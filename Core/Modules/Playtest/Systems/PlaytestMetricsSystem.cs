using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hedron.Core.Commands;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Progression;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// Everything a playtest run produced that grading reads: the world's facts, the bots, the phase
    /// spans and step expectations the runner recorded, the world info and the steps run.
    /// </summary>
    public sealed record PlaytestRunTrace(
        PlaytestRecord Record,
        IReadOnlyList<(BotId Bot, string Name)> Bots,
        IReadOnlyList<PhaseSpan> Phases,
        IReadOnlyList<StepExpectationRecord> Expectations,
        PlaytestWorldInfo Info,
        long TicksRun);

    /// <summary>Derives each bot's metrics and achievements from a run's facts (Post. 7, 8). Pure.</summary>
    public interface IPlaytestMetricsSystem
    {
        IReadOnlyList<BotMeasurements> Compute(PlaytestRunTrace trace);
    }

    /// <summary>
    /// The pure metrics and achievements derivation. Times are game seconds (step ticks × the heartbeat
    /// interval); "per hour" divides by game hours (the run's for global metrics, the band's dwell time for
    /// per-band ones). A zero denominator gives <c>null</c> ("no data"), never <c>0</c>.
    /// </summary>
    public sealed class PlaytestMetricsSystem : IPlaytestMetricsSystem
    {
        public IReadOnlyList<BotMeasurements> Compute(PlaytestRunTrace trace)
        {
            var result = new List<BotMeasurements>();
            foreach (var (bot, name) in trace.Bots)
            {
                var facts = trace.Record.Facts.Where(f => f.Bot == bot).OrderBy(f => f.Seq).ToList();
                // Container (repeat) spans enclose leaf spans; phase lookups, band attribution and A1/A2/A6 read leaves only.
                var phases = trace.Phases.Where(p => p.Bot == bot && !p.IsContainer).OrderBy(p => p.StartTick).ThenBy(p => p.Index).ThenBy(p => p.Visit).ToList();
                var expectations = trace.Expectations.Where(e => e.Bot == bot).ToList();
                var bot1 = new BotFacts(facts, phases, expectations, trace.Info, trace.TicksRun);

                var warnings = new List<string>();
                var bands = BandValues(bot1, warnings);
                result.Add(new BotMeasurements(
                    bot,
                    name,
                    GlobalValues(bot1),
                    bands,
                    Achievements(bot1, bands),
                    warnings));
            }
            return result;
        }

        // ── global metrics ──

        private static IReadOnlyList<MetricValue> GlobalValues(BotFacts b)
        {
            var kills = b.Of(FactKind.Killed);
            var improvements = b.Of(FactKind.Improved);
            var firstKill = kills.FirstOrDefault();
            var firstImprovement = improvements.FirstOrDefault();
            var runHours = b.Hours(b.TicksRun);

            var values = new Dictionary<PlaytestMetricId, MetricValue>
            {
                [PlaytestMetricId.GameTimeToFirstKill] = Value(PlaytestMetricId.GameTimeToFirstKill, firstKill is null ? null : b.Seconds(firstKill.Tick)),
                [PlaytestMetricId.GameTimeToFirstImprovement] = Value(PlaytestMetricId.GameTimeToFirstImprovement, firstImprovement is null ? null : b.Seconds(firstImprovement.Tick)),
                [PlaytestMetricId.KillsToFirstImprovement] = Value(PlaytestMetricId.KillsToFirstImprovement,
                    firstImprovement is null ? null : kills.Count(k => k.Seq < firstImprovement.Seq)),
                [PlaytestMetricId.KillsPerImprovement] = Value(PlaytestMetricId.KillsPerImprovement, Ratio(kills.Count, improvements.Count)),
                [PlaytestMetricId.XpPerHour] = Value(PlaytestMetricId.XpPerHour, Ratio(b.Of(FactKind.XpAwarded).Sum(f => f.Amount ?? 0), runHours)),
                [PlaytestMetricId.DeathsPerHour] = Value(PlaytestMetricId.DeathsPerHour, Ratio(b.Of(FactKind.Died).Count, runHours)),
                [PlaytestMetricId.RecoveryTime] = Value(PlaytestMetricId.RecoveryTime, RecoverySeconds(b)),
                [PlaytestMetricId.CoinEarned] = Value(PlaytestMetricId.CoinEarned, CoinEarnedBefore(b, int.MaxValue)),
                [PlaytestMetricId.CoinSpent] = Value(PlaytestMetricId.CoinSpent, b.Of(FactKind.Bought).Sum(f => f.Amount ?? 0)),
                [PlaytestMetricId.CoinToFirstUpgrade] = Value(PlaytestMetricId.CoinToFirstUpgrade,
                    FirstUpgrade(b) is { } upgrade ? CoinEarnedBefore(b, upgrade.Seq) : null),
                [PlaytestMetricId.RoomsReached] = Value(PlaytestMetricId.RoomsReached, RoomsReached(b)),
                [PlaytestMetricId.FailedCommandRate] = Value(PlaytestMetricId.FailedCommandRate, FailedCommandRate(b)),
                [PlaytestMetricId.StuckEvents] = Value(PlaytestMetricId.StuckEvents, b.Of(FactKind.Stuck).Count),
            };

            return Enum.GetValues<PlaytestMetricId>().Where(PlaytestMetrics.IsGlobal).Select(id => values[id]).ToList();
        }

        private static double? RecoverySeconds(BotFacts b)
        {
            var recoveries = new List<double>();
            foreach (var respawn in b.Of(FactKind.Respawned))
            {
                var next = b.Facts.FirstOrDefault(f => f.Kind == FactKind.Engaged && f.Seq > respawn.Seq);
                if (next is not null)
                    recoveries.Add(b.Seconds(next.Tick - respawn.Tick));
            }
            return recoveries.Count == 0 ? null : recoveries.Average();
        }

        /// <summary>Coin awards plus sale proceeds appended before <paramref name="seq"/>.</summary>
        private static long CoinEarnedBefore(BotFacts b, int seq) =>
            b.Facts.Where(f => f.Seq < seq && (f.Kind == FactKind.Sold || f.Kind == FactKind.CoinAwarded)).Sum(f => f.Amount ?? 0);

        /// <summary>The first bought item that is equipped afterwards.</summary>
        private static PlaytestFact? FirstUpgrade(BotFacts b) =>
            b.Of(FactKind.Bought).FirstOrDefault(bought =>
                b.Facts.Any(f => f.Kind == FactKind.Equipped && f.ItemEntityId == bought.ItemEntityId && f.Seq > bought.Seq));

        private static int RoomsReached(BotFacts b)
        {
            var moves = b.Of(FactKind.Moved);
            var rooms = new HashSet<uint> { moves.Count > 0 ? moves[0].FromRoom!.Value : b.Info.StartingRoomEntityId };
            foreach (var move in moves)
                rooms.Add(move.ToRoom!.Value);
            return rooms.Count;
        }

        /// <summary>Commands whose outcome is not <c>Success</c>, or whose declared expectation went unmet, over all commands issued.</summary>
        private static double? FailedCommandRate(BotFacts b)
        {
            var commands = b.Of(FactKind.Command);
            if (commands.Count == 0)
                return null;
            var failed = commands.Count(c => c.Outcome != CommandOutcome.Success
                                             || b.Expectations.Any(e => e.Tick == c.Tick && !b.IsMet(e)));
            return (double)failed / commands.Count;
        }

        // ── per-band metrics ──

        private static IReadOnlyList<BandMetricValues> BandValues(BotFacts b, List<string> warnings)
        {
            var cells = new SortedSet<(int Tier, int Band)>();
            foreach (var span in b.Phases.Where(p => p.Tier is not null && p.Band is not null))
                cells.Add((span.Tier!.Value, span.Band!.Value));
            foreach (var f in b.Facts.Where(f => f.Kind is FactKind.Killed or FactKind.Considered && f.Tier is not null && f.Band is not null))
                cells.Add((f.Tier!.Value, f.Band!.Value));

            foreach (var kill in b.Of(FactKind.Killed))
            {
                var phase = b.PhaseAt(kill.Tick);
                if (phase?.Band is { } phaseBand && kill.Band is { } killBand && (phase.Tier != kill.Tier || phaseBand != killBand))
                    warnings.Add(string.Create(CultureInfo.InvariantCulture,
                        $"tick {kill.Tick}: killed {kill.BlueprintId} (T{kill.Tier}B{killBand}) during a T{phase.Tier}B{phaseBand} phase; fights/losses/deaths are attributed to the phase band."));
            }

            var result = new List<BandMetricValues>();
            foreach (var (tier, band) in cells)
            {
                var spans = b.Phases.Where(p => p.Tier == tier && p.Band == band).ToList();
                bool InBand(PlaytestFact f) => spans.Any(s => s.Contains(f.Tick));

                var fights = b.Of(FactKind.FightEnded).Count(InBand);
                var losses = b.Of(FactKind.FightEnded).Count(f => InBand(f) && f.Detail == "PlayerIncapacitated");
                var deaths = b.Of(FactKind.Died).Count(InBand);
                var kills = b.Of(FactKind.Killed).Count(f => f.Tier == tier && f.Band == band);
                var dwellHours = b.Hours(spans.Sum(s => s.Ticks));

                var values = new List<MetricValue>
                {
                    Value(PlaytestMetricId.Fights, fights),
                    Value(PlaytestMetricId.Kills, kills),
                    Value(PlaytestMetricId.Losses, losses),
                    Value(PlaytestMetricId.LossRate, Ratio(losses, fights)),
                    Value(PlaytestMetricId.Deaths, deaths),
                    Value(PlaytestMetricId.DeathsPerHour, Ratio(deaths, dwellHours)),
                };

                var labels = new List<RelativePowerLabel>();
                foreach (var considered in b.Of(FactKind.Considered).Where(f => f.Tier == tier && f.Band == band))
                {
                    if (Enum.TryParse<RelativePowerLabel>(considered.Detail, out var label) && !labels.Contains(label))
                        labels.Add(label);
                }

                result.Add(new BandMetricValues(tier, band, values, labels));
            }
            return result;
        }

        // ── achievements (A-criteria as-built definitions) ──

        private static IReadOnlyDictionary<AcceptanceCriterion, Achievement> Achievements(BotFacts b, IReadOnlyList<BandMetricValues> bands) =>
            new Dictionary<AcceptanceCriterion, Achievement>
            {
                [AcceptanceCriterion.A1] = A1(b),
                [AcceptanceCriterion.A2] = A2(b),
                [AcceptanceCriterion.A3] = b.Of(FactKind.Improved).Count > 0
                    ? Achievement.Yes($"first improvement at tick {b.Of(FactKind.Improved)[0].Tick}")
                    : Achievement.No("no improvement"),
                [AcceptanceCriterion.A4] = A4(b),
                [AcceptanceCriterion.A5] = A5(b),
                [AcceptanceCriterion.A6] = A6(b),
                [AcceptanceCriterion.A7] = A7(bands),
                [AcceptanceCriterion.A8] = A8(b),
            };

        private static Achievement A1(BotFacts b)
        {
            var onboard = b.Phases.Where(p => p.Kind == WalkerPhaseKind.Onboard).ToList();
            if (onboard.Count == 0)
                return Achievement.No("no onboard phase");

            var moves = b.Of(FactKind.Moved);
            if (moves.Count > 0 && moves[0].FromRoom != b.Info.StartingRoomEntityId)
                return Achievement.No("the first move did not start from the starting room");

            var indexes = onboard.Select(p => p.Index).ToHashSet();
            var unmet = b.Expectations.FirstOrDefault(e => indexes.Contains(e.PhaseIndex) && !b.IsMet(e));
            if (unmet is not null)
                return Achievement.No($"tick {unmet.Tick}: expected {unmet.Expect}, not met");

            var failed = b.Of(FactKind.Command).FirstOrDefault(c => onboard.Any(p => p.Contains(c.Tick)) && c.Outcome != CommandOutcome.Success);
            if (failed is not null)
                return Achievement.No($"tick {failed.Tick}: '{failed.Verb}' reported {failed.Outcome}");

            return Achievement.Yes("onboarding steps all met");
        }

        private static Achievement A2(BotFacts b)
        {
            foreach (var kill in b.Of(FactKind.Killed).Where(k => k.Band == 1))
            {
                var phase = b.PhaseAt(kill.Tick);
                if (phase is not { Kind: WalkerPhaseKind.Hunt, Band: 1 })
                    continue;
                // Same tick, in any append order: the kill's XP and coin are published by handlers that run
                // before the recorder (priority 95) on the same MobDiedEvent, so they are recorded first.
                var xp = b.Facts.Any(f => f.Kind == FactKind.XpAwarded && f.Tick == kill.Tick && f.Detail == nameof(XpSource.CombatKill));
                var coin = b.Facts.Any(f => f.Kind == FactKind.CoinAwarded && f.Tick == kill.Tick);
                if (xp && coin)
                    return Achievement.Yes($"tick {kill.Tick}: killed {kill.BlueprintId} with kill XP and coin");
            }
            return Achievement.No("no band-1 kill in a band-1 hunt phase followed by kill XP and coin in the same tick");
        }

        /// <summary>A8 (no no-progress loop): achieved iff the run recorded no stuck event for the bot. Room reachability is the static fixture test's.</summary>
        private static Achievement A8(BotFacts b)
        {
            var first = b.Of(FactKind.Stuck).FirstOrDefault();
            return first is null
                ? Achievement.Yes("no stuck events")
                : Achievement.No(string.Create(CultureInfo.InvariantCulture,
                    $"stuck at tick {first.Tick} in phase {first.PhaseIndex} ({first.Detail}); {b.Of(FactKind.Stuck).Count} stuck event(s)"));
        }

        private static Achievement A4(BotFacts b)
        {
            foreach (var bought in b.Of(FactKind.Bought))
            {
                if (CoinEarnedBefore(b, bought.Seq) < (bought.Amount ?? 0))
                    continue;
                if (b.Facts.Any(f => f.Kind == FactKind.Equipped && f.ItemEntityId == bought.ItemEntityId && f.Seq > bought.Seq))
                    return Achievement.Yes($"tick {bought.Tick}: bought with earned coin and equipped");
            }
            return b.Of(FactKind.Bought).Count == 0
                ? Achievement.No("nothing bought")
                : Achievement.No("no item bought with earned coin was then equipped");
        }

        private static Achievement A5(BotFacts b)
        {
            foreach (var picked in b.Of(FactKind.PickedUp))
            {
                var sold = b.Facts.FirstOrDefault(f => f.Kind == FactKind.Sold && f.ItemEntityId == picked.ItemEntityId && f.Seq > picked.Seq);
                if (sold is not null)
                    return Achievement.Yes($"tick {sold.Tick}: sold a found item for {sold.Amount}");
            }
            return Achievement.No("no found item was sold");
        }

        private static Achievement A6(BotFacts b)
        {
            Achievement? firstFailure = null;
            foreach (var died in b.Of(FactKind.Died))
            {
                if (b.PhaseAt(died.Tick) is not { Kind: WalkerPhaseKind.SeekDeath, Band: 3 })
                    continue;
                // Respawn is published inside the death's handling, by a handler that runs before the
                // recorder, so it is recorded first in the same tick: compare ticks, not append order.
                var respawned = b.Facts.FirstOrDefault(f => f.Kind == FactKind.Respawned && f.Tick >= died.Tick);
                // Any qualifying death that satisfies A6 achieves it; the first failure is reported otherwise.
                if (respawned is null)
                    firstFailure ??= Achievement.No("died in band 3 but never respawned");
                else if (respawned.ToRoom != b.Info.StartingRoomEntityId)
                    firstFailure ??= Achievement.No("respawned outside the starting room");
                else if (b.Facts.Any(f => f.Kind == FactKind.Engaged && f.Seq > respawned.Seq))
                    return Achievement.Yes($"tick {respawned.Tick}: respawned at the start and fought again");
                else
                    firstFailure ??= Achievement.No("no engagement after respawn");
            }
            return firstFailure ?? Achievement.No("no death during a band-3 seekDeath phase");
        }

        /// <summary>A7 compares bands 1–3 of tier 0 (the Phase 5 Field ladder).</summary>
        private static Achievement A7(IReadOnlyList<BandMetricValues> bands)
        {
            int[] LadderBands = { 1, 2, 3 };
            var ladder = LadderBands.Select(band => bands.FirstOrDefault(b => b.Tier == 0 && b.Band == band)).ToList();
            for (var i = 0; i < ladder.Count; i++)
            {
                if (ladder[i] is not { } cell || Get(cell, PlaytestMetricId.Fights) is not > 0)
                    return Achievement.No($"band {LadderBands[i]} has no fight");
                if (cell.ConsiderLabels.Count == 0)
                    return Achievement.No($"band {LadderBands[i]} has no consider");
            }

            var lossRates = ladder.Select(c => Get(c!, PlaytestMetricId.LossRate) ?? 0).ToList();
            if (!(lossRates[0] <= lossRates[1] && lossRates[1] <= lossRates[2] && lossRates[2] > lossRates[0]))
                return Achievement.No($"loss rate does not rise B1→B3 ({string.Join(" / ", lossRates.Select(r => r.ToString("0.###", CultureInfo.InvariantCulture)))})");

            var labels = ladder.Select(c => c!.ConsiderLabels.Max()).ToList();
            if (!(labels[0] <= labels[1] && labels[1] <= labels[2] && labels[2] > labels[0]))
                return Achievement.No($"consider labels do not rise B1→B3 ({string.Join(" / ", labels)})");

            return Achievement.Yes("loss rate and consider labels rise B1→B3");
        }

        // ── helpers ──

        private static double? Get(BandMetricValues cell, PlaytestMetricId id) => cell.Values.First(v => v.Id == id).Value;

        private static MetricValue Value(PlaytestMetricId id, double? value) => new(id, value);

        private static double? Ratio(double numerator, double denominator) => denominator > 0 ? numerator / denominator : null;

        /// <summary>One bot's slice of the trace, with the lookups every metric shares.</summary>
        private sealed class BotFacts
        {
            private readonly Dictionary<FactKind, List<PlaytestFact>> _byKind;

            public BotFacts(List<PlaytestFact> facts, List<PhaseSpan> phases, List<StepExpectationRecord> expectations, PlaytestWorldInfo info, long ticksRun)
            {
                Facts = facts;
                Phases = phases;
                Expectations = expectations;
                Info = info;
                TicksRun = ticksRun;
                _byKind = facts.GroupBy(f => f.Kind).ToDictionary(g => g.Key, g => g.ToList());
            }

            public List<PlaytestFact> Facts { get; }
            public List<PhaseSpan> Phases { get; }
            public List<StepExpectationRecord> Expectations { get; }
            public PlaytestWorldInfo Info { get; }
            public long TicksRun { get; }

            public IReadOnlyList<PlaytestFact> Of(FactKind kind) =>
                _byKind.TryGetValue(kind, out var list) ? list : (IReadOnlyList<PlaytestFact>)Array.Empty<PlaytestFact>();

            public double Seconds(long ticks) => ticks * Info.TickInterval.TotalSeconds;

            public double Hours(long ticks) => Seconds(ticks) / 3600.0;

            public PhaseSpan? PhaseAt(long tick) => Phases.LastOrDefault(p => p.Contains(tick));

            public bool IsMet(StepExpectationRecord e) => e.Expect.Kind switch
            {
                StepExpectationKind.Succeeded => Facts.Any(f => f.Kind == FactKind.Command && f.Tick == e.Tick && f.Outcome == CommandOutcome.Success),
                StepExpectationKind.Moved => Facts.Any(f => f.Kind == FactKind.Moved && f.Tick == e.Tick),
                StepExpectationKind.MovedTo => e.RoomEntityId is { } room && Facts.Any(f => f.Kind == FactKind.Moved && f.Tick == e.Tick && f.ToRoom == room),
                _ => false,
            };
        }
    }
}
