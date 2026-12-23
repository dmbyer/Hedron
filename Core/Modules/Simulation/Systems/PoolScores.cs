using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Stats;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>Which pool a <c>*Current</c> score writes to — the one mapping the simulator uses.</summary>
    internal static class PoolScores
    {
        /// <summary><see langword="false"/> when <paramref name="score"/> is not a <c>*Current</c> score.</summary>
        public static bool TryGetPool(ScoreId score, out ResourceType pool)
        {
            (var isPool, pool) = score switch
            {
                ScoreId.HpCurrent => (true, ResourceType.Hp),
                ScoreId.ManaCurrent => (true, ResourceType.Mana),
                ScoreId.StaminaCurrent => (true, ResourceType.Stamina),
                ScoreId.AstraCurrent => (true, ResourceType.Astra),
                _ => (false, default),
            };
            return isPool;
        }
    }
}
