using System;
using System.Collections.Generic;
using System.IO;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.Help;
using Hedron.Core.Modules.Persistence;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.World;
using Hedron.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Composition
{
    /// <summary>
    /// System-unit tests (temp dirs) for <see cref="DataPaths"/> — the single data-location rule:
    /// everything under <c>Paths:DataDirectory</c>, per-location keys override, and relative paths
    /// resolve against the Hedron root (the checkout holding <c>Hedron.sln</c>, else the install folder),
    /// never the working directory.
    /// </summary>
    public sealed class DataPathsTests : IDisposable
    {
        private readonly string _checkout;
        private readonly string _appBase;

        public DataPathsTests()
        {
            _checkout = Path.Combine(Path.GetTempPath(), $"hedron-datapaths-{Guid.NewGuid():N}");
            _appBase = Path.Combine(_checkout, "Server", "bin", "Debug", "net8.0");
            Directory.CreateDirectory(_appBase);
            File.WriteAllText(Path.Combine(_checkout, DataPaths.SolutionFileName), "");
        }

        public void Dispose()
        {
            if (Directory.Exists(_checkout)) Directory.Delete(_checkout, recursive: true);
        }

        private IServiceProvider Compose(Dictionary<string, string?> settings, string? appBase = null)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var services = new ServiceCollection();
            services.AddOptions();
            services.Configure<WorldOptions>(config.GetSection("World"));
            services.Configure<PersistenceOptions>(config.GetSection("Persistence"));
            services.Configure<BalanceOptions>(config.GetSection("Balance"));
            services.Configure<SimulationOptions>(config.GetSection("Simulation"));
            services.Configure<HelpOptions>(config.GetSection("Help"));
            services.Configure<PlaytestOptions>(config.GetSection("Playtest"));
            services.AddDataPaths(config, appBase ?? _appBase);
            return services.BuildServiceProvider();
        }

        private static T Get<T>(IServiceProvider sp) where T : class => sp.GetRequiredService<IOptions<T>>().Value;

        [Fact]
        public void Root_is_the_checkout_holding_the_solution_file()
        {
            Assert.Equal(Path.GetFullPath(_checkout), DataPaths.FindRoot(_appBase));
        }

        [Fact]
        public void Root_is_the_install_folder_when_no_solution_file_is_above_it()
        {
            var install = Path.Combine(Path.GetTempPath(), $"hedron-install-{Guid.NewGuid():N}");
            Directory.CreateDirectory(install);
            try
            {
                Assert.Equal(Path.GetFullPath(install), DataPaths.FindRoot(install));
            }
            finally
            {
                Directory.Delete(install);
            }
        }

        [Fact]
        public void Every_location_derives_from_the_default_data_directory_under_the_root()
        {
            var sp = Compose(new());
            var data = Path.Combine(_checkout, "data");

            Assert.Equal(Path.Combine(data, "content"), Get<WorldOptions>(sp).ContentDirectory);
            Assert.Equal(Path.Combine(data, "hedron.db"), Get<PersistenceOptions>(sp).DatabasePath);
            Assert.Equal(Path.Combine(data, "balance", "standards.yaml"), Get<BalanceOptions>(sp).StandardsPath);
            Assert.Equal(Path.Combine(data, "sim", "reports"), Get<SimulationOptions>(sp).ReportDirectory);
            Assert.Equal(Path.Combine(data, "sim", "scenarios"), Get<SimulationOptions>(sp).ScenarioDirectory);
        }

        [Fact]
        public void An_absolute_data_directory_moves_every_location()
        {
            var elsewhere = Path.Combine(Path.GetTempPath(), "hedron-world-elsewhere");
            var sp = Compose(new() { ["Paths:DataDirectory"] = elsewhere });

            Assert.Equal(Path.Combine(elsewhere, "content"), Get<WorldOptions>(sp).ContentDirectory);
            Assert.Equal(Path.Combine(elsewhere, "hedron.db"), Get<PersistenceOptions>(sp).DatabasePath);
        }

        [Fact]
        public void A_per_location_key_overrides_the_data_directory_and_resolves_against_the_root()
        {
            // The base config's shape, with a machine-level data directory also set: the explicit
            // content location wins and stays in the checkout, while the unkeyed database follows
            // the data directory.
            var elsewhere = Path.Combine(Path.GetTempPath(), "hedron-world-elsewhere");
            var sp = Compose(new()
            {
                ["Paths:DataDirectory"] = elsewhere,
                ["World:ContentDirectory"] = "content/world/",
            });

            Assert.Equal(Path.GetFullPath(Path.Combine(_checkout, "content/world/")), Get<WorldOptions>(sp).ContentDirectory);
            Assert.Equal(Path.Combine(elsewhere, "hedron.db"), Get<PersistenceOptions>(sp).DatabasePath);
        }

        [Fact]
        public void A_relative_database_key_resolves_against_the_root_not_the_data_directory()
        {
            var elsewhere = Path.Combine(Path.GetTempPath(), "hedron-world-elsewhere");
            var sp = Compose(new()
            {
                ["Paths:DataDirectory"] = elsewhere,
                ["Persistence:DatabasePath"] = "data/other.db",
            });

            Assert.Equal(Path.GetFullPath(Path.Combine(_checkout, "data/other.db")), Get<PersistenceOptions>(sp).DatabasePath);
        }

        [Fact]
        public void Sqlite_uris_and_absolute_paths_pass_through_unchanged()
        {
            var absolute = Path.Combine(Path.GetTempPath(), "abs-content");
            var sp = Compose(new()
            {
                ["Persistence:DatabasePath"] = ":memory:",
                ["World:ContentDirectory"] = absolute,
            });

            Assert.Equal(":memory:", Get<PersistenceOptions>(sp).DatabasePath);
            Assert.Equal(absolute, Get<WorldOptions>(sp).ContentDirectory);
            Assert.Equal("file:x?mode=memory", DataPaths.Resolve(_checkout, "file:x?mode=memory"));
        }

        // ── PT-2 U14: playtest locations ────────────

        [Fact]
        public void Playtest_locations_follow_the_data_directory()
        {
            var elsewhere = Path.Combine(Path.GetTempPath(), "hedron-world-elsewhere");
            var moved = Get<PlaytestOptions>(Compose(new() { ["Paths:DataDirectory"] = elsewhere }));

            Assert.Equal(Path.Combine(elsewhere, "playtest", "scenarios"), moved.ScenarioDirectory);
            Assert.Equal(Path.Combine(elsewhere, "playtest", "reports"), moved.ReportDirectory);
            // The default world is the committed game world under the root; it never moves with the data directory.
            Assert.Equal(Path.GetFullPath(Path.Combine(_checkout, PlaytestOptions.DefaultWorldPath)), moved.DefaultWorld);

            var overridden = Get<PlaytestOptions>(Compose(new()
            {
                ["Paths:DataDirectory"] = elsewhere,
                ["Playtest:ScenarioDirectory"] = "content/world/playtest",
            }));
            Assert.Equal(Path.GetFullPath(Path.Combine(_checkout, "content/world/playtest")), overridden.ScenarioDirectory);
        }

        // ── help-topics T10: the engine help layer is install-relative ────────────

        [Fact]
        public void Engine_help_directory_defaults_to_content_help_under_the_root()
        {
            var help = Get<HelpOptions>(Compose(new()));

            Assert.Equal(Path.GetFullPath(Path.Combine(_checkout, "content", "help")), help.EngineTopicDirectory);
        }

        [Fact]
        public void Engine_help_directory_relative_resolves_against_the_root_and_absolute_is_kept()
        {
            var relative = Get<HelpOptions>(Compose(new() { ["Help:EngineTopicDirectory"] = "engine/help" }));
            var absoluteDir = Path.Combine(Path.GetTempPath(), "hedron-abs-help");
            var absolute = Get<HelpOptions>(Compose(new() { ["Help:EngineTopicDirectory"] = absoluteDir }));

            Assert.Equal(Path.GetFullPath(Path.Combine(_checkout, "engine", "help")), relative.EngineTopicDirectory);
            Assert.Equal(absoluteDir, absolute.EngineTopicDirectory);
        }

        [Fact]
        public void Data_directory_moves_the_world_help_layer_but_not_the_engine_layer()
        {
            var help = Get<HelpOptions>(Compose(new() { ["Paths:DataDirectory"] = "elsewhere" }));

            Assert.Equal(Path.GetFullPath(Path.Combine(_checkout, "content", "help")), help.EngineTopicDirectory);
            Assert.Equal(Path.Combine(Path.GetFullPath(Path.Combine(_checkout, "elsewhere")), "content", "help"), help.WorldTopicDirectory);
        }

        [Fact]
        public void World_help_layer_follows_World_ContentDirectory()
        {
            var help = Get<HelpOptions>(Compose(new() { ["World:ContentDirectory"] = "content/world" }));

            Assert.Equal(Path.Combine(Path.GetFullPath(Path.Combine(_checkout, "content", "world")), "help"), help.WorldTopicDirectory);
        }
    
        // ── Committed-content warning (balance-calibration WP3, Postcondition 24) ──

        [Fact]
        public void The_default_standards_path_is_inside_the_data_directory()
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
            var sp = Compose(new());

            Assert.True(DataPaths.IsInside(Get<BalanceOptions>(sp).StandardsPath, DataPaths.DataDirectory(config, _appBase)));
        }

        [Fact]
        public void The_game_world_standards_path_is_outside_the_data_directory()
        {
            var settings = new Dictionary<string, string?> { ["Balance:StandardsPath"] = "content/world/balance/standards.yaml" };
            var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var sp = Compose(settings);

            Assert.False(DataPaths.IsInside(Get<BalanceOptions>(sp).StandardsPath, DataPaths.DataDirectory(config, _appBase)));
        }

        [Theory]
        [InlineData("data/balance/standards.yaml", "data", true)]
        [InlineData("DATA/x.yaml", "data", true)]
        [InlineData("data-other/x.yaml", "data", false)]
        [InlineData("data", "data", false)]
        public void Is_inside_compares_whole_directory_segments(string path, string directory, bool expected)
        {
            Assert.Equal(expected, DataPaths.IsInside(Path.Combine(_checkout, path), Path.Combine(_checkout, directory)));
        }
}
}
