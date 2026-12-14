using System;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Systems
{
    /// <summary>T11 — the stepped clock moves only when told to.</summary>
    public sealed class SteppedClockTests
    {
        [Fact]
        public void Starts_at_the_fixed_default_epoch()
        {
            var clock = new SteppedClock();
            Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), clock.UtcNow);
            Assert.Equal(DateTimeKind.Utc, clock.UtcNow.Kind);
            Assert.Equal(TimeSpan.Zero, clock.Elapsed);
        }

        [Fact]
        public void Advance_accumulates_and_nothing_else_moves_it()
        {
            var clock = new SteppedClock(new DateTime(2030, 5, 1, 0, 0, 0, DateTimeKind.Utc));
            var before = clock.UtcNow;
            Assert.Equal(before, clock.UtcNow); // never reads the wall clock

            clock.Advance(TimeSpan.FromSeconds(2));
            clock.Advance(TimeSpan.FromSeconds(3));

            Assert.Equal(before.AddSeconds(5), clock.UtcNow);
            Assert.Equal(TimeSpan.FromSeconds(5), clock.Elapsed);
        }

        [Fact]
        public void Advance_never_moves_backwards()
        {
            var clock = new SteppedClock();
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(TimeSpan.FromSeconds(-1)));
        }
    }
}
