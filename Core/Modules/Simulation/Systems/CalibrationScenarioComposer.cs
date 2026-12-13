using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <inheritdoc cref="ICalibrationScenarioComposer"/>
    public sealed class CalibrationScenarioComposer : ICalibrationScenarioComposer
    {
        /// <summary>The policy every calibration matchup runs on both sides (melee-only: the ladder's outcome family).</summary>
        public const string PolicyId = "melee-only";

        /// <summary>The per-run tick cap (draws are excluded from win rates).</summary>
        public const int MaxTicksPerRun = 100;

        /// <summary>The default batch size per matchup.</summary>
        public const int DefaultIterations = 400;

        private readonly ICalibrationItemSource _items;

        public CalibrationScenarioComposer(ICalibrationItemSource items)
        {
            _items = items;
        }

        public ScenarioDefinition Compose(PowerBand anchor, int seed, int iterations) => new(
            ScenarioKind.Calibration,
            $"calibration.t{anchor.Tier}b{anchor.Band}",
            seed,
            iterations,
            MaxTicksPerRun,
            new[]
            {
                new ScenarioSide(new[]
                {
                    new CombatantSpec(CombatantSourceKind.ReferenceBuild, PolicyId, Tier: anchor.Tier, Band: anchor.Band),
                }),
            },
            Calibration: new CalibrationSettings(_items.ShopUpgradesAt(anchor)));
    }
}
