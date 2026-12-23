using System.Collections.Generic;
using System.Linq;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Microsoft.Extensions.Options;
using Xunit;
using Hedron.Tests.Harness;

namespace Hedron.Tests.Simulation
{
    /// <summary>
    /// Tier 1 — <see cref="CalibrationScenarioComposer"/> + <see cref="CalibrationItemSource"/>
    /// (balance-calibration WP2, Postcondition 16).
    /// </summary>
    public sealed class CalibrationScenarioComposerTests
    {
        private static readonly IBalanceStandardsRegistry Registry = new BalanceStandardsRegistry(TestTunables.FrozenDocument);

        private static ItemTemplate Item(string id, int tier, int band, params (ScoreId Score, int Magnitude)[] bonuses) =>
            new(id)
            {
                Name = id,
                Tier = tier,
                Band = band,
                StatBonuses = bonuses.Select(b => new EquipmentStatBonus(b.Score, b.Magnitude)).ToList(),
            };

        private static MobTemplate Shop(string id, params string[] stock) => new(id)
        {
            Name = id,
            IsShop = true,
            ShopBaseStock = stock.Select(s => new Hedron.Core.Modules.Shopping.Components.ShopStockRow { BlueprintId = s }).ToList(),
        };

        private static SimulationTestFixtures.InMemoryContentCatalog Catalog() =>
            new SimulationTestFixtures.InMemoryContentCatalog()
                .Add(Item("item.sword", 0, 1, (ScoreId.AttackPower, 2)))
                .Add(Item("item.vest", 0, 1, (ScoreId.Defense, 1)))
                .Add(Item("item.unbanded", 0, 0, (ScoreId.Body, 1)))
                .Add(Item("item.other-cell", 0, 2, (ScoreId.Body, 1)))
                .Add(Item("item.no-bonus", 0, 1))
                .Add(Item("item.not-stocked", 0, 1, (ScoreId.Body, 1)))
                .Add(Shop("mob.shop.a", "item.vest", "item.unbanded", "item.no-bonus"))
                .Add(Shop("mob.shop.b", "item.sword", "item.vest", "item.other-cell"))
                .Add(new MobTemplate("mob.not-a-shop") { ShopBaseStock = new() { new() { BlueprintId = "item.not-stocked" } } });

        [Fact]
        public void Shop_upgrades_are_banded_stocked_items_with_bonuses_at_the_cell_distinct_and_ordinal_sorted()
        {
            var source = SimulationTestFixtures.ItemSource(Catalog(), Registry);

            Assert.Equal(new[] { "item.sword", "item.vest" }, source.ShopUpgradesAt(new PowerBand(0, 1)));
            Assert.Equal(new[] { "item.other-cell" }, source.ShopUpgradesAt(new PowerBand(0, 2)));
            Assert.Empty(source.ShopUpgradesAt(new PowerBand(1, 1)));
        }

        [Fact]
        public void An_item_resolves_to_its_part_and_contribution_reading()
        {
            var source = SimulationTestFixtures.ItemSource(Catalog(), Registry);

            var item = source.Find("item.sword")!;

            Assert.Equal(new PowerBand(0, 1), item.Cell);
            Assert.Equal(2, item.Part.Scores[ScoreId.AttackPower]);
            Assert.Equal(16, item.Reading.Power);           // 2 × weight 8, no tier baseline
            Assert.Equal(0.4, item.Reading.BandSteps, 12);
            Assert.Null(source.Find("mob.shop.a"));
            Assert.Null(source.Find("item.missing"));
        }

        [Fact]
        public void Compose_builds_a_valid_single_anchor_calibration_scenario()
        {
            var composer = new CalibrationScenarioComposer(SimulationTestFixtures.ItemSource(Catalog(), Registry));

            var scenario = composer.Compose(new PowerBand(0, 1), seed: 7, iterations: 50);

            Assert.Equal(ScenarioKind.Calibration, scenario.Kind);
            Assert.Equal(7, scenario.Seed);
            Assert.Equal(50, scenario.Iterations);
            var anchor = Assert.Single(Assert.Single(scenario.Sides).Combatants);
            Assert.Equal(CombatantSourceKind.ReferenceBuild, anchor.Source);
            Assert.Equal((0, 1), (anchor.Tier!.Value, anchor.Band!.Value));
            Assert.Equal(new[] { "item.sword", "item.vest" }, scenario.Calibration!.Items);

            var store = new SimScenarioStore(
                new ISimCombatantPolicy[] { new MeleeOnlyPolicy(), new RoundRobinPolicy(), new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry()) },
                Options.Create(new SimulationOptions()));
            store.Validate(scenario); // does not throw
        }
    }
}
