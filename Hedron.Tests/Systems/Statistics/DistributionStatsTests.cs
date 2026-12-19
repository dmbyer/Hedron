using System.Linq;
using System.Text.Json;
using Hedron.Core.Systems.Statistics;
using Xunit;

namespace Hedron.Tests.Systems.Statistics
{
    /// <summary>
    /// Tier 1 — the shared distribution helper (moved from Simulation to <c>Core/Systems/Statistics</c> for the playtest sweep).
    /// The <c>int</c> form is unchanged; the double form shares its one percentile implementation (INV-19).
    /// </summary>
    public sealed class DistributionStatsTests
    {
        [Fact]
        public void The_int_form_is_unchanged_for_odd_and_even_samples_and_empty()
        {
            var odd = DistributionStats.From(new[] { 5, 1, 3 });
            Assert.Equal(new DistributionStats(3, 3, 1.4, 4.6, 1, 5), odd);

            var even = DistributionStats.From(new[] { 4, 1, 3, 2 });
            Assert.Equal(2.5, even.Median);
            Assert.Equal(1, even.Min);
            Assert.Equal(4, even.Max);

            Assert.Equal(new DistributionStats(0, 0, 0, 0, 0, 0), DistributionStats.From(System.Array.Empty<int>()));
        }

        [Fact]
        public void The_int_form_keeps_integer_min_and_max_in_the_serialized_shape()
        {
            var json = JsonSerializer.Serialize(DistributionStats.From(new[] { 2, 9 }));

            Assert.Contains("\"Min\":2,", json);
            Assert.Contains("\"Max\":9}", json);
            Assert.DoesNotContain("2.0", json);
        }

        [Fact]
        public void The_double_form_gives_min_median_and_max_for_odd_and_even_samples()
        {
            var odd = DoubleDistributionStats.From(new[] { 0.5, 0.1, 0.3 });
            Assert.Equal(0.1, odd.Min);
            Assert.Equal(0.3, odd.Median);
            Assert.Equal(0.5, odd.Max);

            var even = DoubleDistributionStats.From(new[] { 1.5, 0.5, 4.0, 2.5 });
            Assert.Equal(2.0, even.Median);
            Assert.Equal(0.5, even.Min);
            Assert.Equal(4.0, even.Max);

            Assert.Equal(new DoubleDistributionStats(0, 0, 0, 0, 0, 0), DoubleDistributionStats.From(System.Array.Empty<double>()));
        }

        [Fact]
        public void Both_forms_agree_on_the_same_data_and_are_order_independent()
        {
            var ints = new[] { 7, 2, 9, 4, 4, 1 };
            var asInt = DistributionStats.From(ints);
            var asDouble = DoubleDistributionStats.From(ints.Reverse().Select(i => (double)i).ToArray());

            Assert.Equal(asInt.Median, asDouble.Median);
            Assert.Equal(asInt.P10, asDouble.P10);
            Assert.Equal(asInt.P90, asDouble.P90);
            Assert.Equal(asInt.Mean, asDouble.Mean);
        }
    }
}
