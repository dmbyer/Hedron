using System;

namespace Hedron.Core.Systems
{
    /// <summary>
    /// A production <see cref="IClock"/> that only moves when told to. A playtest world's tick
    /// driver advances it by the heartbeat interval once per step, so every <see cref="IClock"/>
    /// reader (spawn timers, shop restock, account timestamps) and the heartbeat's
    /// <c>Timestamp</c> share one stepped source of game time. Never reads the wall clock.
    /// </summary>
    public sealed class SteppedClock : IClock
    {
        /// <summary>The fixed default epoch, 2026-01-01T00:00:00Z.</summary>
        public static DateTime DefaultEpochUtc => new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private DateTime _now;

        public SteppedClock() : this(DefaultEpochUtc) { }

        public SteppedClock(DateTime epochUtc)
        {
            Epoch = DateTime.SpecifyKind(epochUtc, DateTimeKind.Utc);
            _now = Epoch;
        }

        /// <summary>The instant the clock started at.</summary>
        public DateTime Epoch { get; }

        public DateTime UtcNow => _now;

        /// <summary>Game time elapsed since <see cref="Epoch"/>.</summary>
        public TimeSpan Elapsed => _now - Epoch;

        /// <summary>Moves the clock forward. A negative step is a programming error.</summary>
        public void Advance(TimeSpan delta)
        {
            if (delta < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(delta), delta, "A stepped clock never moves backwards.");
            _now += delta;
        }
    }
}
