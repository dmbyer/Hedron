using System.Collections.Generic;
using System.Linq;
using Hedron.Core;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// Tier 1 — the R2 gear-granularity ratchet (gap slice 5e, P12). Over the <b>shipped</b>
    /// standards document, the lowest cell (0,1) of every slot's item contribution rung must be
    /// wide enough to hold the smallest meaningful item for that slot: +1 Defense on every armor
    /// slot, +1/+2/+3 attack power on the main hand, and one point of some positively weighted
    /// score on each accessory slot. A future recalibration that silently narrows a rung below
    /// that (the pre-5e integer-granularity failure) fails here instead of in authored content.
    /// </summary>
    public sealed class GearGranularityTests
    {
        private static readonly BalanceStandardsDocument Shipped = BalanceStandardsDefaults.Document;
        private static readonly PowerBudgetSystem Oracle = new(Shipped.Tunables);
        private static readonly GearBudget Budget = new(Shipped.GearSlotUnits);

        public static readonly TheoryData<WornSlot> ArmorSlots = new()
        {
            WornSlot.OffHand, WornSlot.Head, WornSlot.Chest, WornSlot.Feet,
            WornSlot.Legs, WornSlot.Hands, WornSlot.Arms, WornSlot.Waist,
        };

        public static readonly TheoryData<WornSlot> AccessorySlots = new()
        {
            WornSlot.Neck, WornSlot.Finger, WornSlot.Finger2, WornSlot.Wrist, WornSlot.Wrist2,
        };

        private static PowerRange LowestCell(WornSlot slot) =>
            Oracle.ContributionRange(ContributionKind.Item, 0, 1, Budget.Share(new[] { slot }));

        private static bool Contains(PowerRange range, double power) =>
            power >= range.MinPower && power < range.MaxPower;

        [Theory]
        [MemberData(nameof(ArmorSlots))]
        public void Every_armor_slot_holds_one_point_of_defense_in_the_lowest_cell(WornSlot slot)
        {
            var range = LowestCell(slot);
            var defense = Shipped.Tunables.Weights[ScoreId.Defense];
            Assert.True(Contains(range, defense), $"{slot}: +1 Defense ({defense}) is outside [{range.MinPower},{range.MaxPower}).");
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void The_main_hand_holds_one_to_three_points_of_attack_power_in_the_lowest_cell(int points)
        {
            var range = LowestCell(WornSlot.MainHand);
            var power = points * Shipped.Tunables.Weights[ScoreId.AttackPower];
            Assert.True(Contains(range, power), $"+{points} AttackPower ({power}) is outside [{range.MinPower},{range.MaxPower}).");
        }

        [Theory]
        [MemberData(nameof(AccessorySlots))]
        public void Every_accessory_slot_holds_one_point_of_some_weighted_score_in_the_lowest_cell(WornSlot slot)
        {
            var range = LowestCell(slot);
            var positiveWeights = Shipped.Tunables.Weights.Values.Where(weight => weight > 0).ToList();
            Assert.Contains(positiveWeights, weight => Contains(range, weight));
        }
    }
}
