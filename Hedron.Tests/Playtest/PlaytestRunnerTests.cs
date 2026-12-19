using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit;
using Xunit.Abstractions;

namespace Hedron.Tests.Playtest
{
    /// <summary>F1 / F3 / F4 — the runner over the extended fixture (Post. 3, 8, 9, 11; decision 9).</summary>
    public sealed class PlaytestRunnerTests : IDisposable
    {
        private readonly ITestOutputHelper _log;
        private readonly PlaytestFixtureContent _fixture = new();
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-runner-" + Guid.NewGuid().ToString("N"));

        public PlaytestRunnerTests(ITestOutputHelper log)
        {
            _log = log;
            Directory.CreateDirectory(_temp);
        }

        public void Dispose()
        {
            _fixture.Dispose();
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        /// <summary>
        /// The full walker vocabulary over the fixture: onboard → hunt B1 (the wolf awards kill XP) → rest →
        /// hunt B1 (rats, for coin) → collect → sell → buy+wear → seekDeath B3 → wait → hunt B1.
        /// </summary>
        internal const string FullPlan = """
            schemaVersion: 1
            name: fixture-full
            seed: 1
            maxTicks: 3000
            criteria: [A1, A2, A3, A4, A5, A6, A7, A8]
            bots:
              - name: Bota
                policy: acceptanceWalker
                plan:
                  - phase: onboard
                    steps:
                      - { do: look }
                      - { do: east, expect: { movedTo: room.fx.yard } }
                  - phase: hunt
                    tier: 0
                    band: 1
                    target: mob.fx.wolf
                    kills: 2
                    maxTicks: 600
                  - phase: wait
                    ticks: 30
                  - phase: hunt
                    tier: 0
                    band: 1
                    target: mob.fx.rat
                    kills: 2
                    maxTicks: 600
                  - phase: walk
                    steps:
                      - { do: west, expect: { movedTo: room.fx.start } }
                  - phase: collect
                    item: item.fx.pebble
                  - phase: sell
                    item: item.fx.pebble
                  - phase: buy
                    item: item.fx.stick
                    wear: true
                  - phase: walk
                    steps:
                      - { do: east, expect: moved }
                      - { do: east, expect: { movedTo: room.fx.pit } }
                  - phase: seekDeath
                    tier: 0
                    band: 3
                    target: mob.fx.brute
                    maxTicks: 1200
                  - phase: wait
                    ticks: 5
                  - phase: walk
                    steps:
                      - { do: east, expect: { movedTo: room.fx.yard } }
                  - phase: hunt
                    tier: 0
                    band: 1
                    target: mob.fx.rat
                    kills: 1
                    maxTicks: 600
            """;

        internal static PlaytestRunner Runner(IPlaytestEngineComposer? composer = null) =>
            new(
                new PlaytestWorldFactory(composer ?? new Hedron.Server.Playtest.PlaytestEngineComposer()),
                new IBotPolicy[] { new AcceptanceWalkerPolicy() },
                new PlaytestMetricsSystem(),
                new PlaytestGrader(),
                new PlaytestReportBuilder(),
                new PlaytestStuckDetector(),
                new PlaytestFindingsBuilder());

        internal static PlaytestScenarioStore Store() =>
            new(new IBotPolicy[] { new AcceptanceWalkerPolicy() }, Options.Create(new PlaytestOptions()));

        internal PlaytestScenario Load(string yaml, string fileName = "scenario.yaml")
        {
            var path = Path.Combine(_temp, fileName);
            File.WriteAllText(path, yaml);
            return Store().Load(path);
        }

        internal Task<PlaytestReport> Run(PlaytestScenario scenario, IPlaytestEngineComposer? composer = null, string? standards = null, IConfiguration? baseConfiguration = null) =>
            Runner(composer).RunAsync(
                scenario,
                Store().ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(_fixture.Directory, standards, BaseConfiguration: baseConfiguration ?? PlaytestHarness.BaseConfiguration()));

        private static PlaytestVerdict Verdict(PlaytestReport report, string name) => report.Verdicts.Single(v => v.Name == name);

        // ── F1: the full walker plan ──

        [Fact]
        public async Task A_full_walker_plan_achieves_A1_A2_A4_A5_A6_and_completes()
        {
            var report = await Run(Load(FullPlan));
            _log.WriteLine(new PlaytestReportBuilder().Summarize(report));

            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            foreach (var criterion in new[] { "A1", "A2", "A4", "A5", "A6" })
                Assert.True(Verdict(report, criterion).Passed, $"{criterion}: {Verdict(report, criterion).Reason}");

            // A3 needs an improvement (100 XP on one track); a walker without rest cannot grind that far
            // (decision 8 records the same for game world), so it is measured not achieved here; U8 covers achieved.
            Assert.False(Verdict(report, "A3").Passed);
            // The fixture has no band-2 mobs, so A7's ladder is incomplete; the plan never stalls, so A8 holds.
            Assert.Contains("band 2", Verdict(report, "A7").Reason);
            Assert.True(Verdict(report, "A8").Passed, Verdict(report, "A8").Reason);

            var bot = report.Bots.Single();
            var b3 = bot.Bands.Single(b => b.Band == 3);
            Assert.Equal(1.0, b3.Metrics.Single(m => m.Id == "lossRate").Value);
            Assert.NotEmpty(b3.ConsiderLabels);
        }

        [Fact]
        public async Task A_budget_too_small_ends_budgetExhausted_with_in_scope_criteria_failed()
        {
            var report = await Run(Load(FullPlan.Replace("maxTicks: 3000", "maxTicks: 3")));

            Assert.Equal(PlaytestRunStatus.BudgetExhausted, report.Status);
            Assert.Equal(3, report.TicksRun);
            Assert.False(Verdict(report, "A2").Passed);
            Assert.False(Verdict(report, "A5").Passed);
        }

        [Fact]
        public async Task Unknown_content_fails_before_any_bot_enters_listing_every_miss()
        {
            var yaml = FullPlan
                .Replace("target: mob.fx.brute", "target: mob.does.not.exist")
                .Replace("{ movedTo: room.fx.pit }", "{ movedTo: room.does.not.exist }")
                .Replace("item: item.fx.stick", "item: mob.fx.rat");
            var composer = new CapturingEngineComposer();
            var scenario = Load(yaml);

            var ex = await Assert.ThrowsAsync<PlaytestScenarioContentException>(() => Run(scenario, composer));

            Assert.Contains(ex.Misses, m => m.Contains("mob.does.not.exist"));
            Assert.Contains(ex.Misses, m => m.Contains("room.does.not.exist"));
            Assert.Contains(ex.Misses, m => m.Contains("'mob.fx.rat' is a mob, not a item"));
        }

        [Fact]
        public async Task A_plan_id_missing_from_the_callers_referenced_ids_is_still_flagged()
        {
            var scenario = Load(FullPlan.Replace("target: mob.fx.brute", "target: mob.does.not.exist"));

            var ex = await Assert.ThrowsAsync<PlaytestScenarioContentException>(() => Runner().RunAsync(
                scenario,
                Array.Empty<string>(),
                new PlaytestRunOptions(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration())));

            Assert.Contains(ex.Misses, m => m.Contains("mob.does.not.exist"));
        }

        [Fact]
        public async Task Probing_happens_before_any_bot_enters()
        {
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(_fixture.Directory), composer);

            Assert.False(world.Probe("mob.does.not.exist").Exists);
            Assert.Empty(composer.Get<EntityService>().GetAllComponents<PlayerComponent>());
        }

