using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>
    /// Builds the canonical <see cref="ScenarioKind.Calibration"/> scenario for an anchor cell
    /// (balance-calibration). The <c>simulate --calibrate</c> CLI and the Standards page's Run
    /// calibration both call it, so they measure the same thing for the same seed (R8 parity).
    /// </summary>
    public interface ICalibrationScenarioComposer
    {
        /// <summary>
        /// The anchor's reference build (melee-only) plus a <see cref="CalibrationSettings"/> listing
        /// every shop upgrade authored at <paramref name="anchor"/> (default grid and marginal size).
        /// </summary>
        ScenarioDefinition Compose(PowerBand anchor, int seed, int iterations);
    }
}
