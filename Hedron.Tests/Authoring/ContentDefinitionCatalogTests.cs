using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Aspects;
using Hedron.Core.Modules.Authoring;
using Hedron.Core.Modules.Authoring.Systems;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Items;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Modules.Mobs;
using Hedron.Core.Modules.Mobs.Systems;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.World;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.World.Systems;
using Hedron.Core.Modules.World.Templates;
using Hedron.Core.Systems;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Authoring
{
    /// <summary>
    /// System-unit tests for <see cref="ContentDefinitionCatalog"/> — the shared content-definition
    /// layer both content-tooling tracks consume. Each test points the catalog at a fresh temp
    /// content directory with the real writers, serializer, and validator (no mocks).
    /// </summary>
    public sealed class ContentDefinitionCatalogTests : IDisposable
    {
        private readonly List<string> _tempDirs = new();

        // ── Empty registry stubs for the validator (no cross-refs to satisfy here) ──

        private sealed class StubAbilityRegistry
            : DefinitionRegistry<string, AbilityDefinition>, IAbilityRegistry
        {
            public StubAbilityRegistry() : base(Array.Empty<AbilityDefinition>(), d => d.Id) { }
        }

        private sealed class StubEffectRegistry
            : DefinitionRegistry<string, EffectDefinition>, IEffectRegistry
        {
            public StubEffectRegistry() : base(Array.Empty<EffectDefinition>(), d => d.EffectId) { }
        }

        private sealed class StubAspectRegistry
            : DefinitionRegistry<AspectId, AspectDefinition>, IAspectRegistry
        {
            public StubAspectRegistry() : base(Array.Empty<AspectDefinition>(), d => d.Id) { }
        }

        private (ContentDefinitionCatalog catalog, EntityService ecs) NewCatalog() =>
            NewCatalog(out _);

        private (ContentDefinitionCatalog catalog, EntityService ecs) NewCatalog(out string contentDir)
        {
            var dir = Path.Combine(Path.GetTempPath(), "hedron-catalog-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            _tempDirs.Add(dir);
            contentDir = dir;

            var options = Options.Create(new WorldOptions { ContentDirectory = dir, StartingRoomBlueprintId = "room.crossroads" });
            var serializer = new YamlContentSerializer(new ITemplateDeserializer[]
            {
                new AreaTemplateDeserializer(NullLogger<AreaTemplateDeserializer>.Instance),
                new RoomTemplateDeserializer(NullLogger<RoomTemplateDeserializer>.Instance),
                new ItemTemplateDeserializer(NullLogger<ItemTemplateDeserializer>.Instance),
                new MobTemplateDeserializer(NullLogger<MobTemplateDeserializer>.Instance),
            });

            var ecs = new EntityService();
            var registry = new TemplateRegistry(ecs);
            var validator = new ContentValidator(
                new StubAbilityRegistry(), new StubEffectRegistry(), new StubAspectRegistry(), ecs, registry);

            var catalog = new ContentDefinitionCatalog(
                serializer,
                validator,
                registry,
                new AreaContentWriter(options),
                new RoomContentWriter(options),
                new ItemContentWriter(options),
                new MobContentWriter(options),
                options,
                NullLogger<ContentDefinitionCatalog>.Instance);

            return (catalog, ecs);
        }

        public void Dispose()
        {
            foreach (var dir in _tempDirs)
            {
                try { Directory.Delete(dir, recursive: true); }
                catch { /* best-effort temp cleanup */ }
            }
        }

        // ── Tests ───────────────────────────────────────────────────────────────────

        [Fact]
        public async Task Load_DeserializesExistingDefinition()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Area, "Test Area");
            ((AreaTemplate)def.Template).Description = "A test area.";
            await catalog.SaveAsync(def);

            var loaded = catalog.Load(ContentKind.Area, def.BlueprintId);

            Assert.NotNull(loaded);
            var area = Assert.IsType<AreaTemplate>(loaded!.Template);
            Assert.Equal("Test Area", area.Name);
            Assert.Equal("A test area.", area.Description);
        }

        [Fact]
        public async Task SaveAsync_WritesValidDefinition_RoundTrips_Area()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Area, "Round Area");
            var result = await catalog.SaveAsync(def);
            Assert.True(result.Success);

            var loaded = catalog.Load(ContentKind.Area, def.BlueprintId);
            Assert.Equal(def.BlueprintId, loaded!.BlueprintId);
            Assert.Equal("Round Area", ((AreaTemplate)loaded.Template).Name);
        }

        [Fact]
        public async Task SaveAsync_WritesValidDefinition_RoundTrips_Room()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Room, "Round Room");
            var result = await catalog.SaveAsync(def);
            Assert.True(result.Success);

            var loaded = catalog.Load(ContentKind.Room, def.BlueprintId);
            Assert.Equal("Round Room", ((RoomTemplate)loaded!.Template).Name);
        }

        [Fact]
        public async Task SaveAsync_WritesValidDefinition_RoundTrips_Item()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Item, "Round Sword");
            var item = (ItemTemplate)def.Template;
            item.Description = "A keen blade.";
            item.Keywords = new List<string> { "sword", "blade" };
            item.ItemType = ItemType.Weapon;
            item.WornSlots = new List<WornSlot> { WornSlot.MainHand };
            item.StatBonuses = new List<EquipmentStatBonus>
            {
                new(ScoreId.AttackPower, 7),
                new(ScoreId.Defense, 2),
            };

            var result = await catalog.SaveAsync(def);
            Assert.True(result.Success);

            var loaded = catalog.Load(ContentKind.Item, def.BlueprintId);
            var roundTripped = Assert.IsType<ItemTemplate>(loaded!.Template);
            Assert.Equal("Round Sword", roundTripped.Name);
            Assert.Equal("A keen blade.", roundTripped.Description);
            Assert.Equal(new[] { "sword", "blade" }, roundTripped.Keywords);
            Assert.Equal(ItemType.Weapon, roundTripped.ItemType);
            Assert.Equal(new[] { WornSlot.MainHand }, roundTripped.WornSlots);
            Assert.Equal(
                new[] { new EquipmentStatBonus(ScoreId.AttackPower, 7), new EquipmentStatBonus(ScoreId.Defense, 2) },
                roundTripped.StatBonuses);
        }

        [Fact]
        public async Task SaveAsync_WritesValidDefinition_RoundTrips_Mob()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Mob, "Round Goblin");
            var mob = (MobTemplate)def.Template;
            mob.Description = "A snarling goblin.";
            mob.Keywords = new List<string> { "goblin", "snarl" };
            mob.MobType = MobType.Creature;
            mob.Level = 5;
            mob.MaxHp = 120;
            mob.Mind = 11;
            mob.Body = 12;
            mob.Spirit = 13;
            mob.Attunement = 14;
            mob.MaxMana = 60;
            mob.MaxStamina = 70;
            mob.MaxAstra = 15;

            var result = await catalog.SaveAsync(def);
            Assert.True(result.Success);

            var loaded = catalog.Load(ContentKind.Mob, def.BlueprintId);
            var roundTripped = Assert.IsType<MobTemplate>(loaded!.Template);
            Assert.Equal("Round Goblin", roundTripped.Name);
            Assert.Equal("A snarling goblin.", roundTripped.Description);
            Assert.Equal(new[] { "goblin", "snarl" }, roundTripped.Keywords);
            Assert.Equal(MobType.Creature, roundTripped.MobType);
            Assert.Equal(5, roundTripped.Level);
            Assert.Equal(120, roundTripped.MaxHp);
            Assert.Equal(11, roundTripped.Mind);
            Assert.Equal(12, roundTripped.Body);
            Assert.Equal(13, roundTripped.Spirit);
            Assert.Equal(14, roundTripped.Attunement);
            Assert.Equal(60, roundTripped.MaxMana);
            Assert.Equal(70, roundTripped.MaxStamina);
            Assert.Equal(15, roundTripped.MaxAstra);
        }

        [Fact]
        public async Task SaveAsync_RejectsInvalidDefinition_AndWritesNoFile()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Area, "Bad Area");
            // Aspect weights sum to 60, not 100 — invalid composition.
            ((AreaTemplate)def.Template).AspectAffinities =
                new Dictionary<AspectId, int> { [AspectId.Fire] = 60 };

            var result = await catalog.SaveAsync(def);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            // Validation-before-write: no file landed, so it cannot be loaded back.
            Assert.Null(catalog.Load(ContentKind.Area, def.BlueprintId));
        }

        [Fact]
        public async Task List_EnumeratesAllDefinitionsOfKind()
        {
            var (catalog, _) = NewCatalog();

            var a1 = catalog.CreateNew(ContentKind.Area, "Alpha");
            var a2 = catalog.CreateNew(ContentKind.Area, "Beta");
            await catalog.SaveAsync(a1);
            await catalog.SaveAsync(a2);

            var list = catalog.List(ContentKind.Area);

            Assert.Equal(2, list.Count);
            Assert.Contains(list, s => s.Name == "Alpha");
            Assert.Contains(list, s => s.BlueprintId == a2.BlueprintId);
        }

        [Fact]
        public void CreateNew_GeneratesUniqueBlueprintId_AndCreatesNoLiveEntity()
        {
            var (catalog, ecs) = NewCatalog();

            var a = catalog.CreateNew(ContentKind.Area, "One");
            var b = catalog.CreateNew(ContentKind.Area, "Two");

            Assert.NotEqual(a.BlueprintId, b.BlueprintId);
            Assert.StartsWith("area.adhoc.", a.BlueprintId);
            // INV-12: CreateNew never touches the live world.
            Assert.Empty(ecs.GetAllComponents<AreaComponent>());
        }

        // ── AreaBlueprintId resolution (WP1) ────────────────────────────────────────

        [Fact]
        public async Task List_Room_PopulatesAreaBlueprintId_OneHop()
        {
            var (catalog, _) = NewCatalog();

            // Create a room that references an area blueprint id directly.
            var roomDef = catalog.CreateNew(ContentKind.Room, "Entrance Hall");
            ((RoomTemplate)roomDef.Template).AreaId = "area.adhoc.target";
            await catalog.SaveAsync(roomDef);

            var list = catalog.List(ContentKind.Room);

            Assert.Single(list);
            Assert.Equal("area.adhoc.target", list[0].AreaBlueprintId);
        }

        [Fact]
        public async Task List_Room_BlankAreaId_YieldsNullAreaBlueprintId()
        {
            var (catalog, _) = NewCatalog();

            // Room with no AreaId set (defaults to empty string).
            var roomDef = catalog.CreateNew(ContentKind.Room, "Placeless Room");
            await catalog.SaveAsync(roomDef);

            var list = catalog.List(ContentKind.Room);

            Assert.Single(list);
            Assert.Null(list[0].AreaBlueprintId);
        }

        [Fact]
        public async Task List_Item_PopulatesAreaBlueprintId_FromRoomSpawnRule()
        {
            var (catalog, _) = NewCatalog();

            var itemDef = catalog.CreateNew(ContentKind.Item, "Longsword");
            await catalog.SaveAsync(itemDef);

            // Room with an area, whose spawn rule places the item.
            var roomDef = catalog.CreateNew(ContentKind.Room, "Armory");
            ((RoomTemplate)roomDef.Template).AreaId = "area.adhoc.castle";
            ((RoomTemplate)roomDef.Template).SpawnRules.Add(new SpawnRule(itemDef.BlueprintId, itemDef.BlueprintId, 1, 300));
            await catalog.SaveAsync(roomDef);

            var list = catalog.List(ContentKind.Item);

            Assert.Single(list);
            Assert.Equal("area.adhoc.castle", list[0].AreaBlueprintId);
        }

        [Fact]
        public async Task List_Mob_PopulatesAreaBlueprintId_FromRoomSpawnRule()
        {
            var (catalog, _) = NewCatalog();

            var mobDef = catalog.CreateNew(ContentKind.Mob, "Guard");
            await catalog.SaveAsync(mobDef);

            var roomDef = catalog.CreateNew(ContentKind.Room, "Guard Post");
            ((RoomTemplate)roomDef.Template).AreaId = "area.adhoc.fortress";
            ((RoomTemplate)roomDef.Template).SpawnRules.Add(new SpawnRule(mobDef.BlueprintId, mobDef.BlueprintId, 2, 60));
            await catalog.SaveAsync(roomDef);

            var list = catalog.List(ContentKind.Mob);

            Assert.Single(list);
            Assert.Equal("area.adhoc.fortress", list[0].AreaBlueprintId);
        }

        [Fact]
        public async Task List_Item_NoSpawnRule_YieldsNull_DoesNotThrow()
        {
            var (catalog, _) = NewCatalog();

            // No room rule names this item.
            var itemDef = catalog.CreateNew(ContentKind.Item, "Floating Orb");
            await catalog.SaveAsync(itemDef);

            var list = catalog.List(ContentKind.Item);

            Assert.Single(list);
            Assert.Null(list[0].AreaBlueprintId);
        }

        [Fact]
        public async Task List_Mob_NoSpawnRule_YieldsNull_DoesNotThrow()
        {
            var (catalog, _) = NewCatalog();

            var mobDef = catalog.CreateNew(ContentKind.Mob, "Wandering Spirit");
            await catalog.SaveAsync(mobDef);

            var list = catalog.List(ContentKind.Mob);

            Assert.Single(list);
            Assert.Null(list[0].AreaBlueprintId);
        }

        [Fact]
        public async Task List_Mob_RulesInTwoAreas_AttributesTheOrdinalLeastRoomsArea()
        {
            var (catalog, _) = NewCatalog();

            var mobDef = catalog.CreateNew(ContentKind.Mob, "Wolf");
            await catalog.SaveAsync(mobDef);

            foreach (var (roomId, areaId) in new[] { ("room.zzz", "area.north"), ("room.aaa", "area.south") })
            {
                var room = new RoomTemplate(roomId) { Name = roomId, AreaId = areaId };
                room.SpawnRules.Add(new SpawnRule(mobDef.BlueprintId, mobDef.BlueprintId, 1, 60));
                await catalog.SaveAsync(new ContentDefinition(ContentKind.Room, room));
            }

            var list = catalog.List(ContentKind.Mob);

            Assert.Equal("area.south", Assert.Single(list).AreaBlueprintId);
        }

        [Fact]
        public async Task List_Item_SpawnRuleInRoomWithBlankAreaId_YieldsNull()
        {
            var (catalog, _) = NewCatalog();

            var itemDef = catalog.CreateNew(ContentKind.Item, "Orphan Item");
            await catalog.SaveAsync(itemDef);

            // Room exists but has no AreaId.
            var roomDef = catalog.CreateNew(ContentKind.Room, "Unassigned Room");
            ((RoomTemplate)roomDef.Template).SpawnRules.Add(new SpawnRule(itemDef.BlueprintId, itemDef.BlueprintId, 1, 300));
            await catalog.SaveAsync(roomDef);

            var list = catalog.List(ContentKind.Item);

            Assert.Single(list);
            Assert.Null(list[0].AreaBlueprintId);
        }

        [Fact]
        public async Task List_Area_AlwaysYieldsNullAreaBlueprintId()
        {
            var (catalog, _) = NewCatalog();

            var areaDef = catalog.CreateNew(ContentKind.Area, "The Wilds");
            await catalog.SaveAsync(areaDef);

            var list = catalog.List(ContentKind.Area);

            Assert.Single(list);
            Assert.Null(list[0].AreaBlueprintId);
        }

        // ── RoomsInArea query (WP1) ──────────────────────────────────────────────────

        [Fact]
        public async Task RoomsInArea_ReturnsOnlyMatchingRooms()
        {
            var (catalog, _) = NewCatalog();

            var r1 = catalog.CreateNew(ContentKind.Room, "Hall");
            ((RoomTemplate)r1.Template).AreaId = "area.adhoc.alpha";
            await catalog.SaveAsync(r1);

            var r2 = catalog.CreateNew(ContentKind.Room, "Cellar");
            ((RoomTemplate)r2.Template).AreaId = "area.adhoc.alpha";
            await catalog.SaveAsync(r2);

            var r3 = catalog.CreateNew(ContentKind.Room, "Rooftop");
            ((RoomTemplate)r3.Template).AreaId = "area.adhoc.beta";
            await catalog.SaveAsync(r3);

            var inAlpha = catalog.RoomsInArea("area.adhoc.alpha");

            Assert.Equal(2, inAlpha.Count);
            Assert.Contains(inAlpha, s => s.BlueprintId == r1.BlueprintId);
            Assert.Contains(inAlpha, s => s.BlueprintId == r2.BlueprintId);
            Assert.DoesNotContain(inAlpha, s => s.BlueprintId == r3.BlueprintId);
        }

        [Fact]
        public async Task RoomsInArea_ExcludesNonMatchingRooms()
        {
            var (catalog, _) = NewCatalog();

            var r1 = catalog.CreateNew(ContentKind.Room, "Tower");
            ((RoomTemplate)r1.Template).AreaId = "area.adhoc.beta";
            await catalog.SaveAsync(r1);

            var inAlpha = catalog.RoomsInArea("area.adhoc.alpha");

            Assert.Empty(inAlpha);
        }

        [Fact]
        public void RoomsInArea_UnknownAreaId_ReturnsEmpty()
        {
            var (catalog, _) = NewCatalog();

            // No rooms written — content dir is empty.
            var result = catalog.RoomsInArea("area.adhoc.unknown");

            Assert.Empty(result);
        }

        [Fact]
        public async Task RoomsInArea_UnknownAreaId_WithSomeRoomsOnDisk_ReturnsEmpty()
        {
            var (catalog, _) = NewCatalog();

            var r1 = catalog.CreateNew(ContentKind.Room, "Cave");
            ((RoomTemplate)r1.Template).AreaId = "area.adhoc.gamma";
            await catalog.SaveAsync(r1);

            var result = catalog.RoomsInArea("area.adhoc.unknown");

            Assert.Empty(result);
        }

        // ── WP2: Delete cascade-clear (one test per referrer type) ───────────────────

        [Fact]
        public async Task Delete_ClearAreaId_OnReferringRoom()
        {
            // Deleting room X clears AreaId on a room that references it.
            // (This tests the Room→Area path: delete area X, clear room.AreaId.)
            var (catalog, _) = NewCatalog();

            var area = catalog.CreateNew(ContentKind.Area, "The Area");
            await catalog.SaveAsync(area);

            var room = catalog.CreateNew(ContentKind.Room, "Foyer");
            ((RoomTemplate)room.Template).AreaId = area.BlueprintId;
            await catalog.SaveAsync(room);

            var result = await catalog.DeleteAsync(ContentKind.Area, area.BlueprintId);

            // Target file deleted.
            Assert.Null(catalog.Load(ContentKind.Area, area.BlueprintId));

            // Referring room's AreaId was cleared.
            var reloaded = (RoomTemplate)catalog.Load(ContentKind.Room, room.BlueprintId)!.Template;
            Assert.Empty(reloaded.AreaId);

            // Result enumerates the edit.
            Assert.Equal(area.BlueprintId, result.DeletedBlueprintId);
            Assert.Single(result.CascadeEdits);
            Assert.Equal(ContentKind.Room, result.CascadeEdits[0].ReferrerKind);
            Assert.Equal(room.BlueprintId, result.CascadeEdits[0].ReferrerBlueprintId);
            Assert.Equal("AreaId", result.CascadeEdits[0].FieldLabel);
        }

        [Fact]
        public async Task Delete_RemovesExitEntry_OnReferringRoom()
        {
            // Deleting room X removes the exit entry on a room that points to X.
            var (catalog, _) = NewCatalog();

            var targetRoom = catalog.CreateNew(ContentKind.Room, "East Room");
            await catalog.SaveAsync(targetRoom);

            var sourceRoom = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)sourceRoom.Template).Exits[Direction.East] = targetRoom.BlueprintId;
            await catalog.SaveAsync(sourceRoom);

            var result = await catalog.DeleteAsync(ContentKind.Room, targetRoom.BlueprintId);

            // Target file deleted.
            Assert.Null(catalog.Load(ContentKind.Room, targetRoom.BlueprintId));

            // Source room's East exit removed.
            var reloaded = (RoomTemplate)catalog.Load(ContentKind.Room, sourceRoom.BlueprintId)!.Template;
            Assert.False(reloaded.Exits.ContainsKey(Direction.East));

            // Result enumerates the cascade edit.
            Assert.Single(result.CascadeEdits);
            Assert.Equal("Exits[East]", result.CascadeEdits[0].FieldLabel);
        }

        [Fact]
        public async Task Delete_RemovesRoomFromAreaRoomsList()
        {
            // Deleting room X removes X from a referring area's Rooms list.
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Cave Chamber");
            await catalog.SaveAsync(room);

            var area = catalog.CreateNew(ContentKind.Area, "The Cave");
            ((AreaTemplate)area.Template).Rooms.Add(room.BlueprintId);
            await catalog.SaveAsync(area);

            var result = await catalog.DeleteAsync(ContentKind.Room, room.BlueprintId);

            // Target file deleted.
            Assert.Null(catalog.Load(ContentKind.Room, room.BlueprintId));

            // Room removed from area's Rooms list.
            var reloadedArea = (AreaTemplate)catalog.Load(ContentKind.Area, area.BlueprintId)!.Template;
            Assert.DoesNotContain(room.BlueprintId, reloadedArea.Rooms);

            // Result enumerates the cascade edit.
            Assert.Contains(result.CascadeEdits, e =>
                e.ReferrerKind == ContentKind.Area
                && e.ReferrerBlueprintId == area.BlueprintId
                && e.FieldLabel == "Rooms[]");
        }

        [Fact]
        public async Task Delete_TouchesNoEntityService_NoSqlite()
        {
            // INV-22/23: The catalog ctor has no EntityService or persistence port.
            // Structural assertion: only file/writer ops occur — the ecs from NewCatalog()
            // has nothing added to it by the delete operation.
            var (catalog, ecs) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Delete-Test Room");
            await catalog.SaveAsync(room);

            var entityCountBefore = ecs.GetAllComponents<RoomComponent>().Count();

            await catalog.DeleteAsync(ContentKind.Room, room.BlueprintId);

            // EntityService is completely unchanged — delete is file-only.
            Assert.Equal(entityCountBefore, ecs.GetAllComponents<RoomComponent>().Count());

            // The catalog's ctor signature takes no EntityService or IPersistenceSystem —
            // verified by the fact that NewCatalog() constructs it without those deps
            // and all Delete operations above succeed without them.
        }

        // ── WP2: Warn-but-allow save ──────────────────────────────────────────────────

        [Fact]
        public async Task SaveAsync_WarnButAllow_OnDanglingAreaId_FileWritten()
        {
            // A structurally valid room with a non-resolving AreaId →
            // Success = true, Warnings non-empty, AND the YAML file is written.
            var (catalog, _) = NewCatalog();

            var roomDef = catalog.CreateNew(ContentKind.Room, "Orphan Room");
            ((RoomTemplate)roomDef.Template).AreaId = "area.adhoc.nonexistent";

            var result = await catalog.SaveAsync(roomDef);

            Assert.True(result.Success);
            Assert.NotEmpty(result.Warnings);
            Assert.Contains("area.adhoc.nonexistent", result.Warnings[0]);
            // File must be present on disk.
            Assert.NotNull(catalog.Load(ContentKind.Room, roomDef.BlueprintId));
        }

        [Fact]
        public async Task SaveAsync_StructuralFailure_StillBlocks_NoFileWritten()
        {
            // A structurally invalid definition → Failed, no file written (regression guard).
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Area, "Bad Area");
            // Aspect weights sum to 60, not 100 — structurally invalid.
            ((AreaTemplate)def.Template).AspectAffinities =
                new Dictionary<AspectId, int> { [AspectId.Fire] = 60 };

            var result = await catalog.SaveAsync(def);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            Assert.Null(catalog.Load(ContentKind.Area, def.BlueprintId));
        }

        [Fact]
        public async Task SaveAsync_NoWarnings_WhenAllRefsResolve()
        {
            // A valid room whose AreaId resolves → Success, empty Warnings.
            var (catalog, _) = NewCatalog();

            var area = catalog.CreateNew(ContentKind.Area, "Real Area");
            await catalog.SaveAsync(area);

            var room = catalog.CreateNew(ContentKind.Room, "Connected Room");
            ((RoomTemplate)room.Template).AreaId = area.BlueprintId;

            var result = await catalog.SaveAsync(room);

            Assert.True(result.Success);
            Assert.Empty(result.Warnings);
        }

        // ── WP2: Bidirectional room save ─────────────────────────────────────────────

        [Fact]
        public async Task SaveRoomAsync_Bidirectional_WritesInverseExit()
        {
            // Saving room A east→B with bidirectional=true writes B's west→A.
            var (catalog, _) = NewCatalog();

            var roomB = catalog.CreateNew(ContentKind.Room, "East Room");
            await catalog.SaveAsync(roomB);

            var roomA = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)roomA.Template).Exits[Direction.East] = roomB.BlueprintId;

            var result = await catalog.SaveRoomAsync((RoomTemplate)roomA.Template, bidirectional: true);

            Assert.True(result.Success);
            Assert.Empty(result.Warnings);

            // B's west exit was written.
            var reloadedB = (RoomTemplate)catalog.Load(ContentKind.Room, roomB.BlueprintId)!.Template;
            Assert.True(reloadedB.Exits.TryGetValue(Direction.West, out var westTarget));
            Assert.Equal(roomA.BlueprintId, westTarget);
        }

        [Fact]
        public async Task SaveRoomAsync_Bidirectional_Conflict_WarnAndSkip()
        {
            // B already has west→C; saving A east→B bidirectional warns and does NOT overwrite B.
            var (catalog, _) = NewCatalog();

            var roomC = catalog.CreateNew(ContentKind.Room, "Third Room");
            await catalog.SaveAsync(roomC);

            var roomB = catalog.CreateNew(ContentKind.Room, "East Room");
            ((RoomTemplate)roomB.Template).Exits[Direction.West] = roomC.BlueprintId;
            await catalog.SaveAsync(roomB);

            var roomA = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)roomA.Template).Exits[Direction.East] = roomB.BlueprintId;

            var result = await catalog.SaveRoomAsync((RoomTemplate)roomA.Template, bidirectional: true);

            Assert.True(result.Success);
            Assert.NotEmpty(result.Warnings);
            Assert.Contains(roomB.BlueprintId, result.Warnings[0]);

            // B's west exit is unchanged (still points to C, not A).
            var reloadedB = (RoomTemplate)catalog.Load(ContentKind.Room, roomB.BlueprintId)!.Template;
            Assert.Equal(roomC.BlueprintId, reloadedB.Exits[Direction.West]);
        }

        [Fact]
        public async Task SaveRoomAsync_Bidirectional_AlreadyCorrect_SilentNoOp()
        {
            // B already has west→A; saving A east→B bidirectional produces no warning and no rewrite.
            var (catalog, _) = NewCatalog();

            var roomB = catalog.CreateNew(ContentKind.Room, "East Room");
            // We don't know roomA's blueprint id yet — create A first, then save B with the inverse.
            var roomA = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)roomA.Template).Exits[Direction.East] = roomB.BlueprintId;
            ((RoomTemplate)roomB.Template).Exits[Direction.West] = roomA.BlueprintId;

            await catalog.SaveAsync(roomB);
            await catalog.SaveAsync(roomA);  // Write A first so both exist on disk

            // Now save A again bidirectionally — B already has the correct inverse.
            var result = await catalog.SaveRoomAsync((RoomTemplate)roomA.Template, bidirectional: true);

            Assert.True(result.Success);
            Assert.Empty(result.Warnings);

            // B is unchanged.
            var reloadedB = (RoomTemplate)catalog.Load(ContentKind.Room, roomB.BlueprintId)!.Template;
            Assert.Equal(roomA.BlueprintId, reloadedB.Exits[Direction.West]);
        }

        [Fact]
        public async Task SaveRoomAsync_Bidirectional_SelfLoop_SilentNoOp()
        {
            // A room whose exit points at itself (self-loop) → no write, no warning.
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Mirror Room");
            ((RoomTemplate)room.Template).Exits[Direction.North] = room.BlueprintId;
            await catalog.SaveAsync(room);

            var result = await catalog.SaveRoomAsync((RoomTemplate)room.Template, bidirectional: true);

            Assert.True(result.Success);
            Assert.Empty(result.Warnings);
        }

        [Fact]
        public async Task SaveRoomAsync_Bidirectional_False_DoesNotWriteInverse()
        {
            // Bidirectional=false behaves like SaveAsync — no inverse exit written.
            var (catalog, _) = NewCatalog();

            var roomB = catalog.CreateNew(ContentKind.Room, "Target Room");
            await catalog.SaveAsync(roomB);

            var roomA = catalog.CreateNew(ContentKind.Room, "Source Room");
            ((RoomTemplate)roomA.Template).Exits[Direction.North] = roomB.BlueprintId;

            await catalog.SaveRoomAsync((RoomTemplate)roomA.Template, bidirectional: false);

            // B has no south exit.
            var reloadedB = (RoomTemplate)catalog.Load(ContentKind.Room, roomB.BlueprintId)!.Template;
            Assert.False(reloadedB.Exits.ContainsKey(Direction.South));
        }

        // ── RemoveRoomExitAsync policy matrix (world-editor-grid Postcondition 6) ─────

        [Fact]
        public async Task RemoveRoomExitAsync_RemovesSourceExit_AndWritesSource()
        {
            var (catalog, _) = NewCatalog();

            var roomB = catalog.CreateNew(ContentKind.Room, "East Room");
            await catalog.SaveAsync(roomB);

            var roomA = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)roomA.Template).Exits[Direction.East] = roomB.BlueprintId;
            await catalog.SaveAsync(roomA);

            var result = await catalog.RemoveRoomExitAsync(roomA.BlueprintId, Direction.East, bidirectional: false);

            Assert.True(result.Success);
            var reloadedA = (RoomTemplate)catalog.Load(ContentKind.Room, roomA.BlueprintId)!.Template;
            Assert.False(reloadedA.Exits.ContainsKey(Direction.East));
        }

        [Fact]
        public async Task RemoveRoomExitAsync_Bidirectional_RemovesReciprocal_WhenItPointsBack()
        {
            var (catalog, _) = NewCatalog();

            var roomB = catalog.CreateNew(ContentKind.Room, "East Room");
            var roomA = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)roomA.Template).Exits[Direction.East] = roomB.BlueprintId;
            ((RoomTemplate)roomB.Template).Exits[Direction.West] = roomA.BlueprintId;
            await catalog.SaveAsync(roomB);
            await catalog.SaveAsync(roomA);

            var result = await catalog.RemoveRoomExitAsync(roomA.BlueprintId, Direction.East, bidirectional: true);

            Assert.True(result.Success);
            var reloadedA = (RoomTemplate)catalog.Load(ContentKind.Room, roomA.BlueprintId)!.Template;
            var reloadedB = (RoomTemplate)catalog.Load(ContentKind.Room, roomB.BlueprintId)!.Template;
            Assert.False(reloadedA.Exits.ContainsKey(Direction.East));
            Assert.False(reloadedB.Exits.ContainsKey(Direction.West));
        }

        [Fact]
        public async Task RemoveRoomExitAsync_Bidirectional_LeavesForeignInverseUntouched()
        {
            // B's west exit points at C, not A — removing A's east exit must not touch B's west exit.
            var (catalog, _) = NewCatalog();

            var roomC = catalog.CreateNew(ContentKind.Room, "Third Room");
            await catalog.SaveAsync(roomC);

            var roomB = catalog.CreateNew(ContentKind.Room, "East Room");
            ((RoomTemplate)roomB.Template).Exits[Direction.West] = roomC.BlueprintId;
            await catalog.SaveAsync(roomB);

            var roomA = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)roomA.Template).Exits[Direction.East] = roomB.BlueprintId;
            await catalog.SaveAsync(roomA);

            var result = await catalog.RemoveRoomExitAsync(roomA.BlueprintId, Direction.East, bidirectional: true);

            Assert.True(result.Success);
            var reloadedA = (RoomTemplate)catalog.Load(ContentKind.Room, roomA.BlueprintId)!.Template;
            var reloadedB = (RoomTemplate)catalog.Load(ContentKind.Room, roomB.BlueprintId)!.Template;
            Assert.False(reloadedA.Exits.ContainsKey(Direction.East));
            Assert.Equal(roomC.BlueprintId, reloadedB.Exits[Direction.West]);
        }

        [Fact]
        public async Task RemoveRoomExitAsync_AbsentExit_IsNoOpSuccess()
        {
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Empty Room");
            await catalog.SaveAsync(room);

            var result = await catalog.RemoveRoomExitAsync(room.BlueprintId, Direction.North, bidirectional: true);

            Assert.True(result.Success);
            Assert.Empty(result.Warnings);
        }

        [Fact]
        public async Task RemoveRoomExitAsync_UnknownRoom_Fails()
        {
            var (catalog, _) = NewCatalog();

            var result = await catalog.RemoveRoomExitAsync("room.nonexistent", Direction.North, bidirectional: false);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
        }

        // ── RenameAsync — own file + cascade (blueprint-id-editing) ─────────────────

        [Fact]
        public async Task Rename_WritesNewFile_DeletesOld()
        {
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Old Name");
            ((RoomTemplate)room.Template).Description = "A cozy room.";
            await catalog.SaveAsync(room);

            var result = await catalog.RenameAsync(ContentKind.Room, room.BlueprintId, "room.new-id");

            Assert.True(result.Success);
            Assert.Null(catalog.Load(ContentKind.Room, room.BlueprintId));
            var renamed = catalog.Load(ContentKind.Room, "room.new-id");
            Assert.NotNull(renamed);
            Assert.Equal("Old Name", ((RoomTemplate)renamed!.Template).Name);
            Assert.Equal("A cozy room.", ((RoomTemplate)renamed.Template).Description);
        }

        [Fact]
        public async Task Rename_RewritesReferrer_AreaId()
        {
            var (catalog, _) = NewCatalog();

            var area = catalog.CreateNew(ContentKind.Area, "Old Area");
            await catalog.SaveAsync(area);

            var room = catalog.CreateNew(ContentKind.Room, "Foyer");
            ((RoomTemplate)room.Template).AreaId = area.BlueprintId;
            await catalog.SaveAsync(room);

            var result = await catalog.RenameAsync(ContentKind.Area, area.BlueprintId, "area.new-id");

            Assert.True(result.Success);
            var reloadedRoom = (RoomTemplate)catalog.Load(ContentKind.Room, room.BlueprintId)!.Template;
            Assert.Equal("area.new-id", reloadedRoom.AreaId);
            Assert.Contains(result.CascadeEdits, e =>
                e.ReferrerKind == ContentKind.Room && e.ReferrerBlueprintId == room.BlueprintId && e.FieldLabel == "AreaId");
        }

        [Fact]
        public async Task Rename_Area_PreservesDesignation()
        {
            var (catalog, _) = NewCatalog();

            var area = catalog.CreateNew(ContentKind.Area, "Wilds");
            ((AreaTemplate)area.Template).Designation = AreaDesignation.Of(0, 1, 2);
            await catalog.SaveAsync(area);

            var result = await catalog.RenameAsync(ContentKind.Area, area.BlueprintId, "area.wilds-renamed");

            Assert.True(result.Success);
            var renamed = (AreaTemplate)catalog.Load(ContentKind.Area, "area.wilds-renamed")!.Template;
            Assert.Equal(AreaDesignation.Of(0, 1, 2), renamed.Designation);
        }

        [Fact]
        public async Task Rename_RewritesReferrer_ExitDirection()
        {
            var (catalog, _) = NewCatalog();

            var targetRoom = catalog.CreateNew(ContentKind.Room, "East Room");
            await catalog.SaveAsync(targetRoom);

            var sourceRoom = catalog.CreateNew(ContentKind.Room, "West Room");
            ((RoomTemplate)sourceRoom.Template).Exits[Direction.East] = targetRoom.BlueprintId;
            await catalog.SaveAsync(sourceRoom);

            var result = await catalog.RenameAsync(ContentKind.Room, targetRoom.BlueprintId, "room.east-renamed");

            Assert.True(result.Success);
            var reloadedSource = (RoomTemplate)catalog.Load(ContentKind.Room, sourceRoom.BlueprintId)!.Template;
            Assert.Equal("room.east-renamed", reloadedSource.Exits[Direction.East]);
            Assert.Contains(result.CascadeEdits, e => e.FieldLabel == "Exits[East]");
        }

        [Fact]
        public async Task Rename_RewritesReferrer_AreaRoomsList()
        {
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Cave Chamber");
            await catalog.SaveAsync(room);

            var area = catalog.CreateNew(ContentKind.Area, "The Cave");
            ((AreaTemplate)area.Template).Rooms.Add(room.BlueprintId);
            await catalog.SaveAsync(area);

            var result = await catalog.RenameAsync(ContentKind.Room, room.BlueprintId, "room.cave-2");

            Assert.True(result.Success);
            var reloadedArea = (AreaTemplate)catalog.Load(ContentKind.Area, area.BlueprintId)!.Template;
            Assert.Contains("room.cave-2", reloadedArea.Rooms);
            Assert.DoesNotContain(room.BlueprintId, reloadedArea.Rooms);
            Assert.Contains(result.CascadeEdits, e =>
                e.ReferrerKind == ContentKind.Area && e.FieldLabel == "Rooms[]");
        }

        [Fact]
        public async Task Rename_RewritesReferrer_RoomSpawnRule_KeepingTheRuleId()
        {
            var (catalog, _) = NewCatalog();

            var mob = catalog.CreateNew(ContentKind.Mob, "Goblin");
            await catalog.SaveAsync(mob);

            var room = catalog.CreateNew(ContentKind.Room, "Spawn Room");
            ((RoomTemplate)room.Template).SpawnRules.Add(new SpawnRule("goblins", mob.BlueprintId, 3, 60));
            await catalog.SaveAsync(room);

            var result = await catalog.RenameAsync(ContentKind.Mob, mob.BlueprintId, "mob.goblin-2");

            Assert.True(result.Success);
            var reloadedRoom = (RoomTemplate)catalog.Load(ContentKind.Room, room.BlueprintId)!.Template;
            var rule = Assert.Single(reloadedRoom.SpawnRules);
            Assert.Equal(new SpawnRule("goblins", "mob.goblin-2", 3, 60), rule);
            Assert.Contains(result.CascadeEdits, e =>
                e.ReferrerKind == ContentKind.Room && e.FieldLabel == "SpawnRules[goblins]");
        }

        [Fact]
        public async Task Rename_RewritesOwnSelfLoopExit()
        {
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Mirror Room");
            ((RoomTemplate)room.Template).Exits[Direction.North] = room.BlueprintId;
            await catalog.SaveAsync(room);

            var result = await catalog.RenameAsync(ContentKind.Room, room.BlueprintId, "room.mirror-2");

            Assert.True(result.Success);
            var renamed = (RoomTemplate)catalog.Load(ContentKind.Room, "room.mirror-2")!.Template;
            Assert.Equal("room.mirror-2", renamed.Exits[Direction.North]);
            // No redundant external cascade edit for the self-reference (excluded per Design notes OQ4).
            Assert.DoesNotContain(result.CascadeEdits, e => e.ReferrerBlueprintId == room.BlueprintId);
        }

        [Fact]
        public async Task Rename_RefusesCollision_NoWrite_OldFileIntact()
        {
            var (catalog, _) = NewCatalog();

            var roomA = catalog.CreateNew(ContentKind.Room, "Room A");
            await catalog.SaveAsync(roomA);

            var roomB = catalog.CreateNew(ContentKind.Room, "Room B");
            await catalog.SaveAsync(roomB);

            var result = await catalog.RenameAsync(ContentKind.Room, roomA.BlueprintId, roomB.BlueprintId);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            Assert.NotNull(catalog.Load(ContentKind.Room, roomA.BlueprintId));
            var untouchedB = (RoomTemplate)catalog.Load(ContentKind.Room, roomB.BlueprintId)!.Template;
            Assert.Equal("Room B", untouchedB.Name);
        }

        [Theory]
        [InlineData("room/bad")]
        [InlineData("room..bad")]
        [InlineData("room#bad")]
        public async Task Rename_RefusesMalformedId_NoWrite(string badId)
        {
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Valid Room");
            await catalog.SaveAsync(room);

            var result = await catalog.RenameAsync(ContentKind.Room, room.BlueprintId, badId);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            Assert.NotNull(catalog.Load(ContentKind.Room, room.BlueprintId));
        }

        [Fact]
        public async Task Rename_MissingTarget_Fails()
        {
            var (catalog, _) = NewCatalog();

            var result = await catalog.RenameAsync(ContentKind.Room, "room.nonexistent", "room.new-id");

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
        }

        [Fact]
        public async Task Rename_KindPrefixMismatch_Warns_NotRefuses()
        {
            var (catalog, _) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Prefixed Room");
            await catalog.SaveAsync(room);

            var result = await catalog.RenameAsync(ContentKind.Room, room.BlueprintId, "not-prefixed-id");

            Assert.True(result.Success);
            Assert.NotEmpty(result.Warnings);
            Assert.NotNull(catalog.Load(ContentKind.Room, "not-prefixed-id"));
        }

        [Fact]
        public async Task Rename_StartingRoom_EmitsAdvisoryWarning_NoConfigOrSqliteWrite()
        {
            var (catalog, ecs) = NewCatalog();

            // The catalog's configured fallback (NewCatalog) is "room.crossroads".
            var startingRoom = catalog.CreateNew(ContentKind.Room, "Crossroads", "room.crossroads");
            await catalog.CreateAsync(startingRoom);

            var entityCountBefore = ecs.GetAllComponents<RoomComponent>().Count();

            var result = await catalog.RenameAsync(ContentKind.Room, "room.crossroads", "room.new-crossroads");

            Assert.True(result.Success);
            Assert.Contains(result.Warnings, w => w.Contains("StartingRoomBlueprintId"));
            // Structural: no live entity mutation from rename (no SQLite/EntityService touch, INV-22/23).
            Assert.Equal(entityCountBefore, ecs.GetAllComponents<RoomComponent>().Count());
        }

        [Fact]
        public async Task Rename_BestEffort_ContinuesPastReferrerFailure()
        {
            var (catalog, _) = NewCatalog(out var contentDir);

            var target = catalog.CreateNew(ContentKind.Room, "Target Room");
            await catalog.SaveAsync(target);

            var lockedReferrer = catalog.CreateNew(ContentKind.Room, "Locked Referrer");
            ((RoomTemplate)lockedReferrer.Template).Exits[Direction.East] = target.BlueprintId;
            await catalog.SaveAsync(lockedReferrer);

            var healthyReferrer = catalog.CreateNew(ContentKind.Room, "Healthy Referrer");
            ((RoomTemplate)healthyReferrer.Template).Exits[Direction.West] = target.BlueprintId;
            await catalog.SaveAsync(healthyReferrer);

            var lockedPath = Path.Combine(contentDir, "rooms", lockedReferrer.BlueprintId + ".yaml");

            ContentRenameResult result;
            using (new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                result = await catalog.RenameAsync(ContentKind.Room, target.BlueprintId, "room.target-renamed");
            }

            // Best-effort: the rename overall still succeeds; the locked referrer is skipped.
            Assert.True(result.Success);
            Assert.DoesNotContain(result.CascadeEdits, e => e.ReferrerBlueprintId == lockedReferrer.BlueprintId);
            Assert.Contains(result.CascadeEdits, e => e.ReferrerBlueprintId == healthyReferrer.BlueprintId);

            var reloadedHealthy = (RoomTemplate)catalog.Load(ContentKind.Room, healthyReferrer.BlueprintId)!.Template;
            Assert.Equal("room.target-renamed", reloadedHealthy.Exits[Direction.West]);

            // Locked referrer's file was never touched — still points at the old id.
            var reloadedLocked = (RoomTemplate)catalog.Load(ContentKind.Room, lockedReferrer.BlueprintId)!.Template;
            Assert.Equal(target.BlueprintId, reloadedLocked.Exits[Direction.East]);
        }

        [Fact]
        public async Task Rename_TouchesNoEntityService_NoSqlite()
        {
            // INV-22/23 structural guard, mirrors Delete_TouchesNoEntityService_NoSqlite.
            var (catalog, ecs) = NewCatalog();

            var room = catalog.CreateNew(ContentKind.Room, "Rename-Test Room");
            await catalog.SaveAsync(room);

            var entityCountBefore = ecs.GetAllComponents<RoomComponent>().Count();

            await catalog.RenameAsync(ContentKind.Room, room.BlueprintId, "room.renamed");

            Assert.Equal(entityCountBefore, ecs.GetAllComponents<RoomComponent>().Count());
        }

        // ── Delete parity — the spawn-rule edge fix applies to delete uniformly ──────

        [Fact]
        public async Task Delete_RemovesRoomSpawnRule_ReferencingDeletedMob()
        {
            var (catalog, _) = NewCatalog();

            var mob = catalog.CreateNew(ContentKind.Mob, "Goblin");
            await catalog.SaveAsync(mob);

            var room = catalog.CreateNew(ContentKind.Room, "Spawn Room");
            ((RoomTemplate)room.Template).SpawnRules.Add(new SpawnRule(mob.BlueprintId, mob.BlueprintId, 3, 60));
            await catalog.SaveAsync(room);

            var result = await catalog.DeleteAsync(ContentKind.Mob, mob.BlueprintId);

            Assert.Null(catalog.Load(ContentKind.Mob, mob.BlueprintId));
            var reloadedRoom = (RoomTemplate)catalog.Load(ContentKind.Room, room.BlueprintId)!.Template;
            Assert.DoesNotContain(reloadedRoom.SpawnRules, r => r.BlueprintId == mob.BlueprintId);
            Assert.Contains(result.CascadeEdits, e =>
                e.ReferrerKind == ContentKind.Room && e.FieldLabel == $"SpawnRules[{mob.BlueprintId}]");
        }

        [Fact]
        public async Task Delete_RemovesRoomSpawnRule_ReferencingDeletedItem()
        {
            var (catalog, _) = NewCatalog();

            var item = catalog.CreateNew(ContentKind.Item, "Healing Potion");
            await catalog.SaveAsync(item);

            var room = catalog.CreateNew(ContentKind.Room, "Spawn Room");
            ((RoomTemplate)room.Template).SpawnRules.Add(new SpawnRule(item.BlueprintId, item.BlueprintId, 2, 15));
            await catalog.SaveAsync(room);

            var result = await catalog.DeleteAsync(ContentKind.Item, item.BlueprintId);

            Assert.Null(catalog.Load(ContentKind.Item, item.BlueprintId));
            var reloadedRoom = (RoomTemplate)catalog.Load(ContentKind.Room, room.BlueprintId)!.Template;
            Assert.DoesNotContain(reloadedRoom.SpawnRules, r => r.BlueprintId == item.BlueprintId);
            Assert.Contains(result.CascadeEdits, e =>
                e.ReferrerKind == ContentKind.Room && e.FieldLabel == $"SpawnRules[{item.BlueprintId}]");
        }

        // ── Create-with-id (choose-at-creation) ──────────────────────────────────────

        [Fact]
        public async Task CreateWithId_UsesDeliberateId_RoundTrips()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Area, "Chosen Area", "area.deliberate");
            var result = await catalog.CreateAsync(def);

            Assert.True(result.Success);
            var loaded = catalog.Load(ContentKind.Area, "area.deliberate");
            Assert.NotNull(loaded);
            Assert.Equal("Chosen Area", ((AreaTemplate)loaded!.Template).Name);
        }

        [Fact]
        public async Task CreateWithId_RefusesTakenId()
        {
            var (catalog, _) = NewCatalog();

            var first = catalog.CreateNew(ContentKind.Area, "First", "area.dup");
            await catalog.CreateAsync(first);

            var second = catalog.CreateNew(ContentKind.Area, "Second", "area.dup");
            var result = await catalog.CreateAsync(second);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            var loaded = (AreaTemplate)catalog.Load(ContentKind.Area, "area.dup")!.Template;
            Assert.Equal("First", loaded.Name);
        }

        [Fact]
        public async Task CreateWithId_RefusesMalformedId()
        {
            var (catalog, _) = NewCatalog();

            var def = catalog.CreateNew(ContentKind.Area, "Bad Id Area", "area/bad");
            var result = await catalog.CreateAsync(def);

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
        }

        // ── World manifest: rename cascade (T9) ─────────────────────────────────────

        private const string MalformedManifest = "startingRoomId: [unclosed\n  : : :";

        private static string ManifestPath(string contentDir) => Path.Combine(contentDir, "world.yaml");

        [Fact]
        public async Task Rename_ManifestStartingRoom_RewritesWorldYaml()
        {
            var (catalog, _) = NewCatalog(out var contentDir);
            await catalog.CreateAsync(catalog.CreateNew(ContentKind.Room, "Hub", "room.hub"));
            File.WriteAllText(ManifestPath(contentDir), "schemaVersion: 1\nstartingRoomId: room.hub\n");

            var result = await catalog.RenameAsync(ContentKind.Room, "room.hub", "room.plaza");

            Assert.True(result.Success);
            Assert.Equal("room.plaza", catalog.Load().Manifest.StartingRoomId);
            Assert.Contains(result.Warnings, w => w.Contains("world.yaml"));
        }

        [Fact]
        public async Task Rename_NonStartingRoom_LeavesWorldYamlByteIdentical()
        {
            var (catalog, _) = NewCatalog(out var contentDir);
            await catalog.CreateAsync(catalog.CreateNew(ContentKind.Room, "Hub", "room.hub"));
            await catalog.CreateAsync(catalog.CreateNew(ContentKind.Room, "Side", "room.side"));
            File.WriteAllText(ManifestPath(contentDir), "schemaVersion: 1\nstartingRoomId: room.hub\n");
            var before = File.ReadAllBytes(ManifestPath(contentDir));

            var result = await catalog.RenameAsync(ContentKind.Room, "room.side", "room.alley");

            Assert.True(result.Success);
            Assert.Equal(before, File.ReadAllBytes(ManifestPath(contentDir)));
        }

        [Fact]
        public async Task Rename_Room_WithMalformedWorldYaml_IsRefused_AndNothingIsWritten()
        {
            var (catalog, _) = NewCatalog(out var contentDir);
            await catalog.CreateAsync(catalog.CreateNew(ContentKind.Room, "B", "room.b"));
            var a = catalog.CreateNew(ContentKind.Room, "A", "room.a");
            ((RoomTemplate)a.Template).Exits[Direction.East] = "room.b";
            await catalog.CreateAsync(a);
            File.WriteAllText(ManifestPath(contentDir), MalformedManifest);

            var snapshot = new Dictionary<string, byte[]>();
            foreach (var file in Directory.GetFiles(contentDir, "*", SearchOption.AllDirectories))
                snapshot[file] = File.ReadAllBytes(file);

            var result = await catalog.RenameAsync(ContentKind.Room, "room.b", "room.c");

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            var after = Directory.GetFiles(contentDir, "*", SearchOption.AllDirectories);
            Assert.Equal(snapshot.Keys.OrderBy(k => k), after.OrderBy(k => k));
            foreach (var (file, bytes) in snapshot)
                Assert.Equal(bytes, File.ReadAllBytes(file));
        }

        [Fact]
        public async Task Rename_NonRoom_IsUnaffected_ByMalformedWorldYaml()
        {
            var (catalog, _) = NewCatalog(out var contentDir);
            var item = catalog.CreateNew(ContentKind.Item, "Stone", "item.stone");
            await catalog.CreateAsync(item);
            File.WriteAllText(ManifestPath(contentDir), MalformedManifest);

            var result = await catalog.RenameAsync(ContentKind.Item, "item.stone", "item.pebble");

            Assert.True(result.Success, string.Join("; ", result.Errors));
        }

        // ── World manifest authoring: IWorldManifestAuthoring (T10) ─────────────────

        [Fact]
        public async Task ManifestSave_MalformedRoomId_IsRefused_AndNothingWritten()
        {
            var (catalog, _) = NewCatalog(out var contentDir);

            var result = await catalog.SaveAsync(new WorldManifest(1, "bad id with spaces"));

            Assert.False(result.Success);
            Assert.False(File.Exists(ManifestPath(contentDir)));
        }

        [Fact]
        public async Task ManifestSave_OverMalformedExistingFile_IsRefused_FileByteIdentical()
        {
            var (catalog, _) = NewCatalog(out var contentDir);
            await catalog.CreateAsync(catalog.CreateNew(ContentKind.Room, "Hub", "room.hub"));
            File.WriteAllText(ManifestPath(contentDir), MalformedManifest);
            var before = File.ReadAllBytes(ManifestPath(contentDir));

            var result = await catalog.SaveAsync(new WorldManifest(1, "room.hub"));

            Assert.False(result.Success);
            Assert.Equal(before, File.ReadAllBytes(ManifestPath(contentDir)));
        }

        [Fact]
        public async Task ManifestSave_UnknownRoom_SucceedsWithWarning()
        {
            var (catalog, _) = NewCatalog();

            var result = await catalog.SaveAsync(new WorldManifest(1, "room.nowhere"));

            Assert.True(result.Success);
            Assert.NotEmpty(result.Warnings);
            Assert.Equal("room.nowhere", catalog.Load().Manifest.StartingRoomId);
        }

        [Fact]
        public async Task ManifestSave_NullStartingRoom_WritesManifestWithoutDeclaration()
        {
            var (catalog, _) = NewCatalog(out var contentDir);

            var result = await catalog.SaveAsync(new WorldManifest(null, null));

            Assert.True(result.Success);
            Assert.True(File.Exists(ManifestPath(contentDir)));
            Assert.DoesNotContain("startingRoomId", File.ReadAllText(ManifestPath(contentDir)));
            Assert.Null(catalog.Load().Manifest.StartingRoomId);
        }

        [Fact]
        public async Task ManifestPreview_ResolvesOverCatalogRooms_WithConfigFallback()
        {
            var (catalog, _) = NewCatalog();
            await catalog.CreateAsync(catalog.CreateNew(ContentKind.Room, "Hub", "room.hub"));
            // The catalog's configured fallback (NewCatalog) is "room.crossroads".
            await catalog.CreateAsync(catalog.CreateNew(ContentKind.Room, "Crossroads", "room.crossroads"));

            var declared = catalog.Preview(new WorldManifest(1, "room.hub"));
            var undeclared = catalog.Preview(new WorldManifest(1, null));

            Assert.Equal("room.hub", declared.Preview.BlueprintId);
            Assert.Equal(StartingRoomSource.Manifest, declared.Preview.Source);
            Assert.Equal("room.crossroads", undeclared.Preview.BlueprintId);
            Assert.Equal(StartingRoomSource.Configuration, undeclared.Preview.Source);
            Assert.Equal("room.crossroads", undeclared.ConfigFallbackId);
        }
            // ── ISpawnRuleAuthoring (spawn-authoring T16) ────────────────────────────────

        private static async Task<string> SaveRoom(ContentDefinitionCatalog catalog, string id, string? areaId = null)
        {
            var room = new RoomTemplate(id) { Name = id, AreaId = areaId ?? string.Empty };
            Assert.True((await catalog.SaveAsync(new ContentDefinition(ContentKind.Room, room))).Success);
            return id;
        }

        private static RoomTemplate LoadRoom(ContentDefinitionCatalog catalog, string id) =>
            (RoomTemplate)catalog.Load(ContentKind.Room, id)!.Template;

        [Fact]
        public async Task UpsertSpawnRule_MintsABlankId_AndReplacesBySameId()
        {
            var (catalog, _) = NewCatalog();
            await SaveRoom(catalog, "room.cellar");

            var first = await catalog.UpsertSpawnRuleAsync("room.cellar", new SpawnRule("", "mob.rat", 2, 60));
            var second = await catalog.UpsertSpawnRuleAsync("room.cellar", new SpawnRule("", "mob.rat", 1, 30));
            Assert.True(first.Success);
            Assert.True(second.Success);
            Assert.Equal(new[] { "mob.rat", "mob.rat-2" }, LoadRoom(catalog, "room.cellar").SpawnRules.Select(r => r.Id));

            var replaced = await catalog.UpsertSpawnRuleAsync("room.cellar", new SpawnRule("MOB.RAT", "mob.rat", 5, 60));
            Assert.True(replaced.Success);
            var rules = LoadRoom(catalog, "room.cellar").SpawnRules;
            Assert.Equal(2, rules.Count);
            Assert.Equal(5, rules[0].Count);
        }

        [Fact]
        public async Task UpsertSpawnRule_RefusesAnInvalidRule_LeavingTheFileByteIdentical()
        {
            var (catalog, _) = NewCatalog(out var dir);
            await SaveRoom(catalog, "room.cellar");
            var path = Path.Combine(dir, "rooms", "room.cellar.yaml");
            var before = await File.ReadAllTextAsync(path);

            var result = await catalog.UpsertSpawnRuleAsync("room.cellar", new SpawnRule("rats", "mob.rat", 0, 60));

            Assert.False(result.Success);
            Assert.NotEmpty(result.Errors);
            Assert.Equal(before, await File.ReadAllTextAsync(path));
        }

        [Fact]
        public async Task UpsertAndRemoveSpawnRule_RefuseAnUnknownRoom()
        {
            var (catalog, _) = NewCatalog();

            Assert.False((await catalog.UpsertSpawnRuleAsync("room.none", new SpawnRule("", "mob.rat", 1, 60))).Success);
            Assert.False((await catalog.RemoveSpawnRuleAsync("room.none", "mob.rat")).Success);
        }

        [Fact]
        public async Task RemoveSpawnRule_RemovesById_AndRefusesAnUnknownId()
        {
            var (catalog, _) = NewCatalog();
            await SaveRoom(catalog, "room.cellar");
            await catalog.UpsertSpawnRuleAsync("room.cellar", new SpawnRule("rats", "mob.rat", 1, 60));
            await catalog.UpsertSpawnRuleAsync("room.cellar", new SpawnRule("bats", "mob.bat", 1, 60));

            Assert.True((await catalog.RemoveSpawnRuleAsync("room.cellar", "rats")).Success);
            Assert.False((await catalog.RemoveSpawnRuleAsync("room.cellar", "rats")).Success);
            Assert.Equal(new[] { "bats" }, LoadRoom(catalog, "room.cellar").SpawnRules.Select(r => r.Id));
        }

        [Fact]
        public async Task SpawnSitesFor_ListsEveryRoomRuleNamingTheMob_OrderedByRoom()
        {
            var (catalog, _) = NewCatalog();
            await SaveRoom(catalog, "room.zzz", "area.north");
            await SaveRoom(catalog, "room.aaa", "area.south");
            await catalog.UpsertSpawnRuleAsync("room.zzz", new SpawnRule("rats", "mob.rat", 2, 60));
            await catalog.UpsertSpawnRuleAsync("room.aaa", new SpawnRule("", "mob.rat", 1, 30));
            await catalog.UpsertSpawnRuleAsync("room.aaa", new SpawnRule("", "mob.bat", 1, 30));

            var sites = catalog.SpawnSitesFor(ContentKind.Mob, "mob.rat");

            Assert.Equal(new (string, string?, string)[] { ("room.aaa", "area.south", "mob.rat"), ("room.zzz", "area.north", "rats") },
                sites.Select(s => (s.RoomBlueprintId, s.AreaBlueprintId, s.Rule.Id)));
            Assert.Empty(catalog.SpawnSitesFor(ContentKind.Room, "mob.rat"));
        }

        // ── Legacy-shape reads (spawn-authoring T17) ─────────────────────────────────

        [Fact]
        public void Load_OfALegacyKeyFile_SurfacesTheShapeError_AndListSkipsIt()
        {
            var (catalog, _) = NewCatalog(out var dir);
            Directory.CreateDirectory(Path.Combine(dir, "mobs"));
            File.WriteAllText(Path.Combine(dir, "mobs", "mob.legacy.yaml"),
                "blueprintId: mob.legacy\nname: legacy\nspawnRoomBlueprintId: room.cellar\n");
            File.WriteAllText(Path.Combine(dir, "mobs", "mob.fine.yaml"), "blueprintId: mob.fine\nname: fine\n");

            var ex = Assert.Throws<ContentShapeException>(() => catalog.Load(ContentKind.Mob, "mob.legacy"));
            Assert.Contains("spawnRoomBlueprintId", ex.Message);

            Assert.Equal(new[] { "mob.fine" }, catalog.List(ContentKind.Mob).Select(s => s.BlueprintId));
        }
    }
}
