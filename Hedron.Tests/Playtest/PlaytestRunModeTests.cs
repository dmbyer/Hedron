using System;
using System.Collections.Generic;
using System.IO;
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
            Path.Combine(TestComposition.FindRepositoryRoot(), "content", "dev-world", "playtest", "hub-smoke.yaml");

        private Task<int> Run(params string[] args)
        {
            var settings = new Dictionary<string, string?>(TestComposition.BaseSettings)
            {
                ["Playtest:ReportDirectory"] = _reports,
            };
            var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            return PlaytestRunMode.RunAsync(args, config, _out, _err);
        }

        /// <summary>A scratch copy of dev-world with a scenario (and optional standards file) beside it.</summary>
        private string ScratchWorldScenario(string plan, string? standardsYaml = null)
        {
            var world = Path.Combine(_temp, "world");
            DevWorldContentFixture.CopyDirectory(Path.Combine(TestComposition.FindRepositoryRoot(), "content", "dev-world"), world);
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
            Assert.Contains("dev-world-hub-smoke", _out.ToString());
        }

        [Fact]
        public async Task A_non_integer_seed_exits_two()
        {
            Assert.Equal(2, await Run("playtest", "--scenario", HubSmoke, "--seed", "x"));
            Assert.Contains("--seed", _err.ToString());
        }
    }
}
