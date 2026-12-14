using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>T14 / T25 — a world boots from, and writes only to, a scratch copy of its content.</summary>
    public sealed class PlaytestWorldScratchTests
    {
        [Fact]
        public async Task Builder_verbs_write_to_scratch_and_the_source_is_untouched()
        {
            using var fixture = new PlaytestFixtureContent();
            var sourceHash = PlaytestFixtureContent.HashTree(fixture.Directory);
            var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory));
            var scratch = world.ScratchDirectory;
            var roomsBefore = Directory.GetFiles(Path.Combine(scratch, "content", "rooms")).Length;

            await world.RunSetupAsync(new[] { "dig north Annex" });

            Assert.Equal(roomsBefore + 1, Directory.GetFiles(Path.Combine(scratch, "content", "rooms")).Length);
            Assert.Equal(sourceHash, PlaytestFixtureContent.HashTree(fixture.Directory));

            await world.DisposeAsync();
            Assert.False(Directory.Exists(scratch));
        }

        [Fact]
        public async Task KeepScratch_retains_the_scratch_directory()
        {
            using var fixture = new PlaytestFixtureContent();
            var options = PlaytestHarness.Options(fixture.Directory) with { KeepScratch = true };
            var world = await PlaytestHarness.CreateAsync(options);
            var scratch = world.ScratchDirectory;
            try
            {
                await world.DisposeAsync();
                Assert.True(File.Exists(Path.Combine(scratch, "content", "world.yaml")));
            }
            finally
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    /// <summary>T25 — the committed dev-world baseline boots in a playtest world.</summary>
    public sealed class PlaytestDevWorldSmokeTests
    {
        [Fact]
        public async Task Dev_world_boots_and_a_bot_lands_in_its_starting_room()
        {
            var source = Path.Combine(TestComposition.FindRepositoryRoot(), "content", "dev-world");
            var sourceHash = PlaytestFixtureContent.HashTree(source);
            var composer = new CapturingEngineComposer();
            await using (var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(source, label: "dev-world-smoke"), composer))
            {
                await world.AddBotAsync("Bota");

                var ecs = composer.Get<Hedron.Core.ECS.EntityService>();
                var start = composer.Get<Hedron.Core.WorldConfiguration>().StartingRoomEntityId;
                Assert.NotEqual(0u, start);
                var (id, _) = ecs.GetAllComponents<Hedron.Core.ECS.Components.PlayerComponent>().Single();
                Assert.True(ecs.TryGet<Hedron.Core.ECS.Components.LocationComponent>(id, out var location));
                Assert.Equal(start, location.RoomEntityId);
            }
            Assert.Equal(sourceHash, PlaytestFixtureContent.HashTree(source));
        }
    }
}
