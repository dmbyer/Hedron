using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Tests.Playtest;
using Xunit;

namespace Hedron.Tests.Combat
{
    /// <summary>
    /// Tier 3 — strike order in the playtest world: either fighter can open, whichever id is lower,
    /// and the player reads the round in the order it happened.
    /// </summary>
    public sealed class OpeningStrikeFlowTests
    {
        private sealed class RoundRecorder : IEventHandler<CombatRoundEvent>
        {
            public List<CombatRoundEvent> Seen { get; } = new();
            public int Priority => int.MaxValue;
            public Task HandleAsync(CombatRoundEvent @event) { Seen.Add(@event); return Task.CompletedTask; }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Either_fighter_can_open_and_lines_follow_the_strikes(bool bootSpawned)
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            var ecs = composer.Get<EntityService>();
            var player = ecs.GetAllComponents<PlayerComponent>().Single().EntityId;

            if (bootSpawned)
            {
                world.Enqueue(bot, "east");
                await world.StepAsync();
            }
            else
            {
                await world.RunSetupAsync(new[] { $"spawn {PlaytestFixtureContent.WolfId}" });
            }

            var room = ecs.Get<LocationComponent>(player).RoomEntityId;
            var wolf = ecs.GetAllComponents<BlueprintComponent>()
                .Single(b => b.Component.BlueprintId == PlaytestFixtureContent.WolfId
                             && ecs.Get<LocationComponent>(b.EntityId).RoomEntityId == room)
                .EntityId;
            Assert.Equal(bootSpawned, wolf < player);

            var rounds = new RoundRecorder();
            composer.Get<IEventBus>().Subscribe(rounds);
            world.Drain(bot);
            world.Enqueue(bot, "kill wolf");

            var openers = new HashSet<uint>();
            for (var tick = 0; tick < 40 && openers.Count < 2; tick++)
            {
                // Neither fighter may fall before both have opened a round.
                composer.Get<IAttributeSystem>().SetCurrentHp(player, int.MaxValue);
                composer.Get<IAttributeSystem>().SetCurrentHp(wolf, int.MaxValue);
                rounds.Seen.Clear();
                await world.StepAsync();

                var strikers = rounds.Seen.Select(r => r.AttackerEntityId).ToList();
                Assert.NotEmpty(strikers);
                Assert.Equal(strikers.Distinct(), strikers);
                openers.Add(strikers[0]);

                var lines = world.Drain(bot).Select(PlaytestHarness.Parse)
                    .Where(o => o.GetProperty("type").GetString() == "combatNarration"
                                && o.GetProperty("kind").GetString() is "hit" or "missed")
                    .Select(o => o.GetProperty("perspective").GetString());
                Assert.Equal(strikers.Select(s => s == player ? "self" : "target"), lines);
            }

            Assert.Equal(new[] { player, wolf }.OrderBy(id => id), openers.OrderBy(id => id));
        }
    }
}
