using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Microsoft.Extensions.Configuration;
using Hedron.Core.Systems;
using Microsoft.Extensions.DependencyInjection;

namespace Hedron.Server
{
    /// <summary>
    /// Headless <c>simulate</c> run-mode: a no-chain Initiator (INV-10) that composes the engine's
    /// DI (no gameplay hosted services — no telnet/heartbeat/world-spawn) and runs one of three
    /// modes: <c>--scenario</c> (load + validate one scenario), <c>--calibrate</c> (compose the
    /// anchor's calibration scenario — balance-calibration) or <c>--all</c> (every committed
    /// combat/progression scenario plus the ladder-grading summary). Each run goes through
    /// <see cref="ISimulationRunner.Run"/> and writes its JSON report artifact. Exits 0 (clean run;
    /// FAIL verdicts are advisory) / 1 (engine failure) / 2 (usage or scenario-invalid). Mirrors
    /// <see cref="GenerationRunMode"/>.
    /// </summary>
    public static class SimulateRunMode
    {
        /// <summary>Recognizes the run-mode token as the first CLI argument.</summary>
        public static bool Matches(string[] args) => args.Length > 0 && args[0] == "simulate";

        public static async Task<int> RunAsync(string[] args, IConfiguration configuration, TextWriter? output = null)
        {
            output ??= Console.Out;

            string? scenarioPath = null;
            int? seedOverride = null;
            var calibrate = false;
            var all = false;
            PowerBand? anchor = null;
            int? iterations = null;

            for (var i = 1; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--scenario" when i + 1 < args.Length:
                        scenarioPath = args[++i];
                        break;
                    case "--seed" when i + 1 < args.Length:
                        if (!int.TryParse(args[++i], out var seed))
                        {
                            Console.Error.WriteLine($"simulate: --seed must be an integer, got '{args[i]}'.");
                            return 2;
                        }
                        seedOverride = seed;
                        break;
                    case "--calibrate":
                        calibrate = true;
                        break;
                    case "--all":
                        all = true;
                        break;
                    case "--anchor" when i + 1 < args.Length:
                        if (!TryParseCell(args[++i], out var cell))
                        {
                            Console.Error.WriteLine($"simulate: --anchor must be 'T,B' (e.g. 0,1), got '{args[i]}'.");
                            return 2;
                        }
                        anchor = cell;
                        break;
                    case "--iterations" when i + 1 < args.Length:
                        if (!int.TryParse(args[++i], out var n) || n <= 0)
                        {
                            Console.Error.WriteLine($"simulate: --iterations must be a positive integer, got '{args[i]}'.");
                            return 2;
                        }
                        iterations = n;
                        break;
                    default:
                        Console.Error.WriteLine($"simulate: unrecognized argument '{args[i]}'.");
                        PrintUsage();
                        return 2;
                }
            }

            var modes = (scenarioPath is not null ? 1 : 0) + (calibrate ? 1 : 0) + (all ? 1 : 0);
            if (modes != 1)
            {
                Console.Error.WriteLine("simulate: exactly one of --scenario <path>, --calibrate or --all is required.");
                PrintUsage();
                return 2;
            }
            if (!calibrate && (anchor is not null || iterations is not null))
            {
                Console.Error.WriteLine("simulate: --anchor and --iterations apply only to --calibrate.");
                PrintUsage();
                return 2;
            }

            // Compose DI only — no gameplay hosted services (no telnet/heartbeat/world spawn).
            // AddLogging is required here (unlike GenerationRunMode): ISimCombatantFactory resolves
            // the real IContentDefinitionCatalog for the mob-template combatant source, whose
            // deserializers take ILogger<T> by constructor injection.
            var services = new ServiceCollection();
            services.AddLogging();
            services.Register(configuration);
            await using var provider = services.BuildServiceProvider();

            if (calibrate)
                return await RunCalibrationAsync(provider, anchor ?? new PowerBand(0, 1), seedOverride, iterations, output);
            if (all)
                return await RunAllAsync(provider, seedOverride, output);

            var store = provider.GetRequiredService<ISimScenarioStore>();

            ScenarioDefinition scenario;
            try
            {
                scenario = store.Load(scenarioPath!, seedOverride);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"simulate: failed to load scenario '{scenarioPath}': {ex.Message}");
                return 2;
            }

            var runner = provider.GetRequiredService<ISimulationRunner>();

