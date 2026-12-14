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
    /// Tier 7 — the playtest golden (Post. 14): the committed dev-world hub smoke completes with A1, A2 and
    /// A5 achieved and every other criterion out of scope, inside the resolved-decision-1 time budget.
    /// A failure here means a dev-world, engine or walker change broke the new-player path.
    /// </summary>
    public sealed class DevWorldHubSmokeGolden
    {
        [Fact]
        public async Task Hub_smoke_completes_with_A1_A2_A5_achieved_inside_ten_seconds()
        {
            var root = TestComposition.FindRepositoryRoot();
            var store = PlaytestRunnerTests.Store();
            var scenario = store.Load(Path.Combine(root, "content", "dev-world", "playtest", "hub-smoke.yaml"));

            var clock = Stopwatch.StartNew();
            var report = await PlaytestRunnerTests.Runner().RunAsync(
                scenario,
                store.ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(scenario.World!, BaseConfiguration: PlaytestHarness.BaseConfiguration()));
            clock.Stop();

            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            foreach (var criterion in new[] { "A1", "A2", "A5" })
            {
                var verdict = report.Verdicts.Single(v => v.Name == criterion);
                Assert.True(verdict.Passed, $"{criterion}: {verdict.Reason}");
            }
            foreach (var criterion in new[] { "A3", "A4", "A6", "A7", "A8" })
                Assert.Null(report.Verdicts.Single(v => v.Name == criterion).Passed);
            Assert.True(
                clock.Elapsed.TotalSeconds <= 10,
                $"The hub smoke took {clock.Elapsed.TotalSeconds:F1} s; resolved decision 1 budgets a playtest golden at 10 s (boot to dispose).");
        }
    }
}
