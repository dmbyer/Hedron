using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Tests.Playtest;
using Xunit;

namespace Hedron.Tests.Combat
{
    /// <summary>
    /// Tier 3 — two players fighting one mob: its death ends both fights, not only the killer's.
    /// </summary>
    public sealed class SharedTargetKillFlowTests
    {
        private sealed class Recorder<T> : IEventHandler<T> where T : IEvent
        {
            public List<T> Seen { get; } = new();
            public int Priority => int.MaxValue;
            public Task HandleAsync(T @event) { Seen.Add(@event); return Task.CompletedTask; }
        }

        // The mob's pairing names only the second attacker, so either one landing the blow
        // leaves the other's pairing behind.
        [Theory]
        [InlineData(null)]   // melee, on the heartbeat
        [InlineData(0)]      // ability kill by the first attacker
        [InlineData(1)]      // ability kill by the second attacker
        public async Task Killing_a_shared_target_ends_every_fight_against_it(int? abilityKiller)
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bots = new[] { await world.AddBotAsync("Bota"), await world.AddBotAsync("Botb") };
            await world.RunSetupAsync(new[] { $"spawn {PlaytestFixtureContent.WolfId}" });

            var ecs = composer.Get<EntityService>();
            var players = ecs.GetAllComponents<PlayerComponent>().Select(p => p.EntityId).ToArray();
            Assert.Equal(2, players.Length);
            var room = ecs.Get<LocationComponent>(players[0]).RoomEntityId;
            var wolf = ecs.GetAllComponents<BlueprintComponent>()
                .Single(b => b.Component.BlueprintId == PlaytestFixtureContent.WolfId
                             && ecs.Get<LocationComponent>(b.EntityId).RoomEntityId == room)
                .EntityId;

            foreach (var bot in bots)
            {
                world.Enqueue(bot, "kill wolf");
                await world.StepAsync();
            }
            Assert.All(players, p => Assert.Equal(wolf, ecs.Get<CombatStateComponent>(p).OpponentEntityId));

            var rounds = new Recorder<CombatRoundEvent>();
            var endings = new Recorder<CombatEndedEvent>();
            composer.Get<IEventBus>().Subscribe(rounds);
            composer.Get<IEventBus>().Subscribe(endings);

            composer.Get<IAttributeSystem>().SetCurrentHp(wolf, 1);
            if (abilityKiller is { } killer)
            {
                world.Enqueue(bots[killer], "kick wolf");
                await world.StepAsync();
            }
            for (var i = 0; i < 50 && ecs.HasComponent<MobDataComponent>(wolf); i++)
                await world.StepAsync();

            Assert.False(ecs.HasComponent<MobDataComponent>(wolf));
            Assert.Single(endings.Seen);
            var states = composer.Get<IEntityStateService>();
            Assert.All(players, p => Assert.False(ecs.HasComponent<CombatStateComponent>(p)));
            Assert.All(players, p => Assert.False(states.IsInState(p, EntityStateFlags.InCombat)));

            rounds.Seen.Clear();
            await world.StepAsync();
            await world.StepAsync();
            Assert.Empty(rounds.Seen);
        }
    }
}
