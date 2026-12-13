using System;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Effects.Systems;
using Hedron.Core.Modules.Mobs.Templates;
using Xunit;
using Microsoft.Extensions.Options;

namespace Hedron.Tests.Account
{
    /// <summary>
    /// Tier 1 — default-character parity guard (gap slice 5e, Postcondition 2; INV-27 acknowledged
    /// debt, decision 12). The same eight-number default block is restated in several homes; until
    /// they are consolidated (backlogged), each one must yield the <see cref="CharacterDefaultsOptions"/>
    /// block. The <c>SimCombatantFactory</c> fallbacks are asserted in <c>SimCombatantFactoryTests</c>.
    /// </summary>
    public sealed class DefaultCharacterParityTests
    {
        private static readonly CharacterDefaultsOptions D = new();

        private static void AssertDefaultBlock(AttributesComponent a, PoolsComponent p)
        {
            Assert.Equal(D.AttributeDefault, a.Mind);
            Assert.Equal(D.AttributeDefault, a.Body);
            Assert.Equal(D.AttributeDefault, a.Spirit);
            Assert.Equal(D.AttributeDefault, a.Attunement);
            Assert.Equal(D.MaxHp, p.MaxHp);
            Assert.Equal(D.MaxHp, p.CurrentHp);
            Assert.Equal(D.MaxMana, p.MaxMana);
            Assert.Equal(D.MaxMana, p.CurrentMana);
            Assert.Equal(D.MaxStamina, p.MaxStamina);
            Assert.Equal(D.MaxStamina, p.CurrentStamina);
            Assert.Equal(D.MaxAstra, p.MaxAstra);
            Assert.Equal(D.MaxAstra, p.CurrentAstra);
        }

        [Fact]
        public void Bare_component_initializers_are_the_default_block()
        {
            // The CharacterHydrationHandler migration guard reaches these initializers.
            AssertDefaultBlock(new AttributesComponent(), new PoolsComponent());
        }

        [Fact]
        public void A_zero_stat_mob_template_spawns_with_the_default_block()
        {
            var ecs = new EntityService();
            var entity = ecs.CreateEntity();

            new MobTemplate("mob.test.zero") { Name = "zero" }.Apply(entity, ecs);

            AssertDefaultBlock(ecs.Get<AttributesComponent>(entity.Id), ecs.Get<PoolsComponent>(entity.Id));
        }

        [Fact]
        public void AttributeSystem_getters_on_a_component_less_entity_read_the_default_block()
        {
            var ecs = new EntityService();
            var effects = new EffectSystem(ecs, Array.Empty<IEffectContributor>());
            var attributes = new AttributeSystem(ecs, effects, Options.Create(new DeathOptions()));
            var id = ecs.CreateEntity().Id;

            Assert.Equal(D.AttributeDefault, attributes.GetMind(id));
            Assert.Equal(D.AttributeDefault, attributes.GetBody(id));
            Assert.Equal(D.AttributeDefault, attributes.GetSpirit(id));
            Assert.Equal(D.AttributeDefault, attributes.GetAttunement(id));
            Assert.Equal(D.MaxHp, attributes.GetBaseMaxHp(id));
            Assert.Equal(D.MaxMana, attributes.GetBaseMaxMana(id));
            Assert.Equal(D.MaxStamina, attributes.GetBaseMaxStamina(id));
            Assert.Equal(D.MaxAstra, attributes.GetBaseMaxAstra(id));
        }

        [Fact]
        public void PowerScaling_byAttunement_on_a_component_less_source_uses_the_default_attunement()
        {
            var ecs = new EntityService();
            var source = ecs.CreateEntity().Id;
            var definition = new EffectRegistry().Get("empower");

            var power = PowerScaling.Evaluate("byAttunement", definition, ecs, source);

            Assert.Equal(definition.Params.BaseMagnitude + D.AttributeDefault / 5, power);
        }
    }
}
