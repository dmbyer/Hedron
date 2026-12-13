namespace Hedron.Core.Systems
{
    /// <summary>
    /// Core-tier (INV-2), generic power-budget oracle. Takes a <see cref="PowerSnapshot"/> —
    /// never an entity id — so the same one function serves every consumer (INV-19): the
    /// in-game <c>power</c>/<c>powerband</c> inspectors, the Blazor editor readout, and the
    /// relative-power read (<c>IRelativePowerSystem</c>) that <c>power</c>, <c>consider</c> and
    /// anti-grind share. Pure, deterministic math (INV-26: no
    /// <see cref="IRandom"/>/<see cref="IClock"/> seam needed — no chance, no wall-clock).
    /// </summary>
    public interface IPowerBudgetSystem
    {
        /// <summary>
        /// Weighted sum over <paramref name="snapshot"/> per <see cref="PowerBudgetTunables.Weights"/>,
        /// plus (when <paramref name="tier"/> is positive) the tier baseline contribution for each
        /// of <see cref="PowerBudgetTunables.TrackedScores"/> (mirrors the Ascension tier baseline).
        /// <paramref name="tier"/> of 0 (the default) adds nothing.
        /// </summary>
        int Estimate(PowerSnapshot snapshot, int tier = 0);

        /// <summary>
        /// Classifies a power scalar into a <see cref="PowerBand"/> cell: <c>Tier</c> is the highest
        /// tier (0&#8211;<see cref="PowerBudgetTunables.MaxTier"/>) whose <see cref="BandAnchor"/> is
        /// at or below <paramref name="power"/> (falling back to tier 0 for a power below every
        /// anchor — the shipped tier-boundary hysteresis, retained). <c>Band</c> (1&#8211;3) then
        /// buckets the position within that tier's power span into thirds (low/mid/high); a power
        /// still in the tier-boundary overlap (below the tier's own reference power) floors to band 1.
        /// Computed <c>Band</c> is never 0 &#8212; that value is exclusively the authored "unbanded" tag.
        /// <paramref name="scale"/> is <b>required</b>: a whole is read on its own scale —
        /// <c>Classify(p, s) == Classify(p + ScaleShift(s), Character)</c>. Mobs pass
        /// <see cref="PowerScale.Mob"/>; characters (players, reference builds) pass
        /// <see cref="PowerScale.Character"/>.
        /// </summary>
        PowerBand Classify(int power, PowerScale scale);

        /// <summary>
        /// Inverts a <see cref="PowerBand"/> cell to its target power window — the near-free
        /// reflection of the anchor table used for forward design (author toward this range) and
        /// the drift audit. Within a tier the three bands partition the tier's span (no overlap);
        /// band 3's <see cref="PowerRange.MaxPower"/> abuts the next tier's band-1
        /// <see cref="PowerRange.MinPower"/>. Throws <see cref="System.ArgumentOutOfRangeException"/>
        /// for a <paramref name="tier"/> outside <c>[0, MaxTier]</c> or a <paramref name="band"/>
        /// outside <c>[1, BandsPerTier]</c> (fail-fast — never a reverse-engineered stat block).
        /// On <paramref name="scale"/> (required) both bounds are the character window's, lowered by
        /// <c>ScaleShift(scale)</c>.
        /// </summary>
        PowerRange TargetRange(int tier, int band, PowerScale scale);

        /// <summary>
        /// A power value in band steps (<c>power / BandStep()</c>) — facade over
        /// <see cref="PowerBudgetMath.BandSteps"/>. The relative-power read's band-step distance uses it.
        /// </summary>
        double BandSteps(int power);

        /// <summary>
        /// <paramref name="scale"/>'s offset in band steps (<see cref="PowerBudgetTunables.ScaleOffsets"/>).
        /// The <c>consider</c> labels read the hunting offset (<see cref="PowerScale.Mob"/>) here, so
        /// it has one home. Throws <see cref="System.ArgumentOutOfRangeException"/> for a scale
        /// missing from the map.
        /// </summary>
        double ScaleOffset(PowerScale scale);

        /// <summary>
        /// The lower power anchor for <paramref name="tier"/>: the reference base build's power at
        /// that tier, minus <see cref="PowerBudgetTunables.BandSpan"/> (the deliberate overlap so a
        /// maxed lower-tier build can reach into the next band before formally ascending).
        /// </summary>
        int BandAnchor(int tier);

        /// <summary>
        /// Measures a <em>part</em> (an item's own bonuses; later an ability's estimated
        /// contribution) as a <b>contribution</b>: the power it adds to a build. <c>Power</c> is the
        /// part's weighted sum with <b>no tier baseline</b> (equal to <c>Estimate(part, 0)</c>);
        /// <c>BandSteps</c> is <c>Power / BandStep()</c>; <c>Cell</c> is the
        /// <paramref name="kind"/>'s contribution-ladder cell, clamped to (0, 1) below zero and to
        /// (<c>MaxTier</c>, <c>BandsPerTier</c>) past the top rung. Takes no tier by design — never
        /// classify a part with <c>Classify(Estimate(part, tier))</c> (the whole-character scale).
        /// <paramref name="share"/> is the part's share of its kind's whole budget — an item's slot
        /// units over a full set's (<c>GearBudget.Share</c>, gap slice 5d), <c>1</c> for a kind
        /// without slots — and scales the rung the part is classified on. Required, so every caller
        /// states it. Throws <see cref="System.ArgumentOutOfRangeException"/> for a kind missing from
        /// the ladder, a non-positive rung, or a share that is not a positive finite number.
        /// </summary>
        ContributionReading MeasureContribution(ContributionKind kind, PowerSnapshot part, double share);

        /// <summary>
        /// Inverts a cell to its <paramref name="kind"/> contribution range — the "build toward"
        /// target for a part authored at (<paramref name="tier"/>, <paramref name="band"/>).
        /// Half-open; <c>MaxPower</c> is the next cell's <c>MinPower</c>; every integer power in the
        /// range classifies back into the cell. <paramref name="share"/> as in
        /// <see cref="MeasureContribution"/>. Throws
        /// <see cref="System.ArgumentOutOfRangeException"/> for an out-of-table cell, a kind missing
        /// from the ladder, a non-positive rung, or a share that is not a positive finite number.
        /// </summary>
        PowerRange ContributionRange(ContributionKind kind, int tier, int band, double share);
    }
}
