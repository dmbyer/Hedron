namespace Hedron.Core.Modules.Combat
{
    /// <summary>
    /// Stat-unit literals of the combat round math (configuration Category 3 — System
    /// Math/Balance), named so the Phase 6 hit/miss redesign replaces constants rather than hunting
    /// anonymous literals. Every value here is in stat units at the combat stat scale (gap slice 5e,
    /// ×20): the hit check is a scaled die that reproduces the pre-scale d20 hit probability exactly
    /// at even attacker Body, and every damage bound moves with the scores it is compared against.
    /// </summary>
    public static class CombatConstants
    {
        /// <summary>
        /// Faces of the melee hit die. The round rolls <c>Next(1, HitDieSides + 1) + Body/2</c>
        /// against <c>HitThresholdBase + Defense</c>; each +1 Defense moves the hit chance by
        /// 1/<see cref="HitDieSides"/>.
        /// </summary>
        public const int HitDieSides = 400;

        /// <summary>
        /// Base of the defender's hit threshold. 181 (= 9×20 + 1), not 200: a d20 face <c>r</c>
        /// corresponds to the scaled faces <c>[20(r−1)+1, 20r]</c>, so the old "≥ 10 + Defense" maps
        /// exactly onto "≥ 181 + Defense" at the scaled die.
        /// </summary>
        public const int HitThresholdBase = 181;

        /// <summary>
        /// Lower bound of a damage draw — melee <c>Next(DamageRollMin, AttackPower + DamageRollMin + 1)</c>
        /// and the ability strike's draw over its base power. One constant expresses both the old floor
        /// (1) and the old headroom (+1 above Attack Power), so mean melee damage is exactly ×20.
        /// </summary>
        public const int DamageRollMin = 20;

        /// <summary>Floor of an ability strike's damage after the defender's Defense is subtracted.</summary>
        public const int AbilityStrikeMinDamage = 20;
    }
}
