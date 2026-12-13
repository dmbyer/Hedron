using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Ascension.Components;
using Hedron.Core.Modules.Authoring;
using Hedron.Core.Modules.Authoring.Systems;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.World.Templates;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 1 — <see cref="SimCombatantFactory"/> two-phase resolution (Postcondition 6).</summary>
    public sealed class SimCombatantFactoryTests
    {
        private sealed class FakeCatalog : IContentDefinitionCatalog
        {
            private readonly Dictionary<string, ContentDefinition> _mobs = new();

            public void AddMob(MobTemplate template) => _mobs[template.BlueprintId] = new ContentDefinition(ContentKind.Mob, template);

            public IReadOnlyList<ContentSummary> List(ContentKind kind) => throw new NotImplementedException();
            public IReadOnlyList<ContentSummary> RoomsInArea(string areaBlueprintId) => throw new NotImplementedException();

            public ContentDefinition? Load(ContentKind kind, string blueprintId) =>
                kind == ContentKind.Mob && _mobs.TryGetValue(blueprintId, out var def) ? def : null;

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

        private static (SimCombatantFactory Factory, FakeCatalog Catalog, IBalanceStandardsRegistry Registry, SandboxWorld World) NewFixture()
        {
            var catalog = new FakeCatalog();
            var abilityRegistry = new AbilityRegistry();

            var document = new BalanceStandardsDocument(
                PowerBudgetTunables.Default,
                BandDriftTolerance: 1,
                Outcomes: BalanceStandardsDefaults.Outcomes,
                Cells: new[]
                {
                    new BalanceStandard(2, 2, new ReferenceBuildDefinition(
                        new Dictionary<ScoreId, int> { [ScoreId.AttackPower] = 6 },
                        new List<string> { "kick" }), null),
                });
            var registry = new BalanceStandardsRegistry(document);

            var factory = new SimCombatantFactory(catalog, registry, abilityRegistry);

            var worldFactory = new SandboxWorldFactory(
                abilityRegistry, new EffectRegistry(), new PowerBudgetSystem(PowerBudgetTunables.Default),
                Options.Create(new DeathOptions()));
            var world = worldFactory.Create(new FakeRandom(1));

            return (factory, catalog, registry, world);
        }

        // ── Reference build ──────────────────────────────────────────────────

        [Fact]
        public void Resolve_ReferenceBuild_MaterializedScores_MatchSnapshotPlusTierBaseline_DerivedScoresIncludeTierBody()
        {
            var (factory, _, registry, world) = NewFixture();
            var spec = new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 2, Band: 2);

            var resolved = factory.Resolve(spec);
            var entityId = factory.Materialize(world, resolved);

            var snapshot = registry.ReferenceSnapshot(2, 2);
            var tunables = PowerBudgetTunables.Default;

            var tierStep = tunables.TierBaselineStep * 2;
            var body = snapshot.Scores[ScoreId.Body];
            foreach (var (score, baseValue) in snapshot.Scores)
            {
                // Tracked scores (Body, HpMax) gain the tier baseline directly. Since
                // combat-effective-scores the derived scores derive from *effective* Body, so the
                // tier's Body also raises AttackPower (/2) and Defense (/4) — the residual stays
                // anchored to raw Body (see SimCombatantFactory.ApplyComputedResidual).
                var tierBonus = score switch
                {
                    _ when tunables.TrackedScores.Contains(score) => tierStep,
                    ScoreId.AttackPower => (body + tierStep) / 2 - body / 2,
                    ScoreId.Defense => (body + tierStep) / 4 - body / 4,
                    _ => 0,
                };
                Assert.Equal(baseValue + tierBonus, world.Stats.Get(entityId, score));
            }

            // Spawned full at the effective cap (tier baseline on HpMax included).
            Assert.Equal(world.Stats.Get(entityId, ScoreId.HpMax), world.Stats.Get(entityId, ScoreId.HpCurrent));

            Assert.True(world.Abilities.IsKnown(entityId, "kick"));
            Assert.Equal(new PowerBand(2, 2), resolved.Cell);
        }

        [Fact]
        public void Materialize_fills_pools_to_effective_cap()
        {
            var (factory, _, _, world) = NewFixture();
            var resolved = new ResolvedCombatant(
                "inline", new Dictionary<ScoreId, int> { [ScoreId.HpMax] = 100, [ScoreId.Body] = 10 },
                new List<string>(), Tier: 1, "melee-only", null);

            var id = factory.Materialize(world, resolved);

            var cap = world.Stats.Get(id, ScoreId.HpMax);
            Assert.Equal(100 + PowerBudgetTunables.Default.TierBaselineStep, cap);
            Assert.Equal(cap, world.Attributes.GetCurrent(id, ResourceType.Hp));
        }

        [Fact]
        public void Resolve_ReferenceBuild_MissingTierOrBand_Throws()
        {
            var (factory, _, _, _) = NewFixture();
            var spec = new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 2, Band: null);
            Assert.Throws<InvalidOperationException>(() => factory.Resolve(spec));
        }

        // ── Mob template ──────────────────────────────────────────────────────

        [Fact]
        public void Resolve_MobTemplate_MirrorsTemplateAttributesPoolsTierBand()
        {
            var (factory, catalog, _, world) = NewFixture();
            var template = new MobTemplate("mob.test.goblin")
            {
                Name = "goblin",
                Body = 14,
                Mind = 8,
                Spirit = 8,
                Attunement = 8,
                MaxHp = 60,
                MaxMana = 20,
                MaxStamina = 30,
                MaxAstra = 5,
                Tier = 1,
                Band = 2,
            };
            catalog.AddMob(template);

            var spec = new CombatantSpec(CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.test.goblin");
            var resolved = factory.Resolve(spec);
            var entityId = factory.Materialize(world, resolved);

            Assert.Equal(14, world.EntityService.Get<AttributesComponent>(entityId).Body);
            Assert.Equal(60, world.EntityService.Get<PoolsComponent>(entityId).MaxHp);
            Assert.Equal(1, world.EntityService.Get<AscensionComponent>(entityId).Tier);
            Assert.Equal(new PowerBand(1, 2), resolved.Cell);
        }

        [Fact]
        public void Resolve_UnbandedMobTemplate_WithSpecAnnotation_ResolvesAnnotationAsCell()
        {
            var (factory, catalog, _, _) = NewFixture();
            var template = new MobTemplate("mob.test.unbanded")
            {
                Name = "wisp", Body = 10, Tier = 0, Band = 0,
            };
            catalog.AddMob(template);

            var spec = new CombatantSpec(
                CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.test.unbanded", Tier: 3, Band: 2);
            var resolved = factory.Resolve(spec);

            Assert.Equal(new PowerBand(3, 2), resolved.Cell);
        }

        [Fact]
        public void Resolve_BandedMobTemplate_IgnoresSpecAnnotation_AuthoredTagWins()
        {
            var (factory, catalog, _, _) = NewFixture();
            var template = new MobTemplate("mob.test.banded")
            {
                Name = "guard", Body = 10, Tier = 1, Band = 2,
            };
            catalog.AddMob(template);

            var spec = new CombatantSpec(
                CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.test.banded", Tier: 5, Band: 3);
            var resolved = factory.Resolve(spec);

            Assert.Equal(new PowerBand(1, 2), resolved.Cell);
        }

        [Fact]
        public void Resolve_UnbandedMobTemplate_NoSpecAnnotation_ResolvesNoCell()
        {
            var (factory, catalog, _, _) = NewFixture();
            var template = new MobTemplate("mob.test.plain")
            {
                Name = "rat", Body = 10, Tier = 0, Band = 0,
            };
            catalog.AddMob(template);

            var spec = new CombatantSpec(CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.test.plain");
            var resolved = factory.Resolve(spec);

            Assert.Null(resolved.Cell);
        }

        [Fact]
        public void Resolve_UnknownMobBlueprintId_Throws()
        {
            var (factory, _, _, _) = NewFixture();
            var spec = new CombatantSpec(CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.does.not.exist");
            Assert.Throws<InvalidOperationException>(() => factory.Resolve(spec));
        }

        // ── Inline ─────────────────────────────────────────────────────────────

        [Fact]
        public void Resolve_Inline_StampsDeclaredValuesAndLearnsKit()
        {
            var (factory, _, _, world) = NewFixture();
            var inline = new InlineStatBlock(
                new Dictionary<ScoreId, int> { [ScoreId.Body] = 16, [ScoreId.HpMax] = 80 },
                new List<string> { "kick" });
            var spec = new CombatantSpec(CombatantSourceKind.Inline, "melee-only", Inline: inline);

            var resolved = factory.Resolve(spec);
            var entityId = factory.Materialize(world, resolved);

            Assert.Equal(16, world.EntityService.Get<AttributesComponent>(entityId).Body);
            Assert.Equal(80, world.EntityService.Get<PoolsComponent>(entityId).MaxHp);
            Assert.True(world.Abilities.IsKnown(entityId, "kick"));
        }

        [Fact]
        public void Resolve_Inline_MissingInlineBlock_Throws()
        {
            var (factory, _, _, _) = NewFixture();
            var spec = new CombatantSpec(CombatantSourceKind.Inline, "melee-only");
            Assert.Throws<InvalidOperationException>(() => factory.Resolve(spec));
        }

        [Fact]
        public void Resolve_UnknownAbilityIdInInlineKit_Throws()
        {
            var (factory, _, _, _) = NewFixture();
            var inline = new InlineStatBlock(new Dictionary<ScoreId, int>(), new List<string> { "not-a-real-ability" });
            var spec = new CombatantSpec(CombatantSourceKind.Inline, "melee-only", Inline: inline);
            Assert.Throws<InvalidOperationException>(() => factory.Resolve(spec));
        }

        [Fact]
        public void Resolve_UnknownScoreIdInInlineScores_Throws()
        {
            var (factory, _, _, _) = NewFixture();
            var badScores = new Dictionary<ScoreId, int> { [(ScoreId)999] = 5 };
            var inline = new InlineStatBlock(badScores, new List<string>());
            var spec = new CombatantSpec(CombatantSourceKind.Inline, "melee-only", Inline: inline);
            Assert.Throws<InvalidOperationException>(() => factory.Resolve(spec));
        }
            // ── balance-calibration WP1: Source + the resolved (derived or overridden) reference ──

        [Fact]
        public void Resolve_sets_Source_for_each_kind()
        {
            var (factory, catalog, _, _) = NewFixture();
            catalog.AddMob(new MobTemplate("mob.test.source") { Name = "Source", Tier = 0, Band = 1, Body = 10, MaxHp = 50 });

            var mob = factory.Resolve(new CombatantSpec(CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.test.source"));
            var reference = factory.Resolve(new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 0, Band: 1));
            var inline = factory.Resolve(new CombatantSpec(
                CombatantSourceKind.Inline, "melee-only",
                Inline: new InlineStatBlock(new Dictionary<ScoreId, int> { [ScoreId.Body] = 10 }, new List<string>())));

            Assert.Equal(CombatantSourceKind.MobTemplate, mob.Source);
            Assert.Equal(CombatantSourceKind.ReferenceBuild, reference.Source);
            Assert.Equal(CombatantSourceKind.Inline, inline.Source);
        }

        [Fact]
        public void Resolve_ReferenceBuild_at_an_unauthored_cell_uses_the_derived_bonuses()
        {
            var (factory, _, registry, _) = NewFixture();

            var resolved = factory.Resolve(new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 0, Band: 2));

            var expected = ReferenceLadder.Compose(PowerBudgetTunables.Default, ReferenceLadder.Derive(PowerBudgetTunables.Default, 0, 2));
            Assert.Equal(expected.Scores, resolved.Scores);
            Assert.False(registry.IsReferenceOverridden(0, 2));
        }

        [Fact]
        public void Resolve_ReferenceBuild_at_an_overridden_cell_uses_the_override()
        {
            var (factory, _, registry, _) = NewFixture();

            var resolved = factory.Resolve(new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 2, Band: 2));

            Assert.True(registry.IsReferenceOverridden(2, 2));
            Assert.Equal(PowerBudgetTunables.Default.ReferenceBaseScores[ScoreId.AttackPower] + 6, resolved.Scores[ScoreId.AttackPower]);
            Assert.Equal(PowerBudgetTunables.Default.ReferenceBaseScores[ScoreId.HpMax], resolved.Scores[ScoreId.HpMax]);
        }

        // ── Default-character parity (gap slice 5e, Postcondition 2) ────────────

        private static void AssertDefaultBlock(SandboxWorld world, uint id)
        {
            var d = new Hedron.Core.Modules.Account.CharacterDefaultsOptions();
            var a = world.EntityService.Get<AttributesComponent>(id);
            var p = world.EntityService.Get<PoolsComponent>(id);
            Assert.Equal(new[] { d.AttributeDefault, d.AttributeDefault, d.AttributeDefault, d.AttributeDefault },
                new[] { a.Mind, a.Body, a.Spirit, a.Attunement });
            Assert.Equal(new[] { d.MaxHp, d.MaxMana, d.MaxStamina, d.MaxAstra },
                new[] { p.MaxHp, p.MaxMana, p.MaxStamina, p.MaxAstra });
        }

        [Fact]
        public void A_zero_stat_mob_template_resolves_and_materializes_with_the_default_block()
        {
            var (factory, catalog, _, world) = NewFixture();
            catalog.AddMob(new MobTemplate("mob.test.zero") { Name = "Zero" });

            var resolved = factory.Resolve(new CombatantSpec(CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.test.zero"));

            AssertDefaultBlock(world, factory.Materialize(world, resolved));
        }

        [Fact]
        public void An_empty_inline_block_materializes_with_the_default_block()
        {
            var (factory, _, _, world) = NewFixture();
            var inline = new InlineStatBlock(new Dictionary<ScoreId, int>(), new List<string>());

            var resolved = factory.Resolve(new CombatantSpec(CombatantSourceKind.Inline, "melee-only", Inline: inline));

            AssertDefaultBlock(world, factory.Materialize(world, resolved));
        }
    }
}
