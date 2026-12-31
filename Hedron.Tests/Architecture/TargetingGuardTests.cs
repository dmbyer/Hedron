using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Commands;
using Hedron.Core.Modules.Abilities.Resolvers;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Shopping.Systems;
using Hedron.Core.Modules.World.Systems;
using Hedron.Core.Systems.Selection;
using Hedron.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hedron.Tests.Architecture
{
    /// <summary>
    /// Tier 5 — architecture guard for ordinal targeting (P16): entity targets have one path —
    /// a <see cref="TargetSpec"/> argument resolved through a domain finder over an ordered view.
    /// A player command that declares an entity target as a raw <c>string</c>, a finder that
    /// takes a raw token, or a new entity <see cref="IArgumentResolver"/> would reintroduce a
    /// second targeting path (with its own order, and the old "ambiguous" failure).
    ///
    /// <para>Not covered here: a bare skill verb's raw tail (<c>SkillInvocationCommand</c> is not an
    /// <see cref="ICommand"/> schema) — its <c>kick 2.rat</c> flow test is the check.</para>
    /// </summary>
    public sealed class TargetingGuardTests
    {
        /// <summary>
        /// (command, argument) pairs whose <c>string</c> argument names no entity — free text, a
        /// help topic, a spell name (resolved by <see cref="KnownSpellResolver"/>), config names.
        /// Keyed by both, so a future entity argument that happens to share a name cannot slip in.
        /// </summary>
        private static readonly HashSet<(string Command, string Argument)> NonEntityStrings = new()
        {
            ("say", "message"),
            ("help", "topic"),
            ("cast", "spell"),
            ("config", "name"),
            ("config", "state"),
        };

        /// <summary>The non-entity resolvers allowed to exist (names, never entities).</summary>
        private static readonly HashSet<Type> NonEntityResolvers = new() { typeof(KnownSpellResolver) };

        private static readonly Type[] FinderInterfaces =
        {
            typeof(IItemSystem), typeof(IEquipmentSystem), typeof(IShopSystem),
            typeof(IRoomContentsSystem), typeof(ILookSystem),
        };

        [Fact]
        public void Player_commands_declare_entity_targets_as_TargetSpec()
        {
            var (_, provider) = TestComposition.Build(subscribe: false);

            var offenders = provider.GetServices<ICommand>()
                .Where(c => c.Category == CommandCategory.Player || c.Name == "power")
                .SelectMany(c => c.ArgumentSchema.Arguments.Select(a => (Command: c.Name, Arg: a)))
                .Where(x => x.Arg.ClrType == typeof(string) && !NonEntityStrings.Contains((x.Command, x.Arg.Name)))
                .Select(x => $"{x.Command} {x.Arg.Name}")
                .ToList();

            Assert.True(offenders.Count == 0,
                "These player-command arguments are raw strings: declare an entity target as TargetSpec and " +
                "resolve it through a domain finder, or allowlist a genuinely non-entity argument: " +
                string.Join(", ", offenders));
        }

        /// <summary>
        /// A <c>Token</c> stops at the first space and drops the rest unseen, so `buy leather cap`
        /// would mean the first thing called `leather`.
        /// </summary>
        [Fact]
        public void A_final_entity_target_takes_the_rest_of_the_line()
        {
            var (_, provider) = TestComposition.Build(subscribe: false);

            var offenders = provider.GetServices<ICommand>()
                .Select(c => (Command: c.Name, Last: c.ArgumentSchema.Arguments.LastOrDefault()))
                .Where(x => x.Last?.ClrType == typeof(TargetSpec) && x.Last.Kind != CommandArgumentKind.RestOfLine)
                .Select(x => $"{x.Command} {x.Last!.Name}")
                .ToList();

            Assert.True(offenders.Count == 0,
                "These commands read only the first word of the name a player types: declare the final " +
                "entity target as RestOfLine: " + string.Join(", ", offenders));
        }

        [Fact]
        public void Finders_take_a_TargetSpec_never_a_raw_string()
        {
            var offenders = FinderInterfaces
                .SelectMany(t => t.GetMethods().Select(m => (Type: t, Method: m)))
                .Where(x => x.Method.Name.StartsWith("TryFind", StringComparison.Ordinal))
                .Where(x => x.Method.GetParameters().Any(p => p.ParameterType == typeof(string)))
                .Select(x => $"{x.Type.Name}.{x.Method.Name}")
                .ToList();

            Assert.Empty(offenders);
        }

        [Fact]
        public void Mob_lookup_is_not_a_combat_rule()
        {
            Assert.Null(typeof(ICombatSystem).GetMethod("TryFindTargetInRoom"));
        }

        [Fact]
        public void Only_non_entity_argument_resolvers_exist_or_are_registered()
        {
            var declared = typeof(IArgumentResolver).Assembly.GetTypes()
                .Where(t => !t.IsAbstract && typeof(IArgumentResolver).IsAssignableFrom(t))
                .Where(t => !NonEntityResolvers.Contains(t))
                .Select(t => t.FullName)
                .ToList();
            Assert.Empty(declared);

            var (services, _) = TestComposition.Build(subscribe: false);
            var registered = services
                .Select(d => d.ImplementationType ?? d.ServiceType)
                .Where(t => typeof(IArgumentResolver).IsAssignableFrom(t) && !NonEntityResolvers.Contains(t))
                .Select(t => t.FullName)
                .ToList();
            Assert.Empty(registered);
        }
    }
}
