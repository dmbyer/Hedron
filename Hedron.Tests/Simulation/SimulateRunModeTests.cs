using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Server;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>
    /// Tier 3 — <see cref="SimulateRunMode"/> exit-code contract + report artifact (Postcondition 1),
    /// mirroring <c>GenerationRunModeTests</c>.
    /// </summary>
    public sealed class SimulateRunModeTests : IDisposable
    {
        private readonly List<string> _tempDirs = new();

        private string NewTempDir()
        {
            var dir = Path.Combine(Path.GetTempPath(), "hedron-simrun-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            _tempDirs.Add(dir);
            return dir;
        }

        public void Dispose()
        {
            foreach (var dir in _tempDirs)
            {
                try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
            }
        }

        private static IConfiguration ConfigFor(string reportDirectory) =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Simulation:ReportDirectory"] = reportDirectory,
                })
                .Build();

        private string WriteScenario(string body)
        {
            var dir = NewTempDir();
            var path = Path.Combine(dir, "scenario.yaml");
            File.WriteAllText(path, body);
            return path;
        }

        private const string ValidScenario = """
            kind: Combat
            name: run-mode-probe
            seed: 5
            iterations: 10
            maxTicksPerRun: 50
            sides:
              - combatants:
                  - source: ReferenceBuild
                    tier: 2
                    band: 2
                    policyId: cooldown-first
              - combatants:
                  - source: ReferenceBuild
                    tier: 2
                    band: 2
                    policyId: cooldown-first
            """;

        [Fact]
        public async Task RunAsync_ValidScenario_ExitsZeroAndWritesReport()
        {
            var scenarioPath = WriteScenario(ValidScenario);
            var reportDir = NewTempDir();

            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--scenario", scenarioPath }, ConfigFor(reportDir));

            Assert.Equal(0, exit);
            Assert.Single(Directory.EnumerateFiles(reportDir, "*.json"));
        }

        [Fact]
        public async Task RunAsync_SeedOverride_IsHonored()
        {
            var scenarioPath = WriteScenario(ValidScenario);
            var reportDir = NewTempDir();

            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--scenario", scenarioPath, "--seed", "999" }, ConfigFor(reportDir));

            Assert.Equal(0, exit);
            var reportFile = Directory.EnumerateFiles(reportDir, "*.json").Single();
            Assert.Contains("-999.json", reportFile);
        }

        [Fact]
        public async Task RunAsync_StructurallyInvalidScenario_ExitsTwo()
        {
            var scenarioPath = WriteScenario(ValidScenario.Replace("kind: Combat", "kind: NotAKind"));
            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--scenario", scenarioPath }, ConfigFor(NewTempDir()));

            Assert.Equal(2, exit);
        }

        [Fact]
        public async Task RunAsync_MissingScenarioFile_ExitsTwo()
        {
            var missing = Path.Combine(NewTempDir(), "does-not-exist.yaml");
            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--scenario", missing }, ConfigFor(NewTempDir()));

            Assert.Equal(2, exit);
        }

        [Fact]
        public async Task RunAsync_MissingScenarioArg_ExitsTwo()
        {
            var exit = await SimulateRunMode.RunAsync(new[] { "simulate" }, ConfigFor(NewTempDir()));
            Assert.Equal(2, exit);
        }

        [Fact]
        public void Matches_RecognizesSimulateToken_Only()
        {
            Assert.True(SimulateRunMode.Matches(new[] { "simulate", "--scenario", "p" }));
            Assert.False(SimulateRunMode.Matches(Array.Empty<string>()));
            Assert.False(SimulateRunMode.Matches(new[] { "generate" }));
        }

        // ── progressionRate (sim-4, Postcondition 10) ────────────────────────

        private const string ValidProgressionScenario = """
            kind: ProgressionRate
            name: run-mode-progression-probe
            seed: 5
            iterations: 10
            maxTicksPerRun: 1
            progression:
              targetTrack: body
              targetImprovements: 2
              maxKillsPerRun: 200
            sides:
              - combatants:
                  - source: ReferenceBuild
                    tier: 2
                    band: 2
              - combatants:
                  - source: ReferenceBuild
                    tier: 2
                    band: 2
            """;

        [Fact]
        public async Task RunAsync_ValidProgressionScenario_ExitsZeroAndWritesReportWithProgressionPayload()
        {
            var scenarioPath = WriteScenario(ValidProgressionScenario);
            var reportDir = NewTempDir();

            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--scenario", scenarioPath }, ConfigFor(reportDir));

            Assert.Equal(0, exit);
            var reportFile = Directory.EnumerateFiles(reportDir, "*.json").Single();
            var body = await File.ReadAllTextAsync(reportFile);
            Assert.Contains("\"progressionRate\"", body);
            Assert.Contains("\"targetReached\"", body);
        }

        [Fact]
        public async Task RunAsync_ExampleProgressionRateScenarioFile_ExitsZero()
        {
            var repoRoot = FindRepoRoot();
            var exampleScenario = Path.Combine(repoRoot, "data", "sim", "scenarios", "example-progression-rate.yaml");
            var reportDir = NewTempDir();

            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--scenario", exampleScenario }, ConfigFor(reportDir));

            Assert.Equal(0, exit);
            Assert.Single(Directory.EnumerateFiles(reportDir, "*.json"));
        }

        [Fact]
        public async Task RunAsync_StructurallyInvalidProgressionScenario_ExitsTwo()
        {
            var scenarioPath = WriteScenario(ValidProgressionScenario.Replace("targetImprovements: 2", "targetImprovements: 0"));

            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--scenario", scenarioPath }, ConfigFor(NewTempDir()));

            Assert.Equal(2, exit);
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Hedron.sln")))
                dir = dir.Parent;

            return dir?.FullName
                ?? throw new InvalidOperationException("could not locate repo root (Hedron.sln) from " + AppContext.BaseDirectory);
        }
            // ── --calibrate / --all (balance-calibration WP2, Postconditions 20–22) ──

        [Fact]
        public async Task Calibrate_ExitsZeroAndWritesAReportWithACalibrationSection()
        {
            var reportDir = NewTempDir();
            var output = new StringWriter();

            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--calibrate", "--anchor", "0,1", "--seed", "7", "--iterations", "5" },
                ConfigFor(reportDir), output);

            Assert.Equal(0, exit);
            var body = await File.ReadAllTextAsync(Directory.EnumerateFiles(reportDir, "*.json").Single());
            Assert.Contains("\"calibration\": {", body);
            Assert.Contains("\"yardstick\"", body);
            Assert.Contains("report:", output.ToString());
        }

        [Theory]
        [InlineData("--anchor", "zero")]
        [InlineData("--anchor", "9,1")]  // outside the standards table
        [InlineData("--anchor", "0,0")]
        [InlineData("--iterations", "0")]
        public async Task Calibrate_BadArgument_ExitsTwo(string flag, string value)
        {
            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--calibrate", flag, value }, ConfigFor(NewTempDir()), new StringWriter());

            Assert.Equal(2, exit);
        }

        [Theory]
        [InlineData("--anchor", "0,1")]
        [InlineData("--iterations", "5")]
        public async Task Calibration_only_flags_without_calibrate_exit_two(string flag, string value)
        {
            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--all", flag, value }, ConfigFor(NewTempDir()), new StringWriter());

            Assert.Equal(2, exit);
        }

        [Fact]
        public async Task Two_modes_at_once_exit_two()
        {
            var exit = await SimulateRunMode.RunAsync(
                new[] { "simulate", "--all", "--calibrate" }, ConfigFor(NewTempDir()), new StringWriter());

            Assert.Equal(2, exit);
        }

        [Fact]
        public async Task All_runs_every_scenario_skips_calibration_files_and_prints_the_cell_means()
        {
            var repoRoot = FindRepoRoot();
            var scenarioDir = NewTempDir();
            File.Copy(
                Path.Combine(repoRoot, "content", "dev-world", "sim", "b1-combat-rat.yaml"),
                Path.Combine(scenarioDir, "b1-combat-rat.yaml"));
            File.WriteAllText(Path.Combine(scenarioDir, "ref-vs-ref.yaml"), ValidScenario);
            File.WriteAllText(Path.Combine(scenarioDir, "calibration.yaml"), """
                kind: Calibration
                name: calibration.t0b1
                seed: 1
                iterations: 5
                maxTicksPerRun: 100
                sides:
                  - combatants:
                      - source: ReferenceBuild
                        policyId: melee-only
                        tier: 0
                        band: 1
                calibration:
                  items: []
                """);
            var reportDir = NewTempDir();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Simulation:ReportDirectory"] = reportDir,
                    ["Simulation:ScenarioDirectory"] = scenarioDir,
                    ["World:ContentDirectory"] = Path.Combine(repoRoot, "content", "dev-world"),
                })
                .Build();
            var output = new StringWriter();

            var exit = await SimulateRunMode.RunAsync(new[] { "simulate", "--all" }, config, output);

            Assert.Equal(0, exit); // ladder FAILs are advisory
            Assert.Equal(2, Directory.EnumerateFiles(reportDir, "*.json").Count()); // calibration skipped
            var printed = output.ToString();
            Assert.Contains("calibration.t0b1", printed); // the skip note
            Assert.Contains("cell (0,1)", printed);       // the ladder summary's cell-mean line
        }
    }
}
