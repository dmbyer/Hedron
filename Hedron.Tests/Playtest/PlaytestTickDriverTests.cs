using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Events;
using Hedron.Core.Events;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Spawn.Systems;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Sessions;
using Hedron.Core.Systems;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>T13 / T33 — the tick driver's step order, stepped time, per-bot budget and fault policy.</summary>
    public sealed class PlaytestTickDriverTests
    {
        [Fact]
        public async Task A_queued_line_dispatches_before_the_tick_of_the_same_step()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            var order = new Recorder();
            var bus = composer.Get<IEventBus>();
            bus.Subscribe<CommandExecutedEvent>(order);
            bus.Subscribe<HeartbeatTickEvent>(order);

            world.Enqueue(bot, "look");
            await world.StepAsync();

            Assert.Equal(new[] { "command", "tick" }, order.Sequence);
        }

        [Fact]
        public async Task Each_step_publishes_the_next_tick_with_stepped_time()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var ticks = new Recorder();
            composer.Get<IEventBus>().Subscribe<HeartbeatTickEvent>(ticks);
            var clock = composer.Get<IClock>();
            var start = clock.UtcNow;

            await world.StepAsync(3);

            Assert.Equal(new long[] { 1, 2, 3 }, ticks.Ticks.Select(t => t.TickId));
            Assert.All(ticks.Ticks, t => Assert.Equal(TimeSpan.FromMilliseconds(2000), t.Elapsed));
            Assert.Equal(new[] { 1, 2, 3 }.Select(i => new DateTimeOffset(start.AddSeconds(2 * i))), ticks.Ticks.Select(t => t.Timestamp));
            Assert.Equal(start.AddSeconds(6), clock.UtcNow);
            Assert.Equal(3, world.Tick);
        }

        [Theory]
        [InlineData(1, 2)]
        [InlineData(2, 1)]
        public async Task At_most_N_lines_per_bot_dispatch_per_step(int perStep, int leftAfterOneStep)
        {
            using var fixture = new PlaytestFixtureContent();
            var options = PlaytestHarness.Options(fixture.Directory) with { CommandsPerBotPerStep = perStep };
            await using var world = await PlaytestHarness.CreateAsync(options);
            var bot = await world.AddBotAsync("Bota");

            world.Enqueue(bot, "look");
            world.Enqueue(bot, "score");
            world.Enqueue(bot, "look");
            await world.StepAsync();

            Assert.Equal(leftAfterOneStep, world.GetStatus(bot).Queued);
        }

        [Fact]
        public async Task A_vacated_spawn_slot_refills_after_ceil_delay_over_interval_steps()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            var spawns = composer.Get<ISpawnSystem>();
            var start = composer.Get<WorldConfiguration>().StartingRoomEntityId;
            int LivePebbles() => spawns.DescribeRoom(start).Single(r => r.BlueprintId == PlaytestFixtureContent.FoundItemId).Live;
            Assert.Equal(1, LivePebbles());

            // ⌈6 s ÷ 2 s⌉ = 3 steps, counting the step whose dispatch picks the item up
            // (the slot vacates before that step's clock advance).
            world.Enqueue(bot, "get pebble");
            await world.StepAsync(2);
            Assert.Equal(0, LivePebbles());
            await world.StepAsync();
            Assert.Equal(1, LivePebbles());
        }

        [Fact]
        public async Task Tick_publish_fault_is_logged_and_step_completes()
        {
            var clock = new SteppedClock();
            var driver = new PlaytestTickDriver(
                new EchoDispatcher(), new ThrowingTickBus(), clock, TimeSpan.FromSeconds(2), 1, NullLogger.Instance, new PlaytestTickSource());
            var bot = new BotSession(1, "Bota", () => driver.StampTick);
            driver.AddBot(bot);
            bot.EnqueueInput("look");

            await driver.StepAsync();

            Assert.Equal(1, driver.TickFaults);
            Assert.Equal(1, driver.Tick);
            Assert.Equal(new[] { new Observation(1, 1, "echo:look") }, bot.DrainObservations());

            await driver.StepAsync();
            Assert.Equal(2, driver.TickFaults);
            Assert.Equal(2, driver.Tick);
            Assert.Equal(clock.Epoch.AddSeconds(4), clock.UtcNow);
        }

        [Fact]
        public async Task The_tick_source_equals_the_stamp_tick_before_the_steps_first_dispatch()
        {
            var tickSource = new PlaytestTickSource();
            var seen = new List<(long Source, long Stamp)>();
            PlaytestTickDriver? driver = null;
            var dispatcher = new CallbackDispatcher(() => seen.Add((tickSource.CurrentStepTick, driver!.StampTick)));
            driver = new PlaytestTickDriver(
                dispatcher, new ThrowingTickBus(), new SteppedClock(), TimeSpan.FromSeconds(2), 1, NullLogger.Instance, tickSource);
            var bot = new BotSession(1, "Bota", () => driver.StampTick);
            driver.AddBot(bot);

            Assert.Equal(0, tickSource.CurrentStepTick);
            bot.EnqueueInput("look");
            await driver.StepAsync();
            bot.EnqueueInput("look");
            await driver.StepAsync();

            Assert.Equal(new[] { (1L, 1L), (2L, 2L) }, seen);
            Assert.Equal(2, tickSource.CurrentStepTick);
        }

        private sealed class CallbackDispatcher : ICommandDispatcher
        {
            private readonly Action _onDispatch;
            public CallbackDispatcher(Action onDispatch) => _onDispatch = onDispatch;
            public Task DispatchAsync(ISession session, string input)
            {
                _onDispatch();
                return Task.CompletedTask;
            }
        }

        private sealed class Recorder : IEventHandler<CommandExecutedEvent>, IEventHandler<HeartbeatTickEvent>
        {
            public List<string> Sequence { get; } = new();
            public List<HeartbeatTickEvent> Ticks { get; } = new();
            public int Priority => 1000;

            public Task HandleAsync(CommandExecutedEvent @event)
            {
                Sequence.Add("command");
                return Task.CompletedTask;
            }

            public Task HandleAsync(HeartbeatTickEvent @event)
            {
                Sequence.Add("tick");
                Ticks.Add(@event);
                return Task.CompletedTask;
            }
        }

        private sealed class EchoDispatcher : ICommandDispatcher
        {
            public Task DispatchAsync(ISession session, string input) => session.SendLineAsync("echo:" + input);
        }

        private sealed class ThrowingTickBus : IEventBus
        {
            public void Publish<TEvent>(TEvent @event) where TEvent : IEvent => throw new InvalidOperationException("boom");
            public Task PublishAsync<TEvent>(TEvent @event) where TEvent : IEvent => throw new InvalidOperationException("boom");
            public void Subscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent { }
            public void Unsubscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent { }
        }
    }
}
