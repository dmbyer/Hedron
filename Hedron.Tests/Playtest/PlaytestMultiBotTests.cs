using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>Tier 3 — <c>--bots N</c>: N copies of each scenario bot share one world and compete through the normal command path (R21).</summary>
    public sealed class PlaytestMultiBotTests : IDisposable
    {
        private readonly PlaytestFixtureContent _fixture = new();
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-multibot-" + Guid.NewGuid().ToString("N"));

        public PlaytestMultiBotTests() => Directory.CreateDirectory(_temp);

        public void Dispose()
        {
            _fixture.Dispose();
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private const string Plan = """
            schemaVersion: 1
            name: multibot-fixture
            seed: 1
            maxTicks: 800
            criteria: [A2, A8]
            bots:
              - name: Bota
                policy: acceptanceWalker
                plan:
                  - phase: onboard
                    steps:
                      - { do: east, expect: { movedTo: room.fx.yard } }
                  - { phase: hunt, tier: 0, band: 1, target: mob.fx.rat, kills: 1, maxTicks: 400 }
            """;

        [Fact]
        public async Task Two_copies_enter_one_world_both_act_and_each_is_measured_on_its_own()
        {
            var path = Path.Combine(_temp, "scenario.yaml");
            File.WriteAllText(path, Plan);
            var store = PlaytestRunnerTests.Store();
            var scenario = store.ExpandBots(store.Load(path), 2);

            var result = await PlaytestRunnerTests.Runner().RunWithFindingsAsync(
                scenario,
                store.ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration(), ScenarioDisplayPath: path, BotCopies: 2));

            var report = result.Report;
            Assert.Equal(new[] { "BotaA", "BotaB" }, report.Bots.Select(b => b.Name));
            Assert.All(report.Bots, b => Assert.NotEmpty(b.ActionLog));
            // Kills are attributed to the bot that made them: each copy's own A2 verdict is graded.
            Assert.Equal(2, report.Verdicts.Count(v => v.Name == "A2"));
            Assert.Equal(2, report.Verdicts.Count(v => v.Name == "A8"));
            Assert.All(result.Findings.Findings, f => Assert.Equal("Bota", f.BotBase));
        }
    }
}
