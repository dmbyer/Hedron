using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// Tier 7 — the endurance golden (P25): the committed Band 1 grind completes with A3 (a track improves), A4
    /// (the vest is bought with earned coin and worn) and A8 (no stuck bot) achieved. A failure here means a
    /// game world, regeneration, shop or walker change broke the hunt-rest-earn loop. It runs a thousand-odd
    /// steps in well under a second, so it joins the golden inside its 3 s share of the shared 10 s budget
    /// (see <see cref="GameWorldHubSmokeGolden"/>).
    /// </summary>
    public sealed class GameWorldB1GrindGolden
    {
        [Fact]
        public async Task B1_grind_completes_with_A3_A4_A8_achieved_inside_its_budget()
        {
            var store = PlaytestRunnerTests.Store();
            var scenario = store.Load(Path.Combine(TestComposition.GameWorldDirectory(), "playtest", "b1-grind.yaml"));

            var clock = Stopwatch.StartNew();
            var report = await PlaytestRunnerTests.Runner().RunAsync(
                scenario,
                store.ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(scenario.World!, BaseConfiguration: PlaytestHarness.BaseConfiguration()));
            clock.Stop();

            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            foreach (var criterion in new[] { "A3", "A4", "A8" })
            {
                var verdict = report.Verdicts.Single(v => v.Name == criterion);
                Assert.True(verdict.Passed, $"{criterion}: {verdict.Reason}");
            }
            foreach (var criterion in new[] { "A1", "A2", "A5", "A6", "A7" })
                Assert.Null(report.Verdicts.Single(v => v.Name == criterion).Passed);
            Assert.True(
                clock.Elapsed.TotalSeconds <= 3,
                $"The b1 grind took {clock.Elapsed.TotalSeconds:F1} s; its share of the shared 10 s playtest-golden budget is 3 s (boot to dispose).");
        }
    }
}
