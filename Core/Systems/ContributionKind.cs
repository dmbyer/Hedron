namespace Hedron.Core.Systems
{
    /// <summary>
    /// The kind of <em>part</em> the power oracle measures as a contribution (the power it adds to
    /// a build, with no tier baseline) rather than as a whole stat block. A plain-data key, never a
    /// domain type (INV-2, snapshot-only): each kind has its own ladder fraction in
    /// <see cref="PowerBudgetTunables.ContributionLadder"/>. A new kind (e.g. an ability's
    /// estimated contribution) is a new member plus a ladder default — no oracle code changes.
    /// </summary>
    public enum ContributionKind
    {
        /// <summary>An item's own stat bonuses (gear).</summary>
        Item,
    }
}
