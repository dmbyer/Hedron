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
    /// Tier 3 — a killing blow landed by an ability leaves the combat state consistent, through the
    /// real dispatcher and heartbeat.
    /// </summary>
    public sealed class AbilityKillCleanupFlowTests
    {
        private sealed class Recorder<T> : IEventHandler<T> where T : IEvent
        {
            public List<T> Seen { get; } = new();
            public int Priority => int.MaxValue;
            public Task HandleAsync(T @event) { Seen.Add(@event); return Task.CompletedTask; }
        }

        /// <summary>
        /// Every publisher of a mob-death ending unpairs the fight itself: the death handler only
        /// destroys the mob, and a pairing left behind keeps running rounds whenever the player's id
        /// is the lower one (any mob spawned after the player logged in).
        /// </summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Killing_the_opponent_with_an_ability_ends_the_fight(bool alreadyFighting)
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            await world.RunSetupAsync(new[] { $"spawn {PlaytestFixtureContent.WolfId}" });

            var ecs = composer.Get<EntityService>();
            var player = ecs.GetAllComponents<PlayerComponent>().Single().EntityId;
            var wolf = MobWithPlayer(ecs, player, PlaytestFixtureContent.WolfId);
            Assert.True(player < wolf);

            async Task<string> Send(string line)
            {
                world.Enqueue(bot, line);
                await world.StepAsync();
                return string.Join("\n", world.Drain(bot).Select(o => o.Json));
            }

            world.Drain(bot);
            if (alreadyFighting)
                await Send("kill wolf");
            composer.Get<IAttributeSystem>().SetCurrentHp(wolf, 1);
            await Send("kick wolf");

            var rounds = new Recorder<CombatRoundEvent>();
            composer.Get<IEventBus>().Subscribe(rounds);
            await world.StepAsync();
            await world.StepAsync();

            Assert.False(ecs.HasComponent<MobDataComponent>(wolf));
            Assert.False(ecs.HasComponent<CombatStateComponent>(player));
            Assert.False(composer.Get<IEntityStateService>().IsInState(player, EntityStateFlags.InCombat));
            Assert.Empty(rounds.Seen);
        }

        /// <summary>
        /// A mob's death does not imply its killer's fight is over: an ability can name a mob other
        /// than the current opponent, and that kill leaves the fight under way as it was.
        /// </summary>
        [Fact]
        public async Task Killing_a_bystander_with_an_ability_keeps_the_fight()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            await world.RunSetupAsync(new[]
            {
                $"spawn {PlaytestFixtureContent.WolfId}",
                $"spawn {PlaytestFixtureContent.MobId}",
            });

            var ecs = composer.Get<EntityService>();
            var player = ecs.GetAllComponents<PlayerComponent>().Single().EntityId;
            var wolf = MobWithPlayer(ecs, player, PlaytestFixtureContent.WolfId);
            var rat = MobWithPlayer(ecs, player, PlaytestFixtureContent.MobId);

            world.Enqueue(bot, "kill wolf");
            await world.StepAsync();
            composer.Get<IAttributeSystem>().SetCurrentHp(rat, 1);
            world.Enqueue(bot, "kick rat");
            await world.StepAsync();

            Assert.False(ecs.HasComponent<MobDataComponent>(rat));
            Assert.True(composer.Get<IEntityStateService>().IsInState(player, EntityStateFlags.InCombat));
            Assert.Equal(wolf, ecs.Get<CombatStateComponent>(player).OpponentEntityId);
            Assert.Equal(player, ecs.Get<CombatStateComponent>(wolf).OpponentEntityId);
        }

        // The yard spawns its own copies, so pick the mob standing with the player.
        private static uint MobWithPlayer(EntityService ecs, uint player, string blueprintId)
        {
            var room = ecs.Get<LocationComponent>(player).RoomEntityId;
            return ecs.GetAllComponents<BlueprintComponent>()
                .Single(b => b.Component.BlueprintId == blueprintId
                             && ecs.Get<LocationComponent>(b.EntityId).RoomEntityId == room)
                .EntityId;
        }
    }
}
