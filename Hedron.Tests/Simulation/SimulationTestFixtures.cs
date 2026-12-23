using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Authoring;
using Hedron.Core.Modules.Authoring.Systems;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.Time;
using Hedron.Core.Modules.World.Templates;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Hedron.Tests.Simulation
{
    /// <summary>
    /// Shared, real (non-mock) wiring for <see cref="ISimulationRunner"/>-level tests — the mob
    /// catalog is never touched by a <see cref="CombatantSourceKind.ReferenceBuild"/>-only scenario,
    /// so a throw-on-use stub is enough.
    /// </summary>
    internal static class SimulationTestFixtures
    {
        private sealed class UnusedContentCatalog : IContentDefinitionCatalog
        {
            public IReadOnlyList<ContentSummary> List(ContentKind kind) => throw new NotImplementedException();
            public IReadOnlyList<ContentSummary> RoomsInArea(string areaBlueprintId) => throw new NotImplementedException();
            public ContentDefinition? Load(ContentKind kind, string blueprintId) => throw new NotImplementedException();
            public Task<ContentWriteResult> SaveAsync(ContentDefinition definition, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentWriteResult> SaveRoomAsync(RoomTemplate room, bool bidirectional, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentDeleteResult> DeleteAsync(ContentKind kind, string blueprintId, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentRenameResult> RenameAsync(ContentKind kind, string oldId, string newId, CancellationToken ct = default) => throw new NotImplementedException();
            public ContentDefinition CreateNew(ContentKind kind, string name) => throw new NotImplementedException();
            public ContentDefinition CreateNew(ContentKind kind, string name, string? blueprintId) => throw new NotImplementedException();
            public Task<ContentWriteResult> CreateAsync(ContentDefinition definition, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentWriteResult> RemoveRoomExitAsync(string roomBlueprintId, Direction direction, bool bidirectional, CancellationToken ct = default) => throw new NotImplementedException();
            public ContentDefinition WithBlueprintId(ContentDefinition definition, string? blueprintId) => throw new NotImplementedException();
            public ContentDefinition CreateNextFrom(ContentDefinition previous, string name) => throw new NotImplementedException();
            public void Invalidate() { }
        }

        /// <summary>
        /// An in-memory mob/item catalog (Load + List only) — enough for the combatant factory's
        /// mob-template source and the calibration item source.
        /// </summary>
        public sealed class InMemoryContentCatalog : IContentDefinitionCatalog
        {
            private readonly Dictionary<(ContentKind, string), ContentDefinition> _definitions = new();

            public InMemoryContentCatalog Add(Hedron.Core.Modules.Mobs.Templates.MobTemplate mob)
            {
                _definitions[(ContentKind.Mob, mob.BlueprintId)] = new ContentDefinition(ContentKind.Mob, mob);
                return this;
            }

            public InMemoryContentCatalog Add(Hedron.Core.Modules.Items.Templates.ItemTemplate item)
            {
                _definitions[(ContentKind.Item, item.BlueprintId)] = new ContentDefinition(ContentKind.Item, item);
                return this;
            }

            public IReadOnlyList<ContentSummary> List(ContentKind kind) =>
                _definitions.Where(kv => kv.Key.Item1 == kind)
                    .Select(kv => new ContentSummary(kv.Key.Item2, kv.Key.Item2, string.Empty))
                    .ToList();

            public ContentDefinition? Load(ContentKind kind, string blueprintId) =>
                _definitions.TryGetValue((kind, blueprintId), out var definition) ? definition : null;

            public IReadOnlyList<ContentSummary> RoomsInArea(string areaBlueprintId) => throw new NotImplementedException();
            public Task<ContentWriteResult> SaveAsync(ContentDefinition definition, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentWriteResult> SaveRoomAsync(RoomTemplate room, bool bidirectional, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentDeleteResult> DeleteAsync(ContentKind kind, string blueprintId, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentRenameResult> RenameAsync(ContentKind kind, string oldId, string newId, CancellationToken ct = default) => throw new NotImplementedException();
            public ContentDefinition CreateNew(ContentKind kind, string name) => throw new NotImplementedException();
            public ContentDefinition CreateNew(ContentKind kind, string name, string? blueprintId) => throw new NotImplementedException();
            public Task<ContentWriteResult> CreateAsync(ContentDefinition definition, CancellationToken ct = default) => throw new NotImplementedException();
            public Task<ContentWriteResult> RemoveRoomExitAsync(string roomBlueprintId, Direction direction, bool bidirectional, CancellationToken ct = default) => throw new NotImplementedException();
            public ContentDefinition WithBlueprintId(ContentDefinition definition, string? blueprintId) => throw new NotImplementedException();
            public ContentDefinition CreateNextFrom(ContentDefinition previous, string name) => throw new NotImplementedException();
            public void Invalidate() { }
        }

        /// <summary>The real calibration item source over <paramref name="catalog"/> and <paramref name="standards"/>' tunables.</summary>
        public static ICalibrationItemSource ItemSource(IContentDefinitionCatalog catalog, IBalanceStandardsRegistry standards)
        {
            var projection = new Hedron.Core.Modules.Items.Systems.ItemPowerProjectionSystem();
            var readout = new Hedron.Core.Modules.BalanceInspection.Systems.ItemPowerReadoutSystem(
                new PowerBudgetSystem(standards.Tunables), projection, standards);
            return new CalibrationItemSource(catalog, projection, readout);
        }

        /// <summary>A calibration item source with no items (the fixture catalog holds none).</summary>
        public sealed class NoCalibrationItems : ICalibrationItemSource
        {
            public IReadOnlyList<string> ShopUpgradesAt(PowerBand cell) => Array.Empty<string>();
            public CalibrationItem? Find(string itemBlueprintId) => null;
        }

        /// <summary>A real sandbox world, over the default registries unless one is given.</summary>
        public static SandboxWorld NewSandboxWorld(
            IRandom random, IAbilityRegistry? abilities = null, IEffectRegistry? effects = null) => new SandboxWorldFactory(
            abilities ?? new AbilityRegistry(), effects ?? new EffectRegistry(),
            new PowerBudgetSystem(PowerBudgetTunables.Default), Options.Create(new DeathOptions())).Create(random);

        /// <summary>The one place a test that does not care about the constructor builds an executor.</summary>
        public static CombatScenarioExecutor NewExecutor(TimeSpan? roundLength = null, IAbilityRegistry? abilities = null) => new(
            roundLength ?? new HeartbeatOptions().Interval, abilities ?? new AbilityRegistry());

        /// <summary>The one place a test that does not care about the constructor builds the cooldown-first policy.</summary>
        public static ISimCombatantPolicy NewCooldownFirstPolicy() =>
            new CooldownFirstPolicy(new AbilityRegistry(), new EffectRegistry());

        /// <summary>Heartbeat options validated as the composition root validates them.</summary>
        public static IOptions<HeartbeatOptions> Heartbeat(int intervalMs)
        {
            var services = new ServiceCollection();
            services.AddOptions<HeartbeatOptions>()
                .Configure(o => o.IntervalMs = intervalMs)
                .Validate(HeartbeatOptions.IsValid, HeartbeatOptions.InvalidIntervalMessage);
            return services.BuildServiceProvider().GetRequiredService<IOptions<HeartbeatOptions>>();
        }

        public static ISimulationRunner NewRunner(
            FakeClock clock,
            BalanceStandardsDocument? standards = null,
            IContentDefinitionCatalog? catalog = null,
            int heartbeatMs = HeartbeatOptions.DefaultIntervalMs,
            Func<ISimCombatantFactory, ISimCombatantFactory>? wrapCombatantFactory = null)
        {
            var abilityRegistry = new AbilityRegistry();
            var standardsRegistry = new BalanceStandardsRegistry(standards ?? BalanceStandardsDefaults.Document);
            ISimCombatantFactory combatantFactory =
                new SimCombatantFactory(catalog ?? new UnusedContentCatalog(), standardsRegistry, abilityRegistry);
            combatantFactory = wrapCombatantFactory?.Invoke(combatantFactory) ?? combatantFactory;
            var itemSource = catalog is null ? new NoCalibrationItems() : ItemSource(catalog, standardsRegistry);
            var sandboxFactory = new SandboxWorldFactory(
                abilityRegistry, new EffectRegistry(), new PowerBudgetSystem(PowerBudgetTunables.Default),
                Options.Create(new DeathOptions()));
            var policies = new ISimCombatantPolicy[]
            {
                new MeleeOnlyPolicy(), new RoundRobinPolicy(), new CooldownFirstPolicy(abilityRegistry, new EffectRegistry()),
            };
            var evaluator = new SimOutcomeEvaluator(standardsRegistry);

            return new SimulationRunner(
                combatantFactory, sandboxFactory, policies, evaluator, standardsRegistry,
                itemSource, clock, Heartbeat(heartbeatMs), abilityRegistry);
        }

        public static ScenarioDefinition ReferenceBuildScenario(
            string name, int seed, int iterations, int maxTicksPerRun,
            int tierA, int bandA, int tierB, int bandB, string policyId = "cooldown-first") => new(
            ScenarioKind.Combat, name, seed, iterations, maxTicksPerRun,
            new[]
            {
                new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, policyId, Tier: tierA, Band: bandA) }),
                new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, policyId, Tier: tierB, Band: bandB) }),
            });

        /// <summary>Subject = side 0, victim = side 1 — both <see cref="CombatantSourceKind.ReferenceBuild"/>, policy id omitted (unused by this kind).</summary>
        public static ScenarioDefinition ProgressionScenario(
            string name, int seed, int iterations, int maxKillsPerRun,
            ScoreId targetTrack, int targetImprovements,
            int subjectTier, int subjectBand, int victimTier, int victimBand,
            double? ticksPerKill = null) => new(
            ScenarioKind.ProgressionRate, name, seed, iterations, MaxTicksPerRun: 1,
            Sides: new[]
            {
                new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, string.Empty, Tier: subjectTier, Band: subjectBand) }),
                new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, string.Empty, Tier: victimTier, Band: victimBand) }),
            },
            Progression: new ProgressionSettings(targetTrack, targetImprovements, maxKillsPerRun, ticksPerKill));
    }
}
