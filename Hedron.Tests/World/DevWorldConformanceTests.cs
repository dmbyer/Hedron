using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.World
{
    /// <summary>
    /// Content-fixture guard for the dev-world baseline content policy (Phase 5 content drops, D20):
    /// every rule in <see cref="DevWorldConformanceRules"/> run over the committed
    /// <c>content/dev-world/</c>, booted once through the real loader by
    /// <see cref="DevWorldContentFixture"/>. Rules derive hunting areas and bands from content, so
    /// later drops pass unedited. Already guarded in <see cref="DevWorldFixtureTests"/> and not
    /// repeated here: connectivity, the out-of-designation check, the non-PvP hub, grid coordinates.
    /// </summary>
    public sealed class DevWorldConformanceTests : IClassFixture<DevWorldContentFixture>
    {
        private readonly DevWorldContentFixture _world;

        public DevWorldConformanceTests(DevWorldContentFixture world)
        {
            _world = world;
        }

        private static void AssertConforms(IReadOnlyList<string> violations) =>
            Assert.True(violations.Count == 0, string.Join("\n", violations));

        [Fact]
        public void Every_hunting_area_is_designated() =>
            AssertConforms(DevWorldConformanceRules.EveryHuntingAreaIsDesignated(_world.Registry, _world.Placement));

        [Fact]
        public void Every_hunting_mob_is_banded() =>
            AssertConforms(DevWorldConformanceRules.EveryHuntingMobIsBanded(_world.Registry, _world.Placement));

        [Fact]
        public void At_least_one_designated_hunting_area_exists() =>
            AssertConforms(DevWorldConformanceRules.AtLeastOneDesignatedHuntingArea(_world.Registry, _world.Placement, _world.Standards.Tunables));

        [Fact]
        public void Each_designated_hunting_area_has_three_mobs_in_cell() =>
            AssertConforms(DevWorldConformanceRules.EachDesignatedHuntingAreaHasThreeMobsInCell(_world.Registry, _world.Placement));

        [Fact]
        public void Every_hunting_mob_has_coin_loot() =>
            AssertConforms(DevWorldConformanceRules.EveryHuntingMobHasCoinLoot(_world.Registry, _world.Placement));

        [Fact]
        public void Coin_loot_rises_by_band() =>
            AssertConforms(DevWorldConformanceRules.CoinLootRisesByBand(_world.Registry, _world.Placement, _world.Standards.Tunables));

        [Fact]
        public void Every_found_and_shop_item_has_value() =>
            AssertConforms(DevWorldConformanceRules.EveryFoundAndShopItemHasValue(_world.Registry, _world.Placement));

        [Fact]
        public void Every_powered_item_is_banded() =>
            AssertConforms(DevWorldConformanceRules.EveryPoweredItemIsBanded(_world.Registry));

        /// <summary>
        /// Recorded debt (gap slice 5d, decision 25): under the slot-weighted gear budget a B1 stat
        /// item's rung is a few power wide, and today's integer stats can't express items that small
        /// (+1 attack power or defense is already 8 power). These items read several cells high until
        /// slice 5e (combat stat scale) rescales stats and brings them onto their rungs. Mobs, and
        /// every other item, stay a hard guard.
        /// </summary>
        private static readonly string[] RecordedItemDrift =
        {
            "item.b1.leather_vest",
            "item.b1.padded_gloves",
            "item.b1.short_sword",
            "item.b1.wooden_club", // WP4: AttackPower's calibrated weight (31) prices +1 AP past a main-hand share
        };

        private bool IsRecordedDebt(BalanceAuditEntry entry) =>
            entry.Kind == BalanceAuditKind.Item && RecordedItemDrift.Contains(entry.BlueprintId);

        [Fact]
        public void Band_drift_audit_is_clean_outside_the_recorded_item_debt() =>
            AssertConforms(_world.Audit().Audit().Drifted
                .Where(entry => !IsRecordedDebt(entry))
                .Select(entry => $"{entry.Kind} '{entry.BlueprintId}' authored Tier {entry.AuthoredTier} Band {entry.AuthoredBand} " +
                                 $"computes to Tier {entry.ComputedTier} Band {entry.ComputedBand} (drift {entry.Drift}).")
                .ToList());

        /// <summary>The ratchet: when 5e brings a recorded item onto its rung, this fails until its pin is removed.</summary>
        [Fact]
        public void The_recorded_item_drift_is_still_owed()
        {
            var drifted = _world.Audit().Audit().Drifted.Where(IsRecordedDebt).Select(entry => entry.BlueprintId).ToHashSet();
            Assert.All(RecordedItemDrift, id => Assert.Contains(id, drifted));
        }

        [Fact]
        public void Every_committed_scenario_resolves()
        {
            var store = new SimScenarioStore(
                new ISimCombatantPolicy[] { new MeleeOnlyPolicy(), new RoundRobinPolicy(), new CooldownFirstPolicy(new AbilityRegistry()) },
                Options.Create(new SimulationOptions { ScenarioDirectory = _world.ScenarioDirectory }));

            AssertConforms(DevWorldConformanceRules.EveryCommittedScenarioResolves(_world.Registry, store, _world.ScenarioDirectory));
        }
    }
}
