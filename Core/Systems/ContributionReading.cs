namespace Hedron.Core.Systems
{
    /// <summary>
    /// Result of <see cref="IPowerBudgetSystem.MeasureContribution"/>: a part's contribution
    /// <paramref name="Power"/> (its own weighted sum, no tier baseline), the same value expressed
    /// in <paramref name="BandSteps"/> (<c>Power / BandStep()</c>, the shared yardstick across
    /// stats, gear and abilities), and the contribution-ladder <paramref name="Cell"/> it lands in.
    /// </summary>
    public readonly record struct ContributionReading(int Power, double BandSteps, PowerBand Cell);
}
