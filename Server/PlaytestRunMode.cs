using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Hedron.Server
{
    /// <summary>
    /// The headless <c>playtest</c> run mode (Post. 13), an Initiator branched from <c>Program.Main</c>:
    /// <code>
    /// playtest --scenario &lt;path&gt; [--seed N] [--bots N] [--content &lt;dir&gt;] [--keep-scratch]
    /// playtest --scenario &lt;path&gt; --seeds A-B [--bots N] [--parallel N] [--content &lt;dir&gt;] [--keep-scratch]
    /// playtest --validate --scenario &lt;path&gt; [--content &lt;dir&gt;]
    /// playtest --list [--dir &lt;directory&gt;]
    /// </code>
    /// Exit codes: <c>0</c> the run completed or exhausted its budget (whatever the verdicts); <c>1</c> an engine
    /// failure; <c>2</c> a usage error, an invalid scenario or standards file, or missing content. CLI paths are
    /// cwd-relative; paths inside a scenario resolve against the scenario file. <c>--seeds</c> runs a sweep (one run per seed,
    /// up to <c>--parallel</c> at a time, default <c>min(processors, 4)</c>) and exits <c>0</c> whatever the verdicts and even
    /// when some runs throw, <c>1</c> only when every run failed; <c>--bots N</c> runs N copies of each scenario bot.
    /// </summary>
    public static class PlaytestRunMode
    {
        /// <summary>The most seeds one sweep may cover (one world, report and findings file per seed).</summary>
        public const int MaxSweepSeeds = 1000;

        public static bool Matches(string[] args) => args.Length > 0 && args[0] == "playtest";

        /// <summary>
        /// The run mode's service wiring: logging, the configuration and <c>Register</c>. No hosted service
        /// (no telnet listener, heartbeat, flush timer or bootstrap): each playtest world boots its own.
        /// </summary>
        public static IServiceCollection ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddLogging();
            services.AddSingleton(configuration);
            services.Register(configuration);
            return services;
        }

        public static async Task<int> RunAsync(
            string[] args,
            IConfiguration configuration,
            TextWriter? output = null,
            TextWriter? error = null,
            Func<DateTimeOffset>? clock = null)
        {
            output ??= Console.Out;
            error ??= Console.Error;

            var parsed = RunModeArguments.Parse(
                args,
                valueFlags: new[] { "--scenario", "--seed", "--seeds", "--bots", "--parallel", "--content", "--dir" },
                switches: new[] { "--keep-scratch", "--list", "--validate" });
            if (parsed.Error is { } usage)
                return Usage(error, usage);
            if (!parsed.TryGetInt("--seed", out var seedOverride, out var seedError))
                return Usage(error, seedError!);
            if (!parsed.TryGetIntRange("--seeds", out var seedRange, out var rangeError))
                return Usage(error, rangeError!);
            if (!parsed.TryGetInt("--bots", out var botCopies, out var botsError))
                return Usage(error, botsError!);
            if (!parsed.TryGetInt("--parallel", out var parallelArg, out var parallelError))
                return Usage(error, parallelError!);
            if (seedRange is not null && seedOverride is not null)
                return Usage(error, "playtest: --seed and --seeds cannot be combined.");
            if (seedRange is { } span && (long)span.Last - span.First + 1 > MaxSweepSeeds)
                return Usage(error, $"playtest: --seeds may cover at most {MaxSweepSeeds} seeds.");
            if (parallelArg is not null && seedRange is null)
                return Usage(error, "playtest: --parallel needs --seeds.");
            if (parallelArg is < 1)
                return Usage(error, "playtest: --parallel must be at least 1.");
            if (botCopies is < 1 or > 26)
                return Usage(error, "playtest: --bots must be 1-26.");

            var services = ConfigureServices(new ServiceCollection(), configuration);
            await using var provider = services.BuildServiceProvider();
            var store = provider.GetRequiredService<IPlaytestScenarioStore>();

            if (parsed.Has("--list"))
            {
                var directory = parsed.Value("--dir") is { } dir ? Path.GetFullPath(dir) : null;
                foreach (var entry in store.List(directory))
                    output.WriteLine(entry.Error is null ? $"{entry.Name}  ({entry.FileName})" : $"{entry.Name}  ({entry.FileName}) — invalid: {entry.Error}");
                return 0;
            }

            if (parsed.Value("--scenario") is not { } scenarioArg)
                return Usage(error, "playtest: --scenario <path> is required (or --list).");

            PlaytestScenario scenario;
            try
            {
                scenario = store.Load(Path.GetFullPath(scenarioArg), seedOverride);
            }
            catch (InvalidOperationException ex)
            {
                error.WriteLine($"playtest: {ex.Message}");
                return 2;
            }

            var options = provider.GetRequiredService<IOptions<PlaytestOptions>>().Value;
            var world = parsed.Value("--content") is { } content
                ? Path.GetFullPath(content)
                : scenario.World ?? options.DefaultWorld;
            if (!Directory.Exists(world))
            {
                error.WriteLine($"playtest: world content directory '{world}' does not exist.");
                return 2;
            }

            // One standards file plays and grades the run (resolved decision 9): validate it before boot,
            // so an invalid file is a usage error (exit 2), not an engine failure.
            var standards = scenario.Standards ?? Path.Combine(world, "balance", "standards.yaml");
            if (scenario.Standards is not null && !File.Exists(standards))
            {
                error.WriteLine($"playtest: standards file '{standards}' does not exist.");
                return 2;
            }
            if (File.Exists(standards) && ValidateStandards(provider, standards) is { } standardsError)
            {
                error.WriteLine($"playtest: {standardsError}");
                return 2;
            }

            var copies = botCopies ?? 1;
            try
            {
                scenario = store.ExpandBots(scenario, copies);
            }
            catch (InvalidOperationException ex)
            {
                error.WriteLine($"playtest: {ex.Message}");
                return 2;
            }

            var runner = provider.GetRequiredService<PlaytestRunner>();
            var referenced = store.ReferencedBlueprintIds(scenario);
            var runOptions = new PlaytestRunOptions(
                world, scenario.Standards, parsed.Has("--keep-scratch"), BaseConfiguration: configuration,
                ScenarioDisplayPath: scenarioArg, BotCopies: copies);

            if (parsed.Has("--validate"))
            {
                try
                {
                    await runner.ValidateAsync(scenario, referenced, runOptions);
                }
                catch (PlaytestScenarioContentException ex)
                {
                    error.WriteLine($"playtest: {ex.Message}");
                    return 2;
                }
                catch (Exception ex)
                {
                    error.WriteLine($"playtest: the world failed to boot: {ex.Message}");
                    return 1;
                }
                output.WriteLine($"playtest: '{scenario.Name}' is valid against '{world}'.");
                return 0;
            }

            if (seedRange is { } sweep)
            {
                var degree = parallelArg ?? Math.Min(Environment.ProcessorCount, 4);
                return await RunSweepAsync(provider, scenario, referenced, runOptions, sweep, degree, options.ReportDirectory, output, error, clock);
            }

            PlaytestRunResult result;
            try
            {
                result = await runner.RunWithFindingsAsync(scenario, referenced, runOptions);
            }
            catch (PlaytestScenarioContentException ex)
            {
                error.WriteLine($"playtest: {ex.Message}");
                return 2;
            }
            catch (Exception ex)
            {
                error.WriteLine($"playtest: run failed: {ex.Message}");
                return 1;
            }

            var report = result.Report;
            PlaytestReportPaths paths;
            try
            {
                paths = await provider.GetRequiredService<IPlaytestReportWriter>()
                    .WriteAsync(result, (clock ?? (() => DateTimeOffset.UtcNow))());
            }
            catch (Exception ex)
            {
                error.WriteLine($"playtest: writing the report failed: {ex.Message}");
                return 1;
            }
            output.Write(provider.GetRequiredService<PlaytestReportBuilder>().Summarize(report));
            output.WriteLine();
            output.WriteLine($"Report: {paths.JsonPath}");
            output.WriteLine($"Summary: {paths.SummaryPath}");
            output.WriteLine($"Findings: {paths.FindingsPath}");
            return 0;
        }

        /// <summary>
        /// Runs the scenario once per seed, writes every run's report, summary and findings (named by seed) plus
        /// <c>sweep.json</c> and <c>sweep.summary.md</c> into one directory, and prints the sweep summary. The directory name alone
        /// carries the clock; nothing in <c>sweep.json</c> does.
        /// </summary>
        private static async Task<int> RunSweepAsync(
            IServiceProvider provider,
            PlaytestScenario scenario,
            IReadOnlyCollection<string> referenced,
            PlaytestRunOptions runOptions,
            (int First, int Last) range,
            int parallel,
            string reportDirectory,
            TextWriter output,
            TextWriter error,
            Func<DateTimeOffset>? clock)
        {
            IReadOnlyList<PlaytestSweepRun> runs;
            try
            {
                runs = await provider.GetRequiredService<PlaytestSweepRunner>()
                    .RunAsync(scenario, referenced, runOptions, range.First, range.Last, parallel);
            }
            catch (PlaytestScenarioContentException ex)
            {
                error.WriteLine($"playtest: {ex.Message}");
                return 2;
            }
            catch (Exception ex)
            {
                error.WriteLine($"playtest: the world failed to boot: {ex.Message}");
                return 1;
            }

            var directory = Path.Combine(
                reportDirectory,
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{(clock ?? (() => DateTimeOffset.UtcNow))().UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{PlaytestReportWriter.SafeFileName(scenario.Name)}-sweep-{range.First}-{range.Last}"));
            try
            {
                var writer = provider.GetRequiredService<IPlaytestReportWriter>();
                foreach (var run in runs.Where(r => r.Result is not null))
                    await writer.WriteAsync(
                        run.Result!, DateTimeOffset.UnixEpoch, directory,
                        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{PlaytestReportWriter.SafeFileName(scenario.Name)}-{run.Seed}"));

                var summary = provider.GetRequiredService<IPlaytestSweepAggregator>().Aggregate(scenario.Name, runOptions.BotCopies, runs);
                var (json, markdown) = await provider.GetRequiredService<PlaytestSweepWriter>().WriteAsync(directory, summary);
                output.Write(PlaytestSweepWriter.Summarize(summary));
                output.WriteLine();
                output.WriteLine($"Sweep: {json}");
                output.WriteLine($"Summary: {markdown}");
                foreach (var failed in summary.FailedRuns)
                    error.WriteLine($"playtest: seed {failed.Seed} failed: {failed.Error}");
                return summary.Failed == summary.Runs ? 1 : 0;
            }
            catch (Exception ex)
            {
                error.WriteLine($"playtest: writing the sweep failed: {ex.Message}");
                return 1;
            }
        }

        private static string? ValidateStandards(IServiceProvider provider, string path)
        {
            try
            {
                new BalanceStandardsStore(
                    Options.Create(new BalanceOptions { StandardsPath = path }),
                    provider.GetRequiredService<IOptions<CharacterDefaultsOptions>>(),
                    provider.GetRequiredService<IAbilityRegistry>()).Load();
                return null;
            }
            catch (Exception ex)
            {
                return $"standards file '{path}' is invalid: {ex.Message}";
            }
        }

        private static int Usage(TextWriter error, string message)
        {
            error.WriteLine(message);
            error.WriteLine("usage: playtest --scenario <path> [--seed N] [--bots N] [--content <dir>] [--keep-scratch]");
            error.WriteLine("       playtest --scenario <path> --seeds A-B [--bots N] [--parallel N] [--content <dir>] [--keep-scratch]");
            error.WriteLine("       playtest --validate --scenario <path> [--content <dir>]");
            error.WriteLine("       playtest --list [--dir <directory>]");
            return 2;
        }
    }
}