        // ── F3: probe ──

        [Fact]
        public async Task Probe_returns_kind_keyword_and_band_for_a_mob_and_the_entity_for_a_room()
        {
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(_fixture.Directory));

            var mob = world.Probe(PlaytestFixtureContent.BruteId);
            Assert.Equal((true, DefinitionKind.Mob, "brute", 0, 3), (mob.Exists, mob.Kind, mob.Keyword!, mob.Tier!.Value, mob.Band!.Value));

            var room = world.Probe(PlaytestFixtureContent.StartRoomId);
            Assert.Equal(DefinitionKind.Room, room.Kind);
            Assert.Equal(world.Info.StartingRoomEntityId, room.RoomEntityId);

            Assert.Equal(DefinitionKind.Item, world.Probe(PlaytestFixtureContent.StockItemId).Kind);
            Assert.False(world.Probe("mob.does.not.exist").Exists);
        }

        // ── F4: one standards file plays and grades the run (decision 9) ──

        private const string Smoke = """
            schemaVersion: 1
            name: standards-source
            seed: 1
            maxTicks: 10
            criteria: [A1]
            bots:
              - name: Bota
                policy: acceptanceWalker
                plan:
                  - phase: onboard
                    steps:
                      - { do: look }
            """;

        private static string Standards(double maxFailedRate) =>
            "playtestExpectations:\n  global:\n    failedCommandRate: { max: " +
            maxFailedRate.ToString(CultureInfo.InvariantCulture) + " }\n";

        [Fact]
        public async Task Standards_source_the_worlds_own_file_grades_the_run()
        {
            var dir = Directory.CreateDirectory(Path.Combine(_fixture.Directory, "balance")).FullName;
            File.WriteAllText(Path.Combine(dir, "standards.yaml"), Standards(0.25));

            var verdict = Verdict(await Run(Load(Smoke)), "failedCommandRate");

            Assert.True(verdict.Passed);
            Assert.Contains("0.25", verdict.Reason);
        }

        [Fact]
        public async Task Standards_source_a_named_file_replaces_the_worlds_own()
        {
            var dir = Directory.CreateDirectory(Path.Combine(_fixture.Directory, "balance")).FullName;
            File.WriteAllText(Path.Combine(dir, "standards.yaml"), Standards(0.25));
            var named = Path.Combine(_temp, "named-standards.yaml");
            File.WriteAllText(named, Standards(0.75));

            var verdict = Verdict(await Run(Load(Smoke), standards: named), "failedCommandRate");

            Assert.Contains("0.75", verdict.Reason);
            Assert.DoesNotContain("0.25", verdict.Reason);
        }

        [Fact]
        public async Task Standards_source_the_configured_path_is_never_consulted()
        {
            var configured = Path.Combine(_temp, "configured-standards.yaml");
            File.WriteAllText(configured, Standards(0.5));
            var baseConfiguration = PlaytestHarness.BaseConfiguration(new Dictionary<string, string?> { ["Balance:StandardsPath"] = configured });

            var report = await Run(Load(Smoke), baseConfiguration: baseConfiguration);

            Assert.DoesNotContain(report.Verdicts, v => v.Name == "failedCommandRate");
        }
    }
}
