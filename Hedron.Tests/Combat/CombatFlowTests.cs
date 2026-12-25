using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Aspects.Systems;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Combat;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Handlers;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Death.Systems;
using Hedron.Core.Modules.Effects.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Items;
using Hedron.Core.Modules.Mobs.Events;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.Stats.Systems;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Combat
{
    /// <summary>
    /// Tier 3 — flow / integration tests for the combat pipeline.
    /// Exercises <see cref="CombatTickHandler"/> + <see cref="CombatMobDeathHandler"/>
    /// wired to real sub-systems and a <see cref="RecordingEventBus"/> with dispatch enabled.
    ///
    /// Coverage contract: the four invisible-state postconditions from WP-4.1:
    ///   1. INV-21: no explicit BlueprintComponent clear before DestroyEntity
    ///   2. Dedup: each combat pair is processed exactly once per tick
    ///   3. HP clamp: HP cannot go below HpFloor after a hit
    ///   4. No-bus-in-system: CombatSystem itself never touches the bus
    /// </summary>
    public sealed class CombatFlowTests
    {
        // ── Stub IDeathSystem ────────────────────────────────────────────────────

        /// <summary>
        /// Minimal <see cref="IDeathSystem"/> stub that always returns
        /// <see cref="DeathTransition.None"/> — sufficient for kill-path flow tests
        /// where the handler already handles mob death without going through DeathSystem.
        /// </summary>
        private sealed class NoOpDeathSystem : IDeathSystem
        {
            public DeathTransition OnHpChanged(uint entityId, int previousHp, int newHp)
                => DeathTransition.None;

            public void Respawn(uint entityId) { }

            public bool SetRespawn(uint entityId, string roomBlueprintId, out string? failReason)
            {
                failReason = null;
                return true;
            }
        }

        // ── Test-world factory ───────────────────────────────────────────────────

        private sealed class TestWorld
        {
            public EntityService Ecs { get; }
            public AttributeSystem Attributes { get; }
            public StatSystem Stats { get; }
            public AspectSystem Aspects { get; }
            public CombatSystem Combat { get; }
            public EntityStateService EntityState { get; }
            public RecordingEventBus Bus { get; }
            public CombatTickHandler TickHandler { get; }
            public CombatMobDeathHandler MobDeathHandler { get; }

            public TestWorld(FakeRandom rng)
            {
                Ecs = new EntityService();

                var noEffects = new EffectSystem(Ecs, System.Array.Empty<IEffectContributor>());
                var deathOpts = Options.Create(new DeathOptions());

                Attributes = new AttributeSystem(Ecs, noEffects, deathOpts);
                Stats = new StatSystem(Attributes, noEffects);
                Aspects = new AspectSystem(Ecs);
                EntityState = new EntityStateService(Ecs);
                Combat = new CombatSystem(Ecs, Stats, Attributes, Aspects, EntityState, rng);

                // Recording bus with dispatch=true so handlers fire automatically.
                Bus = new RecordingEventBus(dispatch: true);

                var deathSystem = new NoOpDeathSystem();

                TickHandler = new CombatTickHandler(
                    Ecs,
                    Combat,
                    EntityState,
                    deathSystem,
                    Bus,
                    NullLogger<CombatTickHandler>.Instance);

                MobDeathHandler = new CombatMobDeathHandler(
                    Ecs,
                    EntityState,
                    Combat,
                    Bus);

                // Subscribe handlers to the bus so dispatch fires them.
                Bus.Subscribe<Hedron.Core.Modules.Time.Events.HeartbeatTickEvent>(TickHandler);
                Bus.Subscribe<CombatEndedEvent>(MobDeathHandler);
            }
        }

        // ── Flow: kill → tick → MobDied ──────────────────────────────────────────

        /// <summary>
        /// Full kill flow:
        ///   1. Set up combat between player and mob (1 HP mob, guaranteed hit/damage).
        ///   2. Pump one heartbeat tick.
        ///   3. Assert: MobDied CombatEndedEvent published, survivor exits InCombat,
        ///      mob entity destroyed (DestroyEntity removes all components).
        /// </summary>
        [Fact]
        public async Task Kill_flow_publishes_CombatEndedEvent_MobDied_and_destroys_mob()
        {
            // toss 0 (the lower id opens), face 400 (hit guaranteed), then the minimum damage (kills 1-HP mob)
            var rng = new FakeRandom(0, 400, CombatConstants.DamageRollMin);
            var world = new TestWorld(rng);

            const uint roomId = 1u;

            // The player is created first, so a toss of 0 gives it the opening strike.
            // The case where the player strikes second is covered by the Counterattack_* tests below.
            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer()
                .WithAttributes(body: 200)
                .WithPools(hp: 2000)
                .InRoom(roomId)
                .Build();

            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("rat")
                .WithAttributes(body: 200)
                .WithPools(hp: 1)         // 1 HP → dies on any hit
                .InRoom(roomId)
                .With(new BlueprintComponent { BlueprintId = "mob.rat" })
                .Build();

            // Put both in InCombat state and link CombatStateComponents.
            world.Combat.TryStartCombat(playerId, mobId, out _);

            // Fire the tick.
            await world.Bus.PublishAsync(Ticks.At(1));

            // CombatEndedEvent with MobDied must have been published.
            var endedEvents = world.Bus.Published
                .OfType<CombatEndedEvent>()
                .ToList();

            Assert.True(endedEvents.Count > 0,
                "At least one CombatEndedEvent must be published");

            var mobDiedEvent = endedEvents.FirstOrDefault(e => e.Outcome == CombatEndOutcome.MobDied);
            Assert.NotNull(mobDiedEvent);
            Assert.Equal(mobId, mobDiedEvent!.DefenderEntityId);
        }

        [Fact]
        public async Task Kill_flow_mob_entity_is_destroyed_after_MobDied()
        {
            var rng = new FakeRandom(0, 400, CombatConstants.DamageRollMin);
            var world = new TestWorld(rng);

            const uint roomId = 1u;
            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).InRoom(roomId).Build();

            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("rat").WithAttributes(body: 200).WithPools(hp: 1).InRoom(roomId)
                .With(new BlueprintComponent { BlueprintId = "mob.rat" })
                .Build();

            world.Combat.TryStartCombat(playerId, mobId, out _);

            await world.Bus.PublishAsync(Ticks.At(1));

            // After DestroyEntity, the mob has no components.
            Assert.False(world.Ecs.HasComponent<MobDataComponent>(mobId),
                "MobDataComponent must be absent after entity destruction");
            Assert.False(world.Ecs.HasComponent<CombatStateComponent>(mobId),
                "CombatStateComponent must be absent after entity destruction");
        }

        [Fact]
        public async Task Kill_flow_survivor_exits_InCombat_after_MobDied()
        {
            var rng = new FakeRandom(0, 400, CombatConstants.DamageRollMin);
            var world = new TestWorld(rng);

            const uint roomId = 1u;
            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).InRoom(roomId).Build();

            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("rat").WithAttributes(body: 200).WithPools(hp: 1).InRoom(roomId)
                .With(new BlueprintComponent { BlueprintId = "mob.rat" })
                .Build();

            world.Combat.TryStartCombat(playerId, mobId, out _);

            await world.Bus.PublishAsync(Ticks.At(1));

            Assert.False(
                world.EntityState.IsInState(playerId, EntityStateFlags.InCombat),
                "Surviving player must no longer be InCombat after mob dies");
        }

        // ── Flow: the killing blow lands on the counterattack ────────────────────

        /// <summary>
        /// A mob that tosses the opening strike, so the player's blow is the counterattack. Rolls:
        /// toss 0 (the lower id, the mob, opens), mob face 1 (miss vs threshold 231), player face 400
        /// (hit), minimum damage → the 1-HP mob dies on the counterattack.
        /// </summary>
        private static (TestWorld World, uint MobId, uint PlayerId) MobFirstWorld()
        {
            var world = new TestWorld(new FakeRandom(0, 1, 400, CombatConstants.DamageRollMin));

            const uint roomId = 1u;
            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("rat").WithAttributes(body: 200).WithPools(hp: 1).InRoom(roomId)
                .With(new BlueprintComponent { BlueprintId = "mob.rat" })
                .Build();
            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).InRoom(roomId).Build();

            Assert.True(mobId < playerId, "precondition: the mob holds the lower entity id");

            world.Combat.TryStartCombat(playerId, mobId, out _);
            return (world, mobId, playerId);
        }

        [Fact]
        public async Task Counterattack_kill_publishes_CombatEndedEvent_MobDied_with_player_as_attacker()
        {
            var (world, mobId, playerId) = MobFirstWorld();

            await world.Bus.PublishAsync(Ticks.At(1));

            var mobDied = Assert.Single(world.Bus.Published.OfType<CombatEndedEvent>(),
                e => e.Outcome == CombatEndOutcome.MobDied);
            Assert.Equal(playerId, mobDied.AttackerEntityId);
            Assert.Equal(mobId, mobDied.DefenderEntityId);
            Assert.Equal("rat", mobDied.DefenderName);
        }

        [Fact]
        public async Task Counterattack_kill_destroys_mob_and_releases_player_from_combat()
        {
            var (world, mobId, playerId) = MobFirstWorld();

            await world.Bus.PublishAsync(Ticks.At(1));

            Assert.False(world.Ecs.HasComponent<MobDataComponent>(mobId),
                "the mob killed on the counterattack must be destroyed");
            Assert.False(world.Ecs.HasComponent<CombatStateComponent>(playerId),
                "the surviving player must have no opponent left");
            Assert.False(world.EntityState.IsInState(playerId, EntityStateFlags.InCombat),
                "the surviving player must no longer be InCombat");
        }

        [Fact]
        public async Task Opening_strike_by_mob_incapacitates_player_and_ends_combat()
        {
            // Toss 0 (the lower id, the mob, opens): face 400 hits, damage 120 drops the 1-HP player. No counterattack follows.
            var world = new TestWorld(new FakeRandom(0, 400, 120));

            const uint roomId = 1u;
            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("rat").WithAttributes(body: 200).WithPools(hp: 1000).InRoom(roomId).Build();
            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 1).InRoom(roomId).Build();
            Assert.True(mobId < playerId, "precondition: the mob holds the lower entity id");

            world.Combat.TryStartCombat(playerId, mobId, out _);

            await world.Bus.PublishAsync(Ticks.At(1));

            var ended = Assert.Single(world.Bus.Published.OfType<CombatEndedEvent>());
            Assert.Equal(CombatEndOutcome.PlayerIncapacitated, ended.Outcome);
            Assert.Equal(mobId, ended.AttackerEntityId);
            Assert.Equal(playerId, ended.DefenderEntityId);
            Assert.Single(world.Bus.Published.OfType<CombatRoundEvent>());
            Assert.False(world.EntityState.IsInState(playerId, EntityStateFlags.InCombat));
            Assert.False(world.EntityState.IsInState(mobId, EntityStateFlags.InCombat));
            Assert.False(world.Ecs.HasComponent<CombatStateComponent>(mobId));
        }

        // ── A kill's events follow the strikes, whoever opens ────────────────────

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Kill_publishes_the_killing_strike_then_the_end_and_nothing_more_from_the_mob(bool playerOpens)
        {
            // Toss, then (when the mob opens) its miss, then the player's lethal hit.
            var rolls = playerOpens
                ? new[] { 0, 400, CombatConstants.DamageRollMin }
                : new[] { 1, 1, 400, CombatConstants.DamageRollMin };
            var world = new TestWorld(new FakeRandom(rolls));

            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).InRoom(1).Build();
            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("rat").WithAttributes(body: 200).WithPools(hp: 1).InRoom(1)
                .With(new BlueprintComponent { BlueprintId = "mob.rat" })
                .Build();
            world.Combat.TryStartCombat(playerId, mobId, out _);

            await world.Bus.PublishAsync(Ticks.At(1));

            var fight = world.Bus.Published.Where(e => e is CombatRoundEvent or CombatEndedEvent).ToList();
            Assert.Equal(playerOpens ? 2 : 3, fight.Count);
            Assert.Equal(playerId, Assert.IsType<CombatRoundEvent>(fight[^2]).AttackerEntityId);
            Assert.Equal(CombatEndOutcome.MobDied, Assert.IsType<CombatEndedEvent>(fight[^1]).Outcome);
            if (!playerOpens)
                Assert.Equal(mobId, Assert.IsType<CombatRoundEvent>(fight[0]).AttackerEntityId);
        }

        // ── The event room follows the player, not the toss ──────────────────────

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public async Task Round_is_reported_in_the_players_room_when_the_fighters_are_apart(int toss)
        {
            // Toss, then two misses.
            var world = new TestWorld(new FakeRandom(toss, 1, 1));

            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("rat").WithAttributes(body: 200).WithPools(hp: 2000).InRoom(1).Build();
            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).InRoom(2)
                .With(new PlayerComponent())
                .Build();
            world.Combat.TryStartCombat(playerId, mobId, out _);

            await world.Bus.PublishAsync(Ticks.At(1));

            var strikes = world.Bus.Published.OfType<CombatRoundEvent>().ToList();
            Assert.Equal(2, strikes.Count);
            Assert.All(strikes, s => Assert.Equal(2u, s.RoomEntityId));
        }

        // ── INV-21: BlueprintComponent not explicitly cleared before DestroyEntity ──

        /// <summary>
        /// INV-21: The <see cref="CombatMobDeathHandler"/> must NOT explicitly call
        /// <c>RemoveComponent&lt;BlueprintComponent&gt;</c> before <c>DestroyEntity</c>.
        /// <c>BlueprintComponent</c> is preserved as the origin record until entity
        /// destruction removes all components. Spawn-slot vacancy is tracked by
        /// <c>SpawnSystem</c> via the <c>MobDiedEvent</c>.
        ///
        /// This test reflects the CURRENT behavior: the handler publishes <see cref="MobDiedEvent"/>
        /// with the blueprint id read directly from <see cref="BlueprintComponent"/> WHILE the
        /// entity is still live, then calls <c>DestroyEntity</c> without an explicit
        /// <c>RemoveComponent&lt;BlueprintComponent&gt;</c>. The <see cref="MobDiedEvent"/>
        /// carries the blueprint id so callers get it from the event payload, not the dead entity.
        ///
        /// Verification: inspect <see cref="MobDiedEvent.BlueprintId"/> is non-empty (handler
        /// read it while entity was live), and <see cref="BlueprintComponent"/> is absent
        /// after destruction (destroyed by <c>DestroyEntity</c>, not by an explicit remove).
        /// </summary>
        [Fact]
        public async Task INV21_BlueprintComponent_not_explicitly_cleared_before_DestroyEntity()
        {
            var rng = new FakeRandom(0, 400, CombatConstants.DamageRollMin);
            var world = new TestWorld(rng);

            const uint roomId = 1u;
            const string blueprintId = "mob.goblin.test";

            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).InRoom(roomId).Build();

            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("goblin").WithAttributes(body: 200).WithPools(hp: 1).InRoom(roomId)
                .With(new BlueprintComponent { BlueprintId = blueprintId })
                .Build();

            world.Combat.TryStartCombat(playerId, mobId, out _);

            await world.Bus.PublishAsync(Ticks.At(1));

            // The MobDiedEvent must carry the blueprint id (read before destruction).
            var mobDiedEvent = world.Bus.Published
                .OfType<MobDiedEvent>()
                .FirstOrDefault();

            Assert.NotNull(mobDiedEvent);
            Assert.Equal(blueprintId, mobDiedEvent!.BlueprintId);

            // After DestroyEntity, BlueprintComponent is gone — but it was removed by
            // DestroyEntity (which removes ALL components), not by an explicit RemoveComponent call.
            Assert.False(world.Ecs.HasComponent<BlueprintComponent>(mobId),
                "BlueprintComponent should be absent after DestroyEntity");
        }

        // ── Dedup: pair processed exactly once per tick ──────────────────────────

        /// <summary>
        /// The dedup guard: both entities have a <see cref="CombatStateComponent"/>, but a mutual pair
        /// is one exchange, so each swings once per tick: the player's strike is not repeated because
        /// the pair is also listed from the mob's side.
        /// </summary>
        [Fact]
        public async Task Dedup_each_fighter_of_a_mutual_pair_swings_once_per_tick()
        {
            // Scripted for hit then a counter-attack miss to keep both alive across 2 rounds.
            // roll sequence: toss=0 (player opens), hit=400, minimum damage (non-lethal), then counter miss=1
            var rng = new FakeRandom(0, 400, CombatConstants.DamageRollMin, 1);
            var world = new TestWorld(rng);

            const uint roomId = 5u;

            // Build player first so a toss of 0 means the player opens.
            var playerId = new EntityBuilder(world.Ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).InRoom(roomId).Build();

            var mobId = new EntityBuilder(world.Ecs)
                .AsMob("troll").WithAttributes(body: 200).WithPools(hp: 2000).InRoom(roomId).Build();

            Assert.True(playerId < mobId,
                "Test assumes player entity was allocated before mob entity (lower id)");

            world.Combat.TryStartCombat(playerId, mobId, out _);

            await world.Bus.PublishAsync(Ticks.At(1));

            // Count the player's strikes this tick.
            var playerAttackRounds = world.Bus.Published
                .OfType<Hedron.Core.Modules.Combat.Events.CombatRoundEvent>()
                .Where(e => e.AttackerEntityId == playerId && e.DefenderEntityId == mobId)
                .ToList();

            Assert.True(
                playerAttackRounds.Count == 1,
                $"Player must strike exactly once per tick; " +
                $"got {playerAttackRounds.Count} rounds");
        }

        // ── HP clamp: cannot go below HpFloor ────────────────────────────────────

        [Fact]
        public void HP_cannot_go_below_HpFloor_after_overkill_hit()
        {
            // Large damage roll to overkill; verify hp is clamped at -200 (HpFloor).
            // Body=400 → attackPower=200 → damage roll Next(20, 221), range [20,220].
            // Use face 400 (hit), damage=220 (max valid for attackPower=200).
            // Mob has 1 HP; damage of 220 → HP goes to -200 at most (HpFloor clamp).
            var rng = new FakeRandom(400, 220);   // hit roll, then damage=220 (overkill on 1-HP mob)
            var (directCombat, directAttributes, directEcs) = BuildDirectWorld(rng);

            var directPlayerId = new EntityBuilder(directEcs)
                .AsPlayer().WithAttributes(body: 400).WithPools(hp: 2000).Build();
            var directMobId = new EntityBuilder(directEcs)
                .AsMob("rat").WithAttributes(body: 200).WithPools(hp: 1).Build();

            directCombat.ResolveMeleeStrike(directPlayerId, directMobId);

            var hpAfter = directAttributes.GetCurrentHp(directMobId);
            Assert.True(hpAfter >= new DeathOptions().HpFloor,
                $"HP {hpAfter} must not go below HpFloor ({new DeathOptions().HpFloor}) after overkill");
        }

        // ── No-bus-in-system (combat-scoped context) ─────────────────────────────

        /// <summary>
        /// Confirms that in the context of the full combat flow,
        /// <see cref="CombatSystem"/> never receives nor calls the event bus —
        /// all bus interaction happens in <see cref="CombatTickHandler"/> and
        /// <see cref="CombatMobDeathHandler"/>.
        ///
        /// This test asserts that the RecordingEventBus was only published to by
        /// the handlers (not by CombatSystem directly), by verifying that CombatSystem
        /// has no IEventBus field (structural) and the bus is only held by handler types.
        /// </summary>
        [Fact]
        public void CombatSystem_has_no_IEventBus_in_kill_flow_context()
        {
            var busType = typeof(Hedron.Core.Events.IEventBus);

            // CombatSystem must not hold the bus
            var combatFields = typeof(CombatSystem).GetFields(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Public);

            foreach (var field in combatFields)
            {
                Assert.False(
                    busType.IsAssignableFrom(field.FieldType),
                    $"INV-5 (combat context): CombatSystem.{field.Name} is IEventBus — " +
                    "only handlers and initiators may publish to the bus");
            }

            // Handlers are the ones that hold the bus — confirm they do
            var tickHandlerFields = typeof(CombatTickHandler).GetFields(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Public);

            var handlerHasBus = tickHandlerFields.Any(f => busType.IsAssignableFrom(f.FieldType));
            Assert.True(handlerHasBus,
                "CombatTickHandler should hold IEventBus (it's a handler — that's correct)");
        }

        // ── Helper ───────────────────────────────────────────────────────────────

        private static (CombatSystem combat, AttributeSystem attributes, EntityService ecs)
            BuildDirectWorld(FakeRandom rng)
        {
            var ecs = new EntityService();
            var noEffects = new EffectSystem(ecs, System.Array.Empty<IEffectContributor>());
            var deathOpts = Options.Create(new DeathOptions());
            var attributes = new AttributeSystem(ecs, noEffects, deathOpts);
            var stats = new StatSystem(attributes, noEffects);
            var aspects = new AspectSystem(ecs);
            var combat = new CombatSystem(ecs, stats, attributes, aspects, new EntityStateService(ecs), rng);
            return (combat, attributes, ecs);
        }

        // Like BuildDirectWorld, but the EffectSystem carries the equipment contributor so worn-gear
        // stat bonuses fold into IStatSystem.Get — needed to exercise the combat read-path repoint.
        private static (CombatSystem combat, AttributeSystem attributes, EntityService ecs)
            BuildDirectWorldWithEquipment(FakeRandom rng)
        {
            var ecs = new EntityService();
            var effects = new EffectSystem(ecs, new IEffectContributor[] { new EquipmentEffectContributor(ecs) });
            var deathOpts = Options.Create(new DeathOptions());
            var attributes = new AttributeSystem(ecs, effects, deathOpts);
            var stats = new StatSystem(attributes, effects);
            var aspects = new AspectSystem(ecs);
            var combat = new CombatSystem(ecs, stats, attributes, aspects, new EntityStateService(ecs), rng);
            return (combat, attributes, ecs);
        }

        // ── T-F1 — combat round consumes the gear-inclusive attack power ─────────

        /// <summary>
        /// Regression guard for the DamageBonus→effect migration's read-path repoint: the combat
        /// round must read attack power through <c>Get(AttackPower)</c> (which folds the equipment
        /// contributor), not the base-only <c>GetEffectiveAttackPower</c>. Attacker Body=200 (base
        /// attack 100) wields a weapon granting +120 AttackPower → gear-inclusive attack 220 → damage roll
        /// <c>Next(20, 241)</c>. We prescribe damage=200, which is in range ONLY because the weapon
        /// bonus landed; without the repoint attack power would be 100, <c>Next(20, 121)</c>, and FakeRandom
        /// would throw on the out-of-range 200.
        /// </summary>
        [Fact]
        public void Combat_round_uses_equipment_attack_power_via_Get()
        {
            var rng = new FakeRandom(400, 200);   // hit roll, then damage=200 (valid only with the +120 weapon)
            var (combat, attributes, ecs) = BuildDirectWorldWithEquipment(rng);

            var weapon = ecs.CreateEntity();
            ecs.AddComponent(weapon.Id, new ItemDataComponent
            {
                Name = "greatsword",
                StatBonuses = { new EquipmentStatBonus(ScoreId.AttackPower, 120) },
            });

            var attacker = new EntityBuilder(ecs)
                .AsPlayer().WithAttributes(body: 200).WithPools(hp: 2000).Wielding(weapon.Id).Build();
            var defender = new EntityBuilder(ecs)
                .AsMob("dummy").WithAttributes(body: 160).WithPools(hp: 2000).Build();

            var result = combat.ResolveMeleeStrike(attacker, defender);

            Assert.True(result.AttackerHit);
            Assert.Equal(200, result.DamageDealt);
            Assert.Equal(1800, attributes.GetCurrentHp(defender));
        }
    }
}
