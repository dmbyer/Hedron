using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Systems;
using Microsoft.Extensions.Options;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>Writes a report and its summary under <c>Playtest:ReportDirectory</c>.</summary>
    public interface IPlaytestReportWriter
    {
        /// <summary>
        /// Writes <c>&lt;UTC&gt;-&lt;name&gt;-&lt;seed&gt;.json</c> and <c>.summary.md</c> beside it, atomically.
        /// <paramref name="writtenAtUtc"/> (supplied by the run mode) names the files; it never enters the body.
        /// </summary>
        Task<PlaytestReportPaths> WriteAsync(PlaytestReport report, DateTimeOffset writtenAtUtc, CancellationToken ct = default);

        /// <summary>
        /// Writes the report, its summary and its findings (<c>.findings.json</c>) together, atomically each. With no
        /// <paramref name="directory"/> and <paramref name="fileStem"/> the files go under <c>Playtest:ReportDirectory</c> named by
        /// <paramref name="writtenAtUtc"/>; a sweep passes its own directory and a seed-named stem, so its per-run files carry no timestamp.
        /// </summary>
        Task<PlaytestReportPaths> WriteAsync(PlaytestRunResult run, DateTimeOffset writtenAtUtc, string? directory = null, string? fileStem = null, CancellationToken ct = default);
    }

    /// <summary>The report writer (I/O). Stateless; safe from any thread (INV-31).</summary>
    public sealed class PlaytestReportWriter : IPlaytestReportWriter
    {
        private readonly string _directory;
        private readonly PlaytestReportBuilder _builder;

        public PlaytestReportWriter(IOptions<PlaytestOptions> options, PlaytestReportBuilder builder)
        {
            _directory = options.Value.ReportDirectory;
            _builder = builder;
        }

        public async Task<PlaytestReportPaths> WriteAsync(PlaytestReport report, DateTimeOffset writtenAtUtc, CancellationToken ct = default)
        {
            Directory.CreateDirectory(_directory);
            var stem = string.Create(CultureInfo.InvariantCulture,
                $"{writtenAtUtc.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{SafeName(report.Scenario.Name)}-{report.Scenario.Seed}");
            var json = Path.Combine(_directory, stem + ".json");
            var summary = Path.Combine(_directory, stem + ".summary.md");

            await AtomicFileWrite.ReplaceAsync(json, PlaytestReportJson.Serialize(report), ct).ConfigureAwait(false);
            await AtomicFileWrite.ReplaceAsync(summary, _builder.Summarize(report), ct).ConfigureAwait(false);
            return new PlaytestReportPaths(json, summary);
        }

        public async Task<PlaytestReportPaths> WriteAsync(
            PlaytestRunResult run, DateTimeOffset writtenAtUtc, string? directory = null, string? fileStem = null, CancellationToken ct = default)
        {
            var target = directory ?? _directory;
            Directory.CreateDirectory(target);
            var stem = fileStem ?? string.Create(CultureInfo.InvariantCulture,
                $"{writtenAtUtc.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{SafeName(run.Report.Scenario.Name)}-{run.Report.Scenario.Seed}");
            var json = Path.Combine(target, stem + ".json");
            var summary = Path.Combine(target, stem + ".summary.md");
            var findings = Path.Combine(target, stem + ".findings.json");

            await AtomicFileWrite.ReplaceAsync(json, PlaytestReportJson.Serialize(run.Report), ct).ConfigureAwait(false);
            await AtomicFileWrite.ReplaceAsync(summary, _builder.Summarize(run.Report), ct).ConfigureAwait(false);
            await AtomicFileWrite.ReplaceAsync(findings, PlaytestReportJson.Serialize(run.Findings), ct).ConfigureAwait(false);
            return new PlaytestReportPaths(json, summary, findings);
        }

        /// <summary>The file-name-safe form of a scenario name (shared with the sweep writer's per-seed stems).</summary>
        public static string SafeFileName(string name) => SafeName(name);

        private static string SafeName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var safe = new string(name.Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray());
            return string.IsNullOrEmpty(safe) ? "scenario" : safe;
        }
    }
}
