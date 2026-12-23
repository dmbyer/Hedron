using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.World
{
    /// <summary>
    /// Content-fixture guard for the game world baseline content policy (Phase 5 content drops, D20):
    /// every rule in <see cref="GameWorldConformanceRules"/> run over the committed
    /// <c>content/world/</c>, booted once through the real loader by
    /// <see cref="GameWorldContentFixture"/>. Rules derive hunting areas and bands from content, so
    /// later drops pass unedited. Already guarded in <see cref="GameWorldFixtureTests"/> and not
    /// repeated here: connectivity, the out-of-designation check, the non-PvP hub, grid coordinates.
    /// </summary>
    public sealed class GameWorldConformanceTests : IClassFixture<GameWorldContentFixture>
    {
        private readonly GameWorldContentFixture _world;

        public GameWorldConformanceTests(GameWorldContentFixture world)
        {
            _world = world;
        }

        private static void AssertConforms(IReadOnlyList<string> violations) =>
            Assert.True(violations.Count == 0, string.Join("\n", violations));

        [Fact]
        public void Every_hunting_area_is_designated() =>
            AssertConforms(GameWorldConformanceRules.EveryHuntingAreaIsDesignated(_world.Registry, _world.Placement));

        [Fact]
        public void Every_hunting_mob_is_banded() =>
            AssertConforms(GameWorldConformanceRules.EveryHuntingMobIsBanded(_world.Registry, _world.Placement));

        [Fact]
        public void At_least_one_designated_hunting_area_exists() =>
            AssertConforms(GameWorldConformanceRules.AtLeastOneDesignatedHuntingArea(_world.Registry, _world.Placement, _world.Standards.Tunables));

        [Fact]
        public void Each_designated_hunting_area_has_three_mobs_in_cell() =>
            AssertConforms(GameWorldConformanceRules.EachDesignatedHuntingAreaHasThreeMobsInCell(_world.Registry, _world.Placement));

        [Fact]
        public void Every_hunting_mob_has_coin_loot() =>
            AssertConforms(GameWorldConformanceRules.EveryHuntingMobHasCoinLoot(_world.Registry, _world.Placement));

        [Fact]
        public void Coin_loot_rises_by_band() =>
            AssertConforms(GameWorldConformanceRules.CoinLootRisesByBand(_world.Registry, _world.Placement, _world.Standards.Tunables));

        [Fact]
        public void Every_found_and_shop_item_has_value() =>
            AssertConforms(GameWorldConformanceRules.EveryFoundAndShopItemHasValue(_world.Registry, _world.Placement));

        [Fact]
        public void Every_powered_item_is_banded() =>
            AssertConforms(GameWorldConformanceRules.EveryPoweredItemIsBanded(_world.Registry));

        /// <summary>
        /// Every banded mob and item computes to its authored cell — a hard guard with no exemptions.
        /// (Gap slice 5d recorded four B1 stat items as drift debt; slice 5e's combat stat scale cleared it.)
        /// </summary>
        [Fact]
        public void Band_drift_audit_is_clean() =>
            AssertConforms(_world.Audit().Audit().Drifted
                .Select(entry => $"{entry.Kind} '{entry.BlueprintId}' authored Tier {entry.AuthoredTier} Band {entry.AuthoredBand} " +
                                 $"computes to Tier {entry.ComputedTier} Band {entry.ComputedBand} (drift {entry.Drift}).")
                .ToList());

        [Fact]
        public void Every_committed_scenario_resolves()
        {
            var store = new SimScenarioStore(
                new ISimCombatantPolicy[] { new MeleeOnlyPolicy(), new RoundRobinPolicy(), new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry()) },
                Options.Create(new SimulationOptions { ScenarioDirectory = _world.ScenarioDirectory }));

            AssertConforms(GameWorldConformanceRules.EveryCommittedScenarioResolves(_world.Registry, store, _world.ScenarioDirectory));
        }
    }
}
