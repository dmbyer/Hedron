using System;
using System.Collections.Generic;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// Tier 1 — system-unit tests for <see cref="BalanceStandardsRegistry"/>.
    ///
    /// Coverage contract: docs/roadmap/completed/balance-standards-registry.md Test plan
    /// item 8 — dense fill + composition (sparse cells fill with empty gear + global outcomes,
    /// ReferenceSnapshot = base + gear, OutcomesFor prefers the per-cell override).
    /// </summary>
    public sealed class BalanceStandardsRegistryTests
    {
        [Fact]
        public void Sparse_authored_cells_fill_with_a_derived_reference_and_global_outcomes()
        {
            var globalOutcomes = new OutcomeTolerances(0.5, 0.1, 0.65);
            var document = new BalanceStandardsDocument(
                PowerBudgetTunables.Default, BandDriftTolerance: 1, Outcomes: globalOutcomes,
                Cells: Array.Empty<BalanceStandard>());

            var registry = new BalanceStandardsRegistry(document);

            var cell = registry.Get(new PowerBand(3, 2));
            // balance-calibration: an unauthored cell's reference is derived (null = not overridden).
            Assert.Null(cell.ReferenceBuild.GearBonuses);
            Assert.False(registry.IsReferenceOverridden(3, 2));
            Assert.Equal(ReferenceLadder.Derive(PowerBudgetTunables.Default, 3, 2), registry.ReferenceBonuses(3, 2));
            Assert.Empty(cell.ReferenceBuild.AbilityKit);
            Assert.Null(cell.OutcomesOverride);
            Assert.Equal(globalOutcomes, registry.OutcomesFor(3, 2));
        }

        [Fact]
        public void AllIds_covers_every_cell_in_the_dense_table()
        {
            var document = new BalanceStandardsDocument(
                PowerBudgetTunables.Default, BandDriftTolerance: 1, Outcomes: BalanceStandardsDefaults.Outcomes,
                Cells: Array.Empty<BalanceStandard>());

            var registry = new BalanceStandardsRegistry(document);

            var expectedCount = (PowerBudgetTunables.Default.MaxTier + 1) * PowerBudgetTunables.Default.BandsPerTier;
            Assert.Equal(expectedCount, registry.AllIds.Count);
        }

        [Fact]
        public void ReferenceSnapshot_equals_reference_base_scores_plus_cell_gear_bonuses()
        {
            var tunables = PowerBudgetTunables.Default;
            var gear = new Dictionary<ScoreId, int> { [ScoreId.AttackPower] = 5 };
            var cell = new BalanceStandard(1, 2, new ReferenceBuildDefinition(gear, Array.Empty<string>()), null);
            var document = new BalanceStandardsDocument(
                tunables, BandDriftTolerance: 1, Outcomes: BalanceStandardsDefaults.Outcomes, Cells: new[] { cell });

            var registry = new BalanceStandardsRegistry(document);

            var snapshot = registry.ReferenceSnapshot(1, 2);
            Assert.Equal(tunables.ReferenceBaseScores[ScoreId.AttackPower] + 5, snapshot.Scores[ScoreId.AttackPower]);
            Assert.Equal(tunables.ReferenceBaseScores[ScoreId.Body], snapshot.Scores[ScoreId.Body]);
        }

        [Fact]
        public void OutcomesFor_prefers_the_per_cell_override_over_the_global_default()
        {
            var globalOutcomes = new OutcomeTolerances(0.5, 0.1, 0.65);
            var overrideOutcomes = new OutcomeTolerances(0.6, 0.2, 0.75);
            var cell = new BalanceStandard(
                0, 1, new ReferenceBuildDefinition(new Dictionary<ScoreId, int>(), Array.Empty<string>()), overrideOutcomes);
            var document = new BalanceStandardsDocument(
                PowerBudgetTunables.Default, BandDriftTolerance: 1, Outcomes: globalOutcomes, Cells: new[] { cell });

            var registry = new BalanceStandardsRegistry(document);

            Assert.Equal(overrideOutcomes, registry.OutcomesFor(0, 1));
            Assert.Equal(globalOutcomes, registry.OutcomesFor(0, 2));
        }
    
        // ── Playtest expectations (PT-2 Post. 4, U5) ──────────────────────────────

        [Fact]
        public void Registry_serves_the_documents_playtest_expectations_and_Empty_by_default()
        {
            Assert.Same(PlaytestExpectations.Empty, new BalanceStandardsRegistry(BalanceStandardsDefaults.Document).PlaytestExpectations);

            var expectations = new PlaytestExpectations(
                new System.Collections.Generic.Dictionary<PlaytestMetricId, MetricThreshold> { [PlaytestMetricId.LossRate] = new(null, 1) },
                System.Array.Empty<BandPlaytestExpectations>());
            var registry = new BalanceStandardsRegistry(BalanceStandardsDefaults.Document with { PlaytestExpectations = expectations });

            Assert.Same(expectations, registry.PlaytestExpectations);
        }

        [Fact]
        public void ThresholdFor_never_falls_back_between_global_and_band_scopes()
        {
            var global = new MetricThreshold(null, 0.5);
            var band = new MetricThreshold(0.3, null);
            var expectations = new PlaytestExpectations(
                new System.Collections.Generic.Dictionary<PlaytestMetricId, MetricThreshold> { [PlaytestMetricId.DeathsPerHour] = global },
                new[]
                {
                    new BandPlaytestExpectations(0, 3, new System.Collections.Generic.Dictionary<PlaytestMetricId, MetricThreshold>
                    {
                        [PlaytestMetricId.LossRate] = band,
                    }),
                });

            Assert.Same(global, expectations.ThresholdFor(PlaytestMetricId.DeathsPerHour, null));
            Assert.Null(expectations.ThresholdFor(PlaytestMetricId.DeathsPerHour, new PowerBand(0, 3)));
            Assert.Same(band, expectations.ThresholdFor(PlaytestMetricId.LossRate, new PowerBand(0, 3)));
            Assert.Null(expectations.ThresholdFor(PlaytestMetricId.LossRate, null));
            Assert.Null(expectations.ThresholdFor(PlaytestMetricId.LossRate, new PowerBand(0, 1)));
        }
}
}
