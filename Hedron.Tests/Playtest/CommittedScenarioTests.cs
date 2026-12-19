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
    /// (P24). The golden facts run hub-smoke and the grind; <c>die-and-recover</c> runs here as the one advisory
    /// scenario, to <c>completed</c> with A8 achieved.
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
