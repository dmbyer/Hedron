using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities.Systems;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Tests.Playtest;
using Xunit;

namespace Hedron.Tests.Abilities
{
    /// <summary>
    /// Tier 3 — an ability's HP cost can never take its caster to 0. Nothing on the spend path
    /// reports to the death system, so a caster paid down to 0 would fight on and could never be
    /// incapacitated.
    /// </summary>
    public sealed class HpCostFlowTests
    {
        [Theory]
        [InlineData(200, false)]
        [InlineData(201, true)]
        public async Task Blood_pact_is_cast_only_when_it_leaves_hp_above_zero(int hp, bool casts)
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");

            var ecs = composer.Get<EntityService>();
            var player = ecs.GetAllComponents<PlayerComponent>().Single().EntityId;
            var abilities = composer.Get<IAbilitySystem>();
            var attributes = composer.Get<IAttributeSystem>();
            abilities.Learn(player, "blood_pact");
            attributes.SetCurrentHp(player, hp);
            var mana = attributes.GetCurrentMana(player);

            world.Drain(bot);
            world.Enqueue(bot, "cast blood");
            await world.StepAsync();
            var seen = string.Join("\n", world.Drain(bot).Select(o => o.Json));

            Assert.True(attributes.GetCurrentHp(player) > 0, $"HP {attributes.GetCurrentHp(player)}: {seen}");
            Assert.False(composer.Get<IEntityStateService>().IsInState(player, EntityStateFlags.Incapacitated));
            Assert.Equal(casts, abilities.GetCooldownRemaining(player, "blood_pact") > 0f);
            Assert.Equal(casts, attributes.GetCurrentMana(player) < mana);
            Assert.Equal(!casts, seen.Contains("Not enough Hp to use Blood Pact."));
        }
    }
}
