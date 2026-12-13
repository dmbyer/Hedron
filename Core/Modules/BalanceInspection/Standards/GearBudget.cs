using System;
using System.Collections.Generic;
using System.Linq;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// The gear budget's slot weighting (gap slice 5d, decision 24): how many <b>slot units</b> each
    /// <see cref="WornSlot"/> carries, and so what share of a full gear set's contribution one item
    /// may claim. The one home that turns an item's worn slots into the <c>share</c>
    /// <see cref="Hedron.Core.Systems.IPowerBudgetSystem.MeasureContribution"/> and
    /// <see cref="Hedron.Core.Systems.IPowerBudgetSystem.ContributionRange"/> take (INV-19). Immutable; built
    /// from the standards document's <see cref="BalanceStandardsDocument.GearSlotUnits"/>.
    /// </summary>
    public sealed class GearBudget
    {
        /// <summary>Units per slot. Every <see cref="WornSlot"/> is present (a document merges sparsely over the defaults).</summary>
        public IReadOnlyDictionary<WornSlot, double> SlotUnits { get; }

        /// <summary>A full set's units: the sum over every slot (8 at the defaults).</summary>
        public double TotalUnits { get; }

        public GearBudget(IReadOnlyDictionary<WornSlot, double> slotUnits)
        {
            SlotUnits = slotUnits;
            TotalUnits = Tidy(slotUnits.Values.Sum());
        }

        /// <summary>The units an item occupying <paramref name="slots"/> carries: each distinct slot counted once; a slot missing from the table counts 0.</summary>
        public double Units(IEnumerable<WornSlot>? slots)
            => slots is null
                ? 0.0
                : Tidy(slots.Distinct().Sum(slot => SlotUnits.TryGetValue(slot, out var units) ? units : 0.0));

        /// <summary>
        /// The item's share of a full set: its <see cref="Units"/> ÷ <see cref="TotalUnits"/>. An
        /// item with no worn slot (or slots carrying no units) has no slot to price it by and reads
        /// on the full-set rung — share <c>1</c>, the pre-budget behavior.
        /// </summary>
        public double Share(IEnumerable<WornSlot>? slots)
        {
            var units = Units(slots);
            return units > 0 && TotalUnits > 0 ? Math.Min(1.0, Math.Round(units / TotalUnits, 12)) : 1.0;
        }

        // Unit tables are authored in decimals (0.1, 0.5): summing them in binary floating point
        // leaves noise (0.1 × 5 ≠ 0.5) that would push a rung like 2/8 × 20 = 5 just past an
        // integer and widen its range by one. Units are designer-scale numbers; 9 places is exact.
        private static double Tidy(double units) => Math.Round(units, 9);
    }
}
