using System;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Death.Handlers;
using Hedron.Core.Modules.Death.Systems;
using Hedron.Core.Modules.Effects.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Death
{
    /// <summary>
    /// Tier 2 — <see cref="DeathTickHandler"/> over the real <see cref="DeathSystem"/> and
    /// <see cref="AttributeSystem"/> at the shipped <see cref="DeathOptions"/> (gap slice 5e,
    /// Postcondition 7): bleed and the death floor scale together, so bleeding out takes the pre-scale
    /// tick count.
    /// </summary>
    public sealed class DeathBleedScaleTests
    {
        [Fact]
        public async Task An_incapacitated_character_at_0_HP_dies_after_exactly_10_bleed_ticks()
        {
            var ecs = new EntityService();
            var options = Options.Create(new DeathOptions());
            var effects = new EffectSystem(ecs, Array.Empty<IEffectContributor>());
            var attributes = new AttributeSystem(ecs, effects, options);
            var state = new EntityStateService(ecs);
            var death = new DeathSystem(
                ecs, state, attributes, effects, new TemplateRegistry(ecs),
                new WorldConfiguration { StartingRoom = ResolvedStartingRoom.Unresolved },
                options, NullLogger<DeathSystem>.Instance);
            var bus = new RecordingEventBus();
            var handler = new DeathTickHandler(ecs, attributes, death, bus, options);

            var player = new EntityBuilder(ecs).AsPlayer().WithPools(hp: 2000).Build();
            attributes.SetCurrentHp(player, 0);
            Assert.True(state.TryEnterState(player, EntityStateFlags.Incapacitated, out _));

            var ticks = 0;
            while (!bus.Published.OfType<PlayerDiedEvent>().Any() && ticks < 100)
            {
                ticks++;
                await handler.HandleAsync(Ticks.At(ticks));
            }

            Assert.Equal(10, ticks);
            Assert.Equal(-200, options.Value.HpFloor);
            Assert.Equal(options.Value.HpFloor, attributes.GetCurrentHp(player));
            Assert.Equal(9, bus.Published.OfType<PlayerBleedingEvent>().Count());
        }
    }
}
