using System;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.Modules.Account.Components;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>T15 — setup runs through a privileged setup session; a bot is never privileged.</summary>
    public sealed class PlaytestWorldSetupTests
    {
        [Fact]
        public async Task Setup_session_positions_a_bot_through_admin_verbs()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");

            // The setup name is appended to the base list (which holds "admin"), not replacing it.
            var names = composer.Get<IConfiguration>().GetSection("Admin:PrivilegedNames").GetChildren().Select(c => c.Value);
            Assert.Equal(new[] { "admin", "Setup" }, names);

            var transcript = await world.RunSetupAsync(new[] { "setwallet Bota coin 50" });
            Assert.DoesNotContain("not authorized", PlaytestHarness.Transcript(transcript));

            world.Drain(bot);
            world.Enqueue(bot, "score");
            await world.StepAsync();
            var score = world.Drain(bot).Select(PlaytestHarness.Parse).Single(o => o.GetProperty("type").GetString() == "scoreDisplay");
            Assert.Equal(50, score.GetProperty("walletBalances").GetProperty("coin").GetInt64());
        }

        [Fact]
        public async Task A_bot_cannot_use_admin_verbs()
        {
            using var fixture = new PlaytestFixtureContent();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory));
            var bot = await world.AddBotAsync("Bota");
            world.Drain(bot);

            world.Enqueue(bot, "setwallet Bota coin 50");
            await world.StepAsync();

            Assert.Contains("You are not authorized to use that command.", PlaytestHarness.Transcript(world.Drain(bot)));
        }

        [Fact]
        public async Task A_privileged_name_is_refused_for_a_bot_before_any_entity_exists()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);

            await Assert.ThrowsAsync<InvalidOperationException>(() => world.AddBotAsync("Setup"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => world.AddBotAsync("Admin"));

            var ecs = composer.Get<EntityService>();
            Assert.Empty(ecs.GetEntitiesWith<AccountComponent>());
            Assert.Empty(ecs.GetEntitiesWith<CharacterComponent>());
        }

        [Fact]
        public async Task An_invalid_setup_name_is_refused_before_the_setup_character_exists()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            var options = PlaytestHarness.Options(fixture.Directory) with { SetupCharacterName = "x1" };
            await using var world = await PlaytestHarness.CreateAsync(options, composer);

            await Assert.ThrowsAsync<ArgumentException>(() => world.RunSetupAsync(new[] { "look" }));

            Assert.Empty(composer.Get<EntityService>().GetEntitiesWith<CharacterComponent>());
        }
    }
}
