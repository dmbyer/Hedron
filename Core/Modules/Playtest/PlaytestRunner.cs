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
    /// Initiator: it alone reads the world's measurement surfaces (<c>Record</c>, <c>Probe</c>, <c>Info</c>)
    /// and never hands them to a policy (R4). Each call owns its world; concurrent runs never share one.
    /// </summary>
    public sealed class PlaytestRunner
    {
        private readonly PlaytestWorldFactory _worlds;
        private readonly IReadOnlyDictionary<string, IBotPolicy> _policies;
        private readonly IPlaytestMetricsSystem _metrics;
        private readonly IPlaytestGrader _grader;
        private readonly PlaytestReportBuilder _builder;

        public PlaytestRunner(
            PlaytestWorldFactory worlds,
            IEnumerable<IBotPolicy> policies,
            IPlaytestMetricsSystem metrics,
            IPlaytestGrader grader,
            PlaytestReportBuilder builder)
        {
            _worlds = worlds;
            _policies = policies.ToDictionary(p => p.PolicyId, StringComparer.Ordinal);
            _metrics = metrics;
            _grader = grader;
            _builder = builder;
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

        public async Task<PlaytestReport> RunAsync(
            PlaytestScenario scenario, IReadOnlyCollection<string> referencedIds, PlaytestRunOptions options, CancellationToken ct = default)
        {
            await using var world = await _worlds.CreateAsync(WorldOptions(scenario, options), ct).ConfigureAwait(false);
            var resolved = ProbeContent(world, scenario, referencedIds);

            if (scenario.Setup.Count > 0)
                await world.RunSetupAsync(scenario.Setup).ConfigureAwait(false);

            var bots = new List<BotRun>();
            foreach (var spec in scenario.Bots)
            {
                if (!_policies.TryGetValue(spec.PolicyId, out var policy))
                    throw new InvalidOperationException($"unknown policy id '{spec.PolicyId}'.");
                var id = await world.AddBotAsync(spec.Name).ConfigureAwait(false);
                bots.Add(new BotRun(id, spec.Name, policy.Start(new BotPolicyContext(spec, resolved))));
            }

            var phases = new List<PhaseSpan>();
            var expectations = new List<StepExpectationRecord>();
            var steps = 0;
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
            return _builder.Build(scenario, WorldLabel(options.ContentSourceDirectory), status, world.TickFaults, trace, measurements, verdicts);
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

            foreach (var phase in scenario.Bots.SelectMany(b => b.Plan?.Phases ?? Array.Empty<WalkerPhase>()))
            {
                Want(phase.Target, DefinitionKind.Mob);
                Want(phase.Item, DefinitionKind.Item);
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

        /// <summary>One bot's run and its open phase span.</summary>
        private sealed class BotRun
        {
            private PolicyPhase _phase = PolicyPhase.None;
            private long _start;
            private long _end;

            public BotRun(BotId id, string name, IBotPolicyRun run)
            {
                Id = id;
                Name = name;
                Run = run;
            }

            public BotId Id { get; }
            public string Name { get; }
            public IBotPolicyRun Run { get; }
            public bool Done { get; set; }

            /// <summary>Extends the open span to <paramref name="tick"/>, or closes it and opens the new phase's.</summary>
            public void Track(PolicyPhase phase, long tick, List<PhaseSpan> spans)
            {
                if (phase.Index == _phase.Index)
                {
                    _end = tick;
                    return;
                }
                Close(spans);
                _phase = phase;
                _start = tick;
                _end = tick;
            }

            public void Close(List<PhaseSpan> spans)
            {
                if (_phase.Index >= 0 && _phase.Kind is { } kind)
                    spans.Add(new PhaseSpan(Id, _phase.Index, kind, _phase.Tier, _phase.Band, _start, _end));
                _phase = PolicyPhase.None;
            }
        }
    }
}