            SimulationReport report;
            try
            {
                report = runner.Run(scenario);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"simulate: run failed: {ex.Message}");
                return 1;
            }

            var writer = provider.GetRequiredService<ISimReportWriter>();
            var reportPath = await writer.WriteAsync(report);

            if (report.Calibration is { } calibration)
                PrintCalibration(calibration, reportPath, output);
            else
                PrintSummary(report, reportPath, output);

            return 0;
        }

        /// <summary>
        /// <c>--calibrate</c>: compose the canonical calibration scenario for the anchor through
        /// <see cref="ICalibrationScenarioComposer"/> (the Standards page's composer — R8 parity),
        /// validate, run, write, and print the calibration table. Advisory: nothing is adopted.
        /// </summary>
        private static async Task<int> RunCalibrationAsync(
            IServiceProvider provider, PowerBand anchor, int? seedOverride, int? iterations, TextWriter output)
        {
            var tunables = provider.GetRequiredService<IBalanceStandardsRegistry>().Tunables;
            if (anchor.Tier < 0 || anchor.Tier > tunables.MaxTier || anchor.Band < 1 || anchor.Band > tunables.BandsPerTier)
            {
                Console.Error.WriteLine(
                    $"simulate: --anchor ({anchor.Tier},{anchor.Band}) is outside the standards table " +
                    $"(tiers 0–{tunables.MaxTier}, bands 1–{tunables.BandsPerTier}).");
                return 2;
            }

            ScenarioDefinition scenario;
            try
            {
                scenario = provider.GetRequiredService<ICalibrationScenarioComposer>().Compose(
                    anchor, seedOverride ?? DefaultCalibrationSeed, iterations ?? CalibrationScenarioComposer.DefaultIterations);
                provider.GetRequiredService<ISimScenarioStore>().Validate(scenario);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"simulate: failed to compose the calibration scenario: {ex.Message}");
                return 2;
            }

            SimulationReport report;
            try
            {
                report = provider.GetRequiredService<ISimulationRunner>().Run(scenario);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"simulate: calibration run failed: {ex.Message}");
                return 1;
            }

            var reportPath = await provider.GetRequiredService<ISimReportWriter>().WriteAsync(report);
            PrintCalibration(report.Calibration!, reportPath, output);
            return 0;
        }

        /// <summary>
        /// <c>--all</c>: run every Combat/ProgressionRate scenario in <c>Simulation:ScenarioDirectory</c>
        /// (calibration files are skipped with a note), write each report, print each verdict line,
        /// then the <see cref="LadderGradeSummary"/>. Exit: 1 if any run failed, else 2 if any file
        /// was invalid, else 0 (FAILs are advisory).
        /// </summary>
        private static async Task<int> RunAllAsync(IServiceProvider provider, int? seedOverride, TextWriter output)
        {
            var store = provider.GetRequiredService<ISimScenarioStore>();
            var runner = provider.GetRequiredService<ISimulationRunner>();
            var writer = provider.GetRequiredService<ISimReportWriter>();
            var tunables = provider.GetRequiredService<IBalanceStandardsRegistry>().Tunables;

            var reports = new List<SimulationReport>();
            var invalid = false;
            var failed = false;

            foreach (var file in store.List().OrderBy(f => f.FileName, StringComparer.Ordinal))
            {
                ScenarioDefinition scenario;
                try
                {
                    scenario = store.Load(file.Path, seedOverride);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"{file.FileName}: invalid — {ex.Message}");
                    invalid = true;
                    continue;
                }

                if (scenario.Kind == ScenarioKind.Calibration)
                {
                    output.WriteLine($"{scenario.Name}: skipped (calibration scenarios run with --calibrate)");
                    continue;
                }

                SimulationReport report;
                try
                {
                    report = runner.Run(scenario);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"{scenario.Name}: run failed — {ex.Message}");
                    failed = true;
                    continue;
                }

                await writer.WriteAsync(report);
                reports.Add(report);

                foreach (var verdict in report.Verdicts)
                    output.WriteLine(FormatVerdictLine(scenario.Name, verdict));
            }

            var summary = LadderGradeSummary.From(reports, tunables);
            foreach (var mean in summary.CellMeans)
            {
                output.WriteLine(mean.Mean is { } m
                    ? $"cell ({mean.Cell.Tier},{mean.Cell.Band}): mean {m:P1} over {mean.GradedMobs} graded mob(s) (descriptive)"
                    : $"cell ({mean.Cell.Tier},{mean.Cell.Band}): no mobs (ungraded)");
            }

            return failed ? 1 : invalid ? 2 : 0;
        }

        private static string FormatVerdictLine(string scenarioName, SimVerdict verdict)
        {
            var status = verdict.Passed switch { true => "PASS", false => "FAIL", null => "SKIP" };
            if (verdict.Grade is not { } grade)
                return $"{scenarioName,-24} {verdict.Name} {status} — {verdict.Reason}";

            var window = (grade.RungMin, grade.RungMax) switch
            {
                ({ } lo, { } hi) => $"{lo:P0}–{hi:P0}",
                ({ } lo, null) => $"≥{lo:P0}",
                (null, { } hi) => $"≤{hi:P0}",
                _ => "no rung",
            };
            var side = verdict.Passed == false
                ? grade.RungMax is { } max && grade.WinRate > max ? " (above window)" : " (below window)"
                : string.Empty;
            var verdictText = grade.IsGraded ? status + side : "descriptive";
            return $"{scenarioName,-24} ({grade.ReferenceCell.Tier},{grade.ReferenceCell.Band}) ref vs mob " +
                $"({grade.MobCell.Tier},{grade.MobCell.Band})  offset {grade.Offset:+0;-0;0}  {window,-9}  " +
                $"win {grade.WinRate,6:P1}  {verdictText}";
        }

        private static bool TryParseCell(string text, out PowerBand cell)
        {
            cell = default;
            var parts = text.Split(',');
            if (parts.Length != 2 || !int.TryParse(parts[0].Trim(), out var tier) || !int.TryParse(parts[1].Trim(), out var band))
                return false;
            cell = new PowerBand(tier, band);
            return true;
        }

        /// <summary>The default calibration seed when <c>--seed</c> is omitted.</summary>
        public const int DefaultCalibrationSeed = 42;

        private static void PrintCalibration(CalibrationResult result, string reportPath, TextWriter output)
        {
            output.WriteLine(
                $"Calibration: anchor ({result.Anchor.Tier},{result.Anchor.Band}), seed {result.Seed}, " +
                $"N={result.Iterations} per point, band step {result.BandStep} power");
            var y = result.Yardstick;
            output.WriteLine(
                $"yardstick: +{y.Points} on every tracked score = {y.BandSteps:F2} band steps, win {y.WinRate:P1}" +
                (y.Measurable ? string.Empty : "  UNMEASURABLE — no suggestions"));
            output.WriteLine($"baseline (mirror): win {result.BaselineWinRate:P1}");
            output.WriteLine(result.WeightNormalization is { } k
                ? $"implied weights = raw × {k:F3} (normalized so the tracked scores keep their configured sum — the band step)"
                : "implied weights: no tracked-score normalization (a tracked score is unmeasured) — no weight suggestions");
            output.WriteLine($"{"score",-14}{"configured",11}{"delta",7}{"win",8}{"raw",9}{"implied",9}{"diff",8}   note");
            foreach (var row in result.Scores)
            {
                output.WriteLine(
                    $"{row.Score,-14}{row.ConfiguredWeight,11}{"+" + row.Delta,7}{row.WinRate,8:P1}" +
                    $"{Format(row.RawImpliedWeight),9}{Format(row.ImpliedWeight),9}{Format(row.Difference, signed: true),8}   " +
                    (row.NoMeasurableEffect ? "no measurable effect" : string.Empty));
            }

            if (result.Spacing is { } spacing)
            {
                output.WriteLine(
                    $"reference spacing ({spacing.From.Tier},{spacing.From.Band})→({spacing.To.Tier},{spacing.To.Band}): " +
                    $"{Format(spacing.MeasuredBandSteps)} band steps measured (expected {spacing.ExpectedBandSteps:F2})");
            }

            var offset = result.Offset;
            output.WriteLine(offset.CrossingGap is { } g
                ? $"hunting offset: {offset.Target:P0} reached at gap {g:F2} steps → suggested offset " +
                  $"{Format(offset.SuggestedOffset)} (current {offset.CurrentOffset:F2})"
                : $"hunting offset: {offset.Target:P0} not reached on the grid — no suggestion (current {offset.CurrentOffset:F2})");
            if (offset.NonMonotonic)
                output.WriteLine("  note: the offset grid's win rate is not monotonic in the gap (noise or a saturated point)");

            output.WriteLine("items (measured vs reading, band steps)");
            if (result.Items.Count == 0)
                output.WriteLine("  none at the anchor cell");
            foreach (var item in result.Items)
            {
                output.WriteLine(
                    $"  {item.Name,-24} {Format(item.MeasuredBandSteps, signed: true),7}   reads {item.ReadingBandSteps:+0.00;-0.00;0.00}" +
                    (item.NoMeasurableEffect ? "   no measurable effect" : string.Empty));
            }

            var fraction = result.ItemFraction;
            if (fraction.GearSet is { } set)
            {
                output.WriteLine(
                    $"gear set ({string.Join(", ", set.Items)}; {set.SlotUnits:0.##} of {set.TotalUnits:0.##} slot units): " +
                    $"measured {Format(set.MeasuredBandSteps, signed: true)} vs budget ≤ {set.BudgetBandSteps:F2}, reads {set.ReadingBandSteps:+0.00;-0.00;0.00}" +
                    (set.NoMeasurableEffect ? "   no measurable effect" : string.Empty));
            }
            output.WriteLine(
                $"item fraction: gear's share of a band (full set) → {fraction.Suggested:F2} (current {fraction.Current:F2})");
            output.WriteLine(result.OverriddenCells.Count == 0
                ? "overridden cells: none"
                : "overridden cells: " + string.Join(", ", result.OverriddenCells.Select(c => $"({c.Tier},{c.Band})")));
            output.WriteLine($"report: {reportPath}");
        }

        private static string Format(double? value, bool signed = false) =>
            value is { } v ? (signed ? v.ToString("+0.00;-0.00;0.00") : v.ToString("F2")) : "—";

        private static void PrintSummary(SimulationReport report, string reportPath, TextWriter output)
        {
            output.WriteLine("Simulation run summary");
            output.WriteLine($"  scenario:   {report.Scenario.Name}");
            output.WriteLine($"  seed:       {report.Scenario.Seed}");
            output.WriteLine($"  iterations: {report.Scenario.Iterations}");

            if (report.ProgressionRate is { } progression)
                PrintProgressionSummary(progression, output);
            else
                PrintCombatSummary(report, output);

            output.WriteLine("  verdicts:");
            foreach (var verdict in report.Verdicts)
            {
                var status = verdict.Passed switch { true => "PASS", false => "FAIL", null => "SKIP" };
                output.WriteLine($"    [{status}] {verdict.Name}: {verdict.Reason}");
            }
            output.WriteLine($"  report: {reportPath}");
        }

        private static void PrintCombatSummary(SimulationReport report, TextWriter output)
        {
            output.WriteLine($"  side A wins: {report.SideAWins} ({report.SideAWinRate:P1})");
            output.WriteLine($"  side B wins: {report.SideBWins} ({report.SideBWinRate:P1})");
            output.WriteLine($"  draws:       {report.Draws}");
            output.WriteLine(
                $"  ticks-to-kill: mean {report.TicksToKill.Mean:F1}, median {report.TicksToKill.Median:F1}, " +
                $"p10 {report.TicksToKill.P10:F1}, p90 {report.TicksToKill.P90:F1}");
        }

        private static void PrintProgressionSummary(ProgressionRateResult progression, TextWriter output)
        {
            output.WriteLine($"  target track:        {progression.TargetTrack}");
            output.WriteLine($"  target improvements: {progression.TargetImprovements}");
            output.WriteLine($"  runs reached target: {progression.RunsReachedTarget}");
            output.WriteLine(
                $"  kills-to-target: mean {progression.KillsToTarget.Mean:F1}, median {progression.KillsToTarget.Median:F1}, " +
                $"p10 {progression.KillsToTarget.P10:F1}, p90 {progression.KillsToTarget.P90:F1}");
            if (progression.TicksToTarget is { } ticksToTarget)
                output.WriteLine($"  ticks-to-target: mean {ticksToTarget.Mean:F1} (ticksPerKill {progression.TicksPerKill:F1})");
        }

        private static void PrintUsage() =>
            Console.Error.WriteLine(
                "usage: dotnet run --project Server -- simulate --scenario <path> [--seed N]\n" +
                "       dotnet run --project Server -- simulate --calibrate [--anchor T,B] [--seed N] [--iterations N]\n" +
                "       dotnet run --project Server -- simulate --all [--seed N]");
    }
}
