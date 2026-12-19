using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// Renders and writes a sweep's summary: <c>sweep.json</c> and <c>sweep.summary.md</c> in the sweep's directory (atomic
    /// each; I/O, so it lives outside the pure aggregator). Stateless; safe from any thread (INV-31).
    /// </summary>
    public sealed class PlaytestSweepWriter
    {
        public const string JsonFileName = "sweep.json";
        public const string SummaryFileName = "sweep.summary.md";

        public static string Serialize(PlaytestSweepSummary summary) =>
            System.Text.Json.JsonSerializer.Serialize(summary, PlaytestReportJson.Options);

        public async Task<(string JsonPath, string SummaryPath)> WriteAsync(string directory, PlaytestSweepSummary summary, CancellationToken ct = default)
        {
            Directory.CreateDirectory(directory);
            var json = Path.Combine(directory, JsonFileName);
            var markdown = Path.Combine(directory, SummaryFileName);
            await AtomicFileWrite.ReplaceAsync(json, Serialize(summary), ct).ConfigureAwait(false);
            await AtomicFileWrite.ReplaceAsync(markdown, Summarize(summary), ct).ConfigureAwait(false);
            return (json, markdown);
        }

        /// <summary>The markdown summary printed to the console and written beside <c>sweep.json</c>. Pure.</summary>
        public static string Summarize(PlaytestSweepSummary summary)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(inv, $"# Sweep: {summary.Scenario}\n\n");
            sb.Append(inv, $"- Seeds {summary.FirstSeed}-{summary.LastSeed}, bots {summary.BotCopies}: {summary.Runs} runs ({summary.Completed} completed, {summary.BudgetExhausted} budgetExhausted, {summary.Failed} failed)\n");

            if (summary.Criteria.Count > 0)
            {
                sb.Append("\n## Criteria\n\n| Criterion | Achieved |\n|---|---|\n");
                foreach (var c in summary.Criteria)
                    sb.Append(inv, $"| {c.Criterion} | {c.Achieved}/{c.Graded} |\n");
            }

            if (summary.Metrics.Count > 0)
            {
                sb.Append("\n## Metrics\n\n| Metric | n | min | median | max |\n|---|---|---|---|---|\n");
                foreach (var m in summary.Metrics)
                    sb.Append(inv, $"| {m.Metric} | {m.N} | {m.Min:0.###} | {m.Median:0.###} | {m.Max:0.###} |\n");
            }

            if (summary.Thresholds.Count > 0)
            {
                sb.Append("\n## Thresholds\n\n| Verdict | Passed |\n|---|---|\n");
                foreach (var t in summary.Thresholds)
                    sb.Append(inv, $"| {t.Name} | {t.Passed}/{t.Total} |\n");
            }

            var stuck = summary.Findings.Where(f => f.Category == FindingCategories.Stuck).ToList();
            sb.Append(inv, $"\n## Findings\n\n{summary.Findings.Count} unique");
            if (summary.Findings.Count > 0)
                sb.Append(inv, $" ({string.Join(", ", summary.Findings.GroupBy(f => f.Category).OrderBy(g => g.Key, System.StringComparer.Ordinal).Select(g => $"{g.Count()} {g.Key}"))})");
            sb.Append('\n');
            foreach (var f in summary.Findings)
                sb.Append(inv, $"\n- `{f.Id}` ×{f.Occurrences} (seeds {string.Join(", ", f.Seeds)}): {f.Description}");
            if (summary.Findings.Count > 0)
                sb.Append('\n');
            if (stuck.Count > 0)
                sb.Append(inv, $"\nStuck: {stuck.Sum(s => s.Occurrences)} event(s) across {stuck.Count} id(s).\n");

            if (summary.FailedRuns.Count > 0)
            {
                sb.Append("\n## Failed runs\n\n");
                foreach (var f in summary.FailedRuns)
                    sb.Append(inv, $"- seed {f.Seed}: {f.Error}\n");
            }

            return sb.ToString();
        }
    }
}
