using System;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Account.Components;
using Hedron.Core.Modules.Playtest;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>T12 / T32 — a bot enters through SessionEntry and perceives through the agent formatter.</summary>
    public sealed class PlaytestWorldEntryTests
    {
        [Fact]
        public async Task Bot_lands_in_the_starting_room_on_the_playtest_transport()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);

            var bot = await world.AddBotAsync("Bota");

            var ecs = composer.Get<EntityService>();
            var start = composer.Get<WorldConfiguration>().StartingRoomEntityId;
            var (characterId, player) = ecs.GetAllComponents<PlayerComponent>().Single(p => p.Component.DisplayName == "Bota");
            Assert.True(ecs.TryGet<LocationComponent>(characterId, out var location));
            Assert.Equal(start, location.RoomEntityId);
            var session = Assert.IsType<BotSession>(player.Session);
            Assert.Equal("playtest", session.TransportKey);
            Assert.Equal(BotSession.DeterministicId(1), session.SessionId);

            var observations = world.Drain(bot);
            var types = PlaytestHarness.Types(observations);
            Assert.Contains("roomDescription", types);
            Assert.Contains("prompt", types);
            var room = observations.Select(PlaytestHarness.Parse).First(o => o.GetProperty("type").GetString() == "roomDescription");
            Assert.False(room.TryGetProperty("roomEntityId", out _));
            Assert.Equal("Start Room", room.GetProperty("name").GetString());
        }

        [Fact]
        public async Task Two_bots_in_one_room_each_see_the_other_arrive()
        {
            using var fixture = new PlaytestFixtureContent();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory));

            var a = await world.AddBotAsync("Bota");
            world.Drain(a);
            var b = await world.AddBotAsync("Botb");
            await world.StepAsync(); // a bystander's buffer flushes on the tick, as live

            Assert.Contains("Botb", PlaytestHarness.Transcript(world.Drain(a)));
            Assert.Contains("Bota", PlaytestHarness.Transcript(world.Drain(b))); // in the room description
        }

        [Theory]
        [InlineData("B0t")]
        [InlineData("x")]
        public async Task Invalid_bot_name_is_a_harness_error(string name)
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);

            var ex = await Assert.ThrowsAsync<ArgumentException>(() => world.AddBotAsync(name));
            Assert.StartsWith("Character name", ex.Message);

            var ecs = composer.Get<EntityService>();
            Assert.Empty(ecs.GetEntitiesWith<AccountComponent>());
            Assert.Empty(ecs.GetEntitiesWith<CharacterComponent>());
        }
    }
}
