using Hedron.Core.Systems.Selection;
using Xunit;

namespace Hedron.Tests.Systems.Selection
{
    /// <summary>Tier 1 — <see cref="TargetSpec.Parse"/> grammar (ordinal-targeting P1).</summary>
    public sealed class TargetSpecTests
    {
        [Theory]
        [InlineData("2.sword", "sword", 2)]
        [InlineData("sword", "sword", 1)]
        [InlineData("0.x", "x", 0)]
        [InlineData("-1.sword", "-1.sword", 1)]
        [InlineData("2.", "", 2)]
        [InlineData("2.field rat", "field rat", 2)]
        [InlineData("  3.rat  ", "rat", 3)]
        [InlineData("sword.2", "sword.2", 1)]
        [InlineData("\"short sword\"", "short sword", 1)]
        [InlineData("\"2.short sword\"", "short sword", 2)]
        [InlineData("\"short sword", "short sword", 1)]
        [InlineData("\"\"", "", 1)]
        [InlineData("2.short \t sword", "short sword", 2)]
        public void Parse_splits_a_leading_digits_dot_into_an_ordinal(string text, string keyword, int ordinal)
        {
            var spec = TargetSpec.Parse(text);

            Assert.Equal(keyword, spec.Keyword);
            Assert.Equal(ordinal, spec.Ordinal);
        }

        [Fact]
        public void Parse_clamps_overflowing_digits_to_int_max()
        {
            var spec = TargetSpec.Parse("99999999999999999999.rat");

            Assert.Equal(int.MaxValue, spec.Ordinal);
            Assert.Equal("rat", spec.Keyword);
        }

        [Theory]
        [InlineData("0.rat", false)]
        [InlineData("2.", false)]
        [InlineData("1.rat", true)]
        [InlineData("rat", true)]
        public void CanMatch_needs_a_positive_ordinal_and_a_keyword(string text, bool canMatch) =>
            Assert.Equal(canMatch, TargetSpec.Parse(text).CanMatch);
    }
}
