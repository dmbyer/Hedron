using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>T16 / T17 — same seed + fixture + script → same per-bot logs, also when worlds run concurrently.</summary>
    public sealed class PlaytestDeterminismTests
    {
        private static readonly string[] CombatScript = { "east", "kill rat", "look", "score" };
        private const int Steps = 25;

        [Fact]
        public async Task Same_seed_same_script_same_log()
        {
            using var fixture = new PlaytestFixtureContent();
            var first = await RunAsync(fixture.Directory, seed: 7);
            var second = await RunAsync(fixture.Directory, seed: 7);

            Assert.Equal(first, second);
        }

        [Fact]
        public async Task Different_seed_differs()
        {
            using var fixture = new PlaytestFixtureContent();
            var first = await RunAsync(fixture.Directory, seed: 7);
            var second = await RunAsync(fixture.Directory, seed: 8);

            Assert.NotEqual(first, second);
        }

        [Fact]
        public async Task Concurrent_worlds_match_sequential()
        {
            using var fixture = new PlaytestFixtureContent();
            var sequential = await RunAsync(fixture.Directory, seed: 11);

            var parallel = await Task.WhenAll(
                Task.Run(() => RunAsync(fixture.Directory, seed: 11)),
                Task.Run(() => RunAsync(fixture.Directory, seed: 11)));

            Assert.Equal(parallel[0], parallel[1]);
            Assert.Equal(sequential, parallel[0]);
        }

        /// <summary>Two bots run the combat script; returns each bot's full (tick, seq, json) log.</summary>
        private static async Task<IReadOnlyList<IReadOnlyList<Observation>>> RunAsync(string content, int seed)
        {
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(content, seed, $"det-{seed}"));
            var bots = new[] { await world.AddBotAsync("Bota"), await world.AddBotAsync("Botb") };
            var logs = bots.ToDictionary(b => b, _ => new List<Observation>());

            foreach (var line in CombatScript)
                world.Enqueue(bots[0], line);
            world.Enqueue(bots[1], "east");
            world.Enqueue(bots[1], "look");

            for (var i = 0; i < Steps; i++)
            {
                await world.StepAsync();
                foreach (var bot in bots)
                    logs[bot].AddRange(world.Drain(bot));
            }

            return bots.Select(b => (IReadOnlyList<Observation>)logs[b]).ToList();
        }
    }
}
