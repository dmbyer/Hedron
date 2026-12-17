using System.Linq;
using Hedron.Core.Systems.Selection;
using Xunit;

namespace Hedron.Tests.Systems.Selection
{
    /// <summary>Tier 1 — <see cref="EntityStacker"/> (ordinal-targeting P4).</summary>
    public sealed class EntityStackerTests
    {
        [Fact]
        public void Groups_by_key_with_each_row_at_its_first_member()
        {
            // rat#1, field#2, rat#3 → [rat×2, field×1]; expanded order 1, 3, 2.
            var rows = EntityStacker.Stack(new[] { 1, 2, 3 }, id => id == 2 ? "field" : "rat");

            Assert.Equal(new[] { 1, 2 }, rows.Select(r => r.First));
            Assert.Equal(new[] { 2, 1 }, rows.Select(r => r.Count));
            Assert.Equal(new[] { 1, 3, 2 }, EntityStacker.Expand(rows));
        }

        [Fact]
        public void A_null_key_never_stacks()
        {
            var rows = EntityStacker.Stack(new[] { 1, 2, 3 }, _ => null);

            Assert.Equal(3, rows.Count);
            Assert.All(rows, r => Assert.Equal(1, r.Count));
        }
    }
}
