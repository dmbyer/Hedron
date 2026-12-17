using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// T16 / T17 — same seed + fixture + script → same per-bot logs, also when worlds run concurrently.
    /// Ordinal targeting P15: with two yard mobs sharing a keyword, <c>kill 2.rat</c> is reproducible.
    /// </summary>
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

        [Fact]
        public async Task An_ordinal_kill_over_a_shared_keyword_targets_the_same_mob_in_identically_seeded_worlds()
        {
            using var fixture = new PlaytestFixtureContent();
            // The yard's wolf also answers to "rat", so the yard holds two "rat"s.
            var wolf = Path.Combine(fixture.Directory, "mobs", $"{PlaytestFixtureContent.WolfId}.yaml");
            File.WriteAllText(wolf, File.ReadAllText(wolf).Replace("keywords:\n- wolf", "keywords:\n- wolf\n- rat"));
            Assert.Contains("- rat", File.ReadAllText(wolf));

            var script = new[] { "east", "kill 2.rat" };
            var first = await RunAsync(fixture.Directory, seed: 7, script);
            var second = await RunAsync(fixture.Directory, seed: 7, script);

            Assert.Equal(first, second);
            var firstTarget = EngagedTarget(first[0]);
            // The yard spawns its rat before its wolf, so room order (entity id) makes the wolf the second "rat".
            Assert.Equal("a training wolf", firstTarget, ignoreCase: true);
            Assert.Equal(firstTarget, EngagedTarget(second[0]));
        }

        /// <summary>The <c>targetName</c> of the bot's first <c>engaged</c> combat line.</summary>
        private static string? EngagedTarget(IReadOnlyList<Observation> log)
        {
            foreach (var o in log)
            {
                using var doc = JsonDocument.Parse(o.Json);
                var root = doc.RootElement;
                if (root.GetProperty("type").GetString() == "combatNarration"
                    && root.TryGetProperty("kind", out var kind) && kind.GetString() == "engaged")
                    return root.GetProperty("targetName").GetString();
            }
            return null;
        }

        /// <summary>Two bots run the combat script; returns each bot's full (tick, seq, json) log.</summary>
        private static async Task<IReadOnlyList<IReadOnlyList<Observation>>> RunAsync(
            string content, int seed, IReadOnlyList<string>? script = null)
        {
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(content, seed, $"det-{seed}"));
            var bots = new[] { await world.AddBotAsync("Bota"), await world.AddBotAsync("Botb") };
            var logs = bots.ToDictionary(b => b, _ => new List<Observation>());

            foreach (var line in script ?? CombatScript)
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
