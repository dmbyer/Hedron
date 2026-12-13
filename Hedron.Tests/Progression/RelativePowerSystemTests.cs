using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Effects.Systems;
using Hedron.Core.Modules.Items;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Progression.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.Stats.Systems;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Progression
{
    /// <summary>
    /// Tier 1 — system-unit tests for <see cref="RelativePowerSystem"/>, plus the cut-point
    /// ordering and no-cycle architecture guards.
    ///
    /// Coverage contract: docs/implementation-plans/relative-power-consider.md WP-1 — effective
    /// power on both sides through a real <see cref="StatSystem"/> with the real contributors
    /// (Post 3, 15), HP-independence (Post 3), the ratio and power overload, inclusive label
    /// boundaries with Trivial ≡ below <see cref="ProgressionConstants.AntiGrindFloorRatio"/>
    /// (Post 4), the readability contract (Post 11), and the SR7 band-midpoint gradient (Post 5).
    /// </summary>
    public sealed class RelativePowerSystemTests
    {
        private sealed class TestWorld
        {
            public EntityService Ecs { get; } = new();
            public IStatSystem Stats { get; }
            public IEffectSystem Effects { get; }
            public IProgressionSystem Progression { get; }
            public IPowerBudgetSystem PowerBudget { get; }
            public RelativePowerSystem RelativePower { get; }

            // Real EffectSystem with the production equipment + progression contributors, feeding
            // a real StatSystem — so GetEffectivePower sees exactly what IStatSystem.Get folds in DI.
            // Frozen tunables by default: these tests pin the read's mechanism, not shipped weights.
            public PowerBudgetTunables Tunables { get; }

            public TestWorld(PowerBudgetTunables? tunables = null)
            {
                Tunables = tunables ?? TestTunables.Frozen;
                PowerBudget = new PowerBudgetSystem(Tunables);
                Progression = new ProgressionSystem(Ecs, new FakeRandom(seed: 1), new AdvancementRuleRegistry());
                Effects = new EffectSystem(Ecs, new IEffectContributor[]
                {
                    new EquipmentEffectContributor(Ecs),
                    new ProgressionEffectContributor(Progression),
                });
                var attributes = new AttributeSystem(Ecs, Effects, Options.Create(new DeathOptions()));
                Stats = new StatSystem(attributes, Effects);
                RelativePower = new RelativePowerSystem(Ecs, Stats, PowerBudget);
            }

            /// <summary>
            /// The T0 reference build at this world's scale: attributes and pools from the oracle's
            /// <see cref="PowerBudgetTunables.ReferenceBaseScores"/> (10s / 100 HP under
            /// <see cref="TestTunables.Frozen"/>; the shipped 200s / 2000 HP under the shipped defaults).
            /// </summary>
            public uint FreshPlayer() => Reference(new EntityBuilder(Ecs).AsPlayer(), Ref(ScoreId.HpMax)).Build();

            /// <summary>A reference-build mob; <paramref name="hp"/> defaults to the reference HpMax.</summary>
            public uint Mob(int? hp = null, int tier = 0)
            {
                var id = Reference(new EntityBuilder(Ecs).AsMob("wolf"), hp ?? Ref(ScoreId.HpMax)).Build();
                Ecs.Get<MobDataComponent>(id).Tier = tier;
                return id;
            }

            public int Ref(ScoreId score) => Tunables.ReferenceBaseScores[score];

            private EntityBuilder Reference(EntityBuilder builder, int hp) => builder
                .WithAttributes(mind: Ref(ScoreId.Mind), body: Ref(ScoreId.Body), spirit: Ref(ScoreId.Spirit), attunement: Ref(ScoreId.Attunement))
                .WithPools(hp: hp, mana: Ref(ScoreId.ManaMax), stamina: Ref(ScoreId.StaminaMax), astra: Ref(ScoreId.AstraMax));

            public PowerSnapshot Snapshot(uint entityId) => new(
                ((ScoreId[])Enum.GetValues(typeof(ScoreId))).ToDictionary(s => s, s => Stats.Get(entityId, s)));
        }

        /// <summary><see cref="IStatSystem"/> that reads every score as 0 — drives subject power to 0.</summary>
        private sealed class ZeroStatSystem : IStatSystem
        {
            public int Get(uint entityId, ScoreId score) => 0;
            public int GetEffectiveMind(uint entityId) => 0;
            public int GetEffectiveBody(uint entityId) => 0;
            public int GetEffectiveSpirit(uint entityId) => 0;
            public int GetEffectiveAttunement(uint entityId) => 0;
            public int GetEffectiveAttackPower(uint entityId) => 0;
            public int GetEffectiveDefense(uint entityId) => 0;
            public int GetCurrentHp(uint entityId) => 0;
            public int GetMaxHp(uint entityId) => 0;
        }

        // ── GetEffectivePower (Post 15) ──────────────────────────────────────────

        [Fact]
        public void GetEffectivePower_for_a_player_is_the_stat_snapshot_estimated_at_tier_0()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();

            var power = world.RelativePower.GetEffectivePower(player);

            // golden: Mind 10 + Body 10×10 + Spirit 10 + Attunement 10 + HpMax 100×2 + AttackPower 5×8 + Defense 2×8
            Assert.Equal(386, power);
            Assert.Equal(world.PowerBudget.Estimate(world.Snapshot(player), 0), power);
        }

        [Fact]
        public void GetEffectivePower_for_a_mob_estimates_with_its_authored_tier()
        {
            var world = new TestWorld();
            var mob = world.Mob(tier: 1);

            var power = world.RelativePower.GetEffectivePower(mob);

            // golden: the 386 reference build + tier 1 × (w(Body) + w(HpMax)) × TierBaselineStep = +120
            Assert.Equal(506, power);
            Assert.Equal(world.PowerBudget.Estimate(world.Snapshot(mob), 1), power);
        }

        [Fact]
        public void Worn_gear_raises_effective_power()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();
            var before = world.RelativePower.GetEffectivePower(player);

            var weapon = world.Ecs.CreateEntity().Id;
            world.Ecs.AddComponent(weapon, new ItemDataComponent
            {
                Name = "blade",
                StatBonuses = { new EquipmentStatBonus(ScoreId.AttackPower, 5) },
            });
            world.Ecs.AddComponent(player, new EquipmentComponent { Slots = { [Hedron.Core.WornSlot.MainHand] = weapon } });

            Assert.Equal(before + 5 * TestTunables.Frozen.Weights[ScoreId.AttackPower],
                world.RelativePower.GetEffectivePower(player));
        }

        [Fact]
        public void A_progression_improvement_raises_effective_power()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();
            var before = world.RelativePower.GetEffectivePower(player);

            world.Progression.AwardExperience(player, ScoreId.Body, ProgressionConstants.ThresholdBase, XpSource.CombatKill);

            Assert.True(world.RelativePower.GetEffectivePower(player) > before);
        }

        [Fact]
        public void An_active_buff_raises_effective_power_and_is_recomputed_on_every_read()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();
            var mob = world.Mob();
            var before = world.RelativePower.Relate(player, mob);

            world.Effects.Apply(player, new EffectDefinition(
                EffectId: "buff.body",
                Kind: EffectKind.StatModifier,
                Params: new EffectParams(TargetScore: ScoreId.Body, BaseMagnitude: 5),
                Category: EffectCategory.Buff,
                PowerScalingFormula: "fixed",
                Duration: -1f,
                Stacking: StackPolicy.Stack,
                Phase: EffectPhase.Normal), sourceEntityId: player);

            var after = world.RelativePower.Relate(player, mob);
            Assert.True(after.SubjectPower > before.SubjectPower);
            Assert.True(after.Ratio < before.Ratio);   // nothing cached between reads (SR4)
        }

        [Fact]
        public void A_wounded_mob_reads_the_same_as_at_full_hp()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();
            var mob = world.Mob();
            var fresh = world.RelativePower.Relate(player, mob);

            world.Ecs.Get<PoolsComponent>(mob).CurrentHp = 1;

            Assert.Equal(fresh, world.RelativePower.Relate(player, mob));
        }

        // ── Relate ───────────────────────────────────────────────────────────────

        [Fact]
        public void Relate_ratio_is_target_power_over_subject_power()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();
            var mob = world.Mob(hp: 150);

            var reading = world.RelativePower.Relate(player, mob);

            Assert.True(reading.IsReadable);
            Assert.Equal(world.RelativePower.GetEffectivePower(player), reading.SubjectPower);
            Assert.Equal(world.RelativePower.GetEffectivePower(mob), reading.TargetPower);
            Assert.Equal((double)reading.TargetPower / reading.SubjectPower, reading.Ratio);
            Assert.Equal(world.RelativePower.Classify(reading.Ratio, reading.RungDistance), reading.Label);
        }

        [Fact]
        public void A_mob_reading_adds_the_mob_offset_to_its_band_step_distance()
        {
            // balance-calibration WP4 (Postcondition 28): the label reads the rung distance — band
            // steps plus the target scale's offset, read from the oracle at label time.
            var world = new TestWorld(PowerBudgetTunables.Default);
            var player = world.FreshPlayer();
            var mob = world.Mob(hp: world.Ref(ScoreId.HpMax) + 1000);

            var reading = world.RelativePower.Relate(player, mob);

            Assert.Equal(world.PowerBudget.BandSteps(reading.TargetPower - reading.SubjectPower), reading.BandStepDistance);
            var extra = 1000 * world.Tunables.Weights[ScoreId.HpMax]; // +1000 HpMax × w(HpMax)
            Assert.Equal((double)extra / world.Tunables.BandStep(), reading.BandStepDistance, precision: 9);
            Assert.Equal(reading.BandStepDistance + world.PowerBudget.ScaleOffset(PowerScale.Mob), reading.RungDistance, precision: 12);
            Assert.Equal(world.RelativePower.Classify(reading.Ratio, reading.RungDistance), reading.Label);
            Assert.Equal(0.0, RelativePowerReading.Unreadable.RungDistance);
        }

        [Fact]
        public void A_character_target_reads_on_the_character_scale()
        {
            var world = new TestWorld(PowerBudgetTunables.Default);
            var player = world.FreshPlayer();
            var other = world.FreshPlayer();

            var reading = world.RelativePower.Relate(player, other);

            Assert.Equal(0.0, reading.BandStepDistance);
            Assert.Equal(0.0, reading.RungDistance); // ScaleOffset(Character) is always 0
            Assert.Equal(RelativePowerLabel.Easy, reading.Label);
        }

        [Fact]
        public void The_power_overload_equals_the_entity_overload_at_the_same_power()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();
            var mob = world.Mob(hp: 130);

            var byEntity = world.RelativePower.Relate(player, mob);
            var byPower = world.RelativePower.Relate(player, world.RelativePower.GetEffectivePower(mob), PowerScale.Mob);

            Assert.Equal(byEntity, byPower);
        }

        [Fact]
        public void The_power_overload_clamps_a_negative_target_power_to_zero()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();

            var reading = world.RelativePower.Relate(player, targetPower: -50, PowerScale.Character);

            Assert.True(reading.IsReadable);
            Assert.Equal(0, reading.TargetPower);
            Assert.Equal(0.0, reading.Ratio);
            Assert.Equal(RelativePowerLabel.Trivial, reading.Label);
        }

        // ── Classify boundaries (Post 4, balance-calibration Post 28) ────────────

        public static IEnumerable<object[]> RungBoundaries() => new[]
        {
            new object[] { ProgressionConstants.RelativeEvenFloorRung, RelativePowerLabel.Easy, RelativePowerLabel.Even },
            new object[] { ProgressionConstants.RelativeDangerousFloorRung, RelativePowerLabel.Even, RelativePowerLabel.Dangerous },
            new object[] { ProgressionConstants.RelativeDeadlyFloorRung, RelativePowerLabel.Dangerous, RelativePowerLabel.Deadly },
        };

        [Theory]
        [MemberData(nameof(RungBoundaries))]
        public void Classify_uses_inclusive_lower_rung_bounds(double boundary, RelativePowerLabel below, RelativePowerLabel atOrAbove)
        {
            var system = new TestWorld().RelativePower;

            Assert.Equal(below, system.Classify(ratio: 1.0, rungDistance: boundary - 1e-9));
            Assert.Equal(atOrAbove, system.Classify(ratio: 1.0, rungDistance: boundary));
        }

        [Fact]
        public void The_rung_boundaries_are_exactly_one_two_and_three()
        {
            // h lives only in ScaleOffsets[Mob]; the boundaries are the ladder's integer rungs.
            Assert.Equal(1.0, ProgressionConstants.RelativeEvenFloorRung);
            Assert.Equal(2.0, ProgressionConstants.RelativeDangerousFloorRung);
            Assert.Equal(3.0, ProgressionConstants.RelativeDeadlyFloorRung);
        }

        [Fact]
        public void Interior_points_of_the_mob_scale_cells_read_the_ladder_labels()
        {
            // R18, pure: subject at the derived reference's floor for (1,2); targets at interior
            // points of the oracle's mob-scale TargetRange for cell offsets −1…+3.
            var oracle = new PowerBudgetSystem(PowerBudgetTunables.Default);
            var system = new TestWorld(PowerBudgetTunables.Default).RelativePower;
            var subject = oracle.TargetRange(1, 2, PowerScale.Character).MinPower;
            var expected = new Dictionary<int, RelativePowerLabel>
            {
                [-1] = RelativePowerLabel.Easy,
                [0] = RelativePowerLabel.Easy,
                [1] = RelativePowerLabel.Even,
                [2] = RelativePowerLabel.Dangerous,
                [3] = RelativePowerLabel.Deadly,
            };

            foreach (var (offset, label) in expected)
            {
                var global = 1 * PowerBudgetTunables.Default.BandsPerTier + 1 + offset; // (1,2) is global index 4
                var range = oracle.TargetRange(global / 3, global % 3 + 1, PowerScale.Mob);
                foreach (var target in new[] { range.MinPower + 1, range.MaxPower - 2 })
                {
                    var rung = oracle.BandSteps(target - subject) + oracle.ScaleOffset(PowerScale.Mob);
                    Assert.True(label == system.Classify((double)target / subject, rung),
                        $"offset {offset:+0;-0;0} target {target}: rung {rung:0.00} read {system.Classify((double)target / subject, rung)}, expected {label}");
                }
            }
        }

        [Theory]
        [InlineData(0.8)]
        [InlineData(1.6)]
        [InlineData(2.4)]
        public void The_labels_follow_the_mob_offset_with_no_constant_change(double h)
        {
            // The same rung probes read the same labels at any adopted offset.
            var tunables = PowerBudgetTunables.Default with
            {
                ScaleOffsets = new Dictionary<PowerScale, double> { [PowerScale.Character] = 0.0, [PowerScale.Mob] = h },
            };
            var world = new TestWorld(tunables);
            var player = world.FreshPlayer();
            var power = world.RelativePower.GetEffectivePower(player);
            var step = tunables.BandStep();

            foreach (var (rung, label) in new[]
            {
                (0.5, RelativePowerLabel.Easy), (1.5, RelativePowerLabel.Even),
                (2.5, RelativePowerLabel.Dangerous), (3.5, RelativePowerLabel.Deadly),
            })
            {
                var target = power + (int)Math.Round((rung - h) * step);
                Assert.Equal(label, world.RelativePower.Relate(player, target, PowerScale.Mob).Label);
            }
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(ProgressionConstants.AntiGrindFloorRatio - 1e-9)]
        [InlineData(ProgressionConstants.AntiGrindFloorRatio)]
        [InlineData(ProgressionConstants.AntiGrindFloorRatio + 1e-9)]
        [InlineData(1.0)]
        public void Trivial_is_exactly_below_the_anti_grind_floor(double ratio)
        {
            // One constant, one meaning (SR5): the Trivial boundary IS AntiGrindFloorRatio — the
            // value ProgressionSystem's anti-grind floor makes ineligible below.
            var system = new TestWorld().RelativePower;

            // Trivial reads the ratio alone: no rung distance rescues (or condemns) it.
            foreach (var rung in new[] { -5.0, 0.0, 5.0 })
                Assert.Equal(ratio < ProgressionConstants.AntiGrindFloorRatio,
                    system.Classify(ratio, rung) == RelativePowerLabel.Trivial);
        }

        [Theory]
        [InlineData(ProgressionConstants.AntiGrindFloorRatio - 1e-9)]
        [InlineData(ProgressionConstants.AntiGrindFloorRatio)]
        [InlineData(ProgressionConstants.AntiGrindFloorRatio + 1e-9)]
        [InlineData(0.0)]
        [InlineData(1.0)]
        public void A_trivial_reading_is_exactly_a_zero_award_zero_draw_kill(double ratio)
        {
            // One constant, one meaning — cross-system (SR5, Post 4): the read's Trivial label and
            // ProgressionSystem's anti-grind ineligibility are the same predicate on the same ratio.
            // A real ProgressionSystem over a CountingRandom proves "ineligible" means zero draws,
            // not merely a zero amount.
            var world = new TestWorld();
            var rng = new CountingRandom(ints: new[] { 10, 10 });
            var progression = new ProgressionSystem(world.Ecs, rng, new AdvancementRuleRegistry());
            var killer = world.FreshPlayer();
            var victim = world.Mob();

            var trivial = world.RelativePower.Classify(ratio, rungDistance: 0.0) == RelativePowerLabel.Trivial;
            var result = progression.AwardCombatExperience(killer, victim, ratio);
            var zeroAwardZeroDraws = result.Tracks.All(row => row.AmountAwarded == 0) && rng.Draws.Count == 0;

            Assert.Equal(trivial, zeroAwardZeroDraws);
        }

        // ── Readability (Post 11) ────────────────────────────────────────────────

        [Fact]
        public void A_target_without_AttributesComponent_is_unreadable()
        {
            var world = new TestWorld();
            var player = world.FreshPlayer();
            var stub = new EntityBuilder(world.Ecs).AsMob("ghost").WithPools().Build();

            Assert.Equal(RelativePowerReading.Unreadable, world.RelativePower.Relate(player, stub));
        }

        [Fact]
        public void A_subject_without_AttributesComponent_is_unreadable_on_both_overloads()
        {
            var world = new TestWorld();
            var subject = new EntityBuilder(world.Ecs).AsPlayer().WithPools().Build();
            var mob = world.Mob();

            Assert.Equal(RelativePowerReading.Unreadable, world.RelativePower.Relate(subject, mob));
            Assert.Equal(RelativePowerReading.Unreadable, world.RelativePower.Relate(subject, targetPower: 400, PowerScale.Mob));
        }

        [Fact]
        public void A_subject_with_no_power_is_unreadable_and_never_divides_by_zero()
        {
            var ecs = new EntityService();
            var system = new RelativePowerSystem(ecs, new ZeroStatSystem(), new PowerBudgetSystem(PowerBudgetTunables.Default));
            var subject = new EntityBuilder(ecs).AsPlayer().WithAttributes().Build();
            var target = new EntityBuilder(ecs).AsMob("wolf").WithAttributes().Build();

            var reading = system.Relate(subject, target);

            Assert.False(reading.IsReadable);
            Assert.Equal(0.0, reading.Ratio);
            Assert.Null(reading.Label);
        }

        // ── SR7 gradient (Post 5) ────────────────────────────────────────────────

        [Fact]
        public void A_fresh_character_reads_the_mob_scale_B1_midpoint_as_easy_and_B3_as_dangerous_or_worse()
        {
            // R20 under the shipped defaults: the mob-scale (0,1) midpoint is the in-cell rung.
            var world = new TestWorld(PowerBudgetTunables.Default);
            var player = world.FreshPlayer();

            var b1 = world.RelativePower.Relate(player, MidpointMob(world, player, band: 1));
            var b3 = world.RelativePower.Relate(player, MidpointMob(world, player, band: 3));

            Assert.True(b1.Label == RelativePowerLabel.Easy, $"B1 midpoint read {b1.Label} (rung {b1.RungDistance:0.00})");
            Assert.True(b3.Label >= RelativePowerLabel.Dangerous, $"B3 midpoint read {b3.Label} (rung {b3.RungDistance:0.00})");
        }

        /// <summary>
        /// A synthetic tier-0 mob whose effective power lands on the oracle's mob-scale
        /// <c>TargetRange(0, band, Mob)</c> midpoint: the fresh reference build with MaxHp shifted by
        /// the power delta ÷ w(HpMax). Computed from the oracle, never a copied number.
        /// </summary>
        private static uint MidpointMob(TestWorld world, uint freshPlayer, int band)
        {
            var range = world.PowerBudget.TargetRange(0, band, PowerScale.Mob);
            var midpoint = (range.MinPower + range.MaxPower) / 2;
            var hpWeight = PowerBudgetTunables.Default.Weights[ScoreId.HpMax];
            var delta = midpoint - world.RelativePower.GetEffectivePower(freshPlayer);

            var mob = world.Mob(hp: world.Ref(ScoreId.HpMax) + (int)Math.Round((double)delta / hpWeight));
            var power = world.RelativePower.GetEffectivePower(mob);

            Assert.InRange(power, range.MinPower, range.MaxPower);
            Assert.True(Math.Abs(power - midpoint) < hpWeight, $"mob power {power} is not at midpoint {midpoint}");
            return mob;
        }

        // ── Architecture guards ──────────────────────────────────────────────────

        [Fact]
        public void Rung_boundaries_are_strictly_ordered_above_the_in_cell_rung()
        {
            Assert.True(0.0 < ProgressionConstants.RelativeEvenFloorRung);
            Assert.True(ProgressionConstants.RelativeEvenFloorRung < ProgressionConstants.RelativeDangerousFloorRung);
            Assert.True(ProgressionConstants.RelativeDangerousFloorRung < ProgressionConstants.RelativeDeadlyFloorRung);
        }

        [Fact]
        public void RelativePowerSystem_depends_on_exactly_EntityService_IStatSystem_and_IPowerBudgetSystem()
        {
            // No IProgressionSystem (or anything else) — the read must never close a cycle back
            // through the IStatSystem → contributors → IProgressionSystem chain.
            var parameters = typeof(RelativePowerSystem).GetConstructors()
                .Single()
                .GetParameters()
                .Select(p => p.ParameterType)
                .ToArray();

            Assert.Equal(new[] { typeof(EntityService), typeof(IStatSystem), typeof(IPowerBudgetSystem) }, parameters);
            Assert.DoesNotContain(typeof(IProgressionSystem), parameters);
        }
    }
}
