using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Aspects;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.BalanceInspection.Systems;
using Hedron.Core.Modules.BalanceInspection.Commands;
using Hedron.Core.Modules.Combat;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Progression.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.Stats.Systems;
using Hedron.Core.Output;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Modules.BalanceInspection
{
    /// <summary>
    /// Tier 2 — handler/command tests for <see cref="PowerCommand"/>.
    ///
    /// Coverage contract: docs/roadmap/completed/power-model-revision.md — self/item/mob target
    /// resolution, the two-axis (Tier, Band) readout via the shared item power-projection seam, the
    /// golden-number surfacing end-to-end under the recalibrated constants, and the admin-gate
    /// declaration. relative-power-consider WP-1 (Post 14, 15): live targets measured through
    /// <see cref="IRelativePowerSystem.GetEffectivePower"/> with the goldens unchanged, and the
    /// mob-only relation line (ratio + label vs. the invoker, or unreadable).
    /// </summary>
    public sealed class PowerCommandTests
    {
        /// <summary>Stub <see cref="IStatSystem"/> keyed by (entityId, ScoreId). Unregistered scores return 0.</summary>
        private sealed class StubStatSystem : IStatSystem
        {
            private readonly Dictionary<(uint, ScoreId), int> _values = new();

            public void Set(uint entityId, ScoreId score, int value) => _values[(entityId, score)] = value;

            public int Get(uint entityId, ScoreId score) =>
                _values.TryGetValue((entityId, score), out var v) ? v : 0;

            public int GetEffectiveMind(uint entityId) => Get(entityId, ScoreId.Mind);
            public int GetEffectiveBody(uint entityId) => Get(entityId, ScoreId.Body);
            public int GetEffectiveSpirit(uint entityId) => Get(entityId, ScoreId.Spirit);
            public int GetEffectiveAttunement(uint entityId) => Get(entityId, ScoreId.Attunement);
            public int GetEffectiveAttackPower(uint entityId) => Get(entityId, ScoreId.AttackPower);
            public int GetEffectiveDefense(uint entityId) => Get(entityId, ScoreId.Defense);
            public int GetCurrentHp(uint entityId) => Get(entityId, ScoreId.HpCurrent);
            public int GetMaxHp(uint entityId) => Get(entityId, ScoreId.HpMax);
        }

        /// <summary>Minimal stub — only <see cref="TryFindTargetInRoom"/> is exercised by PowerCommand.</summary>
        private sealed class StubCombatSystem : ICombatSystem
        {
            private readonly EntityService _ecs;

            public StubCombatSystem(EntityService ecs) => _ecs = ecs;

            public bool TryFindTargetInRoom(uint roomEntityId, string token, out uint mobEntityId)
            {
                foreach (var (entityId, mob) in _ecs.GetAllComponents<MobDataComponent>())
                {
                    if (_ecs.TryGet<LocationComponent>(entityId, out var loc) &&
                        loc.RoomEntityId == roomEntityId &&
                        mob.Name.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                    {
                        mobEntityId = entityId;
                        return true;
                    }
                }
                mobEntityId = default;
                return false;
            }

            public bool CanBeAttacked(uint targetEntityId) => throw new NotImplementedException();
            public void StartCombat(uint attackerEntityId, uint defenderEntityId) => throw new NotImplementedException();
            public void EndCombat(uint attackerEntityId, uint defenderEntityId) => throw new NotImplementedException();
            public CombatRoundResult ExecuteRound(uint attackerEntityId, uint defenderEntityId) => throw new NotImplementedException();
            public CombatRoundResult ResolveAbilityStrike(uint attackerEntityId, uint defenderEntityId, int basePower, AspectComposition? composition = null) => throw new NotImplementedException();
        }

        private sealed class TestWorld
        {
            public EntityService Ecs { get; } = new();
            public StubStatSystem Stats { get; } = new();
            public RelativePowerSystem RelativePower { get; }
            public PowerCommand Command { get; }

            public TestWorld(PowerBudgetTunables? tunables = null)
            {
                var itemSystem = new ItemSystem(Ecs);
                var combatSystem = new StubCombatSystem(Ecs);
                var powerBudget = new PowerBudgetSystem(tunables ?? TestTunables.Frozen);
                var itemReadout = new ItemPowerReadoutSystem(
                    powerBudget,
                    new ItemPowerProjectionSystem(),
                    new BalanceStandardsRegistry(TestTunables.FrozenDocument));
                RelativePower = new RelativePowerSystem(Ecs, Stats, powerBudget);
                Command = new PowerCommand(powerBudget, RelativePower, itemSystem, itemReadout, combatSystem, Ecs);
            }
        }

        private static ParsedArguments MakeArgs(string? target)
        {
            var ctor = typeof(ParsedArguments).GetConstructor(
                BindingFlags.NonPublic | BindingFlags.Instance,
                binder: null,
                types: new[] { typeof(IReadOnlyDictionary<string, object?>) },
                modifiers: null)!;

            var values = new Dictionary<string, object?>();
            if (target is not null)
                values["target"] = target;

            return (ParsedArguments)ctor.Invoke(new object[] { values });
        }

        private static CommandContext MakeContext(uint invokerEntityId, ParsedArguments args, RecordingOutput output)
        {
            var session = new StubSession(invokerEntityId);
            return new CommandContext(session, invokerEntityId, args, output.WriterFor(invokerEntityId), Services: null!);
        }

        [Fact]
        public void RequiredPrivileges_contains_AdminRequirement()
        {
            var cmd = new PowerCommand(null!, null!, null!, null!, null!, null!);
            Assert.Contains(cmd.RequiredPrivileges, r => r is AdminRequirement);
        }

        [Fact]
        public async Task Self_target_computes_power_from_IStatSystem_and_has_no_authored_band()
        {
            var world = new TestWorld();
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().Build();

            world.Stats.Set(invokerId, ScoreId.Mind, 10);
            world.Stats.Set(invokerId, ScoreId.Body, 20);
            world.Stats.Set(invokerId, ScoreId.Spirit, 10);
            world.Stats.Set(invokerId, ScoreId.Attunement, 10);
            world.Stats.Set(invokerId, ScoreId.HpMax, 150);
            world.Stats.Set(invokerId, ScoreId.ManaMax, 50);
            world.Stats.Set(invokerId, ScoreId.StaminaMax, 50);
            world.Stats.Set(invokerId, ScoreId.AstraMax, 10);
            world.Stats.Set(invokerId, ScoreId.AttackPower, 10);
            world.Stats.Set(invokerId, ScoreId.Defense, 5);

            var output = new RecordingOutput();
            var ctx = MakeContext(invokerId, MakeArgs(null), output);

            await world.Command.ExecuteAsync(ctx);

            var readout = Assert.Single(GetMessages<PowerReadoutMessage>(output, invokerId));
            Assert.Equal("You", readout.TargetLabel);
            // golden number: 1*10(Mind)+10*20(Body)+1*10(Spirit)+1*10(Attunement)+2*150(HpMax)+8*10(AttackPower)+8*5(Defense)
            Assert.Equal(650, readout.Power);
            Assert.Equal(2, readout.Computed.Tier);
            Assert.Equal(1, readout.Computed.Band);
            Assert.Null(readout.AuthoredTier);
            Assert.Null(readout.AuthoredBand);
            Assert.Null(readout.RelationRatio);
            Assert.Null(readout.RelationLabel);
            Assert.Null(readout.BandSteps); // whole-block readout, not a contribution
        }

        [Fact]
        public async Task Self_alias_resolves_the_same_as_no_argument()
        {
            var world = new TestWorld();
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().Build();
            world.Stats.Set(invokerId, ScoreId.Body, 10);

            var output = new RecordingOutput();
            var ctx = MakeContext(invokerId, MakeArgs("self"), output);

            await world.Command.ExecuteAsync(ctx);

            var readout = Assert.Single(GetMessages<PowerReadoutMessage>(output, invokerId));
            Assert.Equal("You", readout.TargetLabel);
        }

        [Fact]
        public async Task Item_target_reads_its_contribution_on_the_item_ladder_and_echoes_authored_tier_and_band()
        {
            var world = new TestWorld();
            var roomId = new EntityBuilder(world.Ecs).Build();
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().InRoom(roomId)
                .With(new InventoryComponent())
                .Build();

            var item = world.Ecs.CreateEntity();
            world.Ecs.AddComponent(item.Id, new ItemDataComponent
            {
                Name = "Ancient Blade",
                Tier = 2,
                Band = 2,
                StatBonuses = { new EquipmentStatBonus(ScoreId.AttackPower, 15), new EquipmentStatBonus(ScoreId.Defense, 5) },
            });
            world.Ecs.Get<InventoryComponent>(invokerId).ItemEntityIds.Add(item.Id);

            var output = new RecordingOutput();
            var ctx = MakeContext(invokerId, MakeArgs("Ancient Blade"), output);

            await world.Command.ExecuteAsync(ctx);

            // Written to the invoker only.
            Assert.DoesNotContain(output.All, r => r.RecipientEntityId != invokerId);
            var readout = Assert.Single(GetMessages<PowerReadoutMessage>(output, invokerId));
            Assert.Equal("Ancient Blade", readout.TargetLabel);
            // Re-golded (power-contribution-budget): a contribution — 8*15 + 8*5 = 160, no tier
            // baseline — on the item ladder (rung 20): index 8 → (2,3). Was 400 → (0,1) on the
            // whole-character scale.
            Assert.Equal(160, readout.Power);
            Assert.Equal(2, readout.Computed.Tier);
            Assert.Equal(3, readout.Computed.Band);
            Assert.Equal(4.0, readout.BandSteps!.Value, 10);
            Assert.Equal(2, readout.AuthoredTier);
            Assert.Equal(2, readout.AuthoredBand);
            Assert.Null(readout.RelationRatio);
            Assert.Null(readout.RelationLabel);
        }

        [Fact]
        public async Task Mob_target_computes_power_from_IStatSystem_and_echoes_authored_tier_and_band()
        {
            var world = new TestWorld();
            var roomId = new EntityBuilder(world.Ecs).Build();
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().InRoom(roomId).Build();
            var mobId = new EntityBuilder(world.Ecs).AsMob("Goblin", new[] { "goblin" }).InRoom(roomId).Build();
            world.Ecs.Get<MobDataComponent>(mobId).Tier = 3;
            world.Ecs.Get<MobDataComponent>(mobId).Band = 3;

            world.Stats.Set(mobId, ScoreId.Body, 12);
            world.Stats.Set(mobId, ScoreId.HpMax, 80);
            world.Stats.Set(mobId, ScoreId.AttackPower, 6);
            world.Stats.Set(mobId, ScoreId.Defense, 3);

            var output = new RecordingOutput();
            var ctx = MakeContext(invokerId, MakeArgs("Goblin"), output);

            await world.Command.ExecuteAsync(ctx);

            var readout = Assert.Single(GetMessages<PowerReadoutMessage>(output, invokerId));
            Assert.Equal("Goblin", readout.TargetLabel);
            Assert.Equal(712, readout.Power);
            Assert.Equal(2, readout.Computed.Tier);
            Assert.Equal(3, readout.Computed.Band);
            Assert.Equal(3, readout.AuthoredTier);
            Assert.Equal(3, readout.AuthoredBand);
            Assert.Null(readout.BandSteps); // whole-block readout, not a contribution
        }

        [Fact]
        public async Task Mob_target_carries_relation_ratio_and_label_from_the_read()
        {
            var world = new TestWorld();
            var roomId = new EntityBuilder(world.Ecs).Build();
            // AttributesComponent on both sides makes the relation readable; the stub stats
            // (not the component values) drive the power numbers.
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().WithAttributes().InRoom(roomId).Build();
            var mobId = new EntityBuilder(world.Ecs).AsMob("Goblin", new[] { "goblin" })
                .WithAttributes().InRoom(roomId).Build();
            world.Ecs.Get<MobDataComponent>(mobId).Tier = 3;
            world.Ecs.Get<MobDataComponent>(mobId).Band = 3;

            SetSelfGoldenStats(world.Stats, invokerId);   // 650
            world.Stats.Set(mobId, ScoreId.Body, 12);     // 712 at tier 3
            world.Stats.Set(mobId, ScoreId.HpMax, 80);
            world.Stats.Set(mobId, ScoreId.AttackPower, 6);
            world.Stats.Set(mobId, ScoreId.Defense, 3);

            var output = new RecordingOutput();
            await world.Command.ExecuteAsync(MakeContext(invokerId, MakeArgs("Goblin"), output));

            var readout = Assert.Single(GetMessages<PowerReadoutMessage>(output, invokerId));
            Assert.Equal(712, readout.Power);
            Assert.Equal(712.0 / 650.0, readout.RelationRatio!.Value, precision: 9);

            var expected = world.RelativePower.Relate(invokerId, mobId);
            Assert.True(expected.IsReadable);
            Assert.Equal(expected.Ratio, readout.RelationRatio!.Value);
            Assert.Equal(expected.Label!.Value.ToString().ToLowerInvariant(), readout.RelationLabel);
            Assert.Equal(RelativePowerLabel.Even, expected.Label);   // +62 power = 1.55 band steps, + mob offset 0 (frozen) → rung 1.55 ∈ [1, 2)
            // balance-calibration WP1: the relation also carries band steps (62 / 40).
            Assert.Equal(expected.BandStepDistance, readout.RelationBandSteps);
            Assert.Equal(62.0 / 40.0, readout.RelationBandSteps!.Value, precision: 9);
        }

        [Fact]
        public async Task Attribute_less_invoker_gets_an_unreadable_relation_and_unchanged_mob_power()
        {
            var world = new TestWorld();
            var roomId = new EntityBuilder(world.Ecs).Build();
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().InRoom(roomId).Build();   // no AttributesComponent
            var mobId = new EntityBuilder(world.Ecs).AsMob("Goblin", new[] { "goblin" })
                .WithAttributes().InRoom(roomId).Build();
            world.Ecs.Get<MobDataComponent>(mobId).Tier = 3;
            world.Stats.Set(mobId, ScoreId.Body, 12);
            world.Stats.Set(mobId, ScoreId.HpMax, 80);
            world.Stats.Set(mobId, ScoreId.AttackPower, 6);
            world.Stats.Set(mobId, ScoreId.Defense, 3);

            var output = new RecordingOutput();
            await world.Command.ExecuteAsync(MakeContext(invokerId, MakeArgs("Goblin"), output));

            var readout = Assert.Single(GetMessages<PowerReadoutMessage>(output, invokerId));
            Assert.Equal(712, readout.Power);   // GetEffectivePower is ungated
            Assert.Equal(0.0, readout.RelationRatio);
            Assert.Null(readout.RelationLabel);
        }

        [Fact]
        public async Task Unresolved_target_writes_not_found_message()
        {
            var world = new TestWorld();
            var roomId = new EntityBuilder(world.Ecs).Build();
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().InRoom(roomId).Build();

            var output = new RecordingOutput();
            var ctx = MakeContext(invokerId, MakeArgs("unicorn"), output);

            await world.Command.ExecuteAsync(ctx);

            Assert.Empty(GetMessages<PowerReadoutMessage>(output, invokerId));
            var plain = Assert.Single(GetMessages<PlainMessage>(output, invokerId));
            Assert.Equal(OutputSeverity.System, plain.Severity);
        }

        private static void SetSelfGoldenStats(StubStatSystem stats, uint entityId)
        {
            stats.Set(entityId, ScoreId.Mind, 10);
            stats.Set(entityId, ScoreId.Body, 20);
            stats.Set(entityId, ScoreId.Spirit, 10);
            stats.Set(entityId, ScoreId.Attunement, 10);
            stats.Set(entityId, ScoreId.HpMax, 150);
            stats.Set(entityId, ScoreId.AttackPower, 10);
            stats.Set(entityId, ScoreId.Defense, 5);
        }

        private static List<TMessage> GetMessages<TMessage>(RecordingOutput output, uint recipientEntityId)
            where TMessage : IOutputMessage
        {
            var result = new List<TMessage>();
            foreach (var (type, recipient, message) in output.All)
            {
                if (type == typeof(TMessage) && recipient == recipientEntityId)
                    result.Add((TMessage)message);
            }
            return result;
        }
            [Fact]
        public async Task Mob_target_is_classified_on_the_mob_scale_and_self_on_the_character_scale()
        {
            var tunables = TestTunables.Frozen with
            {
                ScaleOffsets = new Dictionary<PowerScale, double> { [PowerScale.Character] = 0.0, [PowerScale.Mob] = 1.0 },
            };
            var oracle = new PowerBudgetSystem(tunables);
            var world = new TestWorld(tunables);
            var roomId = new EntityBuilder(world.Ecs).Build();
            var invokerId = new EntityBuilder(world.Ecs).AsPlayer().InRoom(roomId).Build();
            var mobId = new EntityBuilder(world.Ecs).AsMob("Goblin", new[] { "goblin" }).InRoom(roomId).Build();
            world.Ecs.Get<MobDataComponent>(mobId).Tier = 3;
            world.Ecs.Get<MobDataComponent>(mobId).Band = 3;
            world.Stats.Set(mobId, ScoreId.Body, 12);
            world.Stats.Set(mobId, ScoreId.HpMax, 80);
            world.Stats.Set(mobId, ScoreId.AttackPower, 6);
            world.Stats.Set(mobId, ScoreId.Defense, 3);
            SetSelfGoldenStats(world.Stats, invokerId);

            var mobOutput = new RecordingOutput();
            await world.Command.ExecuteAsync(MakeContext(invokerId, MakeArgs("Goblin"), mobOutput));
            var selfOutput = new RecordingOutput();
            await world.Command.ExecuteAsync(MakeContext(invokerId, MakeArgs(null), selfOutput));

            var mob = Assert.Single(GetMessages<PowerReadoutMessage>(mobOutput, invokerId));
            Assert.Equal(712, mob.Power);
            Assert.Equal(oracle.Classify(712, PowerScale.Mob), mob.Computed);
            Assert.NotEqual(oracle.Classify(712, PowerScale.Character), mob.Computed);

            var self = Assert.Single(GetMessages<PowerReadoutMessage>(selfOutput, invokerId));
            Assert.Equal(oracle.Classify(self.Power, PowerScale.Character), self.Computed);
        }
    }
}
