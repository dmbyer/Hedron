using System;
using System.IO;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>F2 — same scenario and seed → byte-identical report JSON; a different seed → a different report (Post. 4).</summary>
    public sealed class PlaytestReportDeterminismTests : IDisposable
    {
        private readonly PlaytestFixtureContent _fixture = new();
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-determinism-" + Guid.NewGuid().ToString("N"));

        public PlaytestReportDeterminismTests() => Directory.CreateDirectory(_temp);

        public void Dispose()
        {
            _fixture.Dispose();
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private async Task<string> RunJson(int? seed = null)
        {
            var path = Path.Combine(_temp, "scenario.yaml");
            File.WriteAllText(path, PlaytestRunnerTests.FullPlan);
            var store = PlaytestRunnerTests.Store();
            var scenario = store.Load(path, seed);
            var report = await PlaytestRunnerTests.Runner().RunAsync(
                scenario,
                store.ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration()));
            return PlaytestReportJson.Serialize(report);
        }

        [Fact]
        public async Task The_same_scenario_and_seed_produce_byte_identical_report_json()
        {
            Assert.Equal(await RunJson(), await RunJson());
        }

        [Fact]
        public async Task A_different_seed_produces_a_different_report()
        {
            Assert.NotEqual(await RunJson(1), await RunJson(2));
        }
    }
}
