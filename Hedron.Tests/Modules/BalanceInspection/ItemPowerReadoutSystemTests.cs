using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.BalanceInspection.Systems;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;
using Hedron.Tests.Harness;

namespace Hedron.Tests.Modules.BalanceInspection
{
    /// <summary>
    /// Tier 1 — system-unit tests for <see cref="ItemPowerReadoutSystem"/>, the one composition of
    /// projection + contribution measure + contribution range + drift tolerance that the Blazor
    /// <c>ItemEditor</c> and <c>power &lt;item&gt;</c> both render (power-contribution-budget
    /// Postcondition 6). Defaults: AttackPower/Defense weigh 8, item rung 20 (w 0.5 × step 40).
    /// </summary>
    public sealed class ItemPowerReadoutSystemTests
    {
        private static readonly IBalanceStandardsRegistry Standards =
            new BalanceStandardsRegistry(TestTunables.FrozenDocument);

        private static ItemPowerReadoutSystem NewSystem() => new(
            new PowerBudgetSystem(Standards.Tunables),
            new ItemPowerProjectionSystem(),
            Standards);

        private static ItemTemplate Item(int tier = 0, int band = 0, int attackPower = 0, int defense = 0)
        {
            var template = new ItemTemplate("item.readout") { Name = "Readout", Tier = tier, Band = band };
            if (attackPower != 0) template.StatBonuses.Add(new EquipmentStatBonus(ScoreId.AttackPower, attackPower));
            if (defense != 0) template.StatBonuses.Add(new EquipmentStatBonus(ScoreId.Defense, defense));
            return template;
        }

        [Fact]
        public void Contribution_matches_MeasureContribution_over_the_projection_seam()
        {
            var template = Item(tier: 2, band: 2, attackPower: 2);

            var readout = NewSystem().Read(template);

            var expected = new PowerBudgetSystem(Standards.Tunables)
                .MeasureContribution(ContributionKind.Item, new ItemPowerProjectionSystem().Project(template), 1.0);
            Assert.Equal(expected, readout.Contribution);
            Assert.Equal(16, readout.Contribution.Power); // no tier baseline despite authored tier 2
            Assert.Equal(new PowerBand(0, 1), readout.Contribution.Cell);
        }

        [Fact]
        public void An_item_is_priced_at_its_slot_share()
        {
            // +1 attack power = 8 power. A main hand (¼ of the set: 5-power rungs) reads (0,2); the
            // same stats on a two-handed item (⅜ of the set: 7.5-power rungs) read (0,2) too, and a
            // ring (0.1 of 8 units: ¼-power rungs) reads far higher. Unwearable → full-set rung.
            var mainHand = Item(tier: 0, band: 1, attackPower: 1);
            mainHand.WornSlots.Add(Hedron.Core.WornSlot.MainHand);
            var twoHanded = Item(tier: 0, band: 1, attackPower: 1);
            twoHanded.WornSlots.AddRange(new[] { Hedron.Core.WornSlot.MainHand, Hedron.Core.WornSlot.OffHand });
            var ring = Item(tier: 0, band: 1, attackPower: 1);
            ring.WornSlots.Add(Hedron.Core.WornSlot.Finger);
            var unworn = Item(tier: 0, band: 1, attackPower: 1);

            var system = NewSystem();
            Assert.Equal(new PowerBand(0, 2), system.Read(mainHand).Contribution.Cell);
            Assert.Equal(new PowerRange(0, 5), system.Read(mainHand).AuthoredTargetRange);
            Assert.Equal(new PowerRange(0, 8), system.Read(twoHanded).AuthoredTargetRange); // [0, ceil(7.5))
            Assert.Equal(new PowerBand(0, 2), system.Read(twoHanded).Contribution.Cell);
            Assert.True(Standards.Tunables.GlobalBandIndex(system.Read(ring).Contribution.Cell.Tier, system.Read(ring).Contribution.Cell.Band) > 3);
            Assert.Equal(new PowerBand(0, 1), system.Read(unworn).Contribution.Cell);
            Assert.Equal(new PowerRange(0, 20), system.Read(unworn).AuthoredTargetRange);
        }

        [Fact]
        public void The_authored_tier_and_band_are_echoed_unchanged()
        {
            var readout = NewSystem().Read(Item(tier: 4, band: 3));

            Assert.Equal(4, readout.AuthoredTier);
            Assert.Equal(3, readout.AuthoredBand);
        }

        [Fact]
        public void An_authored_cell_carries_its_contribution_range()
        {
            var readout = NewSystem().Read(Item(tier: 0, band: 2));

            Assert.Equal(new PowerRange(20, 40), readout.AuthoredTargetRange);
        }

        [Fact]
        public void An_unbanded_item_has_no_target_range()
        {
            Assert.Null(NewSystem().Read(Item(tier: 1, band: 0)).AuthoredTargetRange);
        }

        [Fact]
        public void An_out_of_table_authored_cell_yields_no_target_range_rather_than_throwing()
        {
            var system = NewSystem();

            Assert.Null(system.Read(Item(tier: 99, band: 1)).AuthoredTargetRange);
            Assert.Null(system.Read(Item(tier: 0, band: 9)).AuthoredTargetRange);
        }

        [Fact]
        public void An_unbanded_item_never_drifts()
        {
            Assert.False(NewSystem().Read(Item(tier: 6, band: 0, attackPower: 500)).DriftsFromAuthoredCell);
        }

        [Fact]
        public void An_item_authored_at_its_contribution_cell_does_not_drift()
        {
            // +8 attack power = 64 → ladder index 3 → (1,1).
            var readout = NewSystem().Read(Item(tier: 1, band: 1, attackPower: 8));

            Assert.Equal(new PowerBand(1, 1), readout.Contribution.Cell);
            Assert.False(readout.DriftsFromAuthoredCell);
        }

        [Fact]
        public void A_plus_two_attack_item_tagged_1_1_drifts()
        {
            // +2 attack power = 16 → (0,1); authored (1,1) is 3 cells away, past tolerance 1.
            var readout = NewSystem().Read(Item(tier: 1, band: 1, attackPower: 2));

            Assert.Equal(new PowerBand(0, 1), readout.Contribution.Cell);
            Assert.True(readout.DriftsFromAuthoredCell);
        }

        [Fact]
        public void Template_and_component_overloads_read_identically()
        {
            var template = Item(tier: 1, band: 2, attackPower: 5, defense: 3);
            var component = new ItemDataComponent
            {
                Name = "Readout",
                Tier = 1,
                Band = 2,
                StatBonuses = { new EquipmentStatBonus(ScoreId.AttackPower, 5), new EquipmentStatBonus(ScoreId.Defense, 3) },
            };

            var system = NewSystem();

            Assert.Equal(system.Read(template), system.Read(component));
        }

        [Fact]
        public void The_readout_writes_nothing_to_the_template()
        {
            var template = Item(tier: 1, band: 1, attackPower: 2);

            NewSystem().Read(template);

            Assert.Equal(1, template.Tier);
            Assert.Equal(1, template.Band);
            var bonus = Assert.Single(template.StatBonuses);
            Assert.Equal(ScoreId.AttackPower, bonus.TargetScore);
            Assert.Equal(2, bonus.Magnitude);
        }
    }
}
