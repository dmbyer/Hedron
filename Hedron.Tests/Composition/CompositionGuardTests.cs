using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hedron.Core.Events;
using Hedron.Core.Modules.Abilities.Handlers;
using Hedron.Core.Modules.Combat.Handlers;
using Hedron.Core.Modules.Effects.Handlers;
using Hedron.Core.Modules.Regeneration.Handlers;
using Hedron.Core.Modules.Time.Events;
using Hedron.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Hedron.Tests.Composition
{
    /// <summary>
    /// Guard tier (PT-1 Postcondition 1). Gameplay subscriptions have one home,
    /// <c>CompositionRoot.SubscribeGameplayHandlers</c>, shared by the telnet host and every playtest
    /// world, so a second composition can never drift from the first (INV-19).
    /// </summary>
    public sealed class CompositionGuardTests
    {
        /// <summary>
        /// Deliberate exceptions to "every registered handler is subscribed for every event it handles":
        /// <c>(handler type name, event type name)</c>. Expected empty; an entry needs a one-line reason.
        /// </summary>
        private static readonly HashSet<(string Handler, string Event)> UnsubscribedAllowlist = new();

        [Fact]
        public void Program_main_has_no_bus_subscriptions()
        {
            var program = Path.Combine(TestComposition.FindRepositoryRoot(), "Server", "Program.cs");
            var source = File.ReadAllText(program);

            Assert.DoesNotContain(".Subscribe<", source, StringComparison.Ordinal);
            Assert.DoesNotContain(".Subscribe(", source, StringComparison.Ordinal);
            Assert.Contains("SubscribeGameplayHandlers()", source, StringComparison.Ordinal);
        }

        [Fact]
        public void SubscribeGameplayHandlers_subscribes_every_registered_handler()
        {
            var (services, provider) = TestComposition.Build(subscribe: true);
            using var _ = provider;

            var bus = Assert.IsType<EventBus>(provider.GetRequiredService<IEventBus>());
            var subscribed = bus.GetSubscriptions()
                .Select(s => (s.HandlerType, s.EventType))
                .ToHashSet();

            var handlerTypes = services
                .Select(d => d.ImplementationType ?? (d.ServiceType.IsClass ? d.ServiceType : null))
                .Where(t => t is { IsAbstract: false } && !typeof(IHostedService).IsAssignableFrom(t))
                .Distinct()
                .ToList();

            var missing = new List<string>();
            foreach (var type in handlerTypes)
            {
                foreach (var iface in type!.GetInterfaces().Where(i =>
                             i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEventHandler<>)))
                {
                    var eventType = iface.GetGenericArguments()[0];
                    if (subscribed.Contains((type, eventType))) continue;
                    if (UnsubscribedAllowlist.Contains((type.Name, eventType.Name))) continue;
                    missing.Add($"{type.Name} handles {eventType.Name} but is not subscribed");
                }
            }

            Assert.True(missing.Count == 0,
                "Every DI-registered IEventHandler<T> must be subscribed in CompositionRoot.SubscribeGameplayHandlers " +
                "for each T it implements:\n" + string.Join("\n", missing));
        }

        /// <summary>These four share a priority, and gameplay relies on their order.</summary>
        [Fact]
        public void Heartbeat_runs_effects_then_cooldowns_then_combat_then_regeneration()
        {
            var (_, provider) = TestComposition.Build(subscribe: true);
            using var disposal = provider;

            var bus = (EventBus)provider.GetRequiredService<IEventBus>();
            var expected = new[]
            {
                typeof(EffectTickHandler), typeof(AbilityCooldownTickHandler),
                typeof(CombatTickHandler), typeof(RegenerationTickHandler),
            };

            var dispatched = bus.GetSubscriptions()
                .Where(s => s.EventType == typeof(HeartbeatTickEvent))
                .Select(s => s.HandlerType)
                .Where(expected.Contains);

            Assert.Equal(expected, dispatched);
        }

        [Fact]
        public void Every_subscription_comes_from_a_registered_singleton()
        {
            var (services, provider) = TestComposition.Build(subscribe: true);
            using var _ = provider;

            var bus = (EventBus)provider.GetRequiredService<IEventBus>();
            var registered = services
                .Select(d => d.ImplementationType ?? d.ServiceType)
                .ToHashSet();

            var strays = bus.GetSubscriptions()
                .Where(s => !registered.Contains(s.HandlerType))
                .Select(s => $"{s.HandlerType.Name} → {s.EventType.Name}")
                .ToList();

            Assert.True(strays.Count == 0, "Subscribed handler types not registered in DI:\n" + string.Join("\n", strays));
        }
    }
}
