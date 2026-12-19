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
    /// Tier 7 — the playtest golden (Post. 14): the committed game world hub smoke completes with A1, A2, A5 and
    /// A8 (no stuck bot) achieved and every other criterion out of scope, inside its share of the Tier 7 budget.
    /// A failure here means a game world, engine or walker change broke the new-player path.
    /// <para>Budget: the playtest goldens share one 10 s allowance (resolved decision 1). Each asserts its own
    /// boot-to-dispose bound, sized from the measured time with CI headroom, and the bounds sum to at most 10 s
    /// (this one 3 s, <see cref="GameWorldB1GrindGolden"/> 3 s). Measured locally: well under 1 s each.</para>
    /// </summary>
    public sealed class GameWorldHubSmokeGolden
    {
        [Fact]
        public async Task Hub_smoke_completes_with_A1_A2_A5_A8_achieved_inside_its_budget()
        {
            var store = PlaytestRunnerTests.Store();
            var scenario = store.Load(Path.Combine(TestComposition.GameWorldDirectory(), "playtest", "hub-smoke.yaml"));

            var clock = Stopwatch.StartNew();
            var report = await PlaytestRunnerTests.Runner().RunAsync(
                scenario,
                store.ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(scenario.World!, BaseConfiguration: PlaytestHarness.BaseConfiguration()));
            clock.Stop();

            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            foreach (var criterion in new[] { "A1", "A2", "A5", "A8" })
            {
                var verdict = report.Verdicts.Single(v => v.Name == criterion);
                Assert.True(verdict.Passed, $"{criterion}: {verdict.Reason}");
            }
            foreach (var criterion in new[] { "A3", "A4", "A6", "A7" })
                Assert.Null(report.Verdicts.Single(v => v.Name == criterion).Passed);
            Assert.True(
                clock.Elapsed.TotalSeconds <= 3,
                $"The hub smoke took {clock.Elapsed.TotalSeconds:F1} s; its share of the shared 10 s playtest-golden budget is 3 s (boot to dispose).");
        }
    }
}
