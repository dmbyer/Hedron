using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hedron.Core.Modules.Playtest.Policies;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// What the findings builder needs beyond the report and trace: the scenario (for each plan node's subject), the
    /// path to print in the replay line, and how many copies of each bot ran.
    /// </summary>
    public sealed record PlaytestFindingsContext(PlaytestScenario Scenario, string ScenarioPath, int BotCopies = 1);

    /// <summary>Turns a run into scripted findings (P14–P17). Pure.</summary>
    public interface IPlaytestFindingsBuilder
    {
        PlaytestFindingsFile Build(PlaytestReport report, PlaytestRunTrace trace, PlaytestFindingsContext context);
    }

    /// <summary>
    /// The scripted findings: a stuck event, an unmet step expectation, an in-scope criterion not achieved, a failed
    /// threshold, an exhausted phase or run, a tick fault, a band mismatch, an unobservable goal. Every finding derives
    /// from the report and the run's recorded trace (the same facts the metrics read), never from a second judgement.
    /// </summary>
    public sealed class PlaytestFindingsBuilder : IPlaytestFindingsBuilder
    {
        private const string RunLevelBot = "*";
        private const string None = "-";

        public PlaytestFindingsFile Build(PlaytestReport report, PlaytestRunTrace trace, PlaytestFindingsContext context)
        {
            var seed = report.Scenario.Seed;
            var names = trace.Bots.ToDictionary(b => b.Bot, b => b.Name);
            var specs = context.Scenario.Bots.ToDictionary(b => b.Name, StringComparer.Ordinal);
            var nodes = context.Scenario.Bots.ToDictionary(
                b => b.Name,
                b => b.Plan is null
                    ? new Dictionary<int, WalkerPhase>()
                    : WalkerPlan.Flatten(WalkerPlan.AssignIndexes(b.Plan.Phases)).ToDictionary(p => p.Index),
                StringComparer.Ordinal);
            var commands = trace.Bots.ToDictionary(
                b => b.Name,
                b => trace.Record.Facts.Where(f => f.Bot == b.Bot && f.Kind == FactKind.Command).OrderBy(f => f.Seq).ToList(),
                StringComparer.Ordinal);
            var replay = Replay(context, seed);

            var raw = new List<PlaytestFinding>();

            string BaseOf(string bot) => specs.TryGetValue(bot, out var spec) ? spec.BaseName : bot;

            WalkerPhase? Node(string bot, int? index) =>
                index is { } i && nodes.TryGetValue(bot, out var map) && map.TryGetValue(i, out var node) ? node : null;

            string? CommandAt(string bot, long tick) =>
                commands.TryGetValue(bot, out var list) && list.LastOrDefault(f => f.Tick <= tick) is { } fact
                    ? $"{fact.Verb} {fact.Args}".Trim()
                    : null;

            void Add(string category, FindingSeverity severity, string bot, long tick, int? phaseIndex, WalkerPhaseKind? phaseKind, string location, string description, string? command)
            {
                var baseName = bot == RunLevelBot ? RunLevelBot : BaseOf(bot);
                var phase = phaseIndex is { } index && index >= 0 && phaseKind is { } kind ? new PlaytestFindingPhase(index, kind) : null;
                var phaseKey = phase is null ? None : "p" + phase.Index.ToString(CultureInfo.InvariantCulture);
                raw.Add(new PlaytestFinding(
                    $"{category}:{baseName}:{phaseKey}:{location}",
                    FindingSource.Scripted,
                    category,
                    severity,
                    bot,
                    baseName,
                    seed,
                    tick,
                    phase,
                    command,
                    location,
                    description,
                    1,
                    replay));
            }

            // stuck: one per Stuck fact, already in the report with its room blueprint id and last commands.
            foreach (var bot in report.Bots)
            {
                foreach (var stuck in bot.StuckEvents)
                {
                    var node = Node(bot.Name, stuck.Phase);
                    var location = node is null
                        ? stuck.Room ?? None
                        : Subject(node) ?? stuck.Room ?? None;
                    var last = stuck.LastCommands.Count > 0 ? stuck.LastCommands[^1] : null;
                    Add(FindingCategories.Stuck, FindingSeverity.High, bot.Name, stuck.Tick, stuck.Phase, stuck.PhaseKind, location,
                        string.Create(CultureInfo.InvariantCulture,
                            $"{stuck.PhaseKind} phase: no progress for {report.Scenario.StuckWindow} steps (last progress at tick {stuck.LastProgressTick})"),
                        last is null ? null : $"{last.Verb} {last.Args}".Trim());
                }
            }

            // expectationUnmet: a declared step expectation the facts do not bear out.
            // Polls are always met, and can number in the thousands: skip them before any fact scan.
            foreach (var e in trace.Expectations.Where(e => e.Expect.Kind != StepExpectationKind.Poll))
            {
                if (!names.TryGetValue(e.Bot, out var bot))
                    continue;
                var facts = trace.Record.Facts.Where(f => f.Bot == e.Bot).ToList();
                if (PlaytestTraceRules.IsMet(facts, e))
                    continue;
                var line = CommandAt(bot, e.Tick);
                var location = e.Expect.Kind == StepExpectationKind.MovedTo && e.Expect.RoomId is { } room ? room : line ?? None;
                // The kind comes from the span: a recover phase's index is not in the plan.
                var kind = trace.Phases.LastOrDefault(p => p.Bot == e.Bot && !p.IsContainer && p.Contains(e.Tick))?.Kind
                           ?? Node(bot, e.PhaseIndex)?.Kind;
                Add(FindingCategories.ExpectationUnmet, FindingSeverity.Medium, bot, e.Tick, e.PhaseIndex, kind, location,
                    $"step expectation '{ExpectationName(e.Expect.Kind)}' was not met", line);
            }

            // criterionNotAchieved / thresholdFailed: verdicts that failed. A criterion that was achieved but failed a
            // linked threshold is reported by that threshold's own verdict, not twice.
            foreach (var verdict in report.Verdicts.Where(v => v.Passed == false))
            {
                if (PlaytestTraceRules.IsCriterionName(verdict.Name))
                {
                    var bot = report.Bots.FirstOrDefault(b => b.Name == verdict.Bot);
                    var achievement = bot?.Achievements.FirstOrDefault(a => a.Criterion.ToString() == verdict.Name);
                    if (achievement is null || achievement.Status == AchievementStatus.Achieved)
                        continue;
                    Add(FindingCategories.CriterionNotAchieved, FindingSeverity.High, verdict.Bot, report.TicksRun, null, null, verdict.Name,
                        $"{verdict.Name} not achieved: {verdict.Reason}", null);
                }
                else
                {
                    Add(FindingCategories.ThresholdFailed, FindingSeverity.Medium, verdict.Bot, report.TicksRun, null, null, verdict.Name,
                        $"{verdict.Name}: {verdict.Reason}", null);
                }
            }

            // budgetExhausted / goalUnobservable: a phase span (leaf or repeat container) that ended that way.
            foreach (var span in trace.Phases.Where(p => p.Outcome is PhaseOutcome.BudgetExhausted or PhaseOutcome.GoalUnobservable))
            {
                if (!names.TryGetValue(span.Bot, out var bot))
                    continue;
                var node = Node(bot, span.Index);
                var location = node is null ? None : span.IsContainer ? GoalLocation(node) : Subject(node) ?? None;
                var exhausted = span.Outcome == PhaseOutcome.BudgetExhausted;
                Add(
                    exhausted ? FindingCategories.BudgetExhausted : FindingCategories.GoalUnobservable,
                    FindingSeverity.Medium,
                    bot,
                    span.EndTick,
                    span.Index,
                    span.Kind,
                    location,
                    exhausted
                        ? $"{span.Kind} phase ran out of its step budget"
                        : $"{span.Kind} phase's goal could not be observed (its item was never listed)",
                    CommandAt(bot, span.EndTick));
            }

            if (report.Status == PlaytestRunStatus.BudgetExhausted)
                Add(FindingCategories.BudgetExhausted, FindingSeverity.Medium, RunLevelBot, report.TicksRun, null, null, None,
                    string.Create(CultureInfo.InvariantCulture, $"the run's step budget ({report.Scenario.MaxTicks}) ran out before every bot finished"), null);

            if (report.TickFaults > 0)
                Add(FindingCategories.TickFault, FindingSeverity.High, RunLevelBot, report.TicksRun, null, null, None,
                    string.Create(CultureInfo.InvariantCulture, $"{report.TickFaults} heartbeat tick fault(s) were logged"), null);

            // bandMismatch: a kill whose template band differs from its (leaf) phase's band.
            foreach (var (botId, bot) in trace.Bots)
            {
                var leaves = trace.Phases.Where(p => p.Bot == botId && !p.IsContainer).ToList();
                foreach (var kill in trace.Record.Facts.Where(f => f.Bot == botId && f.Kind == FactKind.Killed))
                {
                    var phase = leaves.LastOrDefault(p => p.Contains(kill.Tick));
                    if (!PlaytestTraceRules.IsBandMismatch(phase, kill))
                        continue;
                    Add(FindingCategories.BandMismatch, FindingSeverity.Low, bot, kill.Tick, phase!.Index, phase.Kind, kill.BlueprintId ?? None,
                        string.Create(CultureInfo.InvariantCulture,
                            $"killed {kill.BlueprintId} (T{kill.Tier}B{kill.Band}) during a T{phase.Tier}B{phase.Band} phase"),
                        CommandAt(bot, kill.Tick));
                }
            }

            var merged = raw
                .Select((f, order) => (Finding: f, Order: order))
                .GroupBy(x => x.Finding.Id, StringComparer.Ordinal)
                .Select(g =>
                {
                    var first = g.OrderBy(x => x.Finding.Tick).ThenBy(x => x.Order).First().Finding;
                    return first with { Occurrences = g.Count() };
                })
                .OrderBy(f => f.Tick)
                .ThenBy(f => f.Id, StringComparer.Ordinal)
                .ToList();

            return new PlaytestFindingsFile(PlaytestFindingsFile.CurrentSchemaVersion, Automated: true, report.Scenario.Name, seed, merged);
        }

        /// <summary>The phase's subject: its hunt target, its item, else its goal's item.</summary>
        private static string? Subject(WalkerPhase node) => node.Kind == WalkerPhaseKind.Repeat
            ? GoalLocation(node)
            : node.Target ?? node.Item ?? node.Goal?.Item;

        /// <summary>A <c>repeat</c>'s goal as a location: the goal kind, or the item id for <c>untilAffordable</c>; never the room.</summary>
        private static string GoalLocation(WalkerPhase node) => node.EffectiveGoal is { } goal
            ? goal.Kind switch
            {
                PhaseGoalKind.UntilAffordable => goal.Item ?? "untilAffordable",
                PhaseGoalKind.UntilImprovement => "untilImprovement",
                PhaseGoalKind.UntilCoin => "untilCoin",
                _ => "kills",
            }
            : None;

        private static string ExpectationName(StepExpectationKind kind) => char.ToLowerInvariant(kind.ToString()[0]) + kind.ToString()[1..];

        private static string Replay(PlaytestFindingsContext context, int seed)
        {
            var line = string.Create(CultureInfo.InvariantCulture,
                $"dotnet run --project Server -- playtest --scenario {context.ScenarioPath} --seed {seed}");
            return context.BotCopies > 1 ? string.Create(CultureInfo.InvariantCulture, $"{line} --bots {context.BotCopies}") : line;
        }
    }
}
