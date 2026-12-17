using System.Collections.Generic;
using Hedron.Core.Systems.Selection;
using Xunit;

namespace Hedron.Tests.Systems.Selection
{
    /// <summary>Tier 1 — <see cref="OrdinalSelector"/> (ordinal-targeting P3).</summary>
    public sealed class OrdinalSelectorTests
    {
        private static readonly Dictionary<string, string[]> Text = new()
        {
            ["field rat"] = new[] { "a field rat", "rat", "field", "vermin" },
            ["rat"] = new[] { "a rat", "rat" },
            ["longsword"] = new[] { "a longsword", "longsword", "sword" },
        };

        private static bool Pick(string[] ordered, string typed, out string picked) =>
            OrdinalSelector.TrySelect(ordered, TargetSpec.Parse(typed), id => Text[id], out picked);

        [Fact]
        public void Selects_the_nth_match_in_the_given_order()
        {
            var ordered = new[] { "field rat", "longsword", "rat" };

            Assert.True(Pick(ordered, "2.rat", out var picked));
            Assert.Equal("rat", picked);
        }

        [Fact]
        public void Bare_keyword_is_the_first_match()
        {
            Assert.True(Pick(new[] { "longsword", "rat", "field rat" }, "rat", out var picked));
            Assert.Equal("rat", picked);
        }

        [Fact]
        public void An_instance_matching_several_aliases_counts_once()
        {
            // "a field rat" and "rat" both match "rat"/"r", but the field rat is still only #1.
            Assert.True(Pick(new[] { "field rat", "rat" }, "2.r", out var picked));
            Assert.Equal("rat", picked);
        }

        [Fact]
        public void Keyword_prefix_and_case_are_ignored()
        {
            Assert.True(Pick(new[] { "longsword", "longsword" }, "2.LON", out _));
        }

        [Theory]
        [InlineData("0.rat")]
        [InlineData("3.rat")]
        [InlineData("2.")]
        [InlineData("dragon")]
        public void Misses(string typed)
        {
            Assert.False(Pick(new[] { "field rat", "rat" }, typed, out _));
        }
    }
}
