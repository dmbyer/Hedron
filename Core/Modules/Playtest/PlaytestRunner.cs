using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// Runs a playtest scenario end to end (Post. 11): boot a world, probe the content the scenario
    /// names, run setup, add the bots, loop policies against steps, then grade and report. A harness
    /// Initiator: it alone reads the world's measurement surfaces (<c>Record</c>/<c>RecordSince</c>, <c>Probe</c>,
    /// <c>Info</c>, <c>SpawnStatus</c>, <c>RoomBlueprintId</c>) and never hands them to a policy (R4). After each
    /// step it judges every bot for stuck (A8), appends the <c>Stuck</c> harness fact and sends the walker the
    /// "end your phase" control. Each call owns its world; concurrent runs never share one.
    /// </summary>
    public sealed class PlaytestRunner
    {
        private readonly PlaytestWorldFactory _worlds;
        private readonly IReadOnlyDictionary<string, IBotPolicy> _policies;
        private readonly IPlaytestMetricsSystem _metrics;
        private readonly IPlaytestGrader _grader;
        private readonly PlaytestReportBuilder _builder;
        private readonly IPlaytestStuckDetector _detector;
        private readonly IPlaytestFindingsBuilder _findings;

        public PlaytestRunner(
            PlaytestWorldFactory worlds,
            IEnumerable<IBotPolicy> policies,
            IPlaytestMetricsSystem metrics,
            IPlaytestGrader grader,
            PlaytestReportBuilder builder,
            IPlaytestStuckDetector detector,
            IPlaytestFindingsBuilder findings)
        {
            _worlds = worlds;
            _policies = policies.ToDictionary(p => p.PolicyId, StringComparer.Ordinal);
            _metrics = metrics;
            _grader = grader;
            _builder = builder;
            _detector = detector;
            _findings = findings;
        }

        /// <summary>
        /// Boots the world and checks that every blueprint id the scenario names exists with the right kind,
        /// without running it. Throws <see cref="PlaytestScenarioContentException"/> listing every miss.
        /// </summary>
        public async Task ValidateAsync(PlaytestScenario scenario, IReadOnlyCollection<string> referencedIds, PlaytestRunOptions options, CancellationToken ct = default)
        {
            await using var world = await _worlds.CreateAsync(WorldOptions(scenario, options), ct).ConfigureAwait(false);
            ProbeContent(world, scenario, referencedIds);
        }

        /// <summary>Runs the scenario and returns its report.</summary>
        public async Task<PlaytestReport> RunAsync(
            PlaytestScenario scenario, IReadOnlyCollection<string> referencedIds, PlaytestRunOptions options, CancellationToken ct = default) =>
            (await RunCoreAsync(scenario, referencedIds, options, ct).ConfigureAwait(false)).Report;

        /// <summary>
        /// Runs the scenario and returns its report together with its findings (P14). The findings derive from the same
        /// report and trace, so a run's report equals <see cref="RunAsync"/>'s for the same scenario and seed.
        /// </summary>
        public async Task<PlaytestRunResult> RunWithFindingsAsync(
            PlaytestScenario scenario, IReadOnlyCollection<string> referencedIds, PlaytestRunOptions options, CancellationToken ct = default)
        {
            var (report, trace) = await RunCoreAsync(scenario, referencedIds, options, ct).ConfigureAwait(false);
            var context = new PlaytestFindingsContext(
                scenario, options.ScenarioDisplayPath ?? scenario.Name + ".yaml", options.BotCopies);
            return new PlaytestRunResult(report, _findings.Build(report, trace, context));
        }

        private async Task<(PlaytestReport Report, PlaytestRunTrace Trace)> RunCoreAsync(
            PlaytestScenario scenario, IReadOnlyCollection<string> referencedIds, PlaytestRunOptions options, CancellationToken ct)
        {
            await using var world = await _worlds.CreateAsync(WorldOptions(scenario, options), ct).ConfigureAwait(false);
            var resolved = ProbeContent(world, scenario, referencedIds);

            if (scenario.Setup.Count > 0)
                await world.RunSetupAsync(scenario.Setup).ConfigureAwait(false);

            // Policies get names only; the runner keeps the full probe (with room entity ids) for itself (decision S2).
            var policyView = resolved.ToDictionary(
                kv => kv.Key,
                kv => new PolicyDefinition(kv.Value.Kind, kv.Value.Name, kv.Value.Keyword, kv.Value.Tier, kv.Value.Band),
                StringComparer.Ordinal);

            var bots = new List<BotRun>();
            foreach (var spec in scenario.Bots)
            {
                if (!_policies.TryGetValue(spec.PolicyId, out var policy))
                    throw new InvalidOperationException($"unknown policy id '{spec.PolicyId}'.");
                var id = await world.AddBotAsync(spec.Name).ConfigureAwait(false);
                var nodes = spec.Plan is null
                    ? new Dictionary<int, WalkerPhase>()
                    : WalkerPlan.Flatten(WalkerPlan.AssignIndexes(spec.Plan.Phases)).ToDictionary(p => p.Index);
                bots.Add(new BotRun(
                    id,
                    spec.Name,
                    policy.Start(new BotPolicyContext(spec, policyView)),
                    nodes,
                    _detector.Start(world.Info.StartingRoomEntityId, world.Tick)));
            }

            var phases = new List<PhaseSpan>();
            var expectations = new List<StepExpectationRecord>();
            var steps = 0;
            var factCursor = 0;
            while (bots.Any(b => !b.Done) && steps < scenario.MaxTicks)
            {
                ct.ThrowIfCancellationRequested();
                var tick = world.Tick + 1;
                foreach (var bot in bots.Where(b => !b.Done))
                {
                    var decision = bot.Run.Next(world.Drain(bot.Id));
                    bot.Track(bot.Run.CurrentPhase, tick, phases);
                    switch (decision)
                    {
                        case BotDecision.Command command:
                            world.Enqueue(bot.Id, command.Line);
                            if (command.Expect is { } expect)
                                expectations.Add(new StepExpectationRecord(bot.Id, tick, bot.Run.CurrentPhase.Index, expect, RoomFor(expect, resolved)));
                            break;
                        case BotDecision.Done:
                            bot.Done = true;
                            break;
                    }
                }

                if (bots.All(b => b.Done))
                    break;
                await world.StepAsync().ConfigureAwait(false);
                steps++;

                // Judge stuck against every fact stamped up to this tick, so progress made at tick t is seen
                // before the verdict for t. A verdict ends the phase before any bot's next decision.
                var fresh = world.RecordSince(factCursor);
                factCursor += fresh.Count;
                foreach (var bot in bots.Where(b => !b.Done))
                    JudgeStuck(world, scenario, bot, fresh);
            }

            foreach (var bot in bots)
                bot.Close(phases);

            var status = bots.All(b => b.Done) ? PlaytestRunStatus.Completed : PlaytestRunStatus.BudgetExhausted;
            var trace = new PlaytestRunTrace(
                world.Record,
                bots.Select(b => (b.Id, b.Name)).ToList(),
                phases,
                expectations,
                world.Info,
                world.Tick);
            var measurements = _metrics.Compute(trace);
            var verdicts = _grader.Grade(measurements, world.Info.Expectations, scenario.Criteria);
            var report = _builder.Build(scenario, WorldLabel(options.ContentSourceDirectory), status, world.TickFaults, trace, measurements, verdicts);
            return (report, trace);
        }

        /// <summary>
        /// Folds the bot's new facts and judges it. On a verdict, appends one <c>Stuck</c> fact and ends the bot's
        /// current phase; the next phase starts on the bot's next decision (R10, R11).
        /// </summary>
        private void JudgeStuck(PlaytestWorld world, PlaytestScenario scenario, BotRun bot, IReadOnlyList<PlaytestFact> fresh)
        {
            var folded = _detector.Fold(bot.Stuck, fresh.Where(f => f.Bot == bot.Id));
            var phase = bot.Run.CurrentPhase;
            var (state, verdict) = _detector.Judge(
                folded,
                new StuckContext(world.Tick, phase.Kind, TargetRefilling(world, bot, folded, phase), scenario.StuckWindow));
            bot.Stuck = state;
            if (verdict is null)
                return;

            var room = state.CurrentRoom is { } roomEntity ? world.RoomBlueprintId(roomEntity) : null;
            world.AppendHarnessFact(new PlaytestFact(
                verdict.Tick,
                0,
                bot.Id,
                FactKind.Stuck,
                Amount: verdict.LastProgressTick,
                BlueprintId: room,
                Detail: phase.Kind?.ToString(),
                PhaseIndex: phase.Index));
            bot.Run.EndCurrentPhase(PhaseOutcome.Stuck);
            bot.Collect();
        }

        /// <summary>
        /// A hunt or seekDeath phase whose target is absent from the bot's room while that room's spawn slot for it is
        /// refilling is waiting, not stuck (R9). A room with no rule for the target is never exempt. The spawn read
        /// stays here: a policy never sees it.
        /// </summary>
        private static bool TargetRefilling(PlaytestWorld world, BotRun bot, StuckState state, PolicyPhase phase)
        {
            if (phase.Kind is not (WalkerPhaseKind.Hunt or WalkerPhaseKind.SeekDeath)
                || !bot.Nodes.TryGetValue(phase.Index, out var node)
                || node.Target is not { } target
                || state.CurrentRoom is not { } room)
                return false;

            var slots = world.SpawnStatus(room)
                .Where(s => string.Equals(s.BlueprintId, target, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return slots.Count > 0 && slots.All(s => s.Live == 0) && slots.Any(s => s.Refilling);
        }

        private static PlaytestWorldOptions WorldOptions(PlaytestScenario scenario, PlaytestRunOptions options) =>
            new(
                scenario.Seed,
                options.ContentSourceDirectory,
                scenario.Name,
                BaseConfiguration: options.BaseConfiguration,
                CommandsPerBotPerStep: 1,
                KeepScratch: options.KeepScratch,
                LoggerFactory: options.LoggerFactory,
                StandardsSourcePath: options.StandardsSourcePath);

        /// <summary>Probes every referenced id; a miss, or an id of the wrong kind for its use, is listed (Post. 3).</summary>
        private static IReadOnlyDictionary<string, DefinitionProbe> ProbeContent(
            PlaytestWorld world, PlaytestScenario scenario, IReadOnlyCollection<string> referencedIds)
        {
            var resolved = new Dictionary<string, DefinitionProbe>(StringComparer.Ordinal);
            var misses = new List<string>();
            foreach (var id in referencedIds)
            {
                var probe = world.Probe(id);
                if (!probe.Exists)
                    misses.Add($"'{id}' is not defined in this world.");
                else
                    resolved[id] = probe;
            }

            foreach (var phase in WalkerPlan.Flatten(scenario.Bots.SelectMany(b => b.Plan?.Phases ?? Array.Empty<WalkerPhase>())))
            {
                Want(phase.Target, DefinitionKind.Mob);
                Want(phase.Item, DefinitionKind.Item);
                Want(phase.Goal?.Item, DefinitionKind.Item);
                foreach (var step in phase.Steps)
                    Want(step.Expect.RoomId, DefinitionKind.Room);
            }

            if (misses.Count > 0)
                throw new PlaytestScenarioContentException(misses.Distinct().ToList());
            return resolved;

            // The plan's own ids are probed here too, so a caller's incomplete referencedIds can never
            // let a missing target, item or room through unflagged (Post. 3).
            void Want(string? id, DefinitionKind kind)
            {
                if (id is null)
                    return;
                if (!resolved.TryGetValue(id, out var probe))
                {
                    probe = world.Probe(id);
                    if (!probe.Exists)
                    {
                        misses.Add($"'{id}' is not defined in this world.");
                        return;
                    }
                    resolved[id] = probe;
                }
                if (probe.Kind != kind)
                    misses.Add($"'{id}' is a {probe.Kind.ToString().ToLowerInvariant()}, not a {kind.ToString().ToLowerInvariant()}.");
            }
        }

        private static uint? RoomFor(StepExpectation expect, IReadOnlyDictionary<string, DefinitionProbe> resolved) =>
            expect.Kind == StepExpectationKind.MovedTo && expect.RoomId is { } room && resolved.TryGetValue(room, out var probe)
                ? probe.RoomEntityId
                : null;

        private static string WorldLabel(string contentDirectory) =>
            Path.GetFileName(contentDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        /// <summary>One bot's run, its stuck state, and its open leaf and container phase spans.</summary>
        private sealed class BotRun
        {
            private readonly Dictionary<(int Index, int Visit), PhaseOutcome> _outcomes = new();
            private OpenSpan? _leaf;
            private OpenSpan? _container;

            public BotRun(BotId id, string name, IBotPolicyRun run, IReadOnlyDictionary<int, WalkerPhase> nodes, StuckState stuck)
            {
                Id = id;
                Name = name;
                Run = run;
                Nodes = nodes;
                Stuck = stuck;
            }

            public BotId Id { get; }
            public string Name { get; }
            public IBotPolicyRun Run { get; }
            public bool Done { get; set; }

            /// <summary>The bot's phase nodes by pre-order index (the runner's own copy, for targets).</summary>
            public IReadOnlyDictionary<int, WalkerPhase> Nodes { get; }

            public StuckState Stuck { get; set; }

            /// <summary>Takes the phase ends the policy has reported since the last call.</summary>
            public void Collect()
            {
                foreach (var end in Run.TakeEndedPhases())
                    _outcomes[(end.Index, end.Visit)] = end.Outcome;
            }

            /// <summary>
            /// Extends the open spans to <paramref name="tick"/>, or closes a span and opens the new one when its
            /// <c>(index, visit)</c> changes. A leaf phase has a leaf span; the <c>repeat</c> around it (or its own
            /// goal-check step) has a container span that runs from its first decision to its last.
            /// </summary>
            public void Track(PolicyPhase phase, long tick, List<PhaseSpan> spans)
            {
                Collect();
                SettleInterrupted(spans);
                var leafKey = phase.Index >= 0 && phase.Kind is { } leafKind && leafKind != WalkerPhaseKind.Repeat
                    ? (phase.Index, phase.Visit)
                    : ((int, int)?)null;
                var containerKey = phase.Index >= 0 && phase.Kind == WalkerPhaseKind.Repeat
                    ? (phase.Index, phase.Visit)
                    : phase.ContainerIndex >= 0 ? (phase.ContainerIndex, phase.ContainerVisit) : ((int, int)?)null;

                _leaf = Advance(_leaf, leafKey, phase.Kind, phase.Tier, phase.Band, tick, spans);
                _container = Advance(_container, containerKey, WalkerPhaseKind.Repeat, null, null, tick, spans);
            }

            /// <summary>
            /// A phase that was interrupted and then ended on resuming, without issuing a command, has no open span to
            /// carry that end: it replaces the outcome of the phase's interrupted span.
            /// </summary>
            private void SettleInterrupted(List<PhaseSpan> spans)
            {
                foreach (var (key, outcome) in _outcomes.ToList())
                {
                    if (IsOpen(_leaf, key) || IsOpen(_container, key))
                        continue;
                    var at = spans.FindLastIndex(s => s.Bot == Id && s.Index == key.Index && s.Visit == key.Visit);
                    if (at < 0 || spans[at].Outcome != PhaseOutcome.Interrupted)
                        continue;
                    spans[at] = spans[at] with { Outcome = outcome };
                    _outcomes.Remove(key);
                }

                static bool IsOpen(OpenSpan? open, (int Index, int Visit) key) =>
                    open is not null && open.Index == key.Index && open.Visit == key.Visit;
            }

            public void Close(List<PhaseSpan> spans)
            {
                Collect();
                SettleInterrupted(spans);
                _leaf = Advance(_leaf, null, null, null, null, 0, spans);
                _container = Advance(_container, null, null, null, null, 0, spans);
            }

            private OpenSpan? Advance(OpenSpan? open, (int Index, int Visit)? key, WalkerPhaseKind? kind, int? tier, int? band, long tick, List<PhaseSpan> spans)
            {
                if (open is not null && key is { } same && open.Index == same.Index && open.Visit == same.Visit)
                {
                    open.End = tick;
                    // A recovery that issued nothing leaves the span running: it was not interrupted after all.
                    if (_outcomes.TryGetValue(same, out var running) && running == PhaseOutcome.Interrupted)
                        _outcomes.Remove(same);
                    return open;
                }

                if (open is not null)
                {
                    // Taken, not read: a resumed phase's later span must not inherit this one's outcome.
                    var outcome = _outcomes.Remove((open.Index, open.Visit), out var found) ? found : PhaseOutcome.Unfinished;
                    spans.Add(new PhaseSpan(Id, open.Index, open.Kind, open.Tier, open.Band, open.Start, open.End, open.Visit, outcome));
                }

                return key is { } next && kind is { } nextKind
                    ? new OpenSpan(next.Index, next.Visit, nextKind, tier, band, tick)
                    : null;
            }

            private sealed class OpenSpan
            {
                public OpenSpan(int index, int visit, WalkerPhaseKind kind, int? tier, int? band, long start)
                {
                    Index = index;
                    Visit = visit;
                    Kind = kind;
                    Tier = tier;
                    Band = band;
                    Start = start;
                    End = start;
                }

                public int Index { get; }
                public int Visit { get; }
                public WalkerPhaseKind Kind { get; }
                public int? Tier { get; }
                public int? Band { get; }
                public long Start { get; }
                public long End { get; set; }
            }
        }
    }
}
