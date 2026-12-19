using Hedron.Core.Systems.Statistics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Hedron.Web.Services;
using Xunit;

namespace Hedron.Tests.Web
{
    /// <summary>
    /// Tier 1: <see cref="StandardsCalibration"/>, the Standards page's calibration and
    /// ladder-grading helpers (balance-calibration WP3, Postconditions 24–25). Selection and preview
    /// only; every number comes from Core.
    /// </summary>
    public sealed class StandardsCalibrationTests
    {
        private static readonly DateTime Now = new(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);

        private static ScenarioDefinition Scenario(string name, ScenarioKind kind = ScenarioKind.Combat) => new(
            kind, name, Seed: 1, Iterations: 10, MaxTicksPerRun: 10,
            Sides: new[]
            {
                new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 0, Band: 1) }),
            });

        private static CalibrationResult Result(
            IReadOnlyList<CalibrationScoreRow>? scores = null,
            double? suggestedOffset = 1.6, double currentOffset = 0,
            double fractionCurrent = 1.0, double? gearSetSteps = 1.34) => new(
            Seed: 42, Iterations: 400, Anchor: new PowerBand(0, 1), BandStep: 40, BaselineWinRate: 0.48,
            Yardstick: new CalibrationYardstick(3, 0.9, 0.73, Measurable: true),
            Scores: scores ?? Array.Empty<CalibrationScoreRow>(),
            Spacing: null,
            Offset: new CalibrationOffset(0.85, Array.Empty<CalibrationOffsetPoint>(), 1.1, suggestedOffset, currentOffset, NonMonotonic: false),
            Items: Array.Empty<CalibrationItemRow>(),
            ItemFraction: new CalibrationItemFraction(
                fractionCurrent, BalanceStandardsDefaults.GearShareOfBand,
                new CalibrationGearSet(new[] { "item.sword" }, 2.0, 8.0, 0.9, gearSetSteps, 0.4, 0.125, NoMeasurableEffect: false)),
            OverriddenCells: Array.Empty<PowerBand>());

        private static SimulationReport Report(ScenarioDefinition scenario, CalibrationResult? calibration = null) => new(
            SchemaVersion: 1, Scenario: scenario, GeneratedAt: Now,
            SideAWins: 0, SideBWins: 0, Draws: 0, SideAWinRate: 0, SideBWinRate: 0,
            TicksToKill: new DistributionStats(0, 0, 0, 0, 0, 0),
            SideADamageDealt: new DistributionStats(0, 0, 0, 0, 0, 0),
            SideBDamageDealt: new DistributionStats(0, 0, 0, 0, 0, 0),
            Verdicts: Array.Empty<SimVerdict>(),
            Calibration: calibration);

        private static SimReportSummary Summary(string path, string? name, bool readable = true) =>
            new(path, path + ".json", readable, Now, name);

        // ── LatestCalibration ──

        [Fact]
        public void Latest_calibration_is_the_newest_report_with_a_calibration_section()
        {
            var reports = new Dictionary<string, SimulationReport>
            {
                ["combat"] = Report(Scenario("b1-rat")),
                ["new"] = Report(Scenario("calibration.t0b1", ScenarioKind.Calibration), Result()),
                ["old"] = Report(Scenario("calibration.t0b2", ScenarioKind.Calibration), Result()),
            };
            var newestFirst = new[] { Summary("broken", null, readable: false), Summary("combat", "b1-rat"), Summary("new", "calibration.t0b1"), Summary("old", "calibration.t0b2") };

            var latest = StandardsCalibration.LatestCalibration(newestFirst, path => reports[path]);

            Assert.Equal("calibration.t0b1", latest!.Scenario.Name);
        }

        [Fact]
        public void Latest_calibration_is_null_without_one_and_skips_a_report_that_fails_to_read()
        {
            var newestFirst = new[] { Summary("vanished", "calibration.t0b1"), Summary("combat", "b1-rat") };

            var latest = StandardsCalibration.LatestCalibration(newestFirst, path =>
                path == "vanished" ? throw new System.IO.IOException("gone") : Report(Scenario("b1-rat")));

            Assert.Null(latest);
        }

        // ── LatestPerScenario ──

        [Fact]
        public void Latest_per_scenario_keeps_the_newest_report_of_each_named_scenario_only()
        {
            var reports = new Dictionary<string, SimulationReport>
            {
                ["rat-new"] = Report(Scenario("b1-rat")) with { GeneratedAt = Now.AddHours(1) },
                ["rat-old"] = Report(Scenario("b1-rat")),
                ["boar"] = Report(Scenario("b1-boar")),
                ["other"] = Report(Scenario("editor-scenario")),
            };
            var newestFirst = new[] { Summary("rat-new", "b1-rat"), Summary("other", "editor-scenario"), Summary("rat-old", "b1-rat"), Summary("boar", "b1-boar") };

            var latest = StandardsCalibration.LatestPerScenario(newestFirst, path => reports[path], new[] { "b1-rat", "b1-boar", "b1-snake" });

            Assert.Equal(new[] { "b1-rat", "b1-boar" }, latest.Select(r => r.Scenario.Name));
            Assert.Equal(Now.AddHours(1), latest[0].GeneratedAt);
        }

        // ── LoadCommitted ──

        private sealed class FakeStore : ISimScenarioStore
        {
            public Dictionary<string, Func<ScenarioDefinition>> Files { get; } = new();

            public ScenarioDefinition Load(string path, int? seedOverride = null) => Files[path]();
            public void Validate(ScenarioDefinition scenario) { }
            public Task<string> SaveAsync(ScenarioDefinition scenario, CancellationToken ct = default) => throw new NotSupportedException();
            public IReadOnlyList<ScenarioFileSummary> List() =>
                Files.Keys.Select(path => new ScenarioFileSummary(path, path + ".yaml", path)).ToList();
        }

        [Fact]
        public void Load_committed_skips_calibration_files_and_names_an_invalid_one()
        {
            var store = new FakeStore();
            store.Files["rat"] = () => Scenario("b1-rat");
            store.Files["cal"] = () => Scenario("calibration.t0b1", ScenarioKind.Calibration);
            store.Files["bad"] = () => throw new InvalidOperationException("iterations must be > 0.");

            var committed = StandardsCalibration.LoadCommitted(store);

            Assert.Equal("b1-rat", Assert.Single(committed.Scenarios).Name);
            Assert.Contains("bad.yaml: iterations must be > 0.", Assert.Single(committed.Problems));
        }

        // ── Preview ──

        private static BalanceStandardsDocument Defaults => BalanceStandardsDefaults.Document;

        [Fact]
        public void Adopting_a_weight_moves_the_band_step_and_both_scales_anchors()
        {
            var before = Defaults;
            var after = CalibrationAdoption.Apply(before, new CalibrationAdoptionChoice.Weight(ScoreId.Body, before.Tunables.Weights[ScoreId.Body] * 2));

            var preview = StandardsCalibration.Preview(before, after);

            Assert.Equal(before.Tunables.BandStep(), preview.BandStepBefore);
            Assert.Equal(after.Tunables.BandStep(), preview.BandStepAfter);
            Assert.NotEqual(preview.BandStepBefore, preview.BandStepAfter);
            Assert.True(preview.CharacterAnchorShift > 0);
            Assert.True(preview.MobAnchorShift > 0);
        }

        [Fact]
        public void Adopting_the_mob_offset_moves_only_the_mob_anchors_by_the_offset_in_power()
        {
            var before = Defaults;
            var after = CalibrationAdoption.Apply(before, new CalibrationAdoptionChoice.MobOffset(1.5));

            var preview = StandardsCalibration.Preview(before, after);

            Assert.Equal(preview.BandStepBefore, preview.BandStepAfter);
            Assert.Equal(0, preview.CharacterAnchorShift);
            Assert.Equal(Math.Abs(after.Tunables.ScaleShift(PowerScale.Mob) - before.Tunables.ScaleShift(PowerScale.Mob)), preview.MobAnchorShift);
            Assert.NotEqual(0, preview.MobAnchorShift);
        }

        [Fact]
        public void Adopting_the_item_fraction_moves_no_anchor()
        {
            var after = CalibrationAdoption.Apply(Defaults, new CalibrationAdoptionChoice.ItemFraction(0.5));

            var preview = StandardsCalibration.Preview(Defaults, after);

            Assert.Equal(new AdoptPreview(Defaults.Tunables.BandStep(), Defaults.Tunables.BandStep(), 0, 0), preview);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void A_choice_reads_as_adopted_once_the_document_holds_its_rounded_value(int kind)
        {
            CalibrationAdoptionChoice choice = kind switch
            {
                0 => new CalibrationAdoptionChoice.Weight(ScoreId.AttackPower, 39.16),
                1 => new CalibrationAdoptionChoice.MobOffset(2.2123),
                _ => new CalibrationAdoptionChoice.ItemFraction(0.75),
            };

            Assert.False(StandardsCalibration.IsAdopted(Defaults, choice));
            Assert.True(StandardsCalibration.IsAdopted(CalibrationAdoption.Apply(Defaults, choice), choice));
        }

        // ── Headline ──

        [Fact]
        public void Headline_names_the_anchor_the_weights_that_differ_and_the_suggested_offset()
        {
            var result = Result(scores: new[] { Row(ScoreId.AttackPower, 8, 39.16), Row(ScoreId.Body, 10, 10.2) });

            Assert.Equal(
                "calibration (0,1), seed 42, 400/point: 1 weight(s) differ, mob offset 1.60 (now 0.00)",
                StandardsCalibration.Headline(result));
        }

        [Fact]
        public void Headline_of_an_unmeasurable_yardstick_says_there_are_no_suggestions()
        {
            var result = Result() with { Yardstick = new CalibrationYardstick(3, 0.9, 0.5, Measurable: false) };

            Assert.EndsWith("yardstick unmeasurable, no suggestions", StandardsCalibration.Headline(result));
        }

        // ── Offers ──

        private static CalibrationScoreRow Row(ScoreId score, int configured, double? implied, bool noEffect = false) =>
            new(score, configured, Delta: 2, WinRate: 0.6, BandSteps: implied is null ? null : 0.5, implied, implied - configured, noEffect);

        [Fact]
        public void Offers_a_weight_only_when_measurable_and_different_once_rounded()
        {
            var result = Result(scores: new[]
            {
                Row(ScoreId.AttackPower, 8, 39.16),
                Row(ScoreId.Body, 10, 10.4),           // rounds to the configured weight
                Row(ScoreId.Mind, 3, 0, noEffect: true),
                Row(ScoreId.Defense, 8, null),         // unmeasurable yardstick: no figure
            });

            var weights = StandardsCalibration.Offers(result).OfType<CalibrationAdoptionChoice.Weight>().ToList();

            Assert.Equal(ScoreId.AttackPower, Assert.Single(weights).Score);
        }

        [Fact]
        public void Offers_the_mob_offset_only_when_suggested_and_different_once_rounded()
        {
            Assert.Single(StandardsCalibration.Offers(Result(suggestedOffset: 1.6, fractionCurrent: 0.5)).OfType<CalibrationAdoptionChoice.MobOffset>());
            Assert.Empty(StandardsCalibration.Offers(Result(suggestedOffset: 1.61, currentOffset: 1.6)).OfType<CalibrationAdoptionChoice.MobOffset>());
            Assert.Empty(StandardsCalibration.Offers(Result(suggestedOffset: null)).OfType<CalibrationAdoptionChoice.MobOffset>());
        }

        [Fact]
        public void Offers_the_item_fraction_only_with_gear_set_evidence_and_when_it_differs()
        {
            Assert.Single(StandardsCalibration.Offers(Result(fractionCurrent: 1.0, gearSetSteps: 1.34)).OfType<CalibrationAdoptionChoice.ItemFraction>());
            Assert.Empty(StandardsCalibration.Offers(Result(fractionCurrent: 1.0, gearSetSteps: null)).OfType<CalibrationAdoptionChoice.ItemFraction>());
            Assert.Empty(StandardsCalibration.Offers(Result(fractionCurrent: 0.5, gearSetSteps: 1.34)).OfType<CalibrationAdoptionChoice.ItemFraction>());
        }
    }
}
