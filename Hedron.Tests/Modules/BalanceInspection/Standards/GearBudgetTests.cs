using System.Collections.Generic;
using Hedron.Core;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Xunit;

namespace Hedron.Tests.Modules.BalanceInspection.Standards
{
    /// <summary>Tier 1 — <see cref="GearBudget"/>: an item's worn slots → its share of a full gear set (gap slice 5d, decision 24).</summary>
    public sealed class GearBudgetTests
    {
        private static readonly GearBudget Defaults = new(BalanceStandardsDefaults.GearSlotUnits);

        [Fact]
        public void The_default_full_set_is_eight_units_weapons_and_body_armor_heaviest()
        {
            Assert.Equal(8.0, Defaults.TotalUnits, precision: 12);
            Assert.Equal(2.0, Defaults.SlotUnits[WornSlot.MainHand]);
            Assert.Equal(1.5, Defaults.SlotUnits[WornSlot.Chest]);
            Assert.Equal(0.1, Defaults.SlotUnits[WornSlot.Finger]);
        }

        [Theory]
        [InlineData(new[] { WornSlot.MainHand }, 0.25)]
        [InlineData(new[] { WornSlot.Chest }, 0.1875)]
        [InlineData(new[] { WornSlot.Hands }, 0.0625)]
        [InlineData(new[] { WornSlot.Finger }, 0.0125)]
        [InlineData(new[] { WornSlot.MainHand, WornSlot.OffHand }, 0.375)] // a two-slot item counts each
        [InlineData(new[] { WornSlot.MainHand, WornSlot.MainHand }, 0.25)] // a repeated slot counts once
        public void Share_is_the_items_slot_units_over_the_full_set(WornSlot[] slots, double expected)
            => Assert.Equal(expected, Defaults.Share(slots), precision: 12);

        [Fact]
        public void An_item_with_no_slot_reads_on_the_full_set_rung()
        {
            Assert.Equal(1.0, Defaults.Share(null));
            Assert.Equal(1.0, Defaults.Share(new List<WornSlot>()));
        }

        [Fact]
        public void A_slot_missing_from_the_table_counts_zero()
        {
            var partial = new GearBudget(new Dictionary<WornSlot, double> { [WornSlot.MainHand] = 1.0, [WornSlot.Chest] = 1.0 });

            Assert.Equal(0.5, partial.Share(new[] { WornSlot.MainHand, WornSlot.Neck }), precision: 12);
            Assert.Equal(1.0, partial.Share(new[] { WornSlot.Neck }));
        }
    }
}
