using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>U10 — the report has no wall clock, and the writer names and places its files (Post. 10).</summary>
    public sealed class PlaytestReportTests : IDisposable
    {
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-reports-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private static PlaytestReport Report()
        {
            var bot = new BotId(1);
            var scenario = new PlaytestScenario(1, "smoke test", null, null, 7, 40,
                new[] { AcceptanceCriterion.A1 }, Array.Empty<string>(),
                new[] { new BotSpec("Bota", "acceptanceWalker", null) });
            var trace = new PlaytestRunTrace(
                new PlaytestRecord(new[]
                {
                    new PlaytestFact(1, 0, bot, FactKind.Command, Verb: "look", Args: "", Outcome: CommandOutcome.Success),
                    new PlaytestFact(2, 1, bot, FactKind.Moved, FromRoom: 1, ToRoom: 2),
                }),
                new[] { (bot, "Bota") },
                new[] { new PhaseSpan(bot, 0, WalkerPhaseKind.Onboard, null, null, 1, 2) },
                Array.Empty<StepExpectationRecord>(),
                new PlaytestWorldInfo(1, TimeSpan.FromSeconds(2), 7, PlaytestExpectations.Empty),
                TicksRun: 3);
            var measurements = new PlaytestMetricsSystem().Compute(trace);
            var verdicts = new PlaytestGrader().Grade(measurements, PlaytestExpectations.Empty, scenario.Criteria);
            return new PlaytestReportBuilder().Build(scenario, "world", PlaytestRunStatus.Completed, 0, trace, measurements, verdicts);
        }

        [Fact]
        public void The_report_is_schema_2_automated_with_no_wall_clock_anywhere_in_its_graph()
        {
            var report = Report();

            Assert.Equal(2, report.SchemaVersion);
            Assert.True(report.Automated);
            Assert.Equal(6, report.GameTimeSeconds);
            Assert.Equal(new[] { new PlaytestActionLogEntry(1, "look", "", "Success") }, report.Bots.Single().ActionLog);

            var offenders = new List<string>();
            Walk(typeof(PlaytestReport), new HashSet<Type>(), offenders);
            Assert.Empty(offenders);

            var json = PlaytestReportJson.Serialize(report);
            using var doc = JsonDocument.Parse(json);
            Assert.Equal("completed", doc.RootElement.GetProperty("status").GetString());
            Assert.DoesNotContain("EntityId", json, StringComparison.OrdinalIgnoreCase);
        }

        private static void Walk(Type type, HashSet<Type> seen, List<string> offenders)
        {
            if (!seen.Add(type))
                return;
            if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
            {
                offenders.Add(type.Name);
                return;
            }
            if (type.IsGenericType)
                foreach (var arg in type.GetGenericArguments())
                    Walk(arg, seen, offenders);
            if (type.Namespace?.StartsWith("Hedron", StringComparison.Ordinal) != true)
                return;
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var t = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (t == typeof(DateTime) || t == typeof(DateTimeOffset))
                    offenders.Add($"{type.Name}.{property.Name}");
                Walk(t, seen, offenders);
            }
        }

        [Fact]
        public async Task The_writer_names_files_from_the_supplied_time_name_and_seed_and_writes_the_summary_beside()
        {
            var writer = new PlaytestReportWriter(Options.Create(new PlaytestOptions { ReportDirectory = _temp }), new PlaytestReportBuilder());

            var paths = await writer.WriteAsync(Report(), new DateTimeOffset(2026, 12, 14, 9, 30, 5, TimeSpan.Zero));

            Assert.Equal(Path.Combine(_temp, "20261214T093005Z-smoke-test-7.json"), paths.JsonPath);
            Assert.Equal(Path.Combine(_temp, "20261214T093005Z-smoke-test-7.summary.md"), paths.SummaryPath);
            Assert.Equal(PlaytestReportJson.Serialize(Report()), await File.ReadAllTextAsync(paths.JsonPath));
            Assert.Contains("# Playtest: smoke test", await File.ReadAllTextAsync(paths.SummaryPath));
            Assert.Equal(2, Directory.GetFiles(_temp).Length); // atomic: no temp file left behind
        }

        [Fact]
        public async Task A_run_result_writes_report_summary_and_findings_together_and_a_sweep_stem_carries_no_timestamp()
        {
            var writer = new PlaytestReportWriter(Options.Create(new PlaytestOptions { ReportDirectory = _temp }), new PlaytestReportBuilder());
            var run = new PlaytestRunResult(Report(), new PlaytestFindingsFile(1, true, "smoke test", 7, Array.Empty<PlaytestFinding>()));

            var single = await writer.WriteAsync(run, new DateTimeOffset(2026, 12, 14, 9, 30, 5, TimeSpan.Zero));
            Assert.Equal(Path.Combine(_temp, "20261214T093005Z-smoke-test-7.findings.json"), single.FindingsPath);
            Assert.Equal(PlaytestReportJson.Serialize(run.Findings), await File.ReadAllTextAsync(single.FindingsPath!));

            var sweepDirectory = Path.Combine(_temp, "sweep");
            var swept = await writer.WriteAsync(run, DateTimeOffset.UnixEpoch, sweepDirectory, "smoke-test-7");
            Assert.Equal(Path.Combine(sweepDirectory, "smoke-test-7.json"), swept.JsonPath);
            Assert.Equal(Path.Combine(sweepDirectory, "smoke-test-7.findings.json"), swept.FindingsPath);
            Assert.Equal(3, Directory.GetFiles(sweepDirectory).Length);
        }
    }
}
