using System.Collections.Generic;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 1 — the three built-in <see cref="ISimCombatantPolicy"/> decision tables (Postcondition 7).</summary>
    public sealed class SimPolicyTests
    {
        private static SandboxWorld NewWorld()
        {
            var factory = new SandboxWorldFactory(
                new AbilityRegistry(), new EffectRegistry(),
                new PowerBudgetSystem(PowerBudgetTunables.Default), Options.Create(new DeathOptions()));
            return factory.Create(new FakeRandom(1));
        }

        private static uint NewCombatant(SandboxWorld world, int stamina = 1000, int mana = 1000)
        {
            var entity = world.EntityService.CreateEntity();
            world.EntityService.AddComponent(entity.Id, new AttributesComponent { Body = 200, Mind = 200, Spirit = 200, Attunement = 200, Level = 1 });
            world.EntityService.AddComponent(entity.Id, new PoolsComponent
            {
                MaxHp = 2000, CurrentHp = 2000,
                MaxMana = 1000, CurrentMana = mana,
                MaxStamina = 1000, CurrentStamina = stamina,
                MaxAstra = 200, CurrentAstra = 200,
            });
            return entity.Id;
        }

        // ── MeleeOnlyPolicy ───────────────────────────────────────────────────

        [Fact]
        public void MeleeOnlyPolicy_AlwaysReturnsMelee()
        {
            var world = NewWorld();
            var self = NewCombatant(world);
            world.Abilities.Learn(self, "kick");

            var policy = new MeleeOnlyPolicy();
            Assert.IsType<SimAction.MeleeAttack>(policy.ChooseAction(world, self, self, 0));
        }

        // ── RoundRobinPolicy ──────────────────────────────────────────────────

        [Fact]
        public void RoundRobinPolicy_EmptyKit_ReturnsMelee()
        {
            var world = NewWorld();
            var self = NewCombatant(world);

            var policy = new RoundRobinPolicy();
            Assert.IsType<SimAction.MeleeAttack>(policy.ChooseAction(world, self, self, 0));
        }

        [Fact]
        public void RoundRobinPolicy_CyclesThroughKnownAbilities()
        {
            var world = NewWorld();
            var self = NewCombatant(world);
            world.Abilities.Learn(self, "kick");
            world.Abilities.Learn(self, "empower");

            var policy = new RoundRobinPolicy();
            var first = Assert.IsType<SimAction.UseAbility>(policy.ChooseAction(world, self, self, 0));
            var second = Assert.IsType<SimAction.UseAbility>(policy.ChooseAction(world, self, self, 1));
            var third = Assert.IsType<SimAction.UseAbility>(policy.ChooseAction(world, self, self, 2));

            Assert.Equal("kick", first.AbilityId);
            Assert.Equal("empower", second.AbilityId);
            Assert.Equal("kick", third.AbilityId); // wraps
        }

        // ── CooldownFirstPolicy ───────────────────────────────────────────────

        [Fact]
        public void CooldownFirstPolicy_EmptyKit_ReturnsMelee()
        {
            var world = NewWorld();
            var self = NewCombatant(world);

            var policy = new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry());
            Assert.IsType<SimAction.MeleeAttack>(policy.ChooseAction(world, self, self, 0));
        }

        [Fact]
        public void CooldownFirstPolicy_PicksFirstOffCooldownAffordableAbility()
        {
            var world = NewWorld();
            var self = NewCombatant(world);
            world.Abilities.Learn(self, "kick");
            world.Abilities.Learn(self, "empower");

            var policy = new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry());
            var action = Assert.IsType<SimAction.UseAbility>(policy.ChooseAction(world, self, self, 0));
            Assert.Equal("kick", action.AbilityId);
        }

        [Fact]
        public void CooldownFirstPolicy_SkipsAbilityOnCooldown()
        {
            var world = NewWorld();
            var self = NewCombatant(world);
            world.Abilities.Learn(self, "kick");
            world.Abilities.Learn(self, "empower");

            // Put "kick" on cooldown via the real system entry point (mirrors live behavior).
            world.Abilities.Activate(self, "kick", self);

            var policy = new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry());
            var action = Assert.IsType<SimAction.UseAbility>(policy.ChooseAction(world, self, self, 0));
            Assert.Equal("empower", action.AbilityId);
        }

        [Fact]
        public void CooldownFirstPolicy_SkipsUnaffordableAbility()
        {
            var world = NewWorld();
            var self = NewCombatant(world, stamina: 0, mana: 1000);
            world.Abilities.Learn(self, "kick");    // costs 200 stamina — unaffordable
            world.Abilities.Learn(self, "empower"); // costs 200 mana — affordable

            var policy = new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry());
            var action = Assert.IsType<SimAction.UseAbility>(policy.ChooseAction(world, self, self, 0));
            Assert.Equal("empower", action.AbilityId);
        }

        [Fact]
        public void CooldownFirstPolicy_AllUnusable_ReturnsMelee()
        {
            var world = NewWorld();
            var self = NewCombatant(world, stamina: 0, mana: 0);
            world.Abilities.Learn(self, "kick");
            world.Abilities.Learn(self, "empower");

            var policy = new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry());
            Assert.IsType<SimAction.MeleeAttack>(policy.ChooseAction(world, self, self, 0));
        }

        [Theory]
        [InlineData(200, false)]
        [InlineData(201, true)]
        public void CooldownFirstPolicy_PaysAnHpCostOnlyWhenHpStaysAboveZero(int hp, bool casts)
        {
            var world = NewWorld();
            var self = NewCombatant(world, mana: 1000);
            world.Abilities.Learn(self, "blood_pact"); // costs 200 HP and 300 mana
            world.Attributes.SetCurrentHp(self, hp);

            var policy = new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry());

            Assert.Equal(casts, policy.ChooseAction(world, self, self, 0) is SimAction.UseAbility);
        }

        // ── CooldownFirstPolicy: the pure-heal rule (sim-ability-fidelity) ──────

        private static SimAction Choose(SandboxWorld world, uint self) =>
            SimulationTestFixtures.NewCooldownFirstPolicy().ChooseAction(world, self, self, 0);

        [Theory]
        [InlineData(2000, false)]
        [InlineData(1601, false)] // 399 missing
        [InlineData(1600, true)]  // 400 missing
        public void A_pure_heal_is_used_only_when_none_of_it_would_be_wasted(int currentHp, bool used)
        {
            var world = NewWorld();
            var self = NewCombatant(world);
            world.Abilities.Learn(self, "mend");
            world.Attributes.SetCurrentHp(self, currentHp);

            Assert.Equal(used ? SimAction.Ability("mend") : SimAction.Melee, Choose(world, self));
        }

        [Theory]
        [InlineData(2001, false)]
        [InlineData(2000, true)]
        public void The_heal_rule_measures_against_the_effective_maximum(int currentHp, bool used)
        {
            var world = NewWorld();
            var self = NewCombatant(world);
            world.Abilities.Learn(self, "mend");
            world.Abilities.Learn(self, "toughness"); // effective HpMax 2400 over a base of 2000
            world.Attributes.SetCurrentHp(self, currentHp);

            Assert.Equal(used ? SimAction.Ability("mend") : SimAction.Melee, Choose(world, self));
        }

        [Fact]
        public void A_skipped_heal_falls_through_to_the_next_ability()
        {
            var world = NewWorld();
            var self = NewCombatant(world);
            world.Abilities.Learn(self, "mend");
            world.Abilities.Learn(self, "kick");

            Assert.Equal(SimAction.Ability("kick"), Choose(world, self));
        }

        private sealed class OneAbility : DefinitionRegistry<string, AbilityDefinition>, IAbilityRegistry
        {
            public OneAbility(AbilityDefinition row) : base(new[] { row }, d => d.Id) { }
        }

        [Theory]
        [InlineData(Targeting.Self, new[] { "mend_heal", "empower" })] // a buff attached
        [InlineData(Targeting.Self, new[] { "regen" })]                // periodic
        [InlineData(Targeting.Target, new[] { "mend_heal" })]          // aimed at a target
        [InlineData(Targeting.Self, new[] { "mend_heal", "no_such_effect" })]
        public void Anything_but_a_pure_heal_is_never_skipped(Targeting targeting, string[] effects)
        {
            var abilities = new OneAbility(new AbilityDefinition(
                "probe", "Probe", AbilityKind.Spell, Activation.Active, targeting,
                Costs: new List<ResourceCost>(), Effects: effects, CooldownSeconds: 6f));
            var world = SimulationTestFixtures.NewSandboxWorld(new FakeRandom(1), abilities);
            var self = NewCombatant(world); // full HP
            world.Abilities.Learn(self, "probe");

            var policy = new CooldownFirstPolicy(abilities, new EffectRegistry());

            Assert.Equal(SimAction.Ability("probe"), policy.ChooseAction(world, self, self, 0));
        }
    }
}
