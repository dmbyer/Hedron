using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Server;
using Hedron.Tests.Harness;
using Hedron.Tests.World;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>G6 — the <c>playtest</c> CLI plumbing: exit codes, stderr, no stray report (Post. 13, Post. 3).</summary>
    public sealed class PlaytestRunModeTests : IDisposable
    {
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-cli-" + Guid.NewGuid().ToString("N"));
        private readonly string _reports;
        private readonly StringWriter _out = new();
        private readonly StringWriter _err = new();

        public PlaytestRunModeTests()
        {
            _reports = Path.Combine(_temp, "reports");
            Directory.CreateDirectory(_reports);
        }

        public void Dispose()
        {
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private static string HubSmoke =>
            Path.Combine(TestComposition.GameWorldDirectory(), "playtest", "hub-smoke.yaml");

        private Task<int> Run(params string[] args)
        {
            var settings = new Dictionary<string, string?>(TestComposition.BaseSettings)
            {
                ["Playtest:ReportDirectory"] = _reports,
            };
            var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            return PlaytestRunMode.RunAsync(args, config, _out, _err);
        }

        /// <summary>A scratch copy of game world with a scenario (and optional standards file) beside it.</summary>
        private string ScratchWorldScenario(string plan, string? standardsYaml = null)
        {
            var world = Path.Combine(_temp, "world");
            TestComposition.CopyDirectory(TestComposition.GameWorldDirectory(), world);
            var standardsLine = "";
            if (standardsYaml is not null)
            {
                File.WriteAllText(Path.Combine(_temp, "bad-standards.yaml"), standardsYaml);
                standardsLine = "standards: ../../bad-standards.yaml\n";
            }
            var path = Path.Combine(world, "playtest", "probe.yaml");
            File.WriteAllText(path, $"""
                schemaVersion: 1
                name: cli-probe
                world: ..
                {standardsLine}seed: 1
                maxTicks: 10
                criteria: [A1]
                bots:
                  - name: Bota
                    policy: acceptanceWalker
                    plan:
                {plan}
                """);
            return path;
        }

        private const string Onboard = """
                  - phase: onboard
                    steps:
                      - { do: look }
            """;

        private void AssertNoReport() => Assert.Empty(Directory.GetFiles(_reports));

        [Fact]
        public async Task Validate_on_hub_smoke_exits_zero_and_writes_no_report()
        {
            Assert.Equal(0, await Run("playtest", "--validate", "--scenario", HubSmoke));
            AssertNoReport();
        }

        [Fact]
        public async Task A_missing_scenario_flag_exits_two()
        {
            Assert.Equal(2, await Run("playtest"));
            Assert.Contains("--scenario", _err.ToString());
        }

        [Fact]
        public async Task Unknown_content_exits_two_naming_every_miss()
        {
            var scenario = ScratchWorldScenario("""
                      - phase: walk
                        steps:
                          - { do: north, expect: { movedTo: room.does.not.exist } }
                      - phase: hunt
                        target: mob.does.not.exist
                """);

            Assert.Equal(2, await Run("playtest", "--validate", "--scenario", scenario));
            Assert.Contains("mob.does.not.exist", _err.ToString());
            Assert.Contains("room.does.not.exist", _err.ToString());
            AssertNoReport();
        }

        [Fact]
        public async Task A_missing_content_directory_exits_two_naming_the_path()
        {
            var missing = Path.Combine(_temp, "no-such-world");

            Assert.Equal(2, await Run("playtest", "--validate", "--scenario", HubSmoke, "--content", missing));
            Assert.Contains(missing, _err.ToString());
            AssertNoReport();
        }

        [Fact]
        public async Task An_invalid_standards_file_exits_two_naming_the_file_and_the_error()
        {
            var scenario = ScratchWorldScenario(Onboard, """
                playtestExpectations:
                  global:
                    failedCommandRate: { min: 0.5, max: 0.1 }
                """);

            Assert.Equal(2, await Run("playtest", "--validate", "--scenario", scenario));
            Assert.Contains("bad-standards.yaml", _err.ToString());
            Assert.True(_err.ToString().Contains("failedCommandRate", StringComparison.Ordinal), _err.ToString());
            AssertNoReport();
        }

        [Fact]
        public async Task List_prints_the_scenario_names_in_a_directory()
        {
            var dir = Directory.CreateDirectory(Path.Combine(_temp, "scenarios")).FullName;
            File.Copy(HubSmoke, Path.Combine(dir, "hub-smoke.yaml"));

            Assert.Equal(0, await Run("playtest", "--list", "--dir", dir));
            Assert.Contains("hub-smoke", _out.ToString());
        }

        [Fact]
        public async Task A_non_integer_seed_exits_two()
        {
            Assert.Equal(2, await Run("playtest", "--scenario", HubSmoke, "--seed", "x"));
            Assert.Contains("--seed", _err.ToString());
        }

        // ── PT-3: findings, --bots, --seeds, --parallel ──

        [Theory]
        [InlineData("--seed", "1", "--seeds", "1-2")]
        [InlineData("--parallel", "2")]
        [InlineData("--seeds", "7-3")]
        [InlineData("--seeds", "1-2", "--parallel", "0")]
        [InlineData("--seeds", "0-2147483647")]
        [InlineData("--seeds", "1-1001")]
        [InlineData("--bots", "27")]
        [InlineData("--bots", "0")]
        [InlineData("--bots", "x")]
        public async Task Sweep_and_bot_flag_misuse_is_a_usage_error_exiting_two_before_any_run(params string[] extra)
        {
            var args = new[] { "playtest", "--scenario", HubSmoke }.Concat(extra).ToArray();

            Assert.Equal(2, await Run(args));
            Assert.Contains("playtest:", _err.ToString());
            AssertNoReport();
        }

        [Fact]
        public async Task A_single_run_writes_the_findings_file_beside_the_report_and_prints_its_path()
        {
            Assert.Equal(0, await Run("playtest", "--scenario", HubSmoke));

            var report = Directory.GetFiles(_reports, "*.json").Single(f => !f.EndsWith(".findings.json", StringComparison.Ordinal));
            var findings = Path.ChangeExtension(report, ".findings.json");
            Assert.True(File.Exists(findings), "the findings file sits beside the report");
            Assert.Contains("\"automated\": true", File.ReadAllText(findings));
            Assert.Contains("Findings:", _out.ToString());
        }

        [Fact]
        public async Task A_bots_count_over_the_name_rule_exits_two_naming_the_expanded_name()
        {
            var scenario = ScratchWorldScenario(Onboard);
            var text = File.ReadAllText(scenario).Replace("name: Bota", "name: Abcdefghijklmnop");
            File.WriteAllText(scenario, text);

            Assert.Equal(2, await Run("playtest", "--scenario", scenario, "--bots", "2"));
            Assert.Contains("AbcdefghijklmnopA", _err.ToString());
            AssertNoReport();
        }

        [Fact]
        public async Task A_sweep_writes_every_runs_files_named_by_seed_plus_the_sweep_summary_and_exits_zero()
        {
            Assert.Equal(0, await Run("playtest", "--scenario", HubSmoke, "--seeds", "1-2", "--parallel", "2"));

            var directory = Directory.GetDirectories(_reports).Single();
            Assert.EndsWith("-hub-smoke-sweep-1-2", directory);
            foreach (var seed in new[] { 1, 2 })
            {
                Assert.True(File.Exists(Path.Combine(directory, $"hub-smoke-{seed}.json")));
                Assert.True(File.Exists(Path.Combine(directory, $"hub-smoke-{seed}.summary.md")));
                Assert.True(File.Exists(Path.Combine(directory, $"hub-smoke-{seed}.findings.json")));
            }
            Assert.True(File.Exists(Path.Combine(directory, "sweep.json")));
            Assert.True(File.Exists(Path.Combine(directory, "sweep.summary.md")));
            Assert.Contains("# Sweep: hub-smoke", _out.ToString());
        }

        [Fact]
        public async Task A_sweep_where_every_run_fails_exits_one_and_still_records_the_failures()
        {
            // A bot named on Admin:PrivilegedNames is refused by AddBotAsync at run time, so every seed's run throws
            // while ValidateAsync (boot and probe only) passes.
            var scenario = ScratchWorldScenario(Onboard);
            File.WriteAllText(scenario, File.ReadAllText(scenario).Replace("name: Bota", "name: admin"));

            Assert.Equal(1, await Run("playtest", "--scenario", scenario, "--seeds", "1-2", "--parallel", "2"));

            var json = File.ReadAllText(Path.Combine(Directory.GetDirectories(_reports).Single(), "sweep.json"));
            Assert.Contains("\"failed\": 2", json);
            Assert.Contains("seed 1 failed", _err.ToString());
            Assert.Contains("seed 2 failed", _err.ToString());
        }

        [Fact]
        public async Task A_sweep_whose_scenario_names_missing_content_exits_two_before_any_run()
        {
            var scenario = ScratchWorldScenario("""
                      - phase: hunt
                        target: mob.does.not.exist
                """);

            Assert.Equal(2, await Run("playtest", "--scenario", scenario, "--seeds", "1-2"));
            Assert.Contains("mob.does.not.exist", _err.ToString());
            Assert.Empty(Directory.GetDirectories(_reports));
        }
    }
}
