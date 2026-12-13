using System.Collections.Generic;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation
{
    /// <summary>
    /// A calibration batch's payload (balance-calibration) — the additive section
    /// <see cref="SimulationReport.Calibration"/> carries (schema stays 1). Produced by
    /// <see cref="Systems.CalibrationAnalysis.Analyze"/>; advisory only — nothing here is applied
    /// automatically (adoption is an explicit Standards-page edit).
    /// <para>
    /// Win rates are decisive win rates (draws excluded) of the measured side. Band-step figures are
    /// <see langword="null"/> when the yardstick was unmeasurable (no suggestions are made).
    /// <see cref="WeightNormalization"/> is the factor raw implied weights were scaled by so the
    /// tracked scores keep their configured sum (the band step) — <see langword="null"/> when it
    /// couldn't be computed, and then no weight is suggested.
    /// </para>
    /// </summary>
    public sealed record CalibrationResult(
        int Seed,
        int Iterations,
        PowerBand Anchor,
        int BandStep,
        double BaselineWinRate,
        CalibrationYardstick Yardstick,
        IReadOnlyList<CalibrationScoreRow> Scores,
        CalibrationSpacing? Spacing,
        CalibrationOffset Offset,
        IReadOnlyList<CalibrationItemRow> Items,
        CalibrationItemFraction ItemFraction,
        IReadOnlyList<PowerBand> OverriddenCells,
        double? WeightNormalization = null);

    /// <summary>
    /// The weight-independent yardstick: +<see cref="Points"/> on every tracked score, worth exactly
    /// <see cref="BandSteps"/> (<c>PowerBudgetTunables.UniformTrackedGainBandSteps</c>).
    /// <see cref="Measurable"/> is false when its win rate is outside [0.05, 0.95] or within noise of
    /// the baseline — the report then makes no weight or offset suggestions.
    /// </summary>
    public sealed record CalibrationYardstick(int Points, double BandSteps, double WinRate, bool Measurable);

    /// <summary>
    /// One weighted score's marginal: +<see cref="Delta"/> of <see cref="Score"/> on the anchor's
    /// reference vs the reference. <see cref="RawImpliedWeight"/> = <c>BandSteps × BandStep ÷ Delta</c>;
    /// <see cref="ImpliedWeight"/> is it × the result's <c>WeightNormalization</c> (the suggestion).
    /// A negative value is shown as measured (never clamped) and flagged.
    /// </summary>
    public sealed record CalibrationScoreRow(
        ScoreId Score,
        int ConfiguredWeight,
        int Delta,
        double WinRate,
        double? BandSteps,
        double? ImpliedWeight,
        double? Difference,
        bool NoMeasurableEffect,
        double? RawImpliedWeight = null);

    /// <summary>
    /// The reference-spacing readout (the honesty view): the next cell's reference vs the anchor's,
    /// measured in band steps beside the oracle's expectation (≈ 1.0 once weights are calibrated).
    /// </summary>
    public sealed record CalibrationSpacing(
        PowerBand From,
        PowerBand To,
        double WinRate,
        double? MeasuredBandSteps,
        double ExpectedBandSteps);

    /// <summary>One hunting-offset grid point: the reference vs itself lowered by <see cref="Points"/> on every tracked score (a gap of <see cref="GapBandSteps"/>).</summary>
    public sealed record CalibrationOffsetPoint(int Points, double GapBandSteps, double WinRate);

    /// <summary>
    /// The hunting-offset measurement: the gap <see cref="CrossingGap"/> (g*) at which the reference
    /// wins the in-cell rung's <see cref="Target"/>, and <see cref="SuggestedOffset"/> = g* + ½
    /// rounded to 0.05 (puts g* at the mob-cell midpoint, where the fitter places mobs).
    /// <see langword="null"/> when the grid never crosses the target or the yardstick is unmeasurable.
    /// <see cref="NonMonotonic"/> notes a grid whose win rate falls somewhere as the gap grows.
    /// </summary>
    public sealed record CalibrationOffset(
        double Target,
        IReadOnlyList<CalibrationOffsetPoint> Grid,
        double? CrossingGap,
        double? SuggestedOffset,
        double CurrentOffset,
        bool NonMonotonic);

    /// <summary>Item evidence (R10): the anchor's reference wearing the item, measured in band steps beside its contribution reading.</summary>
    public sealed record CalibrationItemRow(
        string BlueprintId,
        string Name,
        PowerBand? Cell,
        double WinRate,
        double? MeasuredBandSteps,
        double ReadingBandSteps,
        bool NoMeasurableEffect);

    /// <summary>
    /// The item-fraction check (R15, decision 22): the fraction gear's share of a band fixes
    /// (<see cref="Suggested"/>, <c>BalanceStandardsDefaults.GearShareOfBand</c>, weight-independent),
    /// the current one, and the measured <see cref="GearSet"/>, which is the cross-check (a single
    /// item's budget is below calibration's noise floor). <see cref="GearSet"/> is
    /// <see langword="null"/> when the scenario lists no item.
    /// </summary>
    public sealed record CalibrationItemFraction(double Current, double Suggested, CalibrationGearSet? GearSet);

    /// <summary>
    /// The gear-set evidence (gap slice 5d, decision 24): the anchor's reference wearing one listed
    /// item per slot (the first by id per slot), measured in band steps beside the set's summed
    /// contribution reading and its budget — the top of the anchor cell's rung for the slots it
    /// fills (<c>(k + 1) · fraction · SlotUnits ÷ TotalUnits</c> band steps, <c>k</c> the anchor's
    /// global band index).
    /// </summary>
    public sealed record CalibrationGearSet(
        IReadOnlyList<string> Items,
        double SlotUnits,
        double TotalUnits,
        double WinRate,
        double? MeasuredBandSteps,
        double ReadingBandSteps,
        double BudgetBandSteps,
        bool NoMeasurableEffect);
}
