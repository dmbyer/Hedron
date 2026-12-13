namespace Hedron.Core.Modules.Death
{
    /// <summary>
    /// Settings bound from the <c>Death:</c> configuration section.
    /// </summary>
    public sealed class DeathOptions
    {
        /// <summary>
        /// Minimum HP a player can reach before dying. Default: -200.
        /// Used as the lower clamp floor in <c>IAttributeSystem.SetCurrentHp</c>
        /// and as the death threshold in <c>IDeathSystem.OnHpChanged</c>.
        /// </summary>
        public int HpFloor { get; set; } = -200;

        /// <summary>
        /// HP drained per heartbeat tick while the player is incapacitated. Default: 20.
        /// </summary>
        public int BleedPerTick { get; set; } = 20;

        /// <summary>
        /// Fraction of each pool's maximum restored on respawn. Default: 0.25 (25%).
        /// Applied as <c>floor(effective max * RespawnPoolPercent)</c> for every pool (the effective cap after impermanent effects are stripped).
        /// </summary>
        public double RespawnPoolPercent { get; set; } = 0.25;
    }
}
