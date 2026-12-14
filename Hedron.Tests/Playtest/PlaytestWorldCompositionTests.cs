using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Events;
using Hedron.Core.Modules.Persistence;
using Hedron.Core.Modules.Playtest.Handlers;
using Hedron.Core.Modules.Time.Events;
using Hedron.Tests.Harness;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>T18 / G3 — a playtest world subscribes exactly the live composition plus the playtest observers.</summary>
    public sealed class PlaytestWorldSubscriptionTests
    {
        [Fact]
        public async Task Playtest_world_subscriptions_equal_live_plus_observers()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);

            var (_, live) = TestComposition.Build(subscribe: true);
            using (live)
            {
                var liveSet = ((EventBus)live.GetRequiredService<IEventBus>()).GetSubscriptions();
                Assert.DoesNotContain(liveSet, s => s.HandlerType.Namespace?.StartsWith("Hedron.Core.Modules.Playtest", StringComparison.Ordinal) == true);

                // G3 (PT-2): the world adds exactly the recorder, at Ai priority, for its 16 events.
                var observers = PlaytestRecorder.ObservedEventTypes
                    .Select(t => (EventType: t, HandlerType: typeof(PlaytestRecorder), Priority: HandlerPriority.Ai));
                Assert.Equal(16, observers.Count());

                static string Key((Type EventType, Type HandlerType, int Priority) s) =>
                    $"{s.EventType.FullName}|{s.HandlerType.FullName}|{s.Priority}";
                var expected = liveSet.Concat(observers).Select(Key).OrderBy(k => k, StringComparer.Ordinal);
                var actual = ((EventBus)composer.Get<IEventBus>()).GetSubscriptions().Select(Key).OrderBy(k => k, StringComparer.Ordinal);
                Assert.Equal(expected, actual);
            }
        }
    }

    /// <summary>T19 — each world persists to its own in-memory database; no file is created.</summary>
    public sealed class PlaytestWorldPersistenceTests
    {
        [Fact]
        public async Task Each_world_has_its_own_in_memory_database_and_bot_entry_writes_to_it()
        {
            using var fixture = new PlaytestFixtureContent();
            var fileDb = Path.Combine(Path.GetTempPath(), $"hedron-playtest-base-{Guid.NewGuid():N}.db");
            var baseConfig = PlaytestHarness.BaseConfiguration(new System.Collections.Generic.Dictionary<string, string?>
            {
                ["Persistence:DatabasePath"] = fileDb,
            });
            var options = PlaytestHarness.Options(fixture.Directory) with { BaseConfiguration = baseConfig };

            var composerA = new CapturingEngineComposer();
            var composerB = new CapturingEngineComposer();
            await using var a = await PlaytestHarness.CreateAsync(options, composerA);
            await using var b = await PlaytestHarness.CreateAsync(options, composerB);
            var pathA = composerA.Get<IOptions<PersistenceOptions>>().Value.DatabasePath;
            var pathB = composerB.Get<IOptions<PersistenceOptions>>().Value.DatabasePath;

            Assert.StartsWith("file:", pathA);
            Assert.Contains("mode=memory", pathA);
            Assert.NotEqual(pathA, pathB);

            await a.AddBotAsync("Bota");

            using (var connection = new SqliteConnection($"Data Source={pathA}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText =
                    "SELECT COUNT(DISTINCT entity_id) FROM entity_components WHERE type_name LIKE '%CharacterComponent%' OR type_name LIKE '%AccountComponent%'";
                Assert.Equal(2L, (long)command.ExecuteScalar()!);
            }

            Assert.False(File.Exists(fileDb));
        }
    }

    /// <summary>T24 — a world is confined to one logical writer.</summary>
    public sealed class PlaytestWorldConfinementTests
    {
        [Fact]
        public async Task Overlapping_calls_throw_while_a_step_is_in_flight()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            var gate = new GateHandler();
            composer.Get<IEventBus>().Subscribe<HeartbeatTickEvent>(gate);

            var inFlight = world.StepAsync();
            await gate.Entered.Task;

            await Assert.ThrowsAsync<InvalidOperationException>(() => world.StepAsync());
            Assert.Throws<InvalidOperationException>(() => world.Enqueue(bot, "look"));
            Assert.Throws<InvalidOperationException>(() => world.Drain(bot));

            gate.Release.SetResult();
            await inFlight;

            world.Enqueue(bot, "look"); // the guard is released once the step completes
        }

        private sealed class GateHandler : Hedron.Core.Events.IEventHandler<HeartbeatTickEvent>
        {
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public int Priority => 1000;

            public async Task HandleAsync(HeartbeatTickEvent @event)
            {
                Entered.TrySetResult();
                await Release.Task;
            }
        }
    }
}
