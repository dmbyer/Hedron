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
            ["horned cap"] = new[] { "a horn-studded cap", "cap" },
            ["horn"] = new[] { "a bleached horn", "horn" },
            ["bone"] = new[] { "an old bone", "bone" },
            ["boots"] = new[] { "a pair of hide boots", "boots", "hide", "armor" },
            ["hide"] = new[] { "a scrap of hide", "hide", "scrap" },
            ["axe"] = new[] { "an iron hand axe", "axe", "hand", "iron" },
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
        [InlineData("field rat", "field rat")]
        [InlineData("FIELD RA", "field rat")]
        [InlineData("a field rat", "field rat")]
        [InlineData("old bone", "bone")]
        [InlineData("hide boots", "boots")]
        [InlineData("iron axe", "axe")]
        [InlineData("horn cap", "horned cap")]
        [InlineData("hide armor", "boots")]
        public void Several_words_match_when_each_begins_a_word_of_the_name_or_a_keyword(string typed, string expected)
        {
            Assert.True(Pick(new[] { "rat", "field rat", "hide", "horn", "bone", "boots", "axe", "horned cap" }, typed, out var picked));
            Assert.Equal(expected, picked);
        }

        [Fact]
        public void A_full_name_ordinal_counts_only_the_instances_with_that_name()
        {
            var ordered = new[] { "field rat", "rat", "field rat" };

            Assert.True(OrdinalSelector.TrySelect(
                new[] { 0, 1, 2 }, TargetSpec.Parse("2.field rat"), i => Text[ordered[i]], out var index));
            Assert.Equal(2, index);
            Assert.False(Pick(ordered, "3.field rat", out _));
        }

        [Fact]
        public void A_typed_article_asks_for_the_name_as_shown()
        {
            Assert.True(Pick(new[] { "field rat", "rat" }, "a rat", out var picked));
            Assert.Equal("rat", picked);
        }

        [Fact]
        public void One_word_never_matches_a_later_word_of_the_name()
        {
            // Otherwise "horn" would start meaning the cap, and every `N.horn` would shift by one.
            Assert.True(Pick(new[] { "horned cap", "horn" }, "horn", out var picked));
            Assert.Equal("horn", picked);
        }

        [Theory]
        [InlineData("0.rat")]
        [InlineData("3.rat")]
        [InlineData("2.")]
        [InlineData("dragon")]
        [InlineData("hide rat")]
        [InlineData("field rats")]
        public void Misses(string typed)
        {
            Assert.False(Pick(new[] { "field rat", "rat" }, typed, out _));
        }
    }
}
