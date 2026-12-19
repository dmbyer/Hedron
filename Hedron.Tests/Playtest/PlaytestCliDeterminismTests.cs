using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Server;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// P1 — the Tier 7 companion: the real CLI process, twice over the hub smoke, writes byte-identical report
    /// bodies; a missing content directory exits 2 with no report. Each child's report directory is set on its
    /// own <see cref="ProcessStartInfo.Environment"/>, never on this (parallel) test process.
    /// </summary>
    public sealed class PlaytestCliDeterminismTests : IDisposable
    {
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-proc-" + Guid.NewGuid().ToString("N"));

        public PlaytestCliDeterminismTests() => Directory.CreateDirectory(_temp);

        public void Dispose()
        {
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private static string HubSmoke =>
            Path.Combine(TestComposition.GameWorldDirectory(), "playtest", "hub-smoke.yaml");

        private static async Task<(int Exit, string Stderr)> Cli(string reportDirectory, params string[] args)
        {
            var server = ServerAssembly();
            var info = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = Path.GetDirectoryName(server)!,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            info.ArgumentList.Add(server);
            info.ArgumentList.Add("playtest");
            foreach (var arg in args) info.ArgumentList.Add(arg);
            info.Environment["HEDRON_Playtest__ReportDirectory"] = reportDirectory;
            info.Environment["DOTNET_ENVIRONMENT"] = "Production";

            using var process = Process.Start(info)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            await stdout;
            return (process.ExitCode, await stderr);
        }

        /// <summary>
        /// Server's own build output (its deps.json resolves its own dependencies), in the configuration this
        /// test assembly was built in: <c>Server/bin/&lt;config&gt;/net8.0/Server.dll</c>.
        /// </summary>
        private static string ServerAssembly()
        {
            var tfm = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var configuration = tfm.Parent!.Name;
            var path = Path.Combine(TestComposition.FindRepositoryRoot(), "Server", "bin", configuration, tfm.Name, "Server.dll");
            Assert.True(File.Exists(path), $"P1 pre-check: Server build output not found at '{path}'; build the solution first.");
            return path;
        }

        private static string ReportBody(string directory) =>
            File.ReadAllText(Directory.GetFiles(directory, "*.json").Single(f => !f.EndsWith(".findings.json", StringComparison.Ordinal)));

        private static string FindingsBody(string directory) =>
            File.ReadAllText(Directory.GetFiles(directory, "*.findings.json").Single());

        [Fact]
        public async Task Two_cli_runs_write_byte_identical_reports_and_missing_content_exits_two()
        {
            var first = Directory.CreateDirectory(Path.Combine(_temp, "a")).FullName;
            var second = Directory.CreateDirectory(Path.Combine(_temp, "b")).FullName;
            var third = Directory.CreateDirectory(Path.Combine(_temp, "c")).FullName;

            var runA = await Cli(first, "--scenario", HubSmoke);
            var runB = await Cli(second, "--scenario", HubSmoke);
            Assert.True(runA.Exit == 0, runA.Stderr);
            Assert.True(runB.Exit == 0, runB.Stderr);
            Assert.Equal(ReportBody(first), ReportBody(second));
            Assert.Equal(FindingsBody(first), FindingsBody(second));

            var missing = await Cli(third, "--scenario", HubSmoke, "--content", Path.Combine(_temp, "no-such-world"));
            Assert.Equal(2, missing.Exit);
            Assert.Empty(Directory.GetFiles(third));
        }

        /// <summary>
        /// P14/P21 — two launches of the same parallel sweep write a byte-identical <c>sweep.json</c> and byte-identical
        /// per-seed findings files (the sweep directory name carries the clock; nothing inside does).
        /// </summary>
        [Fact]
        public async Task Two_cli_sweeps_write_byte_identical_sweep_summaries_and_findings()
        {
            var first = Directory.CreateDirectory(Path.Combine(_temp, "sa")).FullName;
            var second = Directory.CreateDirectory(Path.Combine(_temp, "sb")).FullName;

            var runA = await Cli(first, "--scenario", HubSmoke, "--seeds", "1-2", "--parallel", "2");
            var runB = await Cli(second, "--scenario", HubSmoke, "--seeds", "1-2", "--parallel", "2");
            Assert.True(runA.Exit == 0, runA.Stderr);
            Assert.True(runB.Exit == 0, runB.Stderr);

            var dirA = Directory.GetDirectories(first).Single();
            var dirB = Directory.GetDirectories(second).Single();
            Assert.Equal(File.ReadAllText(Path.Combine(dirA, "sweep.json")), File.ReadAllText(Path.Combine(dirB, "sweep.json")));
            foreach (var seed in new[] { 1, 2 })
                Assert.Equal(
                    File.ReadAllText(Path.Combine(dirA, $"hub-smoke-{seed}.findings.json")),
                    File.ReadAllText(Path.Combine(dirB, $"hub-smoke-{seed}.findings.json")));
        }
    }
}
