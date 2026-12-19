using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Hedron.Core.Modules.BalanceInspection.Standards;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>Assembles a <see cref="PlaytestReport"/> and its markdown summary. Pure.</summary>
    public sealed class PlaytestReportBuilder
    {
        public PlaytestReport Build(
            PlaytestScenario scenario,
            string worldLabel,
            PlaytestRunStatus status,
            int tickFaults,
            PlaytestRunTrace trace,
            IReadOnlyList<BotMeasurements> measurements,
            IReadOnlyList<PlaytestVerdict> verdicts)
        {
            var echo = new PlaytestScenarioEcho(
                scenario.Name,
                scenario.Seed,
                worldLabel,
                scenario.MaxTicks,
                scenario.StuckWindow,
                scenario.Criteria,
                scenario.Bots.Select(b => new PlaytestBotEcho(b.Name, b.PolicyId)).ToList());

            var bots = measurements.Select(m => new PlaytestBotReport(
                m.Name,
                m.Global.Select(ToReport).ToList(),
                m.Bands.Select(b => new PlaytestBandReport(b.Tier, b.Band, b.Values.Select(ToReport).ToList(), b.ConsiderLabels.Select(l => l.ToString()).ToList())).ToList(),
                m.Achievements.OrderBy(a => a.Key).Select(a => new PlaytestAchievementReport(a.Key, a.Value.Status, a.Value.Reason)).ToList(),
                trace.Phases.Where(p => p.Bot == m.Bot).OrderBy(p => p.StartTick).ThenBy(p => p.Index).ThenBy(p => p.Visit)
                    .Select(p => new PlaytestPhaseReport(p.Index, p.Kind, p.Tier, p.Band, p.StartTick, p.EndTick, p.Visit, p.Outcome)).ToList(),
                StuckEvents(trace, m.Bot),
                trace.Record.Facts.Where(f => f.Bot == m.Bot && f.Kind == FactKind.Command).OrderBy(f => f.Seq)
                    .Select(ToLogEntry).ToList(),
                m.Warnings)).ToList();

            return new PlaytestReport(
                PlaytestReport.CurrentSchemaVersion,
                Automated: true,
                echo,
                status,
                trace.TicksRun,
                trace.TicksRun * trace.Info.TickInterval.TotalSeconds,
                tickFaults,
                bots,
                verdicts);
        }

        private static PlaytestActionLogEntry ToLogEntry(PlaytestFact f) =>
            new(f.Tick, f.Verb ?? string.Empty, f.Args ?? string.Empty, f.Outcome?.ToString() ?? string.Empty);

        /// <summary>One entry per <c>Stuck</c> fact: the room's blueprint id and the five commands before it.</summary>
        private static IReadOnlyList<PlaytestStuckEventReport> StuckEvents(PlaytestRunTrace trace, BotId bot)
        {
            var facts = trace.Record.Facts.Where(f => f.Bot == bot).OrderBy(f => f.Seq).ToList();
            return facts.Where(f => f.Kind == FactKind.Stuck).Select(stuck =>
            {
                var kind = System.Enum.TryParse<WalkerPhaseKind>(stuck.Detail, out var parsed) ? parsed : WalkerPhaseKind.Wait;
                var last = facts.Where(f => f.Kind == FactKind.Command && f.Seq < stuck.Seq).TakeLast(5).Select(ToLogEntry).ToList();
                return new PlaytestStuckEventReport(stuck.Tick, stuck.PhaseIndex ?? -1, kind, stuck.Amount ?? 0, stuck.BlueprintId, last);
            }).ToList();
        }

        /// <summary>The human-readable summary printed to the console and written beside the JSON.</summary>
        public string Summarize(PlaytestReport report)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(inv, $"# Playtest: {report.Scenario.Name}\n\n");
            sb.Append(inv, $"- World: {report.Scenario.World}, seed {report.Scenario.Seed}\n");
            sb.Append(inv, $"- Status: {Key(report.Status.ToString())} after {report.TicksRun} of {report.Scenario.MaxTicks} steps ({report.GameTimeSeconds:0.#} s game time)\n");
            if (report.TickFaults > 0)
                sb.Append(inv, $"- Tick faults: {report.TickFaults}\n");

            sb.Append("\n## Verdicts\n\n| Bot | Check | Result | Detail |\n|---|---|---|---|\n");
            foreach (var v in report.Verdicts)
                sb.Append(inv, $"| {v.Bot} | {v.Name} | {(v.Passed switch { true => "pass", false => "FAIL", null => "—" })} | {v.Reason} |\n");

            foreach (var bot in report.Bots)
            {
                sb.Append(inv, $"\n## {bot.Name}\n\n| Metric | Value |\n|---|---|\n");
                foreach (var m in bot.Metrics)
                    sb.Append(inv, $"| {m.Id} | {Show(m)} |\n");
                foreach (var band in bot.Bands)
                {
                    sb.Append(inv, $"\n### Tier {band.Tier}, Band {band.Band}\n\n");
                    sb.Append(string.Join(", ", band.Metrics.Select(m => $"{m.Id} {Show(m)}")));
                    if (band.ConsiderLabels.Count > 0)
                        sb.Append(inv, $"; consider: {string.Join(", ", band.ConsiderLabels)}");
                    sb.Append('\n');
                }
                foreach (var stuck in bot.StuckEvents)
                    sb.Append(inv, $"\n> stuck at tick {stuck.Tick} in phase {stuck.Phase} ({Key(stuck.PhaseKind.ToString())}); last progress at tick {stuck.LastProgressTick}\n");
                foreach (var warning in bot.Warnings)
                    sb.Append(inv, $"\n> warning: {warning}\n");
            }

            return sb.ToString();
        }

        private static PlaytestMetricReport ToReport(MetricValue value) =>
            new(PlaytestMetrics.Key(value.Id), value.Value is { } v ? System.Math.Round(v, 6) : null, value.UnavailableReason);

        private static string Show(PlaytestMetricReport m) =>
            m.Value is { } v ? v.ToString("0.###", CultureInfo.InvariantCulture) : m.Unavailable is { } why ? $"unavailable ({why})" : "no data";

        private static string Key(string name) => char.ToLowerInvariant(name[0]) + name[1..];
    }
}
