using System;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Systems
{
    /// <summary>Default <see cref="IItemPowerReadoutSystem"/>. Pure: returns a result, writes nothing.</summary>
    public sealed class ItemPowerReadoutSystem : IItemPowerReadoutSystem
    {
        private readonly IPowerBudgetSystem _powerBudget;
        private readonly IItemPowerProjectionSystem _itemProjection;
        private readonly IBalanceStandardsRegistry _standards;

        public ItemPowerReadoutSystem(
            IPowerBudgetSystem powerBudget,
            IItemPowerProjectionSystem projection,
            IBalanceStandardsRegistry standards)
        {
            _powerBudget = powerBudget;
            _itemProjection = projection;
            _standards = standards;
        }

        public ItemPowerReadout Read(ItemTemplate template)
            => Compose(_itemProjection.Project(template), template.Tier, template.Band, _standards.GearBudget.Share(template.WornSlots));

        public ItemPowerReadout Read(ItemDataComponent component)
            => Compose(_itemProjection.Project(component), component.Tier, component.Band, _standards.GearBudget.Share(component.WornSlots));

        // share: the item's slot share of a full gear set (GearBudget, gap slice 5d) — its rung and
        // its authored cell's range are both priced by it.
        private ItemPowerReadout Compose(PowerSnapshot part, int authoredTier, int authoredBand, double share)
        {
            var contribution = _powerBudget.MeasureContribution(ContributionKind.Item, part, share);
            var computed = contribution.Cell;

            var drift = Math.Abs(
                _standards.Tunables.GlobalBandIndex(authoredTier, authoredBand) -
                _standards.Tunables.GlobalBandIndex(computed.Tier, computed.Band));

            return new ItemPowerReadout(
                contribution,
                authoredTier,
                authoredBand,
                ContributionRangeOrNull(authoredTier, authoredBand, share),
                // Authored band 0 is "unbanded", not "band zero" — no claim to compare against.
                DriftsFromAuthoredCell: authoredBand != 0 && drift > _standards.BandDriftTolerance);
        }

        /// <summary>
        /// The authored cell's item contribution range, or <c>null</c> when it has none. Band 0 is
        /// unbanded; an out-of-table tier/band is an authored value the oracle fails fast on, and a
        /// readout is a display, not a place to surface that as an exception.
        /// </summary>
        private PowerRange? ContributionRangeOrNull(int tier, int band, double share)
        {
            if (band == 0)
                return null;

            try
            {
                return _powerBudget.ContributionRange(ContributionKind.Item, tier, band, share);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }
    }
}
