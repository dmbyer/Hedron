using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Events;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Systems;
using Microsoft.Extensions.Logging;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// The single writer of a playtest world, and the second <see cref="HeartbeatTickEvent"/>
    /// publisher beside the live heartbeat. One step: (a) each bot, in creation order, dispatches
    /// up to N queued lines; (b) the stepped clock advances by the interval; (c) the tick is
    /// published with <c>Elapsed</c> = the interval, inside a catch-and-log exactly as the live
    /// heartbeat does — the output-flush handler (85) delivers tick-driven output in the same step.
    /// An Initiator: kept out of any <c>*.Systems</c> namespace.
    /// </summary>
    public sealed class PlaytestTickDriver
    {
        private readonly ICommandDispatcher _dispatcher;
        private readonly IEventBus _bus;
        private readonly SteppedClock _clock;
        private readonly TimeSpan _interval;
        private readonly int _commandsPerBotPerStep;
        private readonly ILogger _logger;
        private readonly PlaytestTickSource _tickSource;
        private readonly List<BotSession> _bots = new();

        public PlaytestTickDriver(
            ICommandDispatcher dispatcher,
            IEventBus bus,
            SteppedClock clock,
            TimeSpan interval,
            int commandsPerBotPerStep,
            ILogger logger,
            PlaytestTickSource tickSource)
        {
            if (interval <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(interval), interval, "The step interval must be positive.");
            if (commandsPerBotPerStep < 1)
                throw new ArgumentOutOfRangeException(nameof(commandsPerBotPerStep), commandsPerBotPerStep, "At least one command per bot per step.");
            _dispatcher = dispatcher;
            _bus = bus;
            _clock = clock;
            _interval = interval;
            _commandsPerBotPerStep = commandsPerBotPerStep;
            _logger = logger;
            _tickSource = tickSource;
        }

        /// <summary>The id of the last tick published (0 before the first step).</summary>
        public long Tick { get; private set; }

        /// <summary>
        /// The tick a line delivered now is stamped with: during a step, that step's tick;
        /// between steps, the last published tick.
        /// </summary>
        public long StampTick { get; private set; }

        /// <summary>How many tick publishes threw (caught and logged, as the live heartbeat does).</summary>
        public int TickFaults { get; private set; }

        public TimeSpan Interval => _interval;

        /// <summary>Bots step in the order they were added.</summary>
        public void AddBot(BotSession bot) => _bots.Add(bot);

        public async Task StepAsync()
        {
            var tickId = Tick + 1;
            StampTick = tickId;
            _tickSource.CurrentStepTick = tickId;
            try
            {
                foreach (var bot in _bots)
                {
                    for (var i = 0; i < _commandsPerBotPerStep && bot.TryDequeueInput(out var line); i++)
                        await _dispatcher.DispatchAsync(bot, line).ConfigureAwait(false);
                }

                _clock.Advance(_interval);

                try
                {
                    await _bus.PublishAsync(new HeartbeatTickEvent(tickId, new DateTimeOffset(_clock.UtcNow), _interval))
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    TickFaults++;
                    _logger.LogError(ex, "PlaytestTickDriver: unhandled exception dispatching tick {TickId}.", tickId);
                }
            }
            finally
            {
                Tick = tickId;
            }
        }
    }
}
