using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Systems;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// Creates playtest worlds. Per world it copies the source content to a unique scratch
    /// directory, opens a uniquely named shared-cache in-memory SQLite database (held open by a
    /// keeper connection), builds the configuration overlay, and asks the composer to compose and
    /// boot the engine with a seeded <c>IRandom</c> and one <see cref="SteppedClock"/>.
    /// Nothing outside the scratch directory and the in-memory database is ever written.
    /// </summary>
    public sealed class PlaytestWorldFactory
    {
        /// <summary>Scratch worlds live under <c>&lt;temp&gt;/hedron-playtest/&lt;worldId&gt;</c>.</summary>
        public const string ScratchFolderName = "hedron-playtest";

        private const int DefaultHeartbeatIntervalMs = 2000;

        /// <summary>Where a named standards file (<see cref="PlaytestWorldOptions.StandardsSourcePath"/>) is copied in the scratch root.</summary>
        public const string StandardsFileName = "standards.yaml";

        private readonly IPlaytestEngineComposer _composer;

        public PlaytestWorldFactory(IPlaytestEngineComposer composer)
        {
            _composer = composer;
        }

        public async Task<PlaytestWorld> CreateAsync(PlaytestWorldOptions options, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(options);
            if (!Directory.Exists(options.ContentSourceDirectory))
                throw new DirectoryNotFoundException($"Playtest content source '{options.ContentSourceDirectory}' does not exist.");
            if (options.StandardsSourcePath is { } standards && !File.Exists(standards))
                throw new FileNotFoundException($"Playtest standards file '{standards}' does not exist.", standards);

            var loggerFactory = options.LoggerFactory ?? NullLoggerFactory.Instance;
            var logger = loggerFactory.CreateLogger<PlaytestWorld>();
            using var scope = logger.BeginScope("PlaytestWorld={Label} Seed={Seed}", options.Label, options.Seed);

            // The world id names only the scratch directory and the in-memory database; neither is observed.
            var worldId = Guid.NewGuid().ToString("N");
            var scratchRoot = Path.Combine(Path.GetTempPath(), ScratchFolderName, worldId);
            var contentDirectory = Path.Combine(scratchRoot, "content");
            SqliteConnection? keeper = null;

            try
            {
                CopyDirectory(options.ContentSourceDirectory, contentDirectory);
                if (options.StandardsSourcePath is { } standardsSource)
                    File.Copy(standardsSource, Path.Combine(scratchRoot, StandardsFileName));

                var databaseUri = $"file:hedron_playtest_{worldId}?mode=memory&cache=shared";
                keeper = new SqliteConnection($"Data Source={databaseUri}");
                keeper.Open();

                var interval = TimeSpan.FromMilliseconds(HeartbeatIntervalMs(options.BaseConfiguration));
                var overlay = BuildOverlay(options, scratchRoot, contentDirectory, databaseUri);
                var clock = new SteppedClock();
                var seams = new PlaytestWorldSeams(new PlaytestTickSource(), new PlaytestBotRegistry(), new PlaytestRecordBuffer());

                var engine = await _composer.ComposeAndBootAsync(
                    options.BaseConfiguration,
                    overlay,
                    services =>
                    {
                        services.AddSingleton<IRandom>(new SeededRandom(options.Seed));
                        services.AddSingleton<IClock>(clock);
                        services.AddSingleton(loggerFactory);
                        services.AddSingleton<IPlaytestTickSource>(seams.TickSource);
                        services.AddSingleton<IPlaytestBotRegistry>(seams.Bots);
                        services.AddSingleton(seams.Buffer);
                        services.AddSingleton<Handlers.PlaytestRecorder>();
                    },
                    ct).ConfigureAwait(false);

                logger.LogInformation("PlaytestWorld: booted from {Source} into {Scratch}.", options.ContentSourceDirectory, scratchRoot);
                try
                {
                    return new PlaytestWorld(options, engine, keeper, scratchRoot, clock, interval, logger, seams);
                }
                catch
                {
                    // The engine is booted (hosted services started): stop it before the outer
                    // cleanup releases the keeper connection and the scratch copy.
                    await engine.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }
            catch
            {
                keeper?.Dispose();
                if (!options.KeepScratch && Directory.Exists(scratchRoot))
                    Directory.Delete(scratchRoot, recursive: true);
                throw;
            }
        }

        private static IReadOnlyDictionary<string, string?> BuildOverlay(
            PlaytestWorldOptions options, string scratchRoot, string contentDirectory, string databaseUri)
        {
            var overlay = new Dictionary<string, string?>
            {
                ["Paths:DataDirectory"] = scratchRoot,
                ["World:ContentDirectory"] = contentDirectory,
                ["Persistence:DatabasePath"] = databaseUri,
                // One standards file plays and grades the run (PT-2 decision 9): a named file, else the world's own.
                ["Balance:StandardsPath"] = options.StandardsSourcePath is null
                    ? Path.Combine(contentDirectory, "balance", "standards.yaml")
                    : Path.Combine(scratchRoot, StandardsFileName),
                ["Simulation:ScenarioDirectory"] = Path.Combine(scratchRoot, "sim", "scenarios"),
                ["Simulation:ReportDirectory"] = Path.Combine(scratchRoot, "sim", "reports"),
            };

            // Append the setup actor to the base privileged-name list rather than replacing it.
            var existing = options.BaseConfiguration?.GetSection("Admin:PrivilegedNames").GetChildren().Count() ?? 0;
            overlay[$"Admin:PrivilegedNames:{existing.ToString(CultureInfo.InvariantCulture)}"] = options.SetupCharacterName;

            if (!string.IsNullOrWhiteSpace(options.StartingRoomFallbackId))
                overlay["World:StartingRoomBlueprintId"] = options.StartingRoomFallbackId;

            return overlay;
        }

        private static int HeartbeatIntervalMs(IConfiguration? configuration)
        {
            var raw = configuration?["Heartbeat:IntervalMs"];
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) && ms > 0
                ? ms
                : DefaultHeartbeatIntervalMs;
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, dir)));
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)));
        }
    }
}
