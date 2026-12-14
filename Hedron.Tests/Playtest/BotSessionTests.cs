using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>T23 — the playtest transport's stamping, blank-line drop and deterministic ids.</summary>
    public sealed class BotSessionTests
    {
        [Fact]
        public async Task Blank_and_whitespace_lines_are_dropped()
        {
            var session = new BotSession(1, "Bota", () => 0);
            await session.SendLineAsync(string.Empty);
            await session.SendLineAsync("   ");
            await session.SendLineAsync("{\"type\":\"prompt\"}");

            var drained = session.DrainObservations();
            Assert.Single(drained);
            Assert.Empty(session.DrainObservations());
        }

        [Fact]
        public async Task Lines_are_stamped_with_the_current_tick_and_a_running_sequence()
        {
            long tick = 4;
            var session = new BotSession(1, "Bota", () => tick);
            await session.SendLineAsync("a");
            await session.SendLineAsync("b");
            tick = 5;
            await session.SendLineAsync("c");

            Assert.Equal(new[] { new Observation(4, 1, "a"), new Observation(4, 2, "b"), new Observation(5, 3, "c") },
                session.DrainObservations());
        }

        [Fact]
        public void Session_id_is_deterministic_per_index()
        {
            Assert.Equal(new BotSession(2, "Botb", () => 0).SessionId, new BotSession(2, "Other", () => 9).SessionId);
            Assert.NotEqual(new BotSession(0, "Setup", () => 0).SessionId, new BotSession(1, "Bota", () => 0).SessionId);
            Assert.Equal(BotSession.DeterministicId(3), new BotSession(3, "Botc", () => 0).SessionId);
        }

        [Fact]
        public void Transport_is_playtest_without_color_and_binds_its_character()
        {
            var session = new BotSession(1, "Bota", () => 0);
            Assert.Equal("playtest", session.TransportKey);
            Assert.False(session.SupportsColor);
            Assert.Equal(0u, session.PlayerEntityId);
            session.Bind(42);
            Assert.Equal(42u, session.PlayerEntityId);
        }
    }
}
