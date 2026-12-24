using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Effects;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>
    /// Picks the actor's first known ability (in <c>Known</c> order) that is off cooldown,
    /// <see cref="Abilities.Activation.Active"/>, affordable given current pools, and not a pure heal
    /// that would be partly wasted; degrades to melee when no known ability qualifies (including an
    /// empty kit).
    /// </summary>
    public sealed class CooldownFirstPolicy : ISimCombatantPolicy
    {
        private readonly IAbilityRegistry _abilityRegistry;
        private readonly IEffectRegistry _effectRegistry;

        public CooldownFirstPolicy(IAbilityRegistry abilityRegistry, IEffectRegistry effectRegistry)
        {
            _abilityRegistry = abilityRegistry;
            _effectRegistry = effectRegistry;
        }

        public string PolicyId => "cooldown-first";

        public SimAction ChooseAction(SandboxWorld world, uint selfId, uint opponentId, int roundIndex)
        {
            foreach (var abilityId in world.Abilities.GetKnown(selfId))
            {
                if (world.Abilities.GetCooldownRemaining(selfId, abilityId) > 0f)
                    continue;

                if (!_abilityRegistry.TryGet(abilityId, out var definition))
                    continue;

                if (definition.Activation != Activation.Active)
                    continue;

                if (!CanAfford(world, selfId, definition))
                    continue;

                if (IsWastedHeal(world, selfId, definition))
                    continue;

                return SimAction.Ability(abilityId);
            }

            return SimAction.Melee;
        }

        private static bool CanAfford(SandboxWorld world, uint entityId, AbilityDefinition definition)
        {
            foreach (var cost in definition.Costs)
            {
                if (!cost.CanBePaidFrom(world.Attributes.GetCurrent(entityId, cost.Resource)))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Whether the ability is a pure heal (self-targeted, every effect an instant restore of a
        /// pool) and any of its restores would partly overflow the effective maximum.
        /// </summary>
        private bool IsWastedHeal(SandboxWorld world, uint entityId, AbilityDefinition definition)
        {
            if (definition.Targeting != Targeting.Self || definition.Effects.Count == 0)
                return false;

            var wasted = false;
            foreach (var effectId in definition.Effects)
            {
                if (!_effectRegistry.TryGet(effectId, out var effect)
                    || effect.Kind != EffectKind.Instant
                    || effect.Params.BaseMagnitude <= 0
                    || !PoolScores.TryGetPool(effect.Params.TargetScore, out var pool))
                    return false;

                // BaseMagnitude is the heal's size because mend_heal uses the "fixed" formula; a
                // heal on another formula needs its computed power here instead.
                var missing = world.Attributes.GetEffectiveMax(entityId, pool) - world.Attributes.GetCurrent(entityId, pool);
                if (missing < effect.Params.BaseMagnitude)
                    wasted = true;
            }
            return wasted;
        }
    }
}
