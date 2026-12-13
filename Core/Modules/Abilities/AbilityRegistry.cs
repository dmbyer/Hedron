using System.Collections.Generic;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Abilities
{
    public interface IAbilityRegistry : IRegistry<string, AbilityDefinition> { }

    public sealed class AbilityRegistry : DefinitionRegistry<string, AbilityDefinition>, IAbilityRegistry
    {
        public AbilityRegistry() : base(CreateRows(), d => d.Id) { }

        // XpScale / XpAttributeTrack are the per-ability granular progression knobs (R7).
        // XpAttributeTrack is deliberately opt-in: an ability that names no track grants rank
        // only and adds no attribute power. Passive abilities never publish
        // AbilityActivatedEvent, so they never award — toughness leaves both at their defaults.
        private static IEnumerable<AbilityDefinition> CreateRows() => new AbilityDefinition[]
        {
            new AbilityDefinition(
                "toughness", "Toughness",
                AbilityKind.Skill, Activation.Passive, Targeting.Self,
                Costs: new List<ResourceCost>(),
                Effects: new List<string> { "toughness_passive" },
                CooldownSeconds: 0f),

            new AbilityDefinition(
                "kick", "Kick",
                AbilityKind.Skill, Activation.Active, Targeting.Target,
                Costs: new List<ResourceCost> { new ResourceCost(ResourceType.Stamina, 200) },
                Effects: new List<string> { "kick_damage" },
                CooldownSeconds: 6f,
                XpAttributeTrack: ScoreId.Body),

            new AbilityDefinition(
                "empower", "Empower",
                AbilityKind.Spell, Activation.Active, Targeting.Self,
                Costs: new List<ResourceCost> { new ResourceCost(ResourceType.Mana, 200) },
                Effects: new List<string> { "empower" },
                CooldownSeconds: 30f,
                XpAttributeTrack: ScoreId.Mind),

            new AbilityDefinition(
                "mend", "Mend",
                AbilityKind.Spell, Activation.Active, Targeting.Self,
                Costs: new List<ResourceCost> { new ResourceCost(ResourceType.Mana, 300) },
                Effects: new List<string> { "mend_heal" },
                CooldownSeconds: 20f,
                XpAttributeTrack: ScoreId.Spirit),

            new AbilityDefinition(
                "blood_pact", "Blood Pact",
                AbilityKind.Spell, Activation.Active, Targeting.Self,
                Costs: new List<ResourceCost>
                {
                    new ResourceCost(ResourceType.Hp, 200),
                    new ResourceCost(ResourceType.Mana, 300),
                },
                Effects: new List<string> { "empower" },
                CooldownSeconds: 30f,
                XpAttributeTrack: ScoreId.Spirit),
        };
    }
}
