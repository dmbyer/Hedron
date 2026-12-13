using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.Authoring;
using Hedron.Core.Modules.Authoring.Systems;
using Hedron.Core.Modules.BalanceInspection.Systems;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <inheritdoc cref="ICalibrationItemSource"/>
    public sealed class CalibrationItemSource : ICalibrationItemSource
    {
        private readonly IContentDefinitionCatalog _catalog;
        private readonly IItemPowerProjectionSystem _itemProjection;
        private readonly IItemPowerReadoutSystem _itemReadout;

        public CalibrationItemSource(
            IContentDefinitionCatalog catalog,
            IItemPowerProjectionSystem itemProjection,
            IItemPowerReadoutSystem itemReadout)
        {
            _catalog = catalog;
            _itemProjection = itemProjection;
            _itemReadout = itemReadout;
        }

        public IReadOnlyList<string> ShopUpgradesAt(PowerBand cell)
        {
            var stocked = new HashSet<string>(StringComparer.Ordinal);
            foreach (var summary in _catalog.List(ContentKind.Mob))
            {
                if (_catalog.Load(ContentKind.Mob, summary.BlueprintId)?.Template is not MobTemplate { IsShop: true } shop)
                    continue;
                foreach (var row in shop.ShopBaseStock)
                {
                    if (!string.IsNullOrWhiteSpace(row.BlueprintId))
                        stocked.Add(row.BlueprintId);
                }
            }

            return stocked
                .Where(id => _catalog.Load(ContentKind.Item, id)?.Template is ItemTemplate item
                    && item.Band >= 1
                    && item.Tier == cell.Tier && item.Band == cell.Band
                    && item.StatBonuses.Any(bonus => bonus.Magnitude != 0))
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToList();
        }

        public CalibrationItem? Find(string itemBlueprintId)
        {
            if (_catalog.Load(ContentKind.Item, itemBlueprintId)?.Template is not ItemTemplate item)
                return null;

            var readout = _itemReadout.Read(item);
            return new CalibrationItem(
                item.BlueprintId,
                string.IsNullOrWhiteSpace(item.Name) ? item.BlueprintId : item.Name,
                item.Band >= 1 ? new PowerBand(item.Tier, item.Band) : null,
                _itemProjection.Project(item),
                readout.Contribution,
                item.WornSlots.ToList());
        }
    }
}
