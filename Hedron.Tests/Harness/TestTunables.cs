using System.Collections.Generic;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Tests.Harness
{
    /// <summary>
    /// Frozen oracle tunables for formula and mechanism tests — an explicit literal at the
    /// <b>pre-5e</b> numbers: the pre-calibration weights (Body 10, HpMax 2, Mind/Spirit/Attunement 1,
    /// AttackPower/Defense 8), mob offset 0, and the pre-scale stat anchors (TierBaselineStep 10,
    /// BandSpan 20, the Body-10 reference base scores), so the band step is the pre-5e <b>40</b>.
    /// Tests that pin <em>how</em> the oracle, the readouts, the fitter or the award path compute use
    /// these, so a calibration adoption or a stat-scale change (gap slice 5e) moves only the tests that
    /// pin the <em>shipped</em> numbers — the compiled-defaults shape, the game world guards and the sim
    /// pins — instead of churning every golden. Only the contribution ladder is inherited from
    /// <see cref="PowerBudgetTunables.Default"/> (a band-step fraction, scale-free).
    /// <para>
    /// <b>Deliberate split:</b> <see cref="Frozen"/> no longer mirrors <c>AscensionConstants.TierBaselineStep</c>
    /// (200 at the shipped scale). A test that folds the real <c>AscensionEffectContributor</c> at
    /// tier &gt; 0 while pricing through <see cref="Frozen"/> sees the two disagree by design. Tests
    /// that mean "a fresh character as shipped" build from <c>CharacterDefaultsOptions</c> and the
    /// shipped tunables instead (see <c>GameWorldLadderTests</c>).
    /// </para>
    /// </summary>
    public static class TestTunables
    {
        public static PowerBudgetTunables Frozen { get; } = new(
            Weights: new Dictionary<ScoreId, int>
            {
                [ScoreId.Mind] = 1,
                [ScoreId.Body] = 10,
                [ScoreId.Spirit] = 1,
                [ScoreId.Attunement] = 1,
                [ScoreId.HpMax] = 2,
                [ScoreId.ManaMax] = 0,
                [ScoreId.StaminaMax] = 0,
                [ScoreId.AstraMax] = 0,
                [ScoreId.HpCurrent] = 0,
                [ScoreId.ManaCurrent] = 0,
                [ScoreId.StaminaCurrent] = 0,
                [ScoreId.AstraCurrent] = 0,
                [ScoreId.AttackPower] = 8,
                [ScoreId.Defense] = 8,
            },
            BandSpan: 20,
            BandsPerTier: 3,
            ReferenceBaseScores: new Dictionary<ScoreId, int>
            {
                [ScoreId.Mind] = 10,
                [ScoreId.Body] = 10,
                [ScoreId.Spirit] = 10,
                [ScoreId.Attunement] = 10,
                [ScoreId.HpMax] = 100,
                [ScoreId.ManaMax] = 50,
                [ScoreId.StaminaMax] = 50,
                [ScoreId.AstraMax] = 10,
                [ScoreId.AttackPower] = 5,
                [ScoreId.Defense] = 2,
            },
            MaxTier: 6,
            TierBaselineStep: 10,
            TrackedScores: new[] { ScoreId.Body, ScoreId.HpMax },
            ScaleOffsets: new Dictionary<PowerScale, double>
            {
                [PowerScale.Character] = 0.0,
                [PowerScale.Mob] = 0.0,
            });

        /// <summary>The compiled standards defaults over <see cref="Frozen"/> tunables (the defaults carry no cells).</summary>
        public static BalanceStandardsDocument FrozenDocument { get; } =
            BalanceStandardsDefaults.Document with { Tunables = Frozen };
    }
}
