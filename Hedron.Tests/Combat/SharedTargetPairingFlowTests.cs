using System;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Playtest;
using Hedron.Tests.Playtest;
using Xunit;

namespace Hedron.Tests.Combat
{
    /// <summary>
    /// Tier 3 — two players fighting one mob that survives: one fighter leaving, the round pulse,
    /// and a world reload. A mob names only its latest attacker, so a pairing is not always mutual.
    /// </summary>
    /// <remarks>
    /// <c>bootSpawned</c> picks the id order: a boot-spawned wolf has a lower id than the players,
    /// one spawned after they joined has a higher id. Strike order is tossed, so neither the pairings
    /// nor who swings may depend on which id is lower.
    /// </remarks>
    public sealed class SharedTargetPairingFlowTests
    {
        private sealed class Recorder<T> : IEventHandler<T> where T : IEvent
        {
            public System.Collections.Generic.List<T> Seen { get; } = new();
            public int Priority => int.MaxValue;
            public Task HandleAsync(T @event) { Seen.Add(@event); return Task.CompletedTask; }
        }

        /// <summary>Two bots that attacked one wolf in turn, so the wolf names the second.</summary>
        private sealed class SharedFight : IAsyncDisposable
        {
            private PlaytestFixtureContent _fixture = null!;
            public PlaytestWorld World { get; private set; } = null!;
            public CapturingEngineComposer Composer { get; } = new();
            public BotId[] Bots { get; private set; } = null!;
            public uint[] Players { get; private set; } = null!;
            public uint Wolf { get; private set; }
            public Recorder<CombatRoundEvent> Rounds { get; } = new();

            public EntityService Ecs => Composer.Get<EntityService>();

            public static async Task<SharedFight> StartAsync(bool bootSpawned)
            {
                var fight = new SharedFight { _fixture = new PlaytestFixtureContent() };
                var world = fight.World = await PlaytestHarness.CreateAsync(
                    PlaytestHarness.Options(fight._fixture.Directory), fight.Composer);
                fight.Bots = new[] { await world.AddBotAsync("Bota"), await world.AddBotAsync("Botb") };
                if (!bootSpawned)
                    await world.RunSetupAsync(new[] { $"spawn {PlaytestFixtureContent.WolfId}" });

                var ecs = fight.Ecs;
                fight.Players = ecs.GetAllComponents<PlayerComponent>().Select(p => p.EntityId).ToArray();
                Assert.Equal(2, fight.Players.Length);

                if (bootSpawned)
                {
                    foreach (var bot in fight.Bots) world.Enqueue(bot, "east");
                    await world.StepAsync();
                }
                fight.Wolf = fight.WolfInRoom();
                Assert.Equal(bootSpawned, fight.Players.All(p => fight.Wolf < p));

                await fight.AttackAsync();
                Assert.All(fight.Players, p => Assert.Equal(fight.Wolf, fight.Opponent(p)));
                Assert.Equal(fight.Players[1], fight.Opponent(fight.Wolf));

                fight.Composer.Get<IEventBus>().Subscribe(fight.Rounds);
                return fight;
            }

            public async Task AttackAsync()
            {
                foreach (var bot in Bots)
                {
                    World.Enqueue(bot, "kill wolf");
                    await World.StepAsync();
                }
            }

            public uint WolfInRoom()
            {
                var room = Ecs.Get<LocationComponent>(Players[0]).RoomEntityId;
                return Ecs.GetAllComponents<BlueprintComponent>()
                    .Single(b => b.Component.BlueprintId == PlaytestFixtureContent.WolfId
                                 && Ecs.Get<LocationComponent>(b.EntityId).RoomEntityId == room)
                    .EntityId;
            }

            public uint? Opponent(uint entityId) =>
                Ecs.TryGet<CombatStateComponent>(entityId, out var c) ? c.OpponentEntityId : null;

            public bool InCombat(uint entityId) =>
                Composer.Get<IEntityStateService>().IsInState(entityId, EntityStateFlags.InCombat);

            public async ValueTask DisposeAsync()
            {
                await World.DisposeAsync();
                _fixture.Dispose();
            }

            /// <summary>Steps once and asserts who swung at whom.</summary>
            public async Task AssertPulseAsync(params (uint Striker, uint Struck)[] expected)
            {
                Rounds.Seen.Clear();
                await World.StepAsync();
                Assert.Equal(
                    expected.OrderBy(s => s),
                    Rounds.Seen.Select(r => (Striker: r.AttackerEntityId, Struck: r.DefenderEntityId)).OrderBy(s => s));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Every_attacker_keeps_swinging_and_the_mob_swings_once(bool bootSpawned)
        {
            await using var fight = await SharedFight.StartAsync(bootSpawned);
            var (a, b, wolf) = (fight.Players[0], fight.Players[1], fight.Wolf);

            await fight.AssertPulseAsync((a, wolf), (b, wolf), (wolf, b));
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(0, true)]
        [InlineData(1, true)]
        public async Task Fleeing_leaves_the_other_fighter_in_the_fight(int fleer, bool bootSpawned)
        {
            await using var fight = await SharedFight.StartAsync(bootSpawned);
            var (gone, stays, wolf) = (fight.Players[fleer], fight.Players[1 - fleer], fight.Wolf);

            fight.World.Enqueue(fight.Bots[fleer], "flee");
            await fight.World.StepAsync();

            Assert.Null(fight.Opponent(gone));
            Assert.False(fight.InCombat(gone));
            Assert.Equal(wolf, fight.Opponent(stays));
            Assert.Equal(stays, fight.Opponent(wolf));
            Assert.True(fight.InCombat(stays));
            Assert.True(fight.InCombat(wolf));
            await fight.AssertPulseAsync((stays, wolf), (wolf, stays));

            fight.World.Enqueue(fight.Bots[1 - fleer], "flee");
            await fight.World.StepAsync();

            Assert.Null(fight.Opponent(wolf));
            Assert.False(fight.InCombat(wolf));
            await fight.AssertPulseAsync();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Incapacitating_one_fighter_turns_the_mob_on_the_other(bool bootSpawned)
        {
            await using var fight = await SharedFight.StartAsync(bootSpawned);
            var (stays, victim, wolf) = (fight.Players[0], fight.Players[1], fight.Wolf);

            fight.Composer.Get<IAttributeSystem>().SetCurrentHp(victim, 1);
            for (var i = 0; i < 50 && fight.Opponent(victim) != null; i++)
                await fight.World.StepAsync();

            Assert.Null(fight.Opponent(victim));
            Assert.False(fight.InCombat(victim));
            Assert.Equal(wolf, fight.Opponent(stays));
            Assert.Equal(stays, fight.Opponent(wolf));
            Assert.True(fight.InCombat(wolf));
            await fight.AssertPulseAsync((stays, wolf), (wolf, stays));
        }

        [Fact]
        public async Task Reloading_the_world_ends_every_fight_against_a_destroyed_mob()
        {
            await using var fight = await SharedFight.StartAsync(bootSpawned: true);

            await fight.World.RunSetupAsync(new[] { "reload" });

            Assert.False(fight.Ecs.HasComponent<MobDataComponent>(fight.Wolf));
            Assert.All(fight.Players, p => Assert.Null(fight.Opponent(p)));
            Assert.All(fight.Players, p => Assert.False(fight.InCombat(p)));
            await fight.AssertPulseAsync();

            // The respawned wolf can be attacked at once.
            var wolf = fight.WolfInRoom();
            await fight.AttackAsync();
            Assert.All(fight.Players, p => Assert.Equal(wolf, fight.Opponent(p)));
        }
    }
}
