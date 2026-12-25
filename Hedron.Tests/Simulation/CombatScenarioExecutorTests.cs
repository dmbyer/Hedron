using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Aspects;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;
using Draw = Hedron.Tests.Harness.CountingRandom.Draw;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 3 — <see cref="CombatScenarioExecutor"/> single-run flow (Postconditions 3, 7).</summary>
    public sealed class CombatScenarioExecutorTests
    {
        private static SandboxWorld NewWorld(IRandom random)
        {
            var factory = new SandboxWorldFactory(
                new AbilityRegistry(), new EffectRegistry(),
                new PowerBudgetSystem(PowerBudgetTunables.Default), Options.Create(new DeathOptions()));
            return factory.Create(random);
        }

        private static uint NewMobCombatant(SandboxWorld world, int body, int hp)
        {
            var entity = world.EntityService.CreateEntity();
            world.EntityService.AddComponent(entity.Id, new MobDataComponent { Name = "probe" });
            world.EntityService.AddComponent(entity.Id, new AttributesComponent { Body = body, Mind = 200, Spirit = 200, Attunement = 200, Level = 1 });
            world.EntityService.AddComponent(entity.Id, new PoolsComponent { MaxHp = hp, CurrentHp = hp });
            return entity.Id;
        }

        [Fact]
        public void ExecuteRun_LopsidedMatchup_StrongerSideWinsOnFirstTick()
        {
            var world = NewWorld(new FakeRandom(12345));
            var strong = NewMobCombatant(world, body: 600, hp: 4000); // roll term 300 vs threshold 181 + 25 = 206 — always hits, always kills
            var weak = NewMobCombatant(world, body: 100, hp: 1);

            var executor = SimulationTestFixtures.NewExecutor();
            var record = executor.ExecuteRun(world, strong, weak, new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), maxTicksPerRun: 20, runIndex: 0);

            Assert.Equal(0, record.WinnerSide);
            Assert.Equal(1, record.Ticks);
            Assert.True(record.SideADamageDealt >= 1);
        }

        [Fact]
        public void ExecuteRun_DamageTotals_ConsistentWithHpLost()
        {
            var world = NewWorld(new FakeRandom(777));
            var strong = NewMobCombatant(world, body: 30, hp: 200);
            var weakHp = 50;
            var weak = NewMobCombatant(world, body: 5, hp: weakHp);

            var executor = SimulationTestFixtures.NewExecutor();
            var record = executor.ExecuteRun(world, strong, weak, new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), maxTicksPerRun: 30, runIndex: 0);

            var weakHpAfter = world.Stats.GetCurrentHp(weak);
            var strongHpAfter = world.Stats.GetCurrentHp(strong);

            // Damage dealt by the strong side must account for at least the HP the weak side lost
            // (HP can go slightly negative on the killing blow — DamageDealt is the raw hit, not clamped).
            Assert.True(record.SideADamageDealt >= weakHp - weakHpAfter);
            Assert.True(record.SideBDamageDealt >= 200 - strongHpAfter);
        }

        [Fact]
        public void ExecuteRun_MaxTicksReached_YieldsDrawRecord()
        {
            // Both sides effectively immortal relative to the tick cap — neither can die in 3 ticks.
            var world = NewWorld(new FakeRandom(55));
            var a = NewMobCombatant(world, body: 10, hp: 1_000_000);
            var b = NewMobCombatant(world, body: 10, hp: 1_000_000);

            var executor = SimulationTestFixtures.NewExecutor();
            var record = executor.ExecuteRun(world, a, b, new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), maxTicksPerRun: 3, runIndex: 0);

            Assert.Null(record.WinnerSide);
            Assert.Equal(3, record.Ticks);
        }

        [Fact]
        public void ExecuteRun_RunIndex_IsCarriedIntoRecord()
        {
            var world = NewWorld(new FakeRandom(1));
            var a = NewMobCombatant(world, body: 30, hp: 200);
            var b = NewMobCombatant(world, body: 5, hp: 1);

            var executor = SimulationTestFixtures.NewExecutor();
            var record = executor.ExecuteRun(world, a, b, new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), maxTicksPerRun: 5, runIndex: 42);

            Assert.Equal(42, record.RunIndex);
        }

        // ── combat-effective-scores T21 — sandbox reconcile parity ──────────────

        [Fact]
        public void Reconcile_runs_each_tick_and_preserves_determinism()
        {
            RunRecord Run(out int storedHp, out int cap)
            {
                var world = NewWorld(new FakeRandom(2026));
                var a = NewMobCombatant(world, body: 10, hp: 1_000_000);
                var b = NewMobCombatant(world, body: 10, hp: 1_000_000);
                // A 2-second +500 HpMax buff, filled to the raised cap; it expires mid-run.
                Hedron.Tests.Harness.TestEffects.ApplyStatModifier(world.Effects, a, Hedron.Core.Modules.Stats.ScoreId.HpMax, 500, durationSeconds: 2f);
                world.Attributes.RestoreToFraction(a, ResourceType.Hp, 1.0);

                var record = SimulationTestFixtures.NewExecutor().ExecuteRun(
                    world, a, b, new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), maxTicksPerRun: 5, runIndex: 0);
                storedHp = world.EntityService.Get<PoolsComponent>(a).CurrentHp;
                cap = world.Attributes.GetEffectiveMax(a, ResourceType.Hp);
                return record;
            }

            var first = Run(out var storedHp, out var cap);
            var second = Run(out _, out _);

            Assert.Equal(1_000_000, cap);       // the buff lapsed
            Assert.True(storedHp <= cap);       // and the executor wrote the clamp back
            Assert.Equal(first, second);        // reconcile draws nothing: same seed, same record
        }

        // ── Ability phase (sim-ability-fidelity) ────────────────────────────────

        private const int Hits = 400;
        private const int Misses = 1;

        private static readonly Draw Initiative = new("Next", 0, 2);
        private static readonly Draw HitRoll = new("Next", 1, 401);
        private static readonly Draw KickStrike = new("Next", 20, 171);

        /// <summary>A mob with full pools.</summary>
        private static uint NewCaster(SandboxWorld world, int hp = 1_000_000, int stamina = 1000, params string[] abilities)
        {
            var entity = world.EntityService.CreateEntity();
            world.EntityService.AddComponent(entity.Id, new MobDataComponent { Name = "probe" });
            world.EntityService.AddComponent(entity.Id, new AttributesComponent { Body = 40, Mind = 200, Spirit = 200, Attunement = 200, Level = 1 });
            world.EntityService.AddComponent(entity.Id, new PoolsComponent
            {
                MaxHp = hp, CurrentHp = hp,
                MaxMana = 1000, CurrentMana = 1000,
                MaxStamina = stamina, CurrentStamina = stamina,
                MaxAstra = 200, CurrentAstra = 200,
            });
            foreach (var ability in abilities)
                Assert.True(world.Abilities.Learn(entity.Id, ability));
            return entity.Id;
        }

        private static RunRecord Fight(
            SandboxWorld world, uint a, uint b, ISimCombatantPolicy policyA, ISimCombatantPolicy policyB, int rounds) =>
            SimulationTestFixtures.NewExecutor().ExecuteRun(world, a, b, policyA, policyB, rounds, runIndex: 0);

        private static ISimCombatantPolicy CooldownFirst => SimulationTestFixtures.NewCooldownFirstPolicy();

        /// <summary>Notes the rounds in which the wrapped policy chose an ability.</summary>
        private sealed class AbilityRounds : ISimCombatantPolicy
        {
            private readonly ISimCombatantPolicy _inner;
            public List<int> Rounds { get; } = new();

            public AbilityRounds(ISimCombatantPolicy inner) => _inner = inner;

            public string PolicyId => _inner.PolicyId;

            public SimAction ChooseAction(SandboxWorld world, uint selfId, uint opponentId, int roundIndex)
            {
                var action = _inner.ChooseAction(world, selfId, opponentId, roundIndex);
                if (action is SimAction.UseAbility)
                    Rounds.Add(roundIndex);
                return action;
            }
        }

        [Fact]
        public void A_self_targeted_ability_lands_on_its_caster()
        {
            var world = NewWorld(new CountingRandom(new[] { 0, Misses, Misses }));
            var a = NewCaster(world, abilities: "empower");
            var b = NewCaster(world);

            Fight(world, a, b, CooldownFirst, new MeleeOnlyPolicy(), rounds: 1);

            Assert.Equal(50, world.Stats.Get(a, ScoreId.Body));
            Assert.Equal(40, world.Stats.Get(b, ScoreId.Body));
        }

        [Fact]
        public void An_ability_comes_on_top_of_the_swing()
        {
            var random = new CountingRandom(new[] { 0, 100, Hits, 25, Misses });
            var world = NewWorld(random);
            var a = NewCaster(world, abilities: "kick");
            var b = NewCaster(world);

            var record = Fight(world, a, b, CooldownFirst, new MeleeOnlyPolicy(), rounds: 1);

            Assert.Equal(new[] { Initiative, KickStrike, HitRoll, new Draw("Next", 20, 41), HitRoll }, random.Draws);
            Assert.Equal((100 - 10) + 25, record.SideADamageDealt); // strike minus Defense, then the swing
        }

        [Fact]
        public void Both_abilities_resolve_before_either_swing()
        {
            var random = new CountingRandom(new[] { 1, 100, 160, Misses, Misses });
            var world = NewWorld(random);
            var a = NewCaster(world, abilities: "kick");
            var b = NewCaster(world, abilities: "kick");

            var record = Fight(world, a, b, CooldownFirst, CooldownFirst, rounds: 1);

            Assert.Equal(new[] { Initiative, KickStrike, KickStrike, HitRoll, HitRoll }, random.Draws);
            Assert.Equal((150, 90), (record.SideADamageDealt, record.SideBDamageDealt)); // B drew first
        }

        [Theory]
        [InlineData(2, new[] { 0, 3, 6 })]
        [InlineData(1, new[] { 0, 6 })]
        public void Cooldowns_run_on_the_round_length(int roundSeconds, int[] expectedRounds)
        {
            var world = NewWorld(new FakeRandom(9));
            var a = NewCaster(world, stamina: 2000, abilities: "kick"); // three kicks
            var b = NewCaster(world);
            var policy = new AbilityRounds(CooldownFirst);

            SimulationTestFixtures.NewExecutor(TimeSpan.FromSeconds(roundSeconds))
                .ExecuteRun(world, a, b, policy, new MeleeOnlyPolicy(), maxTicksPerRun: 7, runIndex: 0);

            Assert.Equal(expectedRounds, policy.Rounds);
        }

        [Fact]
        public void A_thirty_second_buff_covers_fourteen_swings()
        {
            // 15 rounds, A first, A always hits and B always misses.
            var random = new CountingRandom(Enumerable.Range(0, 15).SelectMany(_ => new[] { 0, Hits, 20, Misses }));
            var world = NewWorld(random);
            var a = NewCaster(world, abilities: "empower");
            var b = NewCaster(world);

            Fight(world, a, b, CooldownFirst, new MeleeOnlyPolicy(), rounds: 15);

            var damageBounds = random.Draws.Where(d => d.MinInclusive == 20).Select(d => d.MaxExclusive).ToList();
            Assert.Equal(Enumerable.Repeat(46, 14).Append(41), damageBounds); // AttackPower 25 buffed, 20 after
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 1)]
        public void A_lethal_ability_ends_the_run_at_once(int initiative, int expectedWinner)
        {
            // Two rounds of misses, then the first actor's kick (ready in round 3) kills.
            var random = new CountingRandom(new[] { initiative, Misses, Misses, initiative, Misses, Misses, initiative, 170 });
            var world = NewWorld(random);
            var a = NewCaster(world, hp: 100, abilities: "kick");
            var b = NewCaster(world, hp: 100, abilities: "kick");
            foreach (var id in new[] { a, b })
                world.EntityService.Get<AbilitiesComponent>(id).CooldownRemaining["kick"] = 4f;

            var record = Fight(world, a, b, CooldownFirst, CooldownFirst, rounds: 10);

            var loser = expectedWinner == 0 ? b : a;
            Assert.Equal(expectedWinner, record.WinnerSide);
            Assert.Equal(3, record.Ticks);
            Assert.Equal(KickStrike, random.Draws[^1]); // no hit roll, and no second strike
            Assert.Equal(8, random.Draws.Count);
            Assert.Equal(1000, world.Attributes.GetCurrentStamina(loser));
        }

        [Theory]
        [InlineData("cooldown", "kick")]
        [InlineData("unaffordable", "kick")]
        [InlineData("passive", "toughness")]
        [InlineData("unknown", "no_such_ability")]
        public void An_unusable_ability_spends_nothing_and_keeps_the_swing(string reason, string abilityId)
        {
            var random = new CountingRandom(new[] { 0, Misses, Misses });
            var world = NewWorld(random);
            var a = NewCaster(world, stamina: reason == "unaffordable" ? 100 : 1000);
            var b = NewCaster(world);
            var known = new AbilitiesComponent();
            known.Known.Add(abilityId);
            if (reason == "cooldown")
                known.CooldownRemaining[abilityId] = 100f;
            world.EntityService.AddComponent(a, known);
            world.Attributes.RestoreToFraction(a, ResourceType.Hp, 1.0); // a passive raises the cap
            var before = Pools(world, a);
            var opponentBefore = Pools(world, b);

            Fight(world, a, b, new RoundRobinPolicy(), new MeleeOnlyPolicy(), rounds: 1);

            Assert.Equal(before, Pools(world, a));
            Assert.Equal(opponentBefore, Pools(world, b));
            Assert.Equal(reason == "cooldown" ? 98f : 0f, world.Abilities.GetCooldownRemaining(a, abilityId));
            Assert.Equal(new[] { Initiative, HitRoll, HitRoll }, random.Draws);
        }

        private static (int, int, int, int) Pools(SandboxWorld world, uint id) => (
            world.Attributes.GetCurrentHp(id), world.Attributes.GetCurrentMana(id),
            world.Attributes.GetCurrentStamina(id), world.Attributes.GetCurrentAstra(id));

        private sealed class FireAbilities : DefinitionRegistry<string, AbilityDefinition>, IAbilityRegistry
        {
            public FireAbilities() : base(
                new[]
                {
                    new AbilityDefinition(
                        "fire_kick", "Fire Kick", AbilityKind.Skill, Activation.Active, Targeting.Target,
                        Costs: new List<ResourceCost>(), Effects: new List<string> { "kick_damage" },
                        CooldownSeconds: 6f, Aspect: AspectComposition.Single(AspectId.Fire)),
                },
                d => d.Id)
            { }
        }

        [Theory]
        [InlineData(0, 90)]
        [InlineData(100, 0)]
        public void An_ability_strike_carries_the_abilitys_aspect(int fireResistance, int expectedDamage)
        {
            var abilities = new FireAbilities();
            var world = SimulationTestFixtures.NewSandboxWorld(new CountingRandom(new[] { 0, 100, Misses, Misses }), abilities);
            var a = NewCaster(world, abilities: "fire_kick");
            var b = NewCaster(world);
            world.EntityService.AddComponent(b, new AspectAffinitiesComponent
            {
                BaseResistances = new Dictionary<AspectId, int> { [AspectId.Fire] = fireResistance },
            });

            var record = SimulationTestFixtures.NewExecutor(abilities: abilities)
                .ExecuteRun(world, a, b, new RoundRobinPolicy(), new MeleeOnlyPolicy(), maxTicksPerRun: 1, runIndex: 0);

            Assert.Equal(expectedDamage, record.SideADamageDealt);
        }

        [Fact]
        public void No_pool_regenerates_during_a_fight()
        {
            const int rounds = 6; // spans two of the idle regeneration ticks
            var world = NewWorld(new CountingRandom(
                Enumerable.Range(0, rounds).SelectMany(_ => new[] { 0, Misses, Misses })));
            var a = NewCaster(world);
            var b = NewCaster(world);
            foreach (var id in new[] { a, b })
            {
                var pools = world.EntityService.Get<PoolsComponent>(id);
                pools.CurrentHp = 500;
                pools.CurrentMana = 500;
                pools.CurrentStamina = 500;
                pools.CurrentAstra = 100;
            }
            var before = (Pools(world, a), Pools(world, b));

            Fight(world, a, b, new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), rounds);

            Assert.Equal(before, (Pools(world, a), Pools(world, b)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void A_fight_that_cannot_start_throws(bool sideAIncapacitated)
        {
            var world = NewWorld(new CountingRandom());
            var a = NewCaster(world);
            var b = NewCaster(world);
            world.EntityService.AddComponent(
                sideAIncapacitated ? a : b,
                new EntityStateComponent { ActiveStates = EntityStateFlags.Incapacitated });

            Assert.Throws<InvalidOperationException>(
                () => Fight(world, a, b, new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), rounds: 1));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void A_non_positive_round_length_is_refused(int seconds)
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new CombatScenarioExecutor(TimeSpan.FromSeconds(seconds), new AbilityRegistry()));
        }
    }
}
