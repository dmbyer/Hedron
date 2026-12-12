using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Systems
{
    /// <summary>
    /// The per-item power readout the ItemEditor and <c>power &lt;item&gt;</c> show: the item's
    /// <b>contribution</b> (its own weighted bonuses, no tier baseline, in power and band steps)
    /// and its item-ladder cell, beside the authored cell's contribution range and drift flag.
    /// </summary>
    /// <param name="Contribution">The item measured on the item contribution ladder.</param>
    /// <param name="AuthoredTier">The item's authored tier tag.</param>
    /// <param name="AuthoredBand">The item's authored band tag; <c>0</c> means unbanded.</param>
    /// <param name="AuthoredTargetRange">
    /// The authored cell's item contribution range — the "build toward" target — or <c>null</c>
    /// when the authored cell has none: band <c>0</c> (unbanded) or a tier/band outside the table.
    /// </param>
    /// <param name="DriftsFromAuthoredCell">
    /// <c>true</c> when the authored cell and the contribution cell are further apart (by
    /// <c>GlobalBandIndex</c> distance) than the standards document's band-drift tolerance — the
    /// rule <see cref="IBalanceAuditSystem"/>'s sweep applies. Always <c>false</c> when unbanded.
    /// </param>
    public sealed record ItemPowerReadout(
        ContributionReading Contribution,
        int AuthoredTier,
        int AuthoredBand,
        PowerRange? AuthoredTargetRange,
        bool DriftsFromAuthoredCell);

    /// <summary>
    /// Domain-tier (BalanceInspection) single-item readout — the item counterpart of
    /// <see cref="IMobPowerReadoutSystem"/>. Composes the shared <c>IItemPowerProjectionSystem</c>
    /// seam, the core-tier oracle's contribution measure (<c>MeasureContribution</c> /
    /// <c>ContributionRange</c>) and the standards registry's drift tolerance, so the ItemEditor
    /// and <c>power &lt;item&gt;</c> share one composition (INV-19) and the editor's drift
    /// arithmetic is testable outside Razor. An item is a part: it is never classified with
    /// <c>Classify(Estimate(item, tier))</c>. Pure: no write, no bus (INV-5).
    /// </summary>
    public interface IItemPowerReadoutSystem
    {
        /// <summary>Reads an authored template (design-time; the ItemEditor).</summary>
        ItemPowerReadout Read(ItemTemplate template);

        /// <summary>Reads a live in-world item's component (<c>power &lt;item&gt;</c>).</summary>
        ItemPowerReadout Read(ItemDataComponent component);
    }
}
