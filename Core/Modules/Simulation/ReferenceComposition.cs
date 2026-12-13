using System.Collections.Generic;
using Hedron.Core.Modules.Stats;

namespace Hedron.Core.Modules.Simulation
{
    /// <summary>
    /// "A reference character wearing a part": the per-score sum of a reference snapshot's scores
    /// and a part's projected scores (an item's bonuses). One home (INV-19) for the composition the
    /// editor's "Simulate vs reference" item prefill and calibration's item evidence both use —
    /// no weight, band or verdict math, only the sum.
    /// </summary>
    public static class ReferenceComposition
    {
        public static Dictionary<ScoreId, int> Wearing(
            IReadOnlyDictionary<ScoreId, int> reference, IReadOnlyDictionary<ScoreId, int> part)
        {
            var result = new Dictionary<ScoreId, int>(reference);
            foreach (var (score, value) in part)
                result[score] = result.TryGetValue(score, out var existing) ? existing + value : value;
            return result;
        }
    }
}
