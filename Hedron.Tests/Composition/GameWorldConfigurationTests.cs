using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.Help;
using Hedron.Core.Modules.Persistence;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.World;
using Hedron.Core.Modules.World.Systems;
using Hedron.Server;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Composition
{
    /// <summary>
    /// Config-tier guard over the single-world defaults: the shipped base <c>appsettings.json</c> of
    /// Server and Web agree, and point content, sim and playtest scenarios and the balance standards
    /// at the committed game world (<c>content/world/</c>), so a plain <c>dotnet run</c> boots it. The
    /// retired <c>DevWorld</c> profile stays gone, and <c>data/</c> holds runtime state only.
    /// </summary>
    public sealed class GameWorldConfigurationTests
    {
        private static readonly string[] WorldKeys =
        {
            "World:ContentDirectory",
            "World:StartingRoomBlueprintId",
            "Simulation:ScenarioDirectory",
            "Playtest:ScenarioDirectory",
            "Balance:StandardsPath",
        };

        private static string Root => TestComposition.FindRepositoryRoot();

        private static IConfiguration Load(string relativePath) => new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(Root, relativePath), optional: false)
            .Build();

        private static readonly IConfiguration Server = Load("Server/appsettings.json");
        private static readonly IConfiguration Web = Load("Hedron.Web/appsettings.json");

        [Fact]
        public void Server_and_web_base_settings_agree_on_world_locations()
        {
            foreach (var key in WorldKeys)
                Assert.Equal(Server[key], Web[key]);

            Assert.Equal(
                Server.GetSection("CharacterDefaults:StartingAbilities").Get<string[]>(),
                Web.GetSection("CharacterDefaults:StartingAbilities").Get<string[]>());
        }

        [Fact]
        public void Base_settings_point_into_content_world()
        {
            Assert.Equal("content/world/", Server["World:ContentDirectory"]);
            Assert.Equal("room.hub.square", Server["World:StartingRoomBlueprintId"]);
            Assert.Equal("content/world/sim", Server["Simulation:ScenarioDirectory"]);
            Assert.Equal("content/world/playtest", Server["Playtest:ScenarioDirectory"]);
            Assert.Equal("content/world/balance/standards.yaml", Server["Balance:StandardsPath"]);
            // The database is runtime state: it derives from Paths:DataDirectory.
            Assert.Null(Server["Persistence:DatabasePath"]);
            Assert.Null(Web["Persistence:DatabasePath"]);
        }

        [Fact]
        public void The_devworld_profile_is_gone()
        {
            Assert.False(File.Exists(Path.Combine(Root, "Server", "appsettings.DevWorld.json")));
            Assert.False(File.Exists(Path.Combine(Root, "Hedron.Web", "appsettings.DevWorld.json")));
            Assert.DoesNotContain("appsettings.DevWorld", File.ReadAllText(Path.Combine(Root, "Server", "Server.csproj")));
            Assert.DoesNotContain("appsettings.DevWorld", File.ReadAllText(Path.Combine(Root, "Hedron.Web", "Hedron.Web.csproj")));
            Assert.DoesNotContain("\"DevWorld\"", File.ReadAllText(Path.Combine(Root, "Hedron.Web", "Program.cs")));
        }

        [Fact]
        public void Data_directory_is_fully_ignored()
        {
            var lines = File.ReadAllLines(Path.Combine(Root, ".gitignore")).Select(l => l.Trim()).ToList();

            Assert.Contains("/data/", lines);
            Assert.DoesNotContain(lines, l => l.StartsWith("!/data", StringComparison.Ordinal));
            Assert.True(File.Exists(Path.Combine(TestComposition.GameWorldDirectory(), "sim", "example-equal-cell.yaml")));
            Assert.True(File.Exists(Path.Combine(TestComposition.GameWorldDirectory(), "sim", "example-progression-rate.yaml")));
        }

        [Fact]
        public void Shipped_server_settings_resolve_every_location_into_the_world()
        {
            var resolved = Compose(Server);

            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/")), Get<WorldOptions>(resolved).ContentDirectory);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "data", "hedron.db")), Get<PersistenceOptions>(resolved).DatabasePath);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/sim")), Get<SimulationOptions>(resolved).ScenarioDirectory);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/playtest")), Get<PlaytestOptions>(resolved).ScenarioDirectory);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content", "world")), Path.GetFullPath(Get<PlaytestOptions>(resolved).DefaultWorld));
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/balance/standards.yaml")), Get<BalanceOptions>(resolved).StandardsPath);
        }

        [Fact]
        public void A_machine_data_directory_moves_the_database_but_not_the_world()
        {
            var elsewhere = Path.Combine(Path.GetTempPath(), $"hedron-gameworld-data-{Guid.NewGuid():N}");
            var config = new ConfigurationBuilder()
                .AddConfiguration(Server)
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Paths:DataDirectory"] = elsewhere })
                .Build();

            var resolved = Compose(config);

            Assert.Equal(Path.Combine(elsewhere, "hedron.db"), Get<PersistenceOptions>(resolved).DatabasePath);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/")), Get<WorldOptions>(resolved).ContentDirectory);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/sim")), Get<SimulationOptions>(resolved).ScenarioDirectory);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/playtest")), Get<PlaytestOptions>(resolved).ScenarioDirectory);
            Assert.Equal(Path.GetFullPath(Path.Combine(Root, "content/world/balance/standards.yaml")), Get<BalanceOptions>(resolved).StandardsPath);
        }

        [Fact]
        public void Config_fallback_matches_the_manifest_start()
        {
            var store = new WorldManifestStore(Options.Create(new WorldOptions { ContentDirectory = TestComposition.GameWorldDirectory() }));
            var read = store.Read();

            Assert.True(read.Exists);
            Assert.Null(read.Error);
            Assert.Equal(Server["World:StartingRoomBlueprintId"], read.Manifest.StartingRoomId);
        }

        private static IServiceProvider Compose(IConfiguration config)
        {
            var services = new ServiceCollection();
            services.AddOptions();
            services.Configure<WorldOptions>(config.GetSection("World"));
            services.Configure<PersistenceOptions>(config.GetSection("Persistence"));
            services.Configure<BalanceOptions>(config.GetSection("Balance"));
            services.Configure<SimulationOptions>(config.GetSection("Simulation"));
            services.Configure<HelpOptions>(config.GetSection("Help"));
            services.Configure<PlaytestOptions>(config.GetSection("Playtest"));
            services.AddDataPaths(config, AppContext.BaseDirectory);
            return services.BuildServiceProvider();
        }

        private static T Get<T>(IServiceProvider sp) where T : class => sp.GetRequiredService<IOptions<T>>().Value;
    }
}
