using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>What a <see cref="CalibrationMatchup"/> measures.</summary>
    public enum CalibrationMatchupKind
    {
        Baseline,
        Yardstick,
        Marginal,
        Spacing,
        OffsetGrid,
        Item,
        GearSet,
    }

    /// <summary>
    /// An item the calibration measures, resolved once: its projected part, its current
    /// contribution reading (the oracle's estimate the measurement is compared against), and the
    /// slots it occupies (the gear set picks one item per slot).
    /// </summary>
    public sealed record CalibrationItem(
        string BlueprintId,
        string Name,
        PowerBand? Cell,
        PowerSnapshot Part,
        ContributionReading Reading,
        IReadOnlyList<WornSlot> Slots);

    /// <summary>
    /// One inline-vs-inline batch of a calibration plan. The <b>challenger</b> (side A) is the side
    /// whose decisive win rate is measured; the opponent (side B) is the anchor's reference, or —
    /// for <see cref="CalibrationMatchupKind.OffsetGrid"/> — the reference lowered along the tracked
    /// scores. Every matchup runs on the scenario seed (common random numbers).
    /// </summary>
    public sealed record CalibrationMatchup(
        CalibrationMatchupKind Kind,
        string Label,
        IReadOnlyDictionary<ScoreId, int> Challenger,
        int ChallengerTier,
        IReadOnlyDictionary<ScoreId, int> Opponent,
        int OpponentTier,
        ScoreId? Score = null,
        int Delta = 0,
        double GapBandSteps = 0.0,
        double ExpectedBandSteps = 0.0,
        PowerBand? SpacingTo = null,
        CalibrationItem? Item = null,
        IReadOnlyList<CalibrationItem>? SetItems = null,
        double SetSlotUnits = 0.0)
    {
        /// <summary>The opponent stands for a hunted mob (it carries no ability kit), not a character.</summary>
        public bool OpponentIsMob => Kind == CalibrationMatchupKind.OffsetGrid;
    }

    /// <summary>
    /// Pure planning for a <see cref="ScenarioKind.Calibration"/> scenario (balance-calibration). From
    /// the anchor's resolved reference <c>R</c> (the registry's override, else derived) it builds, in
    /// order: the baseline (<c>R</c> vs <c>R</c>), the yardstick (<c>R + d</c> on every tracked score),
    /// one marginal per weighted score (excluding the <c>*Current</c> pools), the reference spacing
    /// (next cell's reference vs <c>R</c>; omitted at the top cell), the hunting-offset grid
    /// (<c>R</c> vs <c>R − k</c> on every tracked score, clamped ≥ 1, distinct <c>k</c>), one
    /// matchup per listed item (<c>R</c> wearing it), and — when any item is listed — the gear set
    /// (<c>R</c> wearing one listed item per slot, first by id; its budget in
    /// <see cref="CalibrationMatchup.ExpectedBandSteps"/>). Band-step sizes come from
    /// <see cref="PowerBudgetTunables.UniformTrackedGainBandSteps"/> — never a local division by bands
    /// per tier. No I/O; the caller supplies item resolution.
    /// </summary>
    public static class CalibrationPlanner
    {
        public static IReadOnlyList<CalibrationMatchup> Plan(
            ScenarioDefinition scenario,
            IBalanceStandardsRegistry registry,
            Func<string, CalibrationItem?> itemLookup)
        {
            var plan = PlanWithoutItems(scenario, registry, out var reference, out var anchor);
            var items = new List<CalibrationItem>();
            foreach (var itemId in Settings(scenario).Items)
            {
                var item = itemLookup(itemId)
                    ?? throw new InvalidOperationException($"calibration item '{itemId}' is not an item template.");
                items.Add(item);
                plan.Add(new CalibrationMatchup(
                    CalibrationMatchupKind.Item, $"wearing {itemId}",
                    ReferenceComposition.Wearing(reference, item.Part.Scores), anchor.Tier, reference, anchor.Tier,
                    Item: item));
            }

            if (items.Count > 0)
                plan.Add(GearSetMatchup(items, reference, anchor, registry));

            return plan;
        }

        /// <summary>
        /// The gear-set matchup: <c>R</c> wearing one item per slot — items in ordinal id order, each
        /// taken when none of its slots is filled yet (an item with no slot is skipped). Its budget
        /// is the anchor cell's rung top for the filled slots:
        /// <c>(k + 1) · LadderRung(Item) · GearBudget.Share(slots) ÷ BandStep</c> band steps
        /// (= <c>(k + 1) · ContributionLadder[Item] · units ÷ TotalUnits</c>).
        /// </summary>
        public static CalibrationMatchup GearSetMatchup(
            IReadOnlyList<CalibrationItem> items,
            IReadOnlyDictionary<ScoreId, int> reference,
            PowerBand anchor,
            IBalanceStandardsRegistry registry)
        {
            var filled = new HashSet<WornSlot>();
            var set = new List<CalibrationItem>();
            foreach (var item in items.OrderBy(i => i.BlueprintId, StringComparer.Ordinal))
            {
                if (item.Slots.Count == 0 || item.Slots.Any(filled.Contains))
                    continue;
                set.Add(item);
                filled.UnionWith(item.Slots);
            }

            var wearing = reference;
            foreach (var item in set)
                wearing = ReferenceComposition.Wearing(wearing, item.Part.Scores);

            var tunables = registry.Tunables;
            var units = registry.GearBudget.Units(filled);
            var k = tunables.GlobalBandIndex(anchor.Tier, anchor.Band);
            // The set's share comes from GearBudget (its one home, INV-19) and its rung from the
            // oracle's LadderRung (which refuses a missing or invalid fraction). An empty set has
            // no budget — Share treats "no units" as a whole item, which a set of nothing is not.
            var budget = set.Count == 0
                ? 0.0
                : (k + 1) * PowerBudgetMath.LadderRung(tunables, ContributionKind.Item)
                    * registry.GearBudget.Share(filled) / tunables.BandStep();

            return new CalibrationMatchup(
                CalibrationMatchupKind.GearSet, $"gear set ({set.Count} item(s))",
                wearing, anchor.Tier, reference, anchor.Tier,
                ExpectedBandSteps: budget, SetItems: set, SetSlotUnits: units);
        }

        /// <summary>
        /// The plan's matchup count without resolving any item (the progress total
        /// <see cref="ISimulationRunner.PlannedRuns"/> needs at enqueue time) — the same structure
        /// <see cref="Plan"/> builds, plus one per listed item and the gear set when any is listed.
        /// </summary>
        public static int Count(ScenarioDefinition scenario, IBalanceStandardsRegistry registry)
        {
            var listed = Settings(scenario).Items.Count;
            return PlanWithoutItems(scenario, registry, out _, out _).Count + listed + (listed > 0 ? 1 : 0);
        }

        private static CalibrationSettings Settings(ScenarioDefinition scenario) =>
            scenario.Calibration
                ?? throw new InvalidOperationException("calibration scenario has no 'calibration' section (should have failed ISimScenarioStore.Validate).");

        private static List<CalibrationMatchup> PlanWithoutItems(
            ScenarioDefinition scenario,
            IBalanceStandardsRegistry registry,
            out IReadOnlyDictionary<ScoreId, int> reference,
            out PowerBand anchor)
        {
            var settings = Settings(scenario);
            anchor = Anchor(scenario);
            var tunables = registry.Tunables;
            reference = registry.ReferenceSnapshot(anchor.Tier, anchor.Band).Scores;

            var plan = new List<CalibrationMatchup>
            {
                new(CalibrationMatchupKind.Baseline, "baseline", reference, anchor.Tier, reference, anchor.Tier),
            };

            var d = YardstickPoints(tunables);
            plan.Add(new CalibrationMatchup(
                CalibrationMatchupKind.Yardstick, $"yardstick +{d} tracked",
                Shift(reference, tunables.TrackedScores, d), anchor.Tier, reference, anchor.Tier,
                Delta: d, GapBandSteps: tunables.UniformTrackedGainBandSteps(d)));

            foreach (var score in MeasuredScores(tunables, reference))
            {
                var delta = MarginalDelta(tunables, score, settings.MarginalBandSteps);
                plan.Add(new CalibrationMatchup(
                    CalibrationMatchupKind.Marginal, $"{score} +{delta}",
                    Shift(reference, new[] { score }, delta), anchor.Tier, reference, anchor.Tier,
                    Score: score, Delta: delta));
            }

            var anchorIndex = tunables.GlobalBandIndex(anchor.Tier, anchor.Band);
            if (anchorIndex < tunables.GlobalBandIndex(tunables.MaxTier, tunables.BandsPerTier))
            {
                var next = tunables.CellAt(anchorIndex + 1);
                var nextReference = registry.ReferenceSnapshot(next.Tier, next.Band);
                var expected = PowerBudgetMath.BandSteps(
                    tunables,
                    PowerBudgetMath.Estimate(tunables, nextReference, next.Tier)
                        - PowerBudgetMath.Estimate(tunables, new PowerSnapshot(reference), anchor.Tier));
                plan.Add(new CalibrationMatchup(
                    CalibrationMatchupKind.Spacing, $"spacing ({anchor.Tier},{anchor.Band})→({next.Tier},{next.Band})",
                    nextReference.Scores, next.Tier, reference, anchor.Tier,
                    ExpectedBandSteps: expected, SpacingTo: next));
            }

            foreach (var k in GridPoints(tunables, settings))
            {
                plan.Add(new CalibrationMatchup(
                    CalibrationMatchupKind.OffsetGrid, $"offset −{k} tracked",
                    reference, anchor.Tier, Shift(reference, tunables.TrackedScores, -k), anchor.Tier,
                    Delta: k, GapBandSteps: tunables.UniformTrackedGainBandSteps(k)));
            }

            return plan;
        }

        /// <summary>The anchor cell: the scenario's single <see cref="CombatantSourceKind.ReferenceBuild"/> combatant.</summary>
        public static PowerBand Anchor(ScenarioDefinition scenario)
        {
            var spec = scenario.Sides[0].Combatants[0];
            return new PowerBand(
                spec.Tier ?? throw new InvalidOperationException("calibration anchor requires tier."),
                spec.Band ?? throw new InvalidOperationException("calibration anchor requires band."));
        }

        /// <summary>
        /// The whole number of points <c>d ≥ 1</c> whose uniform tracked gain is closest to one band
        /// step (3 at the defaults, worth exactly 0.90 steps). Ties go to the smaller <c>d</c>.
        /// </summary>
        public static int YardstickPoints(PowerBudgetTunables tunables)
        {
            var perPoint = tunables.UniformTrackedGainBandSteps(1);
            if (perPoint <= 0)
                return 1;
            var candidate = Math.Max(1, (int)Math.Floor(1.0 / perPoint));
            return Math.Abs(tunables.UniformTrackedGainBandSteps(candidate + 1) - 1.0)
                < Math.Abs(tunables.UniformTrackedGainBandSteps(candidate) - 1.0)
                ? candidate + 1
                : candidate;
        }

        /// <summary>
        /// Δ for a score: <c>max(1, round-half-away(marginalBandSteps × BandStep ÷ max(w, 1)))</c> —
        /// about half a band step at its configured weight; a weight-0 score gets half a step's worth of raw points.
        /// </summary>
        public static int MarginalDelta(PowerBudgetTunables tunables, ScoreId score, double marginalBandSteps)
        {
            var weight = tunables.Weights.TryGetValue(score, out var w) ? w : 0;
            var raw = marginalBandSteps * tunables.BandStep() / Math.Max(weight, 1);
            return Math.Max(1, (int)Math.Round(raw, MidpointRounding.AwayFromZero));
        }

        /// <summary>
        /// The calibrated rows: every weighted score except the <c>*Current</c> pools (<c>Materialize</c>
        /// fills current = max), in <see cref="ScoreId"/> order. A score the reference snapshot doesn't
        /// carry is not measured (its materialized value would be a fallback, not the reference's).
        /// </summary>
        public static IReadOnlyList<ScoreId> MeasuredScores(PowerBudgetTunables tunables, IReadOnlyDictionary<ScoreId, int> reference) =>
            tunables.Weights.Keys
                .Where(score => !score.ToString().EndsWith("Current", StringComparison.Ordinal))
                .Where(reference.ContainsKey)
                .OrderBy(score => score)
                .ToList();

        /// <summary>
        /// The offset grid's distinct whole-point losses <c>k ≥ 1</c>: each grid gap
        /// <c>step, 2·step … max</c> rounded to the nearest whole point of uniform tracked loss.
        /// </summary>
        public static IReadOnlyList<int> GridPoints(PowerBudgetTunables tunables, CalibrationSettings settings)
        {
            var perPoint = tunables.UniformTrackedGainBandSteps(1);
            var points = new List<int>();
            if (perPoint <= 0 || settings.OffsetGridStep <= 0)
                return points;

            var count = (int)Math.Floor(settings.OffsetGridMax / settings.OffsetGridStep + 1e-9);
            for (var i = 1; i <= count; i++)
            {
                var k = (int)Math.Round(i * settings.OffsetGridStep / perPoint, MidpointRounding.AwayFromZero);
                if (k >= 1 && !points.Contains(k))
                    points.Add(k);
            }
            return points;
        }

        private static IReadOnlyDictionary<ScoreId, int> Shift(
            IReadOnlyDictionary<ScoreId, int> reference, IEnumerable<ScoreId> scores, int amount)
        {
            var result = new Dictionary<ScoreId, int>(reference);
            foreach (var score in scores)
            {
                var value = result.TryGetValue(score, out var existing) ? existing : 0;
                result[score] = Math.Max(1, value + amount);
            }
            return result;
        }
    }
}
