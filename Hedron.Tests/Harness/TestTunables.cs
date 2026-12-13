using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Tests.Harness
{
    /// <summary>
    /// Frozen oracle tunables for formula and mechanism tests — the pre-calibration compiled
    /// defaults (Mind/Spirit/Attunement 1, AttackPower/Defense 8, mob offset 0). Tests that pin
    /// <em>how</em> the oracle, the readouts, the fitter or the award path compute use these, so a
    /// calibration adoption (balance-calibration WP4) moves only the tests that pin the
    /// <em>shipped</em> numbers — the compiled-defaults shape, the dev-world guards and the sim
    /// pins — instead of churning every golden. Everything except the weights and scale offsets is
    /// <see cref="PowerBudgetTunables.Default"/>'s, so the band step (tracked weights × baseline
    /// step) is the shipped one.
    /// </summary>
    public static class TestTunables
    {
        public static PowerBudgetTunables Frozen { get; } = PowerBudgetTunables.Default with
        {
            Weights = PowerBudgetTunables.Default.Weights.ToDictionary(
                kv => kv.Key,
                kv => kv.Key switch
                {
                    ScoreId.Mind or ScoreId.Spirit or ScoreId.Attunement => 1,
                    ScoreId.AttackPower or ScoreId.Defense => 8,
                    _ => kv.Value,
                }),
            ScaleOffsets = new Dictionary<PowerScale, double>
            {
                [PowerScale.Character] = 0.0,
                [PowerScale.Mob] = 0.0,
            },
        };

        /// <summary>The compiled standards defaults over <see cref="Frozen"/> tunables (the defaults carry no cells).</summary>
        public static BalanceStandardsDocument FrozenDocument { get; } =
            BalanceStandardsDefaults.Document with { Tunables = Frozen };
    }
}
