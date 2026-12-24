using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Abilities.Events;
using Hedron.Core.Modules.Abilities.Systems;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Tests.Playtest;
using Xunit;

namespace Hedron.Tests.Protection
{
    /// <summary>
    /// Tier 3 — an offensive ability aimed at an Untargetable mob is refused through the real
    /// dispatcher, whether or not the actor is already fighting. A fight already under way does not
    /// make a newly named target attackable: the protection gate applies to every offensive use.
    /// </summary>
    public sealed class ProtectedTargetAbilityFlowTests
    {
        private sealed class Recorder<T> : IEventHandler<T> where T : IEvent
        {
            public List<T> Seen { get; } = new();
            public int Priority => int.MaxValue;
            public Task HandleAsync(T @event) { Seen.Add(@event); return Task.CompletedTask; }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task An_offensive_ability_on_a_protected_mob_is_refused_and_costs_nothing(bool alreadyFighting)
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            await world.RunSetupAsync(new[]
            {
                $"spawn {PlaytestFixtureContent.MobId}",
                $"spawn {PlaytestFixtureContent.WolfId}",
            });

            var ecs = composer.Get<EntityService>();
            var player = ecs.GetAllComponents<PlayerComponent>().Single().EntityId;
            var room = ecs.Get<LocationComponent>(player).RoomEntityId;
            // The yard spawns its own wolf, so pick the one standing with the player.
            var wolf = ecs.GetAllComponents<BlueprintComponent>()
                .Single(b => b.Component.BlueprintId == PlaytestFixtureContent.WolfId
                             && ecs.Get<LocationComponent>(b.EntityId).RoomEntityId == room)
                .EntityId;
            ecs.AddComponent(wolf, new ProtectionComponent { Flags = ProtectionFlags.Untargetable });

            async Task<string> Send(string line)
            {
                world.Enqueue(bot, line);
                await world.StepAsync();
                return string.Join("\n", world.Drain(bot).Select(o => o.Json));
            }

            world.Drain(bot);
            if (alreadyFighting)
                await Send("kill rat");
            Assert.Equal(alreadyFighting,
                composer.Get<IEntityStateService>().IsInState(player, EntityStateFlags.InCombat));

            var activated = new Recorder<AbilityActivatedEvent>();
            var strikes = new Recorder<AbilityStrikeResolvedEvent>();
            composer.Get<IEventBus>().Subscribe(activated);
            composer.Get<IEventBus>().Subscribe(strikes);
            var attributes = composer.Get<IAttributeSystem>();
            var wolfHp = attributes.GetCurrentHp(wolf);
            var stamina = attributes.GetCurrentStamina(player);

            var seen = await Send("kick wolf");

            Assert.Contains("is protected and cannot be attacked.", seen);
            Assert.Empty(activated.Seen);
            Assert.Empty(strikes.Seen);
            Assert.Equal(wolfHp, attributes.GetCurrentHp(wolf));
            Assert.Equal(stamina, attributes.GetCurrentStamina(player));
            Assert.Equal(0f, composer.Get<IAbilitySystem>().GetCooldownRemaining(player, "kick"));
        }
    }
}
