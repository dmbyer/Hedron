using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// Tier 7 — every scenario committed under <c>content/world/playtest/</c> loads and probes green against the
    /// game world, so an advisory scenario (one outside the per-PR golden) cannot rot when a content id moves
    /// (P24). The golden facts run hub-smoke and the acceptance session; <c>b1-grind</c> is advisory and only loads
    /// and probes here; <c>die-and-recover</c> also runs here, to <c>completed</c> with A8 achieved.
    /// </summary>
    public sealed class CommittedScenarioTests
    {
        private static string ScenarioDirectory() => Path.Combine(TestComposition.GameWorldDirectory(), "playtest");

        [Fact]
        public void Every_committed_scenario_loads()
        {
            var store = PlaytestRunnerTests.Store();
            var files = Directory.GetFiles(ScenarioDirectory(), "*.yaml");
            Assert.NotEmpty(files);
            foreach (var file in files)
                Assert.NotEmpty(store.Load(file).Bots);
        }

        [Fact]
        public void The_acceptance_scenario_is_one_fresh_bot_playing_the_whole_loop()
        {
            var store = PlaytestRunnerTests.Store();
            var scenario = store.Load(Path.Combine(ScenarioDirectory(), "acceptance.yaml"));

            var bot = Assert.Single(scenario.Bots);
            Assert.True(bot.RecoverFromDeath);
            Assert.Empty(scenario.Setup);
            Assert.Equal(Enum.GetValues<AcceptanceCriterion>(), scenario.Criteria);

            var phases = bot.Plan!.Phases;
            var onboard = phases[0];
            Assert.Equal(WalkerPhaseKind.Onboard, onboard.Kind);
            var lines = onboard.Steps.Select(s => s.Do).ToList();
            foreach (var command in new[] { "look", "score", "progress", "inventory", "help", "help getting-started", "list" })
                Assert.Contains(command, lines);
            Assert.Equal("room.east_fields.entrance", onboard.Steps[^1].Expect.RoomId);

            var content = store.ReferencedBlueprintIds(scenario)
                .Where(id => id.StartsWith("mob.", StringComparison.Ordinal) || id.StartsWith("item.", StringComparison.Ordinal));
            Assert.Equal(
                new[]
                {
                    "item.east_fields.leather_vest", "item.east_fields.old_bone",
                    "mob.east_fields.rat", "mob.greywood.lynx", "mob.pale_ridge.bear",
                },
                content.Distinct().OrderBy(id => id, StringComparer.Ordinal));

            foreach (var entrance in new[] { "room.greywood.entrance", "room.pale_ridge.entrance" })
            {
                var walk = phases.Select((phase, i) => (phase, i))
                    .First(p => p.phase.Steps.Any(s => s.Expect.RoomId == entrance)).i;
                Assert.Equal(WalkerPhaseKind.Rest, phases[walk - 1].Kind);
            }
        }

        [Fact]
        public async Task Every_referenced_blueprint_id_resolves_in_one_boot()
        {
            var store = PlaytestRunnerTests.Store();
            var scenarios = Directory.GetFiles(ScenarioDirectory(), "*.yaml").Select(f => store.Load(f)).ToList();
            var ids = new HashSet<string>(scenarios.SelectMany(s => store.ReferencedBlueprintIds(s)));
            Assert.NotEmpty(ids);

            // ValidateAsync boots the world once and probes the union of ids; it throws on an unknown one.
            await PlaytestRunnerTests.Runner().ValidateAsync(
                scenarios[0],
                ids.ToList(),
                new PlaytestRunOptions(scenarios[0].World!, BaseConfiguration: PlaytestHarness.BaseConfiguration()));
        }

        [Fact]
        public async Task Die_and_recover_completes_with_no_stuck_bot()
        {
            var store = PlaytestRunnerTests.Store();
            var scenario = store.Load(Path.Combine(ScenarioDirectory(), "die-and-recover.yaml"));

            var report = await PlaytestRunnerTests.Runner().RunAsync(
                scenario,
                store.ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(scenario.World!, BaseConfiguration: PlaytestHarness.BaseConfiguration()));

            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            var a8 = report.Verdicts.Single(v => v.Name == "A8");
            Assert.True(a8.Passed, a8.Reason);
            var bot = report.Bots.Single();
            Assert.Contains(bot.Phases, p => p.Kind == WalkerPhaseKind.SeekDeath && p.Outcome == PhaseOutcome.Achieved);
            Assert.Empty(bot.StuckEvents);
        }
    }
}
