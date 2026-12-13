using System.Collections.Generic;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>
    /// Calibration's view of item content (balance-calibration): which shop upgrades sit at a cell,
    /// and one item's projected part plus its current contribution reading. Reads the
    /// <b>last-saved</b> content through the authoring catalog (the editors' own load path), so the
    /// CLI and the Standards page measure the same items (R8 parity).
    /// </summary>
    public interface ICalibrationItemSource
    {
        /// <summary>
        /// Every item listed in any shop mob template's base stock that carries stat bonuses and is
        /// authored at <paramref name="cell"/> (unbanded items excluded), distinct, ordinal-sorted.
        /// </summary>
        IReadOnlyList<string> ShopUpgradesAt(PowerBand cell);

        /// <summary>The item's projected part and contribution reading, or <see langword="null"/> when the id isn't an item template.</summary>
        CalibrationItem? Find(string itemBlueprintId);
    }
}
