using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Web.Services;
using Xunit;

namespace Hedron.Tests.Web
{
    /// <summary>
    /// U12 (PT-2 Post. 4) — the Standards page's document ↔ form mapping: saving any other field
    /// never drops the playtest-expectations section, and its cells round-trip.
    /// </summary>
    public sealed class StandardsFormTests
    {
        private static PlaytestExpectations SampleExpectations() => new(
            new Dictionary<PlaytestMetricId, MetricThreshold>
            {
                [PlaytestMetricId.GameTimeToFirstKill] = new(null, 600),
                [PlaytestMetricId.FailedCommandRate] = new(null, 0.05),
            },
            new[]
            {
                new BandPlaytestExpectations(0, 3, new Dictionary<PlaytestMetricId, MetricThreshold>
                {
                    [PlaytestMetricId.LossRate] = new(0.3, null),
                }),
            });

        [Fact]
        public void Editing_another_field_keeps_the_playtest_expectations()
        {
            var original = BalanceStandardsDefaults.Document with { PlaytestExpectations = SampleExpectations() };

            var form = StandardsForm.FromDocument(original);
            form.BandDriftTolerance = original.BandDriftTolerance + 1;
            form.Cells.First(c => c.Tier == 0 && c.Band == 1).HasOutcomesOverride = true;
            var rebuilt = form.ToDocument();

            Assert.Equal(original.BandDriftTolerance + 1, rebuilt.BandDriftTolerance);
            Assert.Contains(rebuilt.Cells, c => c.Tier == 0 && c.Band == 1 && c.OutcomesOverride is not null);
            AssertSameExpectations(original.PlaytestExpectations, rebuilt.PlaytestExpectations);
        }

        [Fact]
        public void A_document_without_the_section_round_trips_to_Empty()
        {
            var rebuilt = StandardsForm.FromDocument(BalanceStandardsDefaults.Document).ToDocument();

            Assert.True(rebuilt.PlaytestExpectations.IsEmpty);
        }

        [Fact]
        public void An_edited_expectations_cell_round_trips_and_a_blank_row_stays_descriptive()
        {
            var form = StandardsForm.FromDocument(BalanceStandardsDefaults.Document with { PlaytestExpectations = SampleExpectations() });

            form.PlaytestGlobal.Single(r => r.Metric == PlaytestMetricId.CoinEarned).Min = 50;
            form.PlaytestGlobal.Single(r => r.Metric == PlaytestMetricId.FailedCommandRate).Max = null; // cleared → descriptive
            form.PlaytestBands.Add(new StandardsForm.BandThresholdForm { Tier = 0, Band = 1, Metric = PlaytestMetricId.Deaths, Max = 2 });
            var expectations = form.ToDocument().PlaytestExpectations;

            Assert.Equal(new MetricThreshold(50, null), expectations.Global[PlaytestMetricId.CoinEarned]);
            Assert.False(expectations.Global.ContainsKey(PlaytestMetricId.FailedCommandRate));
            Assert.Equal(new MetricThreshold(null, 2), expectations.ThresholdFor(PlaytestMetricId.Deaths, new Hedron.Core.Systems.PowerBand(0, 1)));
            Assert.Equal(new MetricThreshold(0.3, null), expectations.ThresholdFor(PlaytestMetricId.LossRate, new Hedron.Core.Systems.PowerBand(0, 3)));
        }

        [Fact]
        public void The_global_table_lists_every_global_metric_once()
        {
            var form = StandardsForm.FromDocument(BalanceStandardsDefaults.Document);

            Assert.Equal(
                System.Enum.GetValues<PlaytestMetricId>().Where(PlaytestMetrics.IsGlobal),
                form.PlaytestGlobal.Select(r => r.Metric));
        }

        private static void AssertSameExpectations(PlaytestExpectations expected, PlaytestExpectations actual)
        {
            Assert.Equal(expected.Global.OrderBy(e => e.Key), actual.Global.OrderBy(e => e.Key));
            Assert.Equal(expected.Bands.Count, actual.Bands.Count);
            foreach (var row in expected.Bands)
            {
                var match = Assert.Single(actual.Bands, b => b.Tier == row.Tier && b.Band == row.Band);
                Assert.Equal(row.Thresholds.OrderBy(e => e.Key), match.Thresholds.OrderBy(e => e.Key));
            }
        }
    }
}
