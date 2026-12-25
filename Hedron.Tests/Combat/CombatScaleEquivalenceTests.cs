using System;
using System.Collections.Generic;
using Hedron.Core.ECS;
using Hedron.Core.Modules.Aspects.Systems;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Combat;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.Stats.Systems;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Combat
{
    /// <summary>
    /// Tier 1 — the combat stat scale contract (gap slice 5e, Postconditions 3–5): the scaled hit die
    /// reproduces the pre-scale d20 hit probability exactly, and the damage draws are the old forms ×20.
    /// Driven through the <see cref="IRandom"/> seam (INV-26) with a probe that answers every draw.
    /// </summary>
    public sealed class CombatScaleEquivalenceTests
    {
        private const int K = 20;

        /// <summary>
        /// <see cref="IRandom"/> probe: answers the hit-die draw with <see cref="Face"/>, every other
        /// draw with its lower bound, and records every <c>Next</c> bound pair it was asked for.
        /// </summary>
        private sealed class ProbeRandom : IRandom
        {
            public int Face { get; set; } = 1;
            public List<(int Min, int MaxExclusive)> Calls { get; } = new();

            public int Next(int maxExclusive) => Next(0, maxExclusive);

            public int Next(int minInclusive, int maxExclusive)
            {
                Calls.Add((minInclusive, maxExclusive));
                return minInclusive == 1 && maxExclusive == CombatConstants.HitDieSides + 1 ? Face : minInclusive;
            }

            public double NextDouble() => 0.0;
        }

        private static (CombatSystem Combat, EntityService Ecs, EffectSystem Effects) Build(IRandom rng)
        {
            var ecs = new EntityService();
            var effects = new EffectSystem(ecs, Array.Empty<IEffectContributor>());
            var attributes = new AttributeSystem(ecs, effects, Options.Create(new DeathOptions()));
            var combat = new CombatSystem(ecs, new StatSystem(attributes, effects), attributes, new AspectSystem(ecs), new EntityStateService(ecs), rng);
            return (combat, ecs, effects);
        }

        // ── P3: hit probability preserved ────────────────────────────────────────

        /// <summary>
        /// For every old-scale attacker Body B in 2..40 and defender Defense D in 0..15, the hit count
        /// over all 400 faces at Body 20B vs Defense 20D equals the closed form: with x = D − ⌊B/2⌋,
        /// <c>clamp(220 − 20x, 0, 400)</c> for even B (exactly the old d20 probability × 400) and
        /// <c>clamp(230 − 20x, 0, 400)</c> for odd B (the truncation half-point, decision 9).
        /// </summary>
        [Fact]
        public void Hit_probability_matches_the_pre_scale_d20_check_at_every_stat_pair()
        {
            var probe = new ProbeRandom();
            var (combat, ecs, _) = Build(probe);
            var oddAtXEleven = false;

            for (var oldBody = 2; oldBody <= 40; oldBody++)
            {
                for (var oldDefense = 0; oldDefense <= 15; oldDefense++)
                {
                    var attacker = new EntityBuilder(ecs).AsPlayer().WithAttributes(body: K * oldBody).WithPools(hp: 1_000_000).Build();
                    // Defense = Body/4, so Body 80D gives exactly Defense 20D.
                    var defender = new EntityBuilder(ecs).AsMob("dummy").WithAttributes(body: 4 * K * oldDefense).WithPools(hp: 1_000_000).Build();

                    var hits = 0;
                    for (var face = 1; face <= CombatConstants.HitDieSides; face++)
                    {
                        probe.Face = face;
                        if (combat.ResolveMeleeStrike(attacker, defender).AttackerHit) hits++;
                    }

                    var x = oldDefense - oldBody / 2;
                    var expected = Math.Clamp((oldBody % 2 == 0 ? 220 : 230) - 20 * x, 0, 400);
                    Assert.True(expected == hits,
                        $"Body {oldBody} vs Defense {oldDefense} (x {x}): {hits}/400 hits, expected {expected}/400");

                    if (oldBody % 2 == 0)
                    {
                        // Even Body: identical to the old d20 check, P = clamp((11 − x)/20, 0, 1).
                        var oldHits = Math.Clamp(11 - x, 0, 20);
                        Assert.Equal(oldHits * K, hits);
                    }
                    if (oldBody % 2 == 1 && x == 11) { oddAtXEleven = true; Assert.Equal(10, hits); }

                    ecs.DestroyEntity(attacker);
                    ecs.DestroyEntity(defender);
                }
            }

            Assert.True(oddAtXEleven, "the sweep must reach odd Body at x = 11 (old P 0, new 10/400)");
        }

        // ── P4: melee damage form ───────────────────────────────────────────────

        [Fact]
        public void Melee_damage_draws_from_DamageRollMin_to_attack_power_plus_DamageRollMin()
        {
            var probe = new ProbeRandom { Face = CombatConstants.HitDieSides };
            var (combat, ecs, _) = Build(probe);
            var attacker = new EntityBuilder(ecs).AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).Build(); // AttackPower 100
            var defender = new EntityBuilder(ecs).AsMob("dummy").WithAttributes(body: 200).WithPools(hp: 2000).Build();

            var result = combat.ResolveMeleeStrike(attacker, defender);

            Assert.True(result.AttackerHit);
            Assert.Equal(new[] { (1, CombatConstants.HitDieSides + 1), (20, 100 + 21) }, probe.Calls);
            Assert.Equal(CombatConstants.DamageRollMin, result.DamageDealt);
        }

        [Fact]
        public void Melee_damage_draw_at_zero_attack_power_is_the_single_value_DamageRollMin()
        {
            var probe = new ProbeRandom { Face = CombatConstants.HitDieSides };
            var (combat, ecs, effects) = Build(probe);
            var attacker = new EntityBuilder(ecs).AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).Build();
            var defender = new EntityBuilder(ecs).AsMob("dummy").WithAttributes(body: 0).WithPools(hp: 2000).Build();
            TestEffects.ApplyStatModifier(effects, attacker, ScoreId.AttackPower, -1000); // floors at 0

            combat.ResolveMeleeStrike(attacker, defender);

            Assert.Equal((20, 21), probe.Calls[1]);
        }

        // ── P5: ability strike form ─────────────────────────────────────────────

        [Fact]
        public void Ability_strike_draws_from_DamageRollMin_to_base_power_plus_DamageRollMin()
        {
            var probe = new ProbeRandom();
            var (combat, ecs, _) = Build(probe);
            var attacker = new EntityBuilder(ecs).AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).Build();
            var defender = new EntityBuilder(ecs).AsMob("dummy").WithAttributes(body: 0).WithPools(hp: 2000).Build();

            combat.ResolveAbilityStrike(attacker, defender, basePower: 300);

            Assert.Equal(new[] { (20, 300 + 21) }, probe.Calls);
        }

        [Fact]
        public void Ability_strike_at_or_below_defense_deals_exactly_AbilityStrikeMinDamage()
        {
            var probe = new ProbeRandom(); // the strike draw returns its minimum, 20
            var (combat, ecs, _) = Build(probe);
            var attacker = new EntityBuilder(ecs).AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).Build();
            var defender = new EntityBuilder(ecs).AsMob("dummy").WithAttributes(body: 200).WithPools(hp: 2000).Build(); // Defense 50

            var result = combat.ResolveAbilityStrike(attacker, defender, basePower: 300);

            Assert.Equal(CombatConstants.AbilityStrikeMinDamage, result.DamageDealt);
        }

        [Fact]
        public void The_combat_constants_are_the_scaled_pre_5e_literals()
        {
            // d20 → d(20K); the "10 +" threshold → 9K + 1 (the exact face mapping); the +1 floor and
            // headroom → K; the strike floor 1 → K.
            Assert.Equal(20 * K, CombatConstants.HitDieSides);
            Assert.Equal(9 * K + 1, CombatConstants.HitThresholdBase);
            Assert.Equal(K, CombatConstants.DamageRollMin);
            Assert.Equal(K, CombatConstants.AbilityStrikeMinDamage);
        }
    }
}
