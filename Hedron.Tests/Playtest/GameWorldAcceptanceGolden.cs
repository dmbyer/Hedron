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
    /// Tier 7 — the acceptance golden: one fresh bot plays the committed acceptance session through the whole
    /// new-player loop and all of A1–A8 pass, stated limits included. A failure here means a game world,
    /// balance, engine or walker change broke that loop. It asserts verdicts only, never a metric value.
    /// It shares the 10 s playtest-golden budget with <see cref="GameWorldHubSmokeGolden"/> (3 s); its share is 7 s.
    /// </summary>
    public sealed class GameWorldAcceptanceGolden
    {
        [Fact]
        public async Task Acceptance_completes_with_A1_to_A8_passed_inside_its_budget()
        {
            var store = PlaytestRunnerTests.Store();
            var scenario = store.Load(Path.Combine(TestComposition.GameWorldDirectory(), "playtest", "acceptance.yaml"));

            var clock = Stopwatch.StartNew();
            var report = await PlaytestRunnerTests.Runner().RunAsync(
                scenario,
                store.ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(scenario.World!, BaseConfiguration: PlaytestHarness.BaseConfiguration()));
            clock.Stop();

            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            foreach (var criterion in new[] { "A1", "A2", "A3", "A4", "A5", "A6", "A7", "A8" })
            {
                var verdict = report.Verdicts.Single(v => v.Name == criterion);
                Assert.True(verdict.Passed == true, $"{criterion}: {verdict.Reason}");
            }
            Assert.True(
                clock.Elapsed.TotalSeconds <= 7,
                $"The acceptance run took {clock.Elapsed.TotalSeconds:F1} s; its share of the shared 10 s playtest-golden budget is 7 s (boot to dispose).");
        }
    }
}
