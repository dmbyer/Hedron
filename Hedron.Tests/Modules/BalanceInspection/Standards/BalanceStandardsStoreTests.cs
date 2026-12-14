using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// Tier 1/4 — system-unit + YAML round-trip tests for <see cref="BalanceStandardsStore"/>.
    ///
    /// Coverage contract: docs/roadmap/completed/balance-standards-registry.md Test plan
    /// items 3–7, 12 — band-ordering structural rule, defaults fallback, structural fail-fast,
    /// mirror-drift warnings, save→load round-trip + atomicity, ability-kit shape warning.
    /// </summary>
    public sealed class BalanceStandardsStoreTests : IDisposable
    {
        private readonly string _tempDir;
        private readonly string _path;

        public BalanceStandardsStoreTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), $"hedron-standards-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempDir);
            _path = Path.Combine(_tempDir, "standards.yaml");
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        private BalanceStandardsStore BuildStore(CharacterDefaultsOptions? characterDefaults = null) =>
            new(
                Microsoft.Extensions.Options.Options.Create(new BalanceOptions { StandardsPath = _path }),
                Microsoft.Extensions.Options.Options.Create(characterDefaults ?? new CharacterDefaultsOptions()),
                new AbilityRegistry());

        // ── Defaults fallback (Postcondition 3) ───────────────────────────────────

        [Fact]
        public void Missing_file_returns_compiled_defaults_with_no_warnings()
        {
            var store = BuildStore();

            var (document, warnings) = store.Load();

            Assert.Same(BalanceStandardsDefaults.Document, document);
            Assert.Empty(warnings);
            Assert.Equal(0.5, document.Tunables.ContributionLadder[ContributionKind.Item]);
        }

        // ── Band-ordering structural rule (Postcondition 4, item 3) ───────────────

        [Fact]
        public void BandSpan_not_strictly_below_third_of_tier_span_throws()
        {
            File.WriteAllText(_path, "tunables:\n  bandSpan: 999999\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("bandSpan", ex.Message);
        }

        // ── Structural fail-fast (Postcondition 4, item 5) ────────────────────────

        [Fact]
        public void Unknown_score_id_in_gear_bonuses_throws()
        {
            File.WriteAllText(_path, "cells:\n  - tier: 0\n    band: 1\n    gearBonuses:\n      notAScore: 5\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("unknown score id", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Duplicate_cell_throws()
        {
            File.WriteAllText(_path, "cells:\n  - tier: 0\n    band: 1\n  - tier: 0\n    band: 1\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("duplicate", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Out_of_range_cell_tier_throws()
        {
            File.WriteAllText(_path, "cells:\n  - tier: 99\n    band: 1\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("tier", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Negative_band_drift_tolerance_throws()
        {
            File.WriteAllText(_path, "bandDriftTolerance: -1\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("bandDriftTolerance", ex.Message);
        }

        // ── Mirror-drift warnings (Postcondition 5) ────────────────────────────────

        [Fact]
        public void Drifted_maxTier_and_referenceBaseScores_return_one_warning_each_and_do_not_throw()
        {
            File.WriteAllText(
                _path,
                "tunables:\n" +
                "  maxTier: 7\n" +
                "  referenceBaseScores:\n" +
                "    body: 999\n");
            var store = BuildStore();

            var (document, warnings) = store.Load();

            Assert.Equal(7, document.Tunables.MaxTier);
            Assert.Equal(2, warnings.Count);
            Assert.Contains(warnings, w => w.Contains("maxTier", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(warnings, w => w.Contains("referenceBaseScores", StringComparison.OrdinalIgnoreCase));
        }

        // ── Ability-kit shape (Postcondition 10) ───────────────────────────────────

        [Fact]
        public void Unknown_ability_id_in_ability_kit_warns_and_does_not_throw()
        {
            File.WriteAllText(
                _path,
                "cells:\n  - tier: 0\n    band: 1\n    abilityKit:\n      - not_a_real_ability\n");
            var store = BuildStore();

            var (_, warnings) = store.Load();

            Assert.Contains(warnings, w => w.Contains("not_a_real_ability"));
        }

        // ── Contribution ladder (power-contribution-budget, Postcondition 5) ─────

        [Theory]
        [InlineData("0")]
        [InlineData("-0.1")]
        public void Non_positive_contribution_ladder_fraction_throws(string fraction)
        {
            File.WriteAllText(_path, $"tunables:\n  contributionLadder:\n    item: {fraction}\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("contributionLadder.item must be > 0", ex.Message);
        }

        [Theory]
        [InlineData(".nan")]
        [InlineData(".inf")]
        [InlineData("-.inf")]
        public void Non_finite_contribution_ladder_fraction_throws(string fraction)
        {
            File.WriteAllText(_path, $"tunables:\n  contributionLadder:\n    item: {fraction}\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("contributionLadder.item must be a finite number", ex.Message);
        }

        [Fact]
        public void Unknown_contribution_kind_throws()
        {
            File.WriteAllText(_path, "tunables:\n  contributionLadder:\n    spell: 0.3\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("unknown contribution kind 'spell'", ex.Message);
        }

        [Fact]
        public void Non_positive_band_step_throws()
        {
            // tierBaselineStep 0 → TierSpan 0 → BandStep 0. A negative bandSpan keeps the existing
            // "bandSpan strictly below the band step" check quiet, so only the new check can fire.
            File.WriteAllText(_path, "tunables:\n  tierBaselineStep: 0\n  bandSpan: -1\n");
            var store = BuildStore();

            var ex = Assert.Throws<InvalidOperationException>(() => store.Load());
            Assert.Contains("band step", ex.Message);
            Assert.DoesNotContain("must be strictly below", ex.Message);
        }

        [Fact]
        public void Omitted_contribution_ladder_merges_the_compiled_default()
        {
            File.WriteAllText(_path, "tunables:\n  bandSpan: 20\n");
            var store = BuildStore();

            var (document, _) = store.Load();

            Assert.Equal(0.5, document.Tunables.ContributionLadder[ContributionKind.Item]);
        }

        // ── Save → load round-trip + atomicity (Postcondition 8) ──────────────────

        [Fact]
        public async Task SaveAsync_then_Load_round_trips_scalar_and_dictionary_fields()
        {
            var store = BuildStore();
            var gear = new System.Collections.Generic.Dictionary<Hedron.Core.Modules.Stats.ScoreId, int>
            {
                [Hedron.Core.Modules.Stats.ScoreId.AttackPower] = 7,
            };
            var cell = new BalanceStandard(
                2, 1, new ReferenceBuildDefinition(gear, new[] { "kick" }), OutcomesOverride: null);
            var document = new BalanceStandardsDocument(
                PowerBudgetTunables.Default, BandDriftTolerance: 3,
                Outcomes: new OutcomeTolerances(0.55, 0.12, 0.7),
                Cells: new[] { cell });

            var saveResult = await store.SaveAsync(document);
            Assert.True(saveResult.Success);

            var (loaded, warnings) = store.Load();

            Assert.Empty(warnings);
            Assert.Equal(3, loaded.BandDriftTolerance);
            Assert.Equal(0.55, loaded.Outcomes.EqualCellWinRate);
            var loadedCell = Assert.Single(loaded.Cells);
            Assert.Equal(2, loadedCell.Tier);
            Assert.Equal(1, loadedCell.Band);
            Assert.Equal(7, loadedCell.ReferenceBuild.GearBonuses![Hedron.Core.Modules.Stats.ScoreId.AttackPower]);
            Assert.Equal("kick", Assert.Single(loadedCell.ReferenceBuild.AbilityKit));
        }

        [Fact]
        public async Task SaveAsync_then_Load_round_trips_a_non_default_contribution_ladder()
        {
            var store = BuildStore();
            var tunables = PowerBudgetTunables.Default with
            {
                ContributionLadder = new System.Collections.Generic.Dictionary<ContributionKind, double>
                {
                    [ContributionKind.Item] = 0.4,
                },
            };
            var document = new BalanceStandardsDocument(
                tunables, BandDriftTolerance: 1,
                Outcomes: BalanceStandardsDefaults.Outcomes, Cells: Array.Empty<BalanceStandard>());

            var saveResult = await store.SaveAsync(document);
            Assert.True(saveResult.Success);
            Assert.Contains("contributionLadder", File.ReadAllText(_path));

            var (loaded, _) = store.Load();

            Assert.Equal(0.4, loaded.Tunables.ContributionLadder[ContributionKind.Item]);
        }

        [Fact]
        public async Task SaveAsync_writes_atomically_with_no_leftover_tmp_file()
        {
            var store = BuildStore();
            var document = new BalanceStandardsDocument(
                PowerBudgetTunables.Default, BandDriftTolerance: 1,
                Outcomes: BalanceStandardsDefaults.Outcomes, Cells: Array.Empty<BalanceStandard>());

            await store.SaveAsync(document);

            Assert.True(File.Exists(_path));
            Assert.False(File.Exists(_path + ".tmp"));
        }

        [Fact]
        public async Task SaveAsync_refuses_a_zero_contribution_fraction_and_writes_nothing()
        {
            var store = BuildStore();
            var tunables = PowerBudgetTunables.Default with
            {
                ContributionLadder = new System.Collections.Generic.Dictionary<ContributionKind, double>
                {
                    [ContributionKind.Item] = 0,
                },
            };
            var invalid = new BalanceStandardsDocument(
                tunables, BandDriftTolerance: 1,
                Outcomes: BalanceStandardsDefaults.Outcomes, Cells: Array.Empty<BalanceStandard>());

            var result = await store.SaveAsync(invalid);

            Assert.False(result.Success);
            Assert.Contains(result.Errors, e => e.Contains("contributionLadder.item must be > 0"));
            Assert.False(File.Exists(_path));
        }

        [Fact]
        public async Task SaveAsync_refuses_and_writes_nothing_on_structural_failure()
        {
            var store = BuildStore();
            var invalid = new BalanceStandardsDocument(
                PowerBudgetTunables.Default, BandDriftTolerance: -1,
                Outcomes: BalanceStandardsDefaults.Outcomes, Cells: Array.Empty<BalanceStandard>());

            var result = await store.SaveAsync(invalid);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            Assert.False(File.Exists(_path));
        }
            // ── Hunting ladder (balance-calibration WP1, Postcondition 7) ─────────────

        [Fact]
        public void A_missing_hunting_ladder_section_means_the_shipped_defaults()
        {
            File.WriteAllText(_path, "bandDriftTolerance: 1\n");

            var (document, warnings) = BuildStore().Load();

            Assert.Same(BalanceStandardsDefaults.HuntingLadder, document.HuntingLadder);
            Assert.Empty(warnings);
            Assert.True(document.HuntingLadder.TryGetRung(0, out var inCell));
            Assert.Equal(new LadderRung(0, 0.85, 0.75, 0.98), inCell);
        }

        [Fact]
        public async Task SaveAsync_then_Load_round_trips_a_custom_hunting_ladder()
        {
            var ladder = new HuntingLadder(new[]
            {
                new LadderRung(-1, null, 0.9, null),
                new LadderRung(0, 0.8, 0.7, 0.95),
                new LadderRung(1, null, 0.3, 0.6),
            });
            var document = BalanceStandardsDefaults.Document with { HuntingLadder = ladder };

            var result = await BuildStore().SaveAsync(document);
            var (loaded, _) = BuildStore().Load();

            Assert.True(result.Success, string.Join("; ", result.Errors));
            Assert.Equal(ladder.Rungs, loaded.HuntingLadder.Rungs);
        }

        [Theory]
        [InlineData("- {offset: 0, target: 0.85, min: 0.75, max: 0.98}\n- {offset: 0, min: 0.1}", "duplicate offset")]
        [InlineData("- {offset: 0, target: 0.85, min: 0.75, max: 1.5}", "max must be within [0, 1]")]
        [InlineData("- {offset: 0, target: 0.85, min: -0.1, max: 0.98}", "min must be within [0, 1]")]
        [InlineData("- {offset: 0, target: 0.85, min: 0.9, max: 0.8}", "must not exceed max")]
        [InlineData("- {offset: 0, target: 0.5, min: 0.75, max: 0.98}", "must lie inside its window")]
        [InlineData("- {offset: 0, target: 0.85, min: 0.75, max: 0.98}\n- {offset: 1, target: 0.5}", "needs a min, a max, or both")]
        [InlineData("- {offset: 0, min: 0.75, max: 0.98}", "in-cell rung (offset 0) with a target")]
        [InlineData("- {offset: 1, target: 0.5, min: 0.35, max: 0.65}", "in-cell rung (offset 0) with a target")]
        public async Task A_structurally_invalid_hunting_ladder_throws_on_load_and_is_refused_on_save(string rungs, string expected)
        {
            File.WriteAllText(_path, "huntingLadder:\n" + rungs + "\n");

            var ex = Assert.Throws<InvalidOperationException>(() => BuildStore().Load());
            Assert.Contains(expected, ex.Message);

            File.Delete(_path);
            var ladder = ParseRungs(rungs);
            var result = await BuildStore().SaveAsync(BalanceStandardsDefaults.Document with { HuntingLadder = ladder });
            Assert.False(result.Success);
            Assert.Contains(result.Errors, e => e.Contains(expected));
            Assert.False(File.Exists(_path));
        }

        [Fact]
        public void A_window_that_rises_with_the_offset_warns_and_does_not_throw()
        {
            File.WriteAllText(_path,
                "huntingLadder:\n- {offset: 0, target: 0.85, min: 0.75, max: 0.98}\n- {offset: 1, target: 0.9, min: 0.8, max: 0.99}\n");

            var (_, warnings) = BuildStore().Load();

            var warning = Assert.Single(warnings);
            Assert.Contains("windows should fall", warning);
        }

        // Mirrors the inline-flow YAML rung rows above for the SaveAsync half of the theory.
        private static HuntingLadder ParseRungs(string rungs)
        {
            static double? Field(string row, string name)
            {
                var marker = name + ": ";
                var start = row.IndexOf(marker, StringComparison.Ordinal);
                if (start < 0) return null;
                start += marker.Length;
                var end = row.IndexOfAny(new[] { ',', '}' }, start);
                return double.Parse(row[start..end], System.Globalization.CultureInfo.InvariantCulture);
            }

            return new HuntingLadder(rungs.Split('\n').Select(row => new LadderRung(
                (int)Field(row, "offset")!.Value, Field(row, "target"), Field(row, "min"), Field(row, "max"))).ToList());
        }

        // ── Scale offsets (Postcondition 8) ─────────────────────────────────────

        [Fact]
        public void Scale_offsets_merge_sparsely_over_the_compiled_default()
        {
            File.WriteAllText(_path, "tunables:\n  scaleOffsets:\n    mob: 1.1\n");

            var (document, _) = BuildStore().Load();

            Assert.Equal(1.1, document.Tunables.ScaleOffsets[PowerScale.Mob]);
            Assert.Equal(0.0, document.Tunables.ScaleOffsets[PowerScale.Character]);
        }

        [Theory]
        [InlineData("elite: 1", "unknown power scale 'elite'")]
        [InlineData("mob: -0.5", "scaleOffsets.mob must be >= 0")]
        [InlineData("mob: .nan", "scaleOffsets.mob must be a finite number")]
        [InlineData("mob: .inf", "scaleOffsets.mob must be a finite number")]
        [InlineData("character: 0.5", "scaleOffsets.character must be 0")]
        public void An_invalid_scale_offset_throws(string entry, string expected)
        {
            File.WriteAllText(_path, "tunables:\n  scaleOffsets:\n    " + entry + "\n");

            var ex = Assert.Throws<InvalidOperationException>(() => BuildStore().Load());
            Assert.Contains(expected, ex.Message);
        }

        [Fact]
        public async Task SaveAsync_then_Load_round_trips_scale_offsets()
        {
            var tunables = PowerBudgetTunables.Default with
            {
                ScaleOffsets = new Dictionary<PowerScale, double> { [PowerScale.Character] = 0.0, [PowerScale.Mob] = 1.25 },
            };

            await BuildStore().SaveAsync(BalanceStandardsDefaults.Document with { Tunables = tunables });
            var (loaded, _) = BuildStore().Load();

            Assert.Equal(1.25, loaded.Tunables.ScaleOffsets[PowerScale.Mob]);
        }

        // ── Gear slot units (gap slice 5d, decision 24) ─────────────────────────

        [Fact]
        public void Gear_slot_units_default_to_eight_and_merge_sparsely()
        {
            File.WriteAllText(_path, "gearSlotUnits:\n  mainhand: 3\n");

            var (document, _) = BuildStore().Load();

            Assert.Equal(3.0, document.GearSlotUnits[Hedron.Core.WornSlot.MainHand]);
            Assert.Equal(1.5, document.GearSlotUnits[Hedron.Core.WornSlot.Chest]);
            Assert.Equal(Enum.GetValues<Hedron.Core.WornSlot>().Length, document.GearSlotUnits.Count);
            Assert.Equal(8.0, new GearBudget(BalanceStandardsDefaults.GearSlotUnits).TotalUnits, precision: 12);
        }

        [Theory]
        [InlineData("tail: 1", "unknown worn slot 'tail'")]
        [InlineData("chest: 0", "gearSlotUnits.chest must be > 0")]
        [InlineData("chest: -1", "gearSlotUnits.chest must be > 0")]
        [InlineData("chest: .nan", "gearSlotUnits.chest must be a finite number")]
        public void An_invalid_gear_slot_unit_throws(string entry, string expected)
        {
            File.WriteAllText(_path, "gearSlotUnits:\n  " + entry + "\n");

            var ex = Assert.Throws<InvalidOperationException>(() => BuildStore().Load());
            Assert.Contains(expected, ex.Message);
        }

        [Fact]
        public async Task SaveAsync_refuses_a_zero_slot_unit_and_round_trips_a_valid_table()
        {
            var units = new Dictionary<Hedron.Core.WornSlot, double>(BalanceStandardsDefaults.GearSlotUnits)
            {
                [Hedron.Core.WornSlot.Neck] = 0,
            };
            var refused = await BuildStore().SaveAsync(BalanceStandardsDefaults.Document with { GearSlotUnits = units });
            Assert.False(refused.Success);
            Assert.Contains(refused.Errors, e => e.Contains("gearSlotUnits.neck"));

            units[Hedron.Core.WornSlot.Neck] = 0.25;
            await BuildStore().SaveAsync(BalanceStandardsDefaults.Document with { GearSlotUnits = units });
            var (loaded, _) = BuildStore().Load();
            Assert.Equal(0.25, loaded.GearSlotUnits[Hedron.Core.WornSlot.Neck]);
        }

        // ── gearBonuses presence = override (Postcondition 10) ─────────────────

        [Fact]
        public void An_absent_gear_map_is_derived_and_an_empty_one_is_an_override()
        {
            File.WriteAllText(_path,
                "cells:\n" +
                "  - tier: 0\n    band: 2\n    abilityKit: []\n" +
                "  - tier: 0\n    band: 3\n    gearBonuses: {}\n");

            var (document, _) = BuildStore().Load();

            Assert.Null(document.Cells.Single(c => c.Band == 2).ReferenceBuild.GearBonuses);
            Assert.Empty(document.Cells.Single(c => c.Band == 3).ReferenceBuild.GearBonuses!);
        }

        [Fact]
        public async Task Gear_presence_round_trips_through_save()
        {
            var document = BalanceStandardsDefaults.Document with
            {
                Cells = new[]
                {
                    new BalanceStandard(0, 2, new ReferenceBuildDefinition(null, new[] { "kick" }), null),
                    new BalanceStandard(0, 3, new ReferenceBuildDefinition(new Dictionary<ScoreId, int>(), Array.Empty<string>()), null),
                },
            };

            await BuildStore().SaveAsync(document);
            var text = File.ReadAllText(_path);
            var (loaded, _) = BuildStore().Load();

            Assert.Null(loaded.Cells.Single(c => c.Band == 2).ReferenceBuild.GearBonuses);
            Assert.NotNull(loaded.Cells.Single(c => c.Band == 3).ReferenceBuild.GearBonuses);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "gearBonuses"));
        }
    
        // ── Playtest expectations (PT-2 Post. 4, U4) ──────────────────────────────

        [Fact]
        public void An_absent_playtest_expectations_section_is_Empty()
        {
            File.WriteAllText(_path, "bandDriftTolerance: 1\n");

            var (document, _) = BuildStore().Load();

            Assert.Same(PlaytestExpectations.Empty, document.PlaytestExpectations);
            Assert.True(document.PlaytestExpectations.IsEmpty);
        }

        [Fact]
        public void Playtest_expectations_parse_from_the_authored_shape()
        {
            File.WriteAllText(_path,
                "playtestExpectations:\n" +
                "  global:\n" +
                "    gameTimeToFirstKill: { max: 600 }\n" +
                "    failedCommandRate: { max: 0.05 }\n" +
                "  bands:\n" +
                "    - tier: 0\n" +
                "      band: 3\n" +
                "      lossRate: { min: 0.3 }\n");

            var expectations = BuildStore().Load().Document.PlaytestExpectations;

            Assert.Equal(new MetricThreshold(null, 600), expectations.Global[PlaytestMetricId.GameTimeToFirstKill]);
            Assert.Equal(new MetricThreshold(null, 0.05), expectations.Global[PlaytestMetricId.FailedCommandRate]);
            var row = Assert.Single(expectations.Bands);
            Assert.Equal((0, 3), (row.Tier, row.Band));
            Assert.Equal(new MetricThreshold(0.3, null), row.Thresholds[PlaytestMetricId.LossRate]);
        }

        [Fact]
        public async Task Playtest_expectations_round_trip_through_save()
        {
            var store = BuildStore();
            var expectations = new PlaytestExpectations(
                new Dictionary<PlaytestMetricId, MetricThreshold>
                {
                    [PlaytestMetricId.CoinToFirstUpgrade] = new(100, 140),
                    [PlaytestMetricId.DeathsPerHour] = new(null, 2),
                },
                new[]
                {
                    new BandPlaytestExpectations(0, 1, new Dictionary<PlaytestMetricId, MetricThreshold>
                    {
                        [PlaytestMetricId.LossRate] = new(null, 0.2),
                        [PlaytestMetricId.Fights] = new(3, null),
                    }),
                });
            var document = BalanceStandardsDefaults.Document with { PlaytestExpectations = expectations };

            var saved = await store.SaveAsync(document);
            var loaded = store.Load().Document.PlaytestExpectations;

            Assert.True(saved.Success, string.Join("; ", saved.Errors));
            Assert.Equal(expectations.Global.OrderBy(e => e.Key), loaded.Global.OrderBy(e => e.Key));
            var row = Assert.Single(loaded.Bands);
            Assert.Equal(expectations.Bands[0].Thresholds.OrderBy(e => e.Key), row.Thresholds.OrderBy(e => e.Key));
            Assert.DoesNotContain("null", File.ReadAllText(_path).Split("playtestExpectations")[1]);
        }

        [Fact]
        public void Every_playtest_expectations_error_is_reported_at_once()
        {
            File.WriteAllText(_path,
                "playtestExpectations:\n" +
                "  global:\n" +
                "    notAMetric: { max: 1 }\n" +       // unknown metric
                "    xpPerHour: { }\n" +                // neither bound
                "    coinEarned: { min: 9, max: 3 }\n" + // min > max
                "    lossRate: { max: 0.5 }\n" +        // band-only metric in global
                "  bands:\n" +
                "    - tier: 99\n" +                    // tier out of range
                "      band: 1\n" +
                "      kills: { min: 1 }\n" +
                "    - tier: 0\n" +
                "      band: 1\n" +
                "      lossRate: { max: 0.2 }\n" +
                "    - tier: 0\n" +                     // duplicate row
                "      band: 1\n" +
                "      coinSpent: { max: 5 }\n");       // non-band metric in a band row

            var ex = Assert.Throws<InvalidOperationException>(() => BuildStore().Load());

            Assert.Contains("unknown metric 'notAMetric'", ex.Message);
            Assert.Contains("xpPerHour: state min, max or both", ex.Message);
            Assert.Contains("min (9) is greater than max (3)", ex.Message);
            Assert.Contains("'lossRate' is measured per band only", ex.Message);
            Assert.Contains("tier out of range", ex.Message);
            Assert.Contains("duplicate band row", ex.Message);
            Assert.Contains("'coinSpent' is not measured per band", ex.Message);
        }

        [Fact]
        public async Task SaveAsync_refuses_invalid_playtest_expectations()
        {
            var store = BuildStore();
            var bad = new PlaytestExpectations(
                new Dictionary<PlaytestMetricId, MetricThreshold> { [PlaytestMetricId.XpPerHour] = new(null, null) },
                Array.Empty<BandPlaytestExpectations>());

            var result = await store.SaveAsync(BalanceStandardsDefaults.Document with { PlaytestExpectations = bad });

            Assert.False(result.Success);
            Assert.False(File.Exists(_path));
        }
}
}
