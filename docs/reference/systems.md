# Systems Reference

Living catalog of the systems **implemented** in Hedron (core and domain).

> **Frozen until the cleanup PR.** Add nothing; only fix a name or link `doc_drift.py` reports.

> Idealized designs for systems not yet built live in [`systems-planned.md`](systems-planned.md) — design intent only; do not assume anything there exists. Why implemented and planned are separated: [`../architecture/09-documentation.md`](../architecture/09-documentation.md).

---

## Classification

| | Core Systems | Domain Systems |
|---|---|---|
| **Purpose** | Mechanically generic | Game-specific rules |
| **Test** | "How does X work?" | "What are the rules for X?" |
| **References game concepts?** | No (processes labeled data only) | Yes (stealth, magic, combat…) |
| **Reusable in a different game?** | Yes | No |
| **Typical lifetime** | Singleton | Scoped / Singleton |

---

## Core Systems

### DefinitionRegistry / IRegistry (generic registry infrastructure)
**Purpose:** Uniform lookup contract and instance-based store for all definition families. Two type parameters let each family choose the key type that fits its nature: enum for fixed code-owned vocabularies (Aspect, Score), string for open/persisted/content-authored families (Ability, Effect). Instance-held rows are reload-shaped (a future `Reload(rows)` is additive without touching this contract).
**Location:** `Core/Systems/DefinitionRegistry.cs`
**Dependencies:** none.
```csharp
public interface IRegistry<TKey, TDef> where TKey : notnull
{
    bool TryGet(TKey key, out TDef definition);
    TDef Get(TKey key);
    IReadOnlyCollection<TKey> AllIds { get; }
    IReadOnlyCollection<TDef> All { get; }
}

// Abstract base — subclass supplies rows + key selector at construction.
public abstract class DefinitionRegistry<TKey, TDef> : IRegistry<TKey, TDef> { ... }
```
`AbilityRegistry`, `EffectRegistry`, and `StatRegistry` are all `DefinitionRegistry<TKey,TDef>` subclasses. `AspectRegistry` is the fourth consumer that anchored the extraction. Implemented (Phase 3 slice 11-d).

### Shared YAML definition store (`Core/Systems/Definitions/`)
**Purpose:** The one load/validate-shape/save path for YAML **definition families** (not world-content templates — those stay on `YamlContentSerializer`). Load/save only: each family keeps its own DTO ⇄ domain mapping, validation and warnings. Stateless and safe from any thread (YamlDotNet builders are created per call; INV-31); writes are atomic via `AtomicFileWrite`; reads use `FileShare.ReadWrite | Delete` so they never block a concurrent atomic replace. Multi-line strings are written as literal `|` blocks.
**Location:** `Core/Systems/Definitions/` — `YamlDocumentFile.cs`, `YamlDefinitionDirectory.cs`, `YamlReadResult.cs`, `YamlFileEntry.cs`, `YamlCodecOptions.cs`, `DefinitionValidation.cs` (+ internal `YamlCodec.cs`).
**Dependencies:** none (YamlDotNet).
```csharp
public sealed record YamlReadResult<TDto>(TDto? Dto, bool Exists, string? Error, Exception? Fault = null);
public sealed record YamlFileEntry(string Path, string FileName, string Name, string? Error);
public sealed record YamlCodecOptions(bool OmitNulls = false);   // camelCase + ignore-unmatched always on

public sealed class YamlDocumentFile<TDto>        // single-document families (standards, world manifest)
{   string Path; YamlReadResult<TDto> Read(); Task WriteAsync(TDto, CancellationToken); }

public sealed class YamlDefinitionDirectory<TDto> // one-file-per-definition families (scenarios, help topics)
{
    string Directory;
    IReadOnlyList<YamlFileEntry> List(Func<TDto, string?> nameOf);   // ordinal; unparseable files listed with Error
    YamlReadResult<TDto> Read(string path);
    Task<string> WriteAsync(string name, TDto dto, CancellationToken ct = default, string fallbackName = "definition"); // sanitized <name>.yaml, upsert
    bool Delete(string path);                                        // ArgumentException outside Directory; false when absent
}

public static class DefinitionValidation { InvalidOperationException Failed(string subject, IReadOnlyList<string> errors); }
```
`Read` **never throws**: a missing file is `Exists = false`; an unreadable/unparseable one carries `Error` plus the original exception in `Fault`, so a store whose public contract throws (standards, scenarios) rethrows it unchanged. Consumers: `BalanceStandardsStore`, `SimScenarioStore`, `WorldManifestStore`, the help-topic layer reader and authoring; guard-tested (no family builds its own YamlDotNet (de)serializer). Implemented (Phase 5 help-topics WP1 — the ≥3-instance extraction, INV-19).

### IContentReloadParticipant / ContentDiagnostic (core port)
**Purpose:** The re-derivation port for definition families that rebuild whenever world content loads. `WorldContentLoader` invokes every DI-registered participant, in registration order, after a **successful** `LoadAndSpawnAsync`/`ReloadAsync` (after `ResolveStartingRoom`), in every host that loads world content. **Warn-only:** participants report `ContentDiagnostic(Severity, Source, Message)` (`Warning` | `Error`) and never refuse a load; a throwing participant becomes one `Error` and the load succeeds; a refused reload runs none. Core-owned so World (the caller) and a participant's module never reference each other (INV-2).
**Location:** `Core/Systems/Definitions/IContentReloadParticipant.cs` · `ContentDiagnostic.cs`
```csharp
public interface IContentReloadParticipant
{
    string Name { get; }
    Task<IReadOnlyList<ContentDiagnostic>> RebuildAsync(CancellationToken ct = default);
}
```
Registrants: `HelpTopicReloadParticipant`. Shaped for later: the world manifest's resolution, standards live-reload, YAML-backed Ability/Effect. Implemented (Phase 5 help-topics WP2).

### BroadcastSystem
**Purpose:** Deliver typed `IOutputMessage` output to rooms, every session, or a single player. Each recipient's message is rendered by their transport's `IOutputFormatter` via `IOutputWriterFactory`, so callers never construct raw strings.
**Location:** [`Core/Systems/BroadcastSystem.cs`](../../Core/Systems/BroadcastSystem.cs) · interface [`Core/Systems/IBroadcastSystem.cs`](../../Core/Systems/IBroadcastSystem.cs)
**Dependencies:** `EntityService`, `ISessionManager`, `IOutputWriterFactory`, `IRoomContentsSystem` (core → core).
**Note:** Classified as output infrastructure rather than a pure-computation core system; it does I/O (calls `IOutputWriter` per recipient) as the designated multi-recipient fan-out seam. Extended in slice prog-6 with `SendToEntityAsync(playerEntityId, message)` — the intended single-recipient write, which resolves the session directly and no-ops when there is none; the older `SendToRoomAsync(room, msg, id => id == recipient)` workaround also demands a `LocationComponent` and silently drops the message without one (nineteen call sites still to migrate — see [`../roadmap/backlog.md`](../roadmap/backlog.md)). `SendRoomDescriptionAsync` builds the room view from the observer's ordered, stacked `IRoomContentsSystem` views (ordinal targeting): `OccupantNames` = the other players, `Mobs` and `Items` = `ListingRow(Name, Count)` lists in room order — the same order every room finder counts. Channel mode (global chat, newbie channel) is acknowledged backlog debt — needs channel-membership state. See [`../features/output/output-framework.md#broadcast-model`](../features/output/output-framework.md#broadcast-model) for the full broadcast design; see [`../features/communication/chat-system.md`](../features/communication/chat-system.md) for how the `say` command uses this seam.
Implemented (Phase 2, rewritten in Phase 3 slice 4).

### Selection substrate — TargetSpec, OrdinalSelector, EntityStacker, EntityMatchText (`Core/Systems/Selection/`)
**Purpose:** The shared, core-tier pieces of ordinal targeting ([command-framework.md — Targeting](../features/commands/command-framework.md#targeting)). `TargetSpec(Keyword, Ordinal = 1)` is the parsed target (`Parse("2.rat")`; `CanMatch` is false for ordinal < 1 or an empty keyword). `OrdinalSelector.TrySelect(ordered, spec, matchTextOf, out selected)` picks the Nth instance whose match text a keyword prefixes (case-insensitive; each instance counts once). `EntityStacker.Stack(ordered, keyOf)` groups instances with equal keys (adjacent or not) into `StackRow<T>(First, Members)` rows at the first member's position (a null key never stacks) and `Expand(rows)` restores the counted instance order. `EntityMatchText.Of`/`NameOf` give an entity's name + keywords (an item or mob) or display name (a player); `StackKeys.Default` keys on (`BlueprintId`, name), null for players and blueprint-less entities. Pure statics and records — no state, no events.
**Location:** `Core/Systems/Selection/TargetSpec.cs` · `OrdinalSelector.cs` · `EntityStacker.cs` · `EntityMatchText.cs`
**Dependencies:** `EntityService` (`EntityMatchText` only). Implemented (ordinal targeting, 5b-i).

### IPerceptionSystem / PerceptionSystem (core)
**Purpose:** The one perceive choke point: `CanPerceive(observerEntityId, entityId)`. Every ordered view filters through it, so a hidden entity takes no ordinal and is absent from listings. Returns `true` for everything today; future stealth/darkness/invisibility enter as state read here, never a per-view roll ([backlog](../roadmap/backlog.md)).
**Location:** `Core/Systems/Selection/IPerceptionSystem.cs` (interface and `PerceptionSystem`)
**Dependencies:** none. Registered as a singleton in `CompositionRoot`. Implemented (ordinal targeting, 5b-i).

### IRoomContentsSystem / RoomContentsSystem (core)
**Purpose:** The observer's ordered, stacked view of a room and its finders: `GetItems` / `GetMobs` / `GetPlayers(observer, room)` return `StackRow<uint>` rows in entity-id order, filtered through `IPerceptionSystem` (players exclude the observer and never stack); `TryFindItem` / `TryFindMob` / `TryFindPlayer(observer, room, TargetSpec, out id)` select over the expanded view. The one home for room lookup — the room view, `kill`/`consider`/abilities, `look`, `list` and `power` all read it. Read-only; no events.
**Location:** `Core/Systems/Selection/IRoomContentsSystem.cs` · `RoomContentsSystem.cs`
**Dependencies:** `EntityService`, `IPerceptionSystem`. Registered as a singleton in `CompositionRoot`. Implemented (ordinal targeting, 5b-i).

### Output Infrastructure (IOutputFormatter, IOutputFormatterRegistry, IOutputWriterFactory)
**Purpose:** Formatter pipeline that converts typed `IOutputMessage` shapes to transport-encoded strings before writing to sessions.
**Location:** [`Core/Output/`](../../Core/Output/) — `IOutputFormatter.cs`, `IOutputFormatterRegistry.cs`, `IOutputWriter.cs`, `IOutputWriterFactory.cs`, `TelnetOutputFormatter.cs`, `AgentOutputFormatter.cs`, `OutputFormatterRegistry.cs`, `NarrationMessage.cs`, `CommandRefusalMessage.cs`
**Dependencies:** `ISession` (for `TransportKey` and `SupportsColor`).

`IOutputFormatter` has one implementation per transport (`TransportKey` string). `IOutputFormatterRegistry` resolves the right formatter by `session.TransportKey`, falling back to the first registered if no exact match. `IOutputWriter` is the single-session output seam; `IOutputWriterFactory` creates one per request. `TelnetOutputFormatter` (`TransportKey = "telnet"`) applies the four-role ANSI palette (system/error/room-name/direction) and parses `<role>text</role>` inline markers. Strips all color when `session.SupportsColor == false`; a `NarrationMessage` subclass renders exactly as the equivalent `PlainMessage`. `AgentOutputFormatter` (`TransportKey = "playtest"`, registered second so telnet stays the fallback) renders one compact JSON object per message for playtest bots ([Flow 34](../architecture/flows/flow-34-playtest-world.md); rules in [`output.md`](../features/output/output.md#surfaces)). See [`../features/output/output-framework.md`](../features/output/output-framework.md) for the full design including the palette table, inline marker syntax, and transport extension points.

Implemented (Phase 3 slice 4).

### ComponentTypeRegistry
**Purpose:** Reflection-built map of every `IComponent` implementor; records which types carry `[Persistent]`.
**Location:** `Core/Systems/ComponentTypeRegistry.cs`
**Dependencies:** none (reflection over Core assembly).
```csharp
public interface IComponentTypeRegistry
{
    bool IsPersistent(Type componentType);
    Type? Resolve(string typeName);
    IReadOnlyList<Type> AllPersistentTypes();
}
```
Built once at construction; immutable thereafter. Implemented (Phase 3 slice 1).

### ComponentSerializer
**Purpose:** Serialize/deserialize individual `IComponent` instances to/from JSON.
**Location:** `Core/Systems/ComponentSerializer.cs`
**Dependencies:** `IComponentTypeRegistry`.
```csharp
public interface IComponentSerializer
{
    string Serialize(IComponent component);
    IComponent? Deserialize(string typeName, string data);
}
```
Uses `System.Text.Json` with camelCase policy and `JsonStringEnumConverter`. Implemented (Phase 3 slice 1).

### PersistenceSystem
**Purpose:** Save and load entity state using the two-level model backed by SQLite: an entity is written only if it carries `PersistentEntity`; among its components, only those tagged `[Persistent]` are included in the snapshot. Registers `EntityService.OnPersistentEntityDestroying` so every `DestroyEntity` call for a persistent entity automatically deletes its SQLite rows — no caller ever needs to clean up manually.
**Location:** `Core/Systems/PersistenceSystem.cs`
**Dependencies:** `EntityService`, `IComponentTypeRegistry`, `IComponentSerializer`, `IConfiguration`, `ILogger<PersistenceSystem>`, `Microsoft.Data.Sqlite`. No `IEventBus` dependency — all event publishing is the caller's responsibility.
```csharp
public interface IPersistenceSystem
{
    Task SaveEntityAsync(uint entityId, CancellationToken ct = default);
    Task FlushAllAsync(CancellationToken ct = default);
    Task FlushDirtyAsync(CancellationToken ct = default);
    Task<IReadOnlyList<uint>> LoadAllAsync(CancellationToken ct = default);
}
```
SQLite schema: `entity_components(entity_id INTEGER, type_name TEXT, data TEXT, PRIMARY KEY(entity_id, type_name))`. On save: delete existing rows for the entity, then insert one row per `[Persistent]` component (wrapped in a transaction). `SaveEntityAsync` is the caller-initiated boundary-save path — used at entity construction (account/character creation), for admin boundary saves (an admin-gated mutation command paired with an audit event, e.g. `setplayer`/`setrespawn`), and for session-end force-saves (player logout/disconnect/`quit`); never for ordinary runtime mutations, which the flush covers. `FlushDirtyAsync` is called by `PersistenceFlushTimer` on each tick — performs a full sweep of all `PersistentEntity`-carrying entities (no footprint calculation). `FlushAllAsync` is called by `PersistenceBootstrap.StopAsync` for a complete shutdown sweep; identical logic to `FlushDirtyAsync`. Configuration key: `Persistence:DatabasePath` (default `data/hedron.db`); Docker env var override: `HEDRON_PERSISTENCE__DATABASEPATH`. Implements `IDisposable` — holds the open `SqliteConnection` for the process lifetime. Implemented (Phase 3 persistence-reform Stage A).

### TemplateRegistry
**Purpose:** Cross-cutting registry of authored `IEntityTemplate`s. Every content-bearing module (world, mobs, items, shops) registers into the same registry.
**Location:** `Core/Systems/TemplateRegistry.cs`
**Dependencies:** `EntityService`.
```csharp
public interface ITemplateRegistry
{
    void Register(string blueprintId, IEntityTemplate template);
    bool TryGet(string blueprintId, out IEntityTemplate? template);
    Entity Spawn(string blueprintId);
    Entity Spawn(string blueprintId, IDictionary<string, object>? overrides);
    IReadOnlyCollection<string> AllBlueprintIds(); // ordinal case-insensitive order (contract: seeded replays)
    void Clear();
}
```
On `Spawn`, the registry allocates an entity, attaches a `BlueprintComponent` recording the blueprint id, then invokes `IEntityTemplate.Apply` to add archetype-specific components. No events published — callers (e.g. admin `@spawn`) publish their own past-tense events. Implemented (Phase 3 slice 2).

### YamlContentSerializer
**Purpose:** Cross-cutting kind-dispatcher that routes YAML file bodies to the right `ITemplateDeserializer`. Owns no module knowledge — modules register their own per-kind deserializers via DI.
**Location:** `Core/Systems/YamlContentSerializer.cs` (interface `IContentSerializer`).
**Dependencies:** `IEnumerable<ITemplateDeserializer>` (DI-collected).
```csharp
public interface IContentSerializer
{
    IEntityTemplate Deserialize(string kind, string fileBody);
    string FormatExtension { get; }   // ".yaml"
}

public interface ITemplateDeserializer
{
    string Kind { get; }                            // e.g. "room", "area", "mob"
    IEntityTemplate Deserialize(string fileBody);
}
```
Persistence (slice 1) keeps `System.Text.Json` on a separate code path — content authoring (designer-write) and runtime persistence (machine round-trip) coexist by design and do not share serializer code. The World module registers `RoomTemplateDeserializer` and `AreaTemplateDeserializer`; future content modules register their own kinds the same way. Implemented (Phase 3 slice 2).

### ArchetypeRegistry
**Purpose:** Validation and detection gateway for entity archetypes. Defines the required/optional component composition for each `EntityArchetype`, validates that an entity carries all required components (`Validate`), infers the best-matching archetype by inspecting an entity's component set (`Detect`), and yields which required components are absent (`MissingRequired`). Never used for entity construction.
**Location:** `Core/ECS/ArchetypeRegistry.cs` (implementation) · `Core/ECS/IArchetypeRegistry.cs` (interface) · `Core/ECS/ArchetypeDefinition.cs` (definition shape) · `Core/ECS/EntityArchetype.cs` (enum)
**Dependencies:** `EntityService`.
```csharp
public interface IArchetypeRegistry
{
    IReadOnlyList<Type> RequiredComponents(EntityArchetype archetype);
    IReadOnlyList<Type> OptionalComponents(EntityArchetype archetype);
    bool Validate(uint entityId, EntityArchetype expected);
    EntityArchetype Detect(uint entityId);
    IEnumerable<Type> MissingRequired(uint entityId, EntityArchetype archetype);
}
```
Detection order (most-specific → least-specific): `Mob` → `Player` → `Room` → `Area` → `StaticItem`. `Detect` returns `EntityArchetype.Custom` when no standard archetype matches. `MissingRequired` is consumed by `WorldContentLoader.MigrateEntityComponentsAsync` at startup/reload to repair entities missing required components — adding missing components without ever removing extras (data-safety guarantee). Registered as a singleton in `CompositionRoot.Register` (`Server/CompositionRoot.cs`). Implemented (Phase 3 slice 9).

### PasswordHasher
**Purpose:** PBKDF2-SHA256 password hashing and verification with no external NuGet dependency.
**Location:** `Core/Systems/PasswordHasher.cs`
**Dependencies:** none (`System.Security.Cryptography`).
**Interface:** [`IPasswordHasher.cs`](../../Core/Systems/IPasswordHasher.cs) — `Hash(password)` / `Verify(password, hash)`. 100,000 PBKDF2 iterations, 16-byte random salt, 32-byte key; stores `Base64(salt + hash)` as a single opaque string. `Verify` uses `CryptographicOperations.FixedTimeEquals` to prevent timing attacks. Cryptographic randomness stays on `RandomNumberGenerator` and is **not** routed through `IRandom` — security RNG must never be seedable. Implemented (Phase 3 slice 5).

### IRandom / SystemRandom
**Purpose:** Injectable randomness seam — the single source of non-determinism for game logic, so chance-based outcomes can be made deterministic in tests by substituting a fake (INV-26). Systems take `IRandom` by constructor injection instead of reaching for `Random.Shared`. Pure: no events, no persistence.
**Location:** `Core/Systems/IRandom.cs` (interface) · `Core/Systems/SystemRandom.cs` (production impl)
**Dependencies:** none.
```csharp
public interface IRandom
{
    int Next(int maxExclusive);
    int Next(int minInclusive, int maxExclusive);   // mirrors System.Random.Next(int,int)
    double NextDouble();                              // [0.0, 1.0)
}
```
`SystemRandom` wraps the thread-safe `Random.Shared`; registered as a DI singleton in `Server/CompositionRoot.cs`. `CombatSystem` is the first consumer (hit roll + damage rolls). Richer helpers (dice notation, weighted choice) layer on additively as consumers need them. Note: cryptographic randomness (`PasswordHasher`) stays on `RandomNumberGenerator` and is **not** routed through this seam — security RNG must never be made seedable. Implemented (testing-strategy effort).

### IClock / SystemClock
**Purpose:** Injectable time seam — the single source of wall-clock time for game logic, so time-dependent outcomes can be made deterministic in tests by substituting a fake (INV-26). Systems take `IClock` by constructor injection instead of reaching for `DateTime.UtcNow`. Production wiring binds `SystemClock`.
**Location:** `Core/Systems/IClock.cs` (interface) · `Core/Systems/SystemClock.cs` (production impl)
**Dependencies:** none.
```csharp
public interface IClock
{
    DateTime UtcNow { get; }
}
```
`SystemClock` wraps `DateTime.UtcNow`; registered as a DI singleton in `Server/CompositionRoot.cs`. `SpawnSystem` and `AccountSystem` are the primary consumers (respawn scheduling, account/character timestamps). Implemented (testing-harness-and-backfill WP-3).

`SteppedClock` (`Core/Systems/SteppedClock.cs`) is the second production implementation: it starts at a fixed epoch (default 2026-01-01T00:00:00Z), never reads the wall clock, and moves only by `Advance(TimeSpan)`. A playtest world registers one as its `IClock` and its tick driver advances it by the heartbeat interval each step, so every `IClock` reader and the tick `Timestamp` share stepped game time. Implemented (PT-1 WP2).

### ISession / ISessionManager
**Purpose:** Core-tier session contract. `ISession` is the live-connection abstraction consumed by commands, the dispatcher, the output pipeline, and broadcast — it carries `PlayerEntityId` (0 until bound after login), `TransportKey` (formatter selection), and `SupportsColor`. `ISessionManager` is the registry that tracks all live sessions; `BroadcastSystem` and domain systems use it to address connected players by entity id. Session lifecycle: registered by `SessionEntry.EnterWorldAsync` (before `PlayerConnectedEvent`), unregistered by `SessionEntry.LeaveWorldAsync` (after `PlayerDisconnectedEvent`) — telnet and playtest bots alike.
**Location:** [`Core/Sessions/ISession.cs`](../../Core/Sessions/ISession.cs) · [`Core/Sessions/ISessionManager.cs`](../../Core/Sessions/ISessionManager.cs)
**Dependencies:** none (core tier; no domain or game-concept references).
Production implementation: `TelnetSession` (implements `ISession`) · `SessionManager` (`Server/Sessions/SessionManager.cs`) registered as a singleton.
See [`../features/accounts/accounts.md`](../features/accounts/accounts.md) for the full session lifecycle.

---

## Domain / feature Systems

### WorldContentLoader
**Purpose:** Scans the configured content directory, registers authored YAML templates with `ITemplateRegistry`, and fresh-spawns **room and area** entities on every startup (mobs and found items are placed only by room spawn rules — `SpawnSystem`). A staged, fail-fast corpus read collects every `ContentShapeException` into one `ContentLoadException` before anything is registered or torn down (boot aborts; `reload` refuses with the world untouched); other per-file failures stay log-and-skip. Wraps `LoadAndSpawnAsync` in a hosted-service shell (`Server/WorldContentBootstrap`) to enforce startup ordering after `PersistenceBootstrap`.
**Location:** `Core/Modules/World/Systems/WorldContentLoader.cs`
**Dependencies:** `EntityService`, `ITemplateRegistry`, `IContentSerializer`, `IRoomContentWriter`, `IWorldManifestStore`, `WorldConfiguration`, `IOptions<WorldOptions>`, `ILogger`, `IEnumerable<IContentReloadParticipant>` (optional trailing parameter).
**Interface:** [`IWorldContentLoader.cs`](../../Core/Modules/World/Systems/IWorldContentLoader.cs) — `LoadAndSpawnAsync` / `ReloadAsync(→ ContentReloadResult)` / `ResolveStartingRoom(→ ResolvedStartingRoom)`. `ResolveStartingRoom` re-reads `world.yaml`, resolves over the live **room** set via `StartingRoomResolver`, and publishes the snapshot to `WorldConfiguration.StartingRoom` (a state write, not an event); load and reload both run it, then every `IContentReloadParticipant` (`RunParticipantsAsync`: logs the diagnostics as one block — the boot report — and returns them in `ContentReloadResult.Diagnostics`, which is empty, never null, even for `default`). A refused reload runs no participant. Pure: returns results; never touches the event bus (INV-5); callers publish `ContentReloadedEvent`.
Empty/missing content directory → seeds a single hardcoded `room.void` and warns (host stays up for first-run authors). No `PersistentEntity` is added to any world-content entity — the YAML file is the sole durable state. The world blueprint map (`SpawnMissingEntities` dedup, exit/area linking) is built from **non-persistent** entities only, so a persisted player-owned copy never suppresses an authored re-spawn. `ReloadAsync` is a **full rebuild**, whole-or-nothing — after a clean staged read it destroys all world content (`DestroyWorldContent`) and re-spawns from YAML, preserving persistent entities; the `reload` command re-publishes `WorldContentReadyEvent` to re-run the post-load fan-out. See [`../features/world/world-content.md`](../features/world/world-content.md) and [Flow 5](../architecture/flows/flow-05-content-reload.md). Implemented (Phase 3 slices 2, persistence-reform-stage-b, 8, shopping-reload-reconciliation; Phase 5 dev-world-foundation WP1).

### WorldManifestStore
**Purpose:** File store for the optional `world.yaml` manifest at the content root (see [`../features/world/world-content.md`](../features/world/world-content.md#world-manifest--worldyaml)). Missing file → `WorldManifest.Empty`, `Exists=false`; malformed → `Empty` + `Error`, never throws; unknown keys ignored on read, not preserved on write. Stateless — builds its YamlDotNet (de)serializer per call, so it is safe from any thread (INV-31); writes go through `AtomicFileWrite`.
**Location:** `Core/Modules/World/Systems/WorldManifestStore.cs`
**Dependencies:** `IOptions<WorldOptions>` (rooted at `ContentDirectory`).
**Interface:** [`IWorldManifestStore.cs`](../../Core/Modules/World/Systems/IWorldManifestStore.cs) — `FilePath` / `Read(→ WorldManifestReadResult(Manifest, Exists, Error))` / `WriteAsync(WorldManifest)` / `UpdateAsync(change → WorldManifestUpdateResult)` — the single read-modify-write path every manifest writer uses (`startroom`, the World page, the rename cascade): refuses while the file is malformed and defaults `schemaVersion`. Singleton, registered by `WorldModule`. Single-document YAML over the shared `YamlDocumentFile` (nulls omitted). Implemented (Phase 5 dev-world-foundation WP1; migrated onto the shared store help-topics WP1, closing slice 1's bounded debt).

### IHelpLookupSystem / HelpLookupSystem (Help module)
**Purpose:** The `help` lookup decision (extracted from `HelpCommand`): exact before prefix, verb → topic → ability within each tier, visibility-gated at every tier; a multi-word query walks the topic/ability tiers with the whole query, then the verb tiers with its first word. `BuildIndex(invoker)` returns the visible verbs plus every topic. Reads `IHelpTopicRegistry.Current` once per call; returns a `HelpResolution` (`Index`/`Verb`/`Topic`/`Ability`/`Ambiguous`/`NotFound`) whose verb case is plain `VerbHelp` metadata — never an `ICommand`. Stateless; publishes nothing.
**Location:** `Core/Modules/Help/Systems/IHelpLookupSystem.cs` · `HelpLookupSystem.cs` · `HelpQuery.cs` · `HelpResolution.cs`
**Dependencies:** `Lazy<IVerbRegistry>` (read-only command metadata — the sanctioned domain read, [01-layers](../architecture/01-layers.md#cross-layer-dependency-rules)), `IAuthorizationChecker`, `IAbilityRegistry`, `IHelpTopicRegistry`.
Registered as a singleton in `HelpModule.AddHelpModule`. See [`../features/help/help-system.md`](../features/help/help-system.md). Implemented (Phase 5 help-topics WP3).

### HelpTopicLayerReader / IHelpTopicLayerReader (Help module)
**Purpose:** Reads the help-topic layers from disk — engine root (`HelpOptions.EngineTopicDirectory`), then world root (`HelpOptions.WorldTopicDirectory` = `<World:ContentDirectory>/help`) — through the shared `YamlDefinitionDirectory`, in ordinal file order. I/O only (no validation or merge); never throws for a missing directory or unparseable file. Stateless.
**Location:** `Core/Modules/Help/Systems/IHelpTopicLayerReader.cs` · `HelpTopicLayerReader.cs` · `HelpLayerRead.cs`
**Dependencies:** `IOptions<HelpOptions>`.
Registered as a singleton in `HelpModule.AddHelpModule`. Implemented (Phase 5 help-topics WP2).

### HelpTopicSetBuilder (Help module, pure)
**Purpose:** The pure help-topic decision: per-file validation (missing/invalid fields → skipped with an `Error`), layer merge by id (later layer wins; a skipped world file never displaces the engine topic), alias resolution, verb-collision and `seeAlso` warnings. Deterministic and I/O-free — boot, `reload` and the editor apply one rule set. `Build(layers, verbTokens, adminOnlyVerbTokens) → HelpTopicBuildResult(HelpTopicSet, Diagnostics)`.
**Location:** `Core/Modules/Help/Systems/HelpTopicSetBuilder.cs` · `HelpVerbTokens.cs`
**Dependencies:** none (static).
Implemented (Phase 5 help-topics WP2).

### IHelpTopicRegistry / HelpTopicRegistry / HelpTopicSet (Help module)
**Purpose:** The game's current help-topic snapshot (Spine F, string-keyed). `HelpTopicSet` is an immutable `DefinitionRegistry<string, HelpTopic>` plus its alias index and id order (`TryResolve(token)`, `PrefixMatches(prefix)`, `Ordered`, `Empty`), built once per rebuild so rows and aliases swap together. `HelpTopicRegistry` holds one reference published with `Volatile.Write` — readers never lock (INV-31); `Publish` is on the concrete type only (the participant is its one writer). `IRegistry` members delegate to `Current`.
**Location:** `Core/Modules/Help/Systems/IHelpTopicRegistry.cs` · `HelpTopicRegistry.cs` · `HelpTopicSet.cs`; records in `Core/Modules/Help/HelpTopic.cs`
**Dependencies:** none.
Registered as a singleton (concrete + interface forward) in `HelpModule.AddHelpModule`. Implemented (Phase 5 help-topics WP2).

### HelpTopicReloadParticipant (Help module)
**Purpose:** Help topics' `IContentReloadParticipant`: reads both layers, gathers the verb tokens, runs `HelpTopicSetBuilder`, publishes the new set, returns the diagnostics. Runs on the loader caller's thread (confined).
**Location:** `Core/Modules/Help/Systems/HelpTopicReloadParticipant.cs`
**Dependencies:** `IHelpTopicLayerReader`, `HelpTopicRegistry`, `Lazy<IVerbRegistry>` (`ReloadCommand` → loader → participants → dispatcher would otherwise be a DI cycle).
Registered as a singleton `IContentReloadParticipant` in `HelpModule.AddHelpModule`. Implemented (Phase 5 help-topics WP2).

### IHelpTopicAuthoring / HelpTopicAuthoring (Help module)
**Purpose:** Authoring for world help topics, the editor's thin-caller seam (INV-18): `List()`, `Load(id)`, `Preview(draft)`, `Validate(draft)`, `SaveAsync(draft, previousId?)`, `OverrideAsync(engineId)`, `DeleteAsync(id)` → `ContentWriteResult`. Reads disk on every call through the same reader and builder; writes the **world** layer only (the engine root is never written). Writes serialize on the module's own `SemaphoreSlim(1,1)` gate (INV-31; last save wins); a rename or misnamed file is consolidated to `<id>.yaml`.
**Location:** `Core/Modules/Help/Systems/IHelpTopicAuthoring.cs` · `HelpTopicAuthoring.cs`
**Dependencies:** `IHelpTopicLayerReader`, `Lazy<IVerbRegistry>`.
Registered as a singleton in `HelpModule.AddHelpModule`; consumed by `Hedron.Web`'s Help topics pages. See [`../features/help/help-topics.md`](../features/help/help-topics.md). Implemented (Phase 5 help-topics WP3).

### StartingRoomResolver
**Purpose:** Pure static helper (precedent: `RoomCoordinateCollisions`) — `Resolve(manifestId, configId, roomIds) → StartingRoomDecision(BlueprintId, Source, Warnings)`. Chain: manifest → config → `room.void` → ordinal-least room id → `Unresolved`; case-insensitive; returns the canonical id from the room set. Shared by the loader's live resolution and the authoring preview.
**Location:** `Core/Modules/World/Systems/StartingRoomResolver.cs`
**Dependencies:** none.
Implemented (Phase 5 dev-world-foundation WP1).

### AreaSystem
**Purpose:** Domain system for area–room membership queries and mutation. Provides `GetRoomsInArea`, `GetAreaForRoom`, and `AssignRoomToArea`. All operations are pure ECS mutations; no event publication (INV-5). `AssignRoomToArea` sets `RoomComponent.AreaEntityId` on the live entity and mirrors `areaBlueprintId` to `RoomTemplate.AreaId` in the template registry so the assignment survives `@reload`.
**Location:** `Core/Modules/World/Systems/AreaSystem.cs`
**Dependencies:** `EntityService`, `ITemplateRegistry`.
**Interface:** [`IAreaSystem.cs`](../../Core/Modules/World/Systems/IAreaSystem.cs) — `GetRoomsInArea` / `GetAreaForRoom` / `AssignRoomToArea`. Pure ECS mutations; no event bus (INV-5). See [`../features/world/area-model.md`](../features/world/area-model.md) for the bidirectional membership model, persistence rules ([INV-23](../architecture/checklist.md)), and area aspect affinities design.
Registered as a singleton in `WorldModule.AddWorldModule`. Consumed by `RoomBuilderSystem` and `DigCommand`. Implemented (Phase 3, area-model WP-1).

### IAreaContentWriter
**Purpose:** Serializes an `AreaTemplate` to YAML at `{contentDirectory}/areas/{blueprintId}.yaml` using an atomic write (tmp → rename). Symmetric write path for `AreaTemplateDeserializer`. Called by admin commands that create area blueprint definitions.
**Location:** `Core/Modules/World/Systems/IAreaContentWriter.cs` (interface) · `Core/Modules/World/Systems/AreaContentWriter.cs` (implementation)
**Dependencies:** `IConfiguration`.
**Interface:** [`IAreaContentWriter.cs`](../../Core/Modules/World/Systems/IAreaContentWriter.cs) — `WriteAsync(AreaTemplate, CancellationToken)`. Registered as a singleton in `WorldModule.AddWorldModule`. Consumed by `MkareaCommand` after `IAreaBuilderSystem.CreateArea` returns (INV-5: the system never calls persistence). Implemented (Phase 3 admin-area-authoring WP-1).

### AreaPlacementSystem / IAreaPlacementSystem (World module)
**Purpose:** Registry-backed out-of-designation queries for in-game surfaces: `Findings(areaBlueprintId?)` (the `area` verb) and `JudgeRule(roomBlueprintId, rule)` (`RoomBuilderSystem` after an add or update commits). It wraps the pure, static [`AreaPlacementCheck`](../../Core/Modules/World/Systems/AreaPlacementCheck.cs) (`Judge`, `Sweep`; the one judgement every surface shares, INV-19) over a `RegistryPlacementSource`. The check compares a placed mob's or item's *authored* (Tier, Band) with its room's area designation and never calls the power oracle. Stateless; returns results, publishes nothing (INV-5). See [`../features/world/area-model.md`](../features/world/area-model.md#area-designation).
**Location:** `Core/Modules/World/Systems/IAreaPlacementSystem.cs` · `AreaPlacementSystem.cs`, with `AreaPlacementCheck.cs`, `IAreaPlacementSource.cs` (`PlacementSite`, `PlacedTag`, `PlacedKind`) and `RegistryPlacementSource.cs` beside them. The value type `AreaDesignation` + `AreaDesignationValidation` is at `Core/Modules/World/AreaDesignation.cs`.
**Dependencies:** `ITemplateRegistry`.
**Interface:** [`IAreaPlacementSystem.cs`](../../Core/Modules/World/Systems/IAreaPlacementSystem.cs). Registered as a singleton in `WorldModule.AddWorldModule`. The web-host counterpart over disk is `IAreaDesignationAudit` (Authoring). Implemented (Phase 5 area-designation).

### LookSystem / ILookSystem (World module)
**Purpose:** What `look <target>` names and what it reads. `TryFindTarget(observer, room, TargetSpec, out id)` counts one sequence — players → mobs → room items → carried (inventory rows) → worn (slot order) — and `Describe(id)` returns a `LookReadout(Name, Description)` (an item's or mob's description; empty for a player, so the command prints its fallback). Read-only; no events.
**Location:** `Core/Modules/World/Systems/ILookSystem.cs` · `LookSystem.cs`
**Dependencies:** `EntityService`, `IRoomContentsSystem`, `IItemSystem`, `IEquipmentSystem`. Registered as a singleton in `WorldModule.AddWorldModule`. Implemented (ordinal targeting, 5b-i).

### IContentValidator
**Purpose:** On-demand content validator, factored out of `RegistryValidationBootstrap` so the same referential-integrity rules run in two call modes. `ValidateRegistry` is the whole-registry sweep (ability→effect/aspect cross-refs, aspect-composition normalization, starting-ability cross-refs, live area-entity affinity normalization, a warn-not-error room-coordinate-collision check sourced from `ITemplateRegistry`, a warn-not-error check that each room spawn rule names a registered mob/item template, and one warn-not-error entry per out-of-designation placement via `AreaPlacementCheck.Sweep(new RegistryPlacementSource(...))`) used at boot (never on `reload`). `Validate(IEntityTemplate)` is the single in-memory definition check used by the authoring editor per edit, the JSON endpoints, and the bulk generator pre-write; per-kind rules today are the **room** spawn-rule shape check (`SpawnRuleValidation`, the same rules the room deserializer throws on), the **area** aspect-affinity composition check and designation shape check (`AreaDesignationValidation`, the same rule the area deserializer throws on; both reported together), and the **mob** currency-loot check (each authored range non-negative and `Min ≤ Max` — fail-fast, refused rather than clamped, since an inverted range makes the spawn-time roll undefined; added authoring-api-surface WP1, replacing a partial clamp in `MobEditor.razor` so every writing surface gets the rule). `ValidateBlueprintId(ContentKind, string)` validates a candidate blueprint id — shared by `IContentDefinitionCatalog.RenameAsync` and the create-with-id guard: format errors (empty, path separator, `..` segment, a character outside `[A-Za-z0-9._-]`, a reserved Windows device name) refuse; a kind-prefix mismatch (e.g. a room id not starting with `room.`) is a non-blocking warning — the loader keys off the kind subdirectory, not the prefix. Returns a structured `ValidationReport` (`Errors` + `Warnings`; `IsValid` is errors-only) and **never throws** (INV-5) — the host decides fail-fast policy, logging warnings without aborting.
**Location:** `Core/Modules/World/Systems/IContentValidator.cs` (interface) · `ContentValidator.cs` (implementation) · `ValidationReport.cs` · `RoomCoordinateCollisions.cs` (shared collision-detection helper, also consumed by `IAreaLayoutSystem.Propose`).
**Dependencies:** `IAbilityRegistry`, `IEffectRegistry`, `IAspectRegistry`, `EntityService`, `ITemplateRegistry`.
**Interface:** [`IContentValidator.cs`](../../Core/Modules/World/Systems/IContentValidator.cs) — `ValidateRegistry(startingAbilityIds)` / `Validate(IEntityTemplate)` / `ValidateBlueprintId(ContentKind, string)`. Registered as a singleton in `WorldModule.AddWorldModule`. Consumed by `RegistryValidationBootstrap` (boot), `IContentDefinitionCatalog.SaveAsync` (per-edit), and `IContentDefinitionCatalog.RenameAsync`/`CreateAsync` (id validation). Implemented (Phase 3 content-tooling WP-1; coordinate-collision warning added world-editor-grid WP1; `ValidateBlueprintId` added blueprint-id-editing WP1).

### IContentReferenceIndex (Authoring module)
**Purpose:** Declared-edge reference model over the on-disk YAML definition set. Answers three read questions without applying any policy: *does this target exist?*, *who points at this id?*, and *what is broken across all definitions?* Pure read — returns structured results, publishes nothing, holds no live entities (INV-5). The declared edge set drives all consumers (delete-cascade, rename-cascade, warn-but-allow save, integrity sweep, and save-time cross-ref check) without per-edge code paths (INV-19).
**Location:** `Core/Modules/Authoring/Systems/IContentReferenceIndex.cs` (interface) · `ContentReferenceIndex.cs` (implementation).
**Dependencies:** `IContentSerializer`, `IOptions<WorldOptions>`, `ILogger`.

Declared edges (four total; adding a new edge is a one-line data change — INV-19). Each edge declares one or more target kinds (`EdgeDeclaration.TargetKinds`); `Referrers` matches when the searched kind is *in* the set (contains-match), while `SweepBroken`/`BrokenFor` flag broken only when the id resolves against *none* of the declared target kinds:
- `(Room, AreaId) → Area`
- `(Room, Exits[dir]) → Room` — one tuple per non-blank exit direction
- `(Area, Rooms[]) → Room` — one tuple per room blueprint id in `AreaTemplate.Rooms`
- `(Room, SpawnRules[].BlueprintId) → {Mob, Item}` — **two-kind target**; one tuple per spawn rule, labeled `SpawnRules[<rule id>]` (the rule's identity, not its blueprint or a list index, so cascade rewrites are stable/idempotent and a rename keeps the rule id). A rule's blueprint id carries no kind discriminator, so it resolves against either kind — the pathological case of a mob file and an item file sharing an id is a bounded, accepted over-match (harmless for rename/delete cascades). Added blueprint-id-editing WP1, closing a pre-existing gap where deleting a mob/item left dangling `Room.SpawnRules` entries invisible to the sweep.

```csharp
public interface IContentReferenceIndex
{
    bool Resolves(ContentKind targetKind, string targetBlueprintId);
    IReadOnlyList<ReferrerEdit> Referrers(ContentKind targetKind, string targetBlueprintId);
    IReadOnlyList<BrokenReference> SweepBroken();
    IReadOnlyList<BrokenReference> BrokenFor(IEntityTemplate definition);
}
```
`Resolves` returns `true` if a definition file for the given kind and id exists on disk. `Referrers` returns every definition that references the given blueprint id as a target. `SweepBroken` sweeps the entire on-disk set and returns every edge whose target does not resolve. `BrokenFor` checks one in-memory definition's cross-references. Registered as a singleton in `AuthoringModule.AddAuthoringModule`. Implemented (Phase 3 content-tooling Slice B, WP-1 + WP-2 fifth-edge addition; `TargetKind → TargetKinds` generalization + sixth edge added blueprint-id-editing WP1).

Data records (`Core/Modules/Authoring/ContentReference.cs`): `ReferenceEdge(SourceKind, FieldLabel, TargetKind)` · `BrokenReference(SourceKind, SourceBlueprintId, FieldLabel, MissingTargetId)` · `ReferrerEdit(ReferrerKind, ReferrerBlueprintId, FieldLabel)`.

### IContentDefinitionCatalog (Authoring module)
**Purpose:** The shared content-definition layer both content-tooling tracks call — the offline Blazor editor and the headless bulk generator. Reads/lists/loads/creates/validates/writes/deletes/renames the YAML content-definition families (area, room, item, mob). **Writes and deletes YAML only** — never creates or destroys a live entity, adds `PersistentEntity`, or calls `SaveEntityAsync` ([INV-12](../architecture/checklist.md)/[INV-22/23](../architecture/checklist.md)); applying content changes to the live world is a separate `reload` step. `SaveAsync` validates before writing. `CreateNew` mints an ad-hoc blueprint id (or accepts a deliberate one) without touching the registry or the world; `CreateAsync` is the create-guarded write; `RenameAsync` changes a definition's blueprint id and cascades the change through every YAML reference. `WithBlueprintId` and `CreateNextFrom` are pure authoring-form helpers (rekey-in-place, and the per-kind carry-forward policy for "save and create next"). **Reads are cached** — see *Caching and concurrency* below.
**Location:** `Core/Modules/Authoring/Systems/IContentDefinitionCatalog.cs` (interface) · `ContentDefinitionCatalog.cs` (implementation).
**Dependencies:** `IContentSerializer`, `IContentValidator`, `ITemplateRegistry`, `IContentReferenceIndex`, per-kind content writers, `IOptions<WorldOptions>`, `ILogger`, `IContentFileReader` (optional — the catalog-scoped read seam; defaults to direct `System.IO` when omitted), `IWorldManifestStore` (optional — defaults to one rooted at `WorldOptions.ContentDirectory`).
**Interface:** [`IContentDefinitionCatalog.cs`](../../Core/Modules/Authoring/Systems/IContentDefinitionCatalog.cs) — `List` / `RoomsInArea` / `Load` / `SaveAsync` / `SaveRoomAsync` / `DeleteAsync` / `RenameAsync` / `CreateNew` (two overloads) / `CreateAsync` / `RemoveRoomExitAsync` / `WithBlueprintId` / `CreateNextFrom` / `Invalidate`. Also implements [`ISpawnRuleAuthoring`](../../Core/Modules/Authoring/Systems/ISpawnRuleAuthoring.cs) — `SpawnSitesFor(kind, blueprintId)` (lock-free, from the cached room sweep) / `AllSpawnSites()` (every site, same cached sweep; feeds `IAreaDesignationAudit`) / `UpsertSpawnRuleAsync` (mints a blank id, replaces by id) / `RemoveSpawnRuleAsync`, both under the write gate and validated through `SaveRoomCoreAsync` — and [`IWorldManifestAuthoring`](../../Core/Modules/Authoring/Systems/IWorldManifestAuthoring.cs) — `Load` / `Preview(WorldManifest)` / `SaveAsync(WorldManifest)` → `WorldManifestView` / `ContentWriteResult` — so `world.yaml` saves serialize under the same write gate as the rename cascade; a room `RenameAsync` rewrites a matching `world.yaml` `startingRoomId` (and refuses, before any write, while the manifest is malformed). Registered as a singleton in `AuthoringModule.AddAuthoringModule` and forwarded under both interfaces. Implemented (Phase 3 content-tooling WP-1; area-association read-model added in Slice A; `Delete`, warn-but-allow save, bidirectional room save added in Slice B WP-2; `RemoveRoomExitAsync` added world-editor-grid WP1; `RenameAsync`/`CreateAsync`/choose-at-creation added blueprint-id-editing WP1; caching + `WithBlueprintId`/`CreateNextFrom`/`Invalidate` added authoring-editor-repair). The Blazor host, the bulk-generation system, and the visual grid area editor are thin callers. See [`../features/admin-authoring/content-tooling.md`](../features/admin-authoring/content-tooling.md) for the full design.

`List(kind)` returns `ContentSummary` rows; each row carries a resolved `AreaBlueprintId`:
- **Room** — one hop: its own `RoomTemplate.AreaId` (`null` if blank).
- **Item / Mob** — the `AreaId` of the **ordinal-least** room whose spawn rule names it (`null` when no rule does), from a rule-site map built in the same room sweep.
- **Area** — always `null` (areas have no parent area).
The two-hop resolution uses a room→area map **derived from the cached room summaries** — so listing all four kinds sweeps each kind's directory at most once per invalidation, and item/mob area resolution stays O(1) per entry.

`RoomsInArea(areaBlueprintId)` returns the subset of rooms from `List(Room)` whose resolved `AreaBlueprintId` equals the argument. Returns an empty list for an unknown area id.

`SaveAsync(definition)` runs structural `Validate`; on structural failure returns `Failed` and writes nothing. On structural pass, writes the file via the matching `I*ContentWriter` and then calls `IContentReferenceIndex.BrokenFor` — any dangling cross-references become non-blocking `Warnings` on the returned `Success` result (warn-but-allow; the file is still written). Use `SaveRoomAsync` for a room with bidirectional exit linking.

`SaveRoomAsync(room, bidirectional)` behaves identically to `SaveAsync` for the room itself; when `bidirectional = true`, also writes the inverse exit on each target room (`Direction.Opposite`). Conflict policy: if a target already has a *different* exit in the inverse direction, the paired write is skipped and a warning is added. If the target already has the *correct* inverse exit (or it is a self-loop), the write is a silent no-op (no warning, no spurious rewrite).

`DeleteAsync(kind, blueprintId)` uses `IContentReferenceIndex.Referrers` to find every referrer of the target, rewrites each to clear the dangling link (room `AreaId` → empty; exit entry removed; room spawn rules naming a deleted mob/item removed; area `Rooms` entry removed), then calls `File.Delete` on the target YAML file. **No `EntityService.DestroyEntity`, no SQLite delete, no live-world mutation** (INV-22/23). Returns `ContentDeleteResult` with the deleted file path and every cascade edit applied.

**Caching and concurrency.** Reads are served from an in-memory index: per-kind summary lists and the derived room→area map are corpus sweeps; **the per-id definition map fills one id at a time, on demand**. That granularity is load-bearing — corpus-populated per-id caching plus whole-index invalidation would turn `ITemplateConformanceSystem.ApplyFlaggedAsync`'s and `IAreaLayoutSystem.ApplyProposalAsync`'s per-entry `Load`→write loops into N full sweeps; as built, a `Load` after an invalidation is one file read and both loops stay O(N). **Every mutator invalidates the whole index** (`SaveAsync`, `SaveRoomAsync`, `CreateAsync`, `DeleteAsync`, `RenameAsync`, `RemoveRoomExitAsync`) because writes cascade across files, so entry-scoped invalidation cannot express them. The per-id map caches file *text*, not templates — `Load` deserializes per call, since callers mutate what they get back.

Concurrency posture ([INV-31](../architecture/checklist.md)), **posture: guard** — two guards, for two different things.

*Index consistency.* The catalog is a DI singleton reached concurrently from multiple Blazor circuits. Every mutator is `async` and invalidates *after* an awaited write, so a thread-affine `ReaderWriterLockSlim` is unusable (it cannot be held across an `await`). The index is a snapshot object swapped under a plain `lock`; readers take the reference with no lock and populate lazily into it, and snapshot identity carries the generation so a sweep that began before a concurrent write cannot republish pre-write state. Two consequences worth stating: the one-sweep-per-invalidation bound is **per reader** (concurrent cold readers may duplicate a sweep — benign, last publish wins), and a sustained write loop can invalidate faster than a concurrent reader publishes, leaving that reader re-sweeping. Both are deliberate: correctness over cache retention while writes are in flight.

*Write serialization* (added authoring-api-surface WP2, when the authoring host's JSON endpoints made request threads a **second concurrent writer** alongside the circuits). Every public mutator runs under one `SemaphoreSlim(1,1)` — a guard, and an async-compatible one for the same no-lock-across-`await` reason. The critical section spans the write cascade **and** the index invalidation that ends it. This also closes a real TOCTOU in `CreateAsync`, which checks `Resolves` and then writes non-atomically; concurrent creates of one id now admit exactly one winner. **Re-entrancy is load-bearing:** `CreateAsync` is defined in terms of `SaveAsync`, so a semaphore taken inside every public mutator self-deadlocks on `create`. The shape is a private `*Core` per mutator that calls only other `*Core` methods, plus a public wrapper that takes the gate exactly once — never call a public mutator from inside the gate.

Three things *outside* the catalog are what make its lock-free read side actually safe under that concurrency, each a live hazard once request threads read alongside a circuit:

1. The `I*ContentWriter` family publishes through `AtomicFileWrite` — write a `.tmp`, then **`File.Replace`** the destination — so no reader observes a truncated file.
2. `ContentFileReader` reads with `FileShare.ReadWrite | FileShare.Delete`.
3. Each `ITemplateDeserializer` holds its YamlDotNet deserializer **thread-locally**, since YamlDotNet's is not thread-safe and a shared instance corrupts its type cache under concurrent reads.

(1) and (2) are **jointly** necessary and neither works alone — measured on Windows with a reader holding the destination: `File.Move(overwrite: true)` fails under *both* `FileShare.Read` and `ReadWrite|Delete` (it cannot rename over a delete-pending file however it was opened); `File.Replace` fails under `FileShare.Read` and succeeds only under `ReadWrite|Delete`. A retry backstop exists in `AtomicFileWrite` for scanner/indexer interference, but it is not the mechanism — the concurrent-reader case is handled correctly, not merely retried past. Weakening any of the three re-breaks concurrent reads.

Neither guard makes the **multi-file cascade** transactional: a reader can still observe a mid-cascade state where one file of a delete/rename has been rewritten and another has not, and a mid-cascade failure still leaves a partial edit. That is the pre-existing, [backlog](../roadmap/backlog.md)-tracked debt, unchanged.

Writes that bypass the catalog — the `generate` CLI in its own process, the game host's `mk*`/`set*`/`dig` verbs writing through `I*ContentWriter` — do not invalidate a running editor's index. `Invalidate()` is the explicit escape hatch (surfaced as the content browser's **Refresh from disk** action); the residual staleness is recorded in [backlog.md](../roadmap/backlog.md).

`WithBlueprintId(definition, blueprintId)` returns the definition with only its id replaced — every other authored field preserved, self-referential ids rewritten by the same `CloneWithNewId` rule `RenameAsync` uses (one id-rewrite rule, not two). A blank id falls back to a freshly minted ad-hoc id. This is what the four editors' `OnBlueprintIdChanged` calls; calling `CreateNew` there instead silently discards the in-progress form, and an architecture guard now forbids it.

`CreateNextFrom(previous, name)` mints the next definition in a "save and create next" run, delegating id minting to `CreateNew` (no third id-minting path). Carry-forward is authoring policy plus kind dispatch, so it lives here rather than in a component: **Area** carries nothing; **Room** carries `AreaId`; **Item** carries Tier, Band, `ItemType`, `WornSlots`; **Mob** carries Tier, Band, `XpScale`. Everything else resets to a fresh definition's defaults.

*(`IContentFileReader` is an infrastructure port, not a domain system — no row here by [INV-16](../architecture/checklist.md)/[INV-29](../architecture/checklist.md). It wraps the catalog's directory listings and file reads so a test can count them deterministically, and is registered in `AuthoringModule` for the composition-root smoke guard.)*

`ContentWriteResult` shape (Slice B addition): `record(bool Success, string BlueprintId, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)`. A `Success` result may carry non-empty `Warnings`. Factories: `Ok(id)` · `OkWithWarnings(id, warnings)` · `Failed(id, errors)`.

`ContentDeleteResult` shape: `record(string DeletedPath, string DeletedBlueprintId, IReadOnlyList<ReferrerEdit> CascadeEdits)` (`Core/Modules/Authoring/ContentDeleteResult.cs`).

`RemoveRoomExitAsync(roomBlueprintId, direction, bidirectional, ct)` removes one exit — the mirror of `SaveRoomAsync`'s bidirectional *add* policy. Removing an absent exit is a no-op success (no file write). When `bidirectional = true`, also removes the target room's inverse exit, but only when it still points back at the source; an inverse pointing elsewhere (or already absent) is left untouched. Added world-editor-grid WP1.

`RenameAsync(kind, oldId, newId, ct)` changes a definition's blueprint id and cascades the change through the content graph. `IContentValidator.ValidateBlueprintId(kind, newId)` runs first — format errors refuse with no write; a kind-prefix mismatch is a deferred warning. `IContentReferenceIndex.Resolves(kind, newId)` then guards uniqueness — a collision refuses with no write (no merge). On pass, a fresh template is constructed with `BlueprintId = newId` (template ids are get-only/constructor-set; every field is copied and the definition's own self-referential fields — e.g. a self-loop exit — are rewritten `oldId → newId` in the same pass), written via the matching writer, then every *external* referrer found via `Referrers(kind, oldId)` (the target's own self-reference is excluded — already handled) is rewritten by the same `TryApplyCascadeAsync` helper `DeleteAsync` uses, passing `newId` instead of `null`. The `oldId` file is then deleted. Out-of-YAML advisories are folded into `Warnings`: renaming a room always warns that persistent player/item locations re-key on the next `reload`; renaming the room matching `WorldOptions.StartingRoomBlueprintId` adds a second warning to update `appsettings.json` by hand. **YAML-file operation only** — no `EntityService`, no SQLite, no live-world mutation (INV-22/23); best-effort per referrer, matching `DeleteAsync`. Returns `ContentRenameResult`. Added blueprint-id-editing WP1.

`CreateNew(kind, name, string? blueprintId)` overload — when `blueprintId` is non-null/non-empty, the definition carries that deliberate id; when null/empty, falls back to the existing `AdhocBlueprintId.Generate` path. `CreateAsync(definition, ct)` is the create-guarded write: runs `ValidateBlueprintId` + a `Resolves` uniqueness refusal before delegating to `SaveAsync` — the guard a deliberate id needs that adhoc ids never required (they never collide by construction). Edits stay on the unguarded `SaveAsync` (overwrite-on-edit, contract unchanged). Added blueprint-id-editing WP1.

`ContentRenameResult` shape: `record(bool Success, string OldPath, string NewPath, string OldBlueprintId, string NewBlueprintId, IReadOnlyList<ReferrerEdit> CascadeEdits, IReadOnlyList<string> Warnings, IReadOnlyList<string> Errors)` (`Core/Modules/Authoring/ContentRenameResult.cs`) — modeled on `ContentDeleteResult` (the cascade edits) fused with `ContentWriteResult` (success/errors/warnings, because a rename can be refused). Factories: `Ok(oldPath, newPath, oldId, newId, cascadeEdits, warnings)` · `Failed(oldId, newId, errors)`.

### AreaDesignationAudit / IAreaDesignationAudit (Authoring module)
**Purpose:** Catalog-backed out-of-designation findings for the web host. `Findings(areaBlueprintId?)` runs `AreaPlacementCheck.Sweep` over a fresh `CatalogPlacementSource` (sites from `ISpawnRuleAuthoring.AllSpawnSites`, area/target tags through `Load`, memoized per sweep). It therefore reflects disk with no reload. An unreadable area/mob/item file is logged and treated as unknown, giving no finding. Consumed by the area editor's findings list and `ContentIntegritySweepService` (the Integrity page). Stateless; publishes nothing. A parity test pins identical findings to the registry-backed `IAreaPlacementSystem`.
**Location:** `Core/Modules/Authoring/Systems/IAreaDesignationAudit.cs` · `AreaDesignationAudit.cs` · `CatalogPlacementSource.cs`.
**Dependencies:** `IContentDefinitionCatalog`, `ISpawnRuleAuthoring`, `ILogger<AreaDesignationAudit>`.
**Interface:** [`IAreaDesignationAudit.cs`](../../Core/Modules/Authoring/Systems/IAreaDesignationAudit.cs). Registered as a singleton in `AuthoringModule`. Implemented (Phase 5 area-designation).

### IAreaLayoutSystem (Authoring module)
**Purpose:** Deterministic auto-layout for an area's rooms that lack authored `X/Y/Z` coordinates — the visual grid area editor's ghost-cell proposal and its "Apply layout" bulk write. `Propose(areaBlueprintId)` loads the area's rooms via the catalog and runs a pure BFS placement (anchored rooms fixed and never moved; seeded from anchors in ordinal blueprint-id order; exits iterated in `Direction` enum order; an occupied target cell spills to the nearest free cell via an expanding Chebyshev ring scan with a deterministic tie-break; a component with no anchor is placed at the next deterministic free origin). Never writes; the same disk state always yields the same proposal. `ApplyProposalAsync` re-derives the proposal from disk and writes coordinates only for rooms that still lack them (best-effort per room — one room's failure does not stop the rest). **Returns results; never publishes** (INV-5); no RNG or wall-clock (INV-26 moot).
**Location:** `Core/Modules/Authoring/Systems/IAreaLayoutSystem.cs` (interface) · `AreaLayoutSystem.cs` (implementation).
**Dependencies:** `IContentDefinitionCatalog`.
**Interface:**
```csharp
public interface IAreaLayoutSystem
{
    AreaLayoutProposal Propose(string areaBlueprintId);
    Task<AreaLayoutApplyResult> ApplyProposalAsync(string areaBlueprintId, CancellationToken ct = default);
    Task<AreaConnectResult> ConnectAsync(
        string fromRoomBlueprintId, string toRoomBlueprintId, CancellationToken ct = default);
}
public sealed record RoomPosition(int X, int Y, int Z);
public sealed record AreaLayoutProposal(
    IReadOnlyDictionary<string, RoomPosition> Anchored,
    IReadOnlyDictionary<string, RoomPosition> Proposed,
    IReadOnlyList<CoordinateCollision> Collisions);
public sealed record AreaLayoutApplyResult(int Written, IReadOnlyList<string> Warnings);
public enum AreaConnectOutcome { Connected, RoomNotFound, NotAdjacent, WriteFailed }
public sealed record AreaConnectResult(
    AreaConnectOutcome Outcome,
    Direction? Direction,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);
```
`ConnectAsync(from, to)` owns the grid's **connect policy** — which direction pair to write, that the write is bidirectional, and what counts as connectable. It derives the direction from the two rooms' laid-out positions (authored coordinates, or a coordless room's position in this area's `Propose` proposal, so the gesture agrees with the ghost cell the author sees), then writes that exit through `SaveRoomAsync(bidirectional: true)` and inherits its conflict policy. Adjacency is judged in all three axes: a room directly above another yields `Up`, and two rooms on different Z layers are never connected as though on one. A refusal is a **result, not an exception** — `NotAdjacent` (including a target laid out in another area, whose grid is a separate coordinate space) and `RoomNotFound` both mean "not a connect gesture", which the grid renders as a selection change. Added authoring-api-surface WP1, extracting the decision out of `AreaGridEditor.razor`; the direction *arithmetic* was already the tested Core helper `DirectionExtensions.FromOffset`, and an architecture guard now forbids that helper inside `Hedron.Web/`.

Registered as a singleton in `AuthoringModule.AddAuthoringModule`. Consumed by `AreaGridEditor.razor`. Implemented (world-editor-grid WP2; `ConnectAsync` added authoring-api-surface WP1).

### IContentGenerationSystem (Authoring module)
**Purpose:** Headless bulk content generator (content-tooling track T1). Composes the four existing per-kind content writers + `*Template` types to emit a connected, walkable swath of world-content YAML from a `GenerationProfile` (area count, rooms-per-area range, level range, mob/item density, aspect mix, scaling curve, seed, blueprint prefix). Each area's rooms are wired into an east/west chain and consecutive areas are joined up/down, so the generated world is one reachable graph (Resolved Decision 3). All randomness flows through a per-run `SeededRandom` constructed from `profile.Seed`, and blueprint ids are derived deterministically from `prefix + a per-kind counter` (never `Guid`), so a fixed-seed run is byte-reproducible within a runtime image (INV-26). **Writes YAML only** — creates no live entities, registers nothing in `TemplateRegistry`, never calls persistence (INV-12/22/23). **Returns a `GenerationResult`; never publishes** (INV-5); validation is the caller's (run-mode's) concern.
**Location:** `Core/Modules/Authoring/Systems/IContentGenerationSystem.cs` (interface) · `ContentGenerationSystem.cs` (implementation); data types `GenerationProfile`/`GenerationResult`/`AspectMixEntry`/`ScalingCurve` under `Core/Modules/Authoring/`; the seedable `SeededRandom : IRandom` at `Core/Systems/`.
**Dependencies:** `IAreaContentWriter`, `IRoomContentWriter`, `IItemContentWriter`, `IMobContentWriter`.
```csharp
public interface IContentGenerationSystem
{
    Task<GenerationResult> GenerateAsync(GenerationProfile profile, CancellationToken ct = default);
}
```
Registered as a singleton in `AuthoringModule.AddAuthoringModule`. Implemented (Phase 3 content-tooling bulk-content-generation slice, WP-1). The headless `generate` run-mode in `Server` (WP-2) is the v1 caller; it composes DI without gameplay hosted services, loads a profile YAML, runs one `GenerateAsync`, validates each emitted definition via `IContentValidator.Validate` (single-definition mode) and the same fail-fast deserializers (`ValidateEmitted`); every generated mob/item is placed by a count-1 rule on its room (no spawn-room key; same-seed output stays byte-identical), prints a summary, and exits 0/non-zero. See [`../features/admin-authoring/content-tooling.md`](../features/admin-authoring/content-tooling.md) and [Flow 29](../architecture/flows/flow-29-bulk-content-generation.md).

### AccountSystem
**Purpose:** Domain system owning all account and character lifecycle operations: registration, authentication, character creation, character list, and logout recording.
**Location:** `Core/Modules/Account/Systems/AccountSystem.cs`
**Dependencies:** `EntityService`, `IPasswordHasher`, `WorldConfiguration`, `IOptions<CharacterDefaultsOptions>`, `IAbilitySystem`, `IAttributeSystem`, `IClock`, `ILogger<AccountSystem>`.
**Interface:** [`IAccountSystem.cs`](../../Core/Modules/Account/Systems/IAccountSystem.cs) — `UsernameExists` / `CharacterNameExists` / `ValidateUsername` / `ValidatePassword` / `ValidateCharacterName` (the shape rules every creation path applies — telnet wizard and playtest bots — each returning the player-facing error text or `null`) / `CreateAccountAsync` / `AuthenticateAsync` / `CreateCharacterAsync` (learns the starting abilities, then fills every pool to its effective cap via `IAttributeSystem.RestoreAllToFraction(…, 1.0)` so a passive max bonus starts full) / `GetCharacterList` / `RecordLogout`. Pure: returns results; never touches the event bus or persistence (INV-5). `IClock` used for `CreatedAtUtc`/`LastLoginUtc` timestamps (INV-26 seam). The construction-time saves and creation events are made by the caller, `SessionEntry.CreateCharacterAsync` (INV-22 category 1). See [`../features/accounts/account-system.md`](../features/accounts/account-system.md) for the full design, entity model, and in-memory index strategy. Implemented (Phase 3 slices 5, persistence-two-level-model, 8a, 9-d, testing-harness).

### RoomBuilderSystem
**Purpose:** Runtime room authoring — creates room entities, wires bidirectional exits, and mutates room properties (`Name`, `Description`). All methods return pure results or mutate in-place; event publication is the caller's responsibility, keeping this system reusable by a future in-game editor without a live player session.
**Location:** `Core/Modules/Admin/Systems/RoomBuilderSystem.cs`
**Dependencies:** `EntityService`, `ITemplateRegistry`, `IAreaSystem`, `ISpawnSystem` (lateral; precedent `IAreaSystem`), `IAreaPlacementSystem` (judges an added or updated rule against its area designation), `ILogger<RoomBuilderSystem>`.
**Interface:** [`IRoomBuilderSystem.cs`](../../Core/Modules/Admin/Systems/IRoomBuilderSystem.cs) — `CreateRoom` / `LinkExits` / `SetRoomName` / `SetRoomDescription` / `TryGetAuthorableRoom` / `AddSpawnRule` / `UpdateSpawnRule` / `RemoveSpawnRule` (→ `SpawnRuleMutationResult(Success, Error, Rule, RoomBlueprintId, Sync, Findings?)`, where `Findings` carries the added/updated rule's out-of-designation finding, which is advisory and never carried on a removal; `SpawnRuleUpdate(Count?, RespawnDelaySeconds?, BlueprintId?)`). The spawn-rule operations validate (`SpawnRuleValidation`; the blueprint must be a registered non-room/area template), then update the registered `RoomTemplate`, the live `SpawnConfigComponent` (added with the first rule, removed with the last) and the tracker (`ISpawnSystem.SyncRoom`); a refusal changes nothing; the caller writes YAML and publishes. `CreateRoom` generates a unique blueprint id (`room.adhoc.<8-char-base36>`), creates the entity, attaches `RoomComponent` + `BlueprintComponent` (no `PersistentEntity`), and registers a `RoomTemplate`. When `areaId` is non-empty it sets `RoomTemplate.AreaId` and calls `IAreaSystem.AssignRoomToArea` immediately. `LinkExits` updates both `RoomComponent.Exits` and the in-memory `RoomTemplate` exit maps for same-session `reload` consistency. The `DigCommand` initiator writes YAML for both rooms after this method returns (INV-5). See [`../features/admin-authoring/admin-commands.md`](../features/admin-authoring/admin-commands.md) for the builder-verb pattern. Implemented (Phase 3 slices 5a, persistence-two-level-model, area-model WP-1).

### AreaBuilderSystem
**Purpose:** Runtime area authoring — creates ad-hoc area entities. Mirrors `IRoomBuilderSystem`: all methods mutate ECS state only; event publication and YAML writing remain in the command (INV-5). No `IAreaSystem` or `IEventBus` dependency.
**Location:** `Core/Modules/Admin/Systems/AreaBuilderSystem.cs`
**Dependencies:** `EntityService`, `ITemplateRegistry`, `ILogger<AreaBuilderSystem>`.
**Interface:** [`IAreaBuilderSystem.cs`](../../Core/Modules/Admin/Systems/IAreaBuilderSystem.cs) — `CreateArea(string name) → AreaCreationResult`, plus the `areaset` setters `SetAreaName` / `SetAreaDescription` / `SetAreaDesignation(areaBp, AreaDesignation?)` → `AreaPropertyResult(Success, Error, AreaBlueprintId, AreaEntityId, Template)`. These update the registered template and the live area entity when spawned (`AreaComponent`; add/replace/remove `AreaDesignationComponent`; INV-21), and refuse an unknown area or a malformed designation with nothing changed (area-designation). Generates a unique blueprint id (`area.adhoc.<8-char-base36>`), creates the entity, attaches `AreaComponent` + `BlueprintComponent` (no `PersistentEntity`), and registers a minimal `AreaTemplate`. The `MkareaCommand` initiator writes YAML after this method returns (INV-5). See [`../features/admin-authoring/admin-commands.md`](../features/admin-authoring/admin-commands.md). Implemented (Phase 3 admin-area-authoring WP-2).

### MovementSystem
**Purpose:** Domain system that resolves a direction to a room exit, validates the move, and updates `LocationComponent`. Returns `MoveResult`; never publishes events or calls persistence (INV-5). `MoveCommand` is the Initiator that calls it and publishes `PlayerMovedEvent`.
**Location:** `Core/Modules/Movement/Systems/MovementSystem.cs`
**Dependencies:** `EntityService`.
**Interface:** [`IMovementSystem.cs`](../../Core/Modules/Movement/Systems/IMovementSystem.cs) — `TryMove(playerEntityId, direction) → MoveResult`. See [`../features/world/movement-system.md`](../features/world/movement-system.md) for the move-resolution steps and extension points. Implemented (Phase 3 slice 2+).

### ItemSystem
**Purpose:** Query and mutation operations on item entities — lists items in a room or inventory, resolves a `TargetSpec` against the observer's ordered view of the room or of a holder's inventory, moves items between ground and inventory, and moves items between two inventory holders (shop↔player, give-to-NPC, player-trade, banking). All mutation methods are pure ECS mutations; no event publication, no persistence calls.
**Location:** `Core/Modules/Items/Systems/ItemSystem.cs`
**Dependencies:** `EntityService`, `IRoomContentsSystem`, `IPerceptionSystem`.
**Interface:** [`IItemSystem.cs`](../../Core/Modules/Items/Systems/IItemSystem.cs) — `GetItemsInRoom` / `GetItemsInInventory` / `GetInventoryRows(observer, holder)` (stacked `StackRow<uint>` rows in carried order — the `inventory` readout) / `TryFindItemInRoom(observer, room, TargetSpec, out)` (delegates to the room view) / `TryFindItemInInventory(observer, holder, TargetSpec, out)` / `MoveToInventory` / `DropToRoom` / `MoveBetweenInventories(itemEntityId, fromHolderEntityId, toHolderEntityId)`. See [`../features/items/item-inventory-system.md`](../features/items/item-inventory-system.md) for the location model, persistence lifecycle, and targeting. `MoveBetweenInventories` added in slice 12c (WP-2): removes the item id from the source holder's `InventoryComponent` and appends it to the destination's; touches no `LocationComponent` and no `BlueprintComponent` (INV-21). Implemented (Phase 3 slice 6; `MoveBetweenInventories` slice 12c; `TargetSpec` finders and inventory rows, ordinal targeting 5b-i).

### ItemBuilderSystem
**Purpose:** Runtime item authoring — registers ad-hoc item templates (`CreateItem` creates no entity; the instance comes from a room spawn rule) and mutates item properties **blueprint-keyed** — the template and every live world instance, never `PersistentEntity` (INV-21); each setter returns the instance count (`-1` = no such template) — (`Name`, `Description`, `Keywords`, `ItemType`, `WornSlots`, `StatBonuses`, `Value`). Mirrors `IRoomBuilderSystem`: all methods mutate ECS state only; event publication and persistence calls remain in the command (INV-5).
**Location:** `Core/Modules/Items/Systems/ItemBuilderSystem.cs`
**Dependencies:** `EntityService`, `ITemplateRegistry`, `ILogger<ItemBuilderSystem>`.
**Interface:** [`IItemBuilderSystem.cs`](../../Core/Modules/Items/Systems/IItemBuilderSystem.cs) — `CreateItem` / `SetItemName` / `SetItemDescription` / `SetItemKeywords` / `SetItemType` / `SetItemSlots` / `SetItemStatBonus` / `ClearItemStatBonuses` / `SetItemValue` / `SetItemTier` / `SetItemBand`. Returns `ItemCreationResult(BlueprintId, Template)`; never calls persistence or events. `SetItemStatBonus` add-or-replaces one `(ScoreId, magnitude)` row (magnitude 0 removes it); both it and `SetItemSlots` mirror changes to `ItemDataComponent` **and** `ItemTemplate` so the assignment survives `@reload`. `SetItemValue` sets the item's base-unit Coin `Value` (`long`, default 0) with the same dual-write to `ItemDataComponent` and `ItemTemplate`; it is a pure setter (the command rejects negatives at the edge). `SetItemTier`/`SetItemBand` (prog-3b, replacing the one-axis `SetItemBand`) dual-write `ItemDataComponent.Tier`/`Band` and `ItemTemplate.Tier`/`Band`; the command range-validates (tier 0–6, band 0–3) before calling. See [`../features/items/item-inventory-system.md`](../features/items/item-inventory-system.md) for the authoring flow. Implemented (Phase 3 slices 6, 7, 9-c; `StatBonuses` in wearable-equipment-expansion; Tier×Band split prog-3b).

### EquipmentSystem
**Purpose:** Query and mutation operations on character equipment slots — finds equipped items, resolves a `TargetSpec` against worn items in slot order, equips items from inventory into their declared slots (with implicit displacement of existing occupants), and removes items from slots back to inventory. All methods are pure ECS mutations; no event publication, no persistence calls.
**Location:** `Core/Modules/Items/Systems/EquipmentSystem.cs`
**Dependencies:** `EntityService`, `IPerceptionSystem`.
**Interface:** [`IEquipmentSystem.cs`](../../Core/Modules/Items/Systems/IEquipmentSystem.cs) — `GetWornSlots` / `GetEquippedItems` / `GetEquippedInOrder(observer, character)` (`WornSlot` enum order, an item in several slots once at its first) / `TryFindEquippedItem(observer, character, TargetSpec, out)` / `EquipItem` / `RemoveItem` / `RemoveFromSlot`. `EquipItem` owns the implicit-remove loop: for each slot declared on the item, displaces the existing occupant (silently, no event) before placing the new item. `WearCommand` calls only `EquipItem` — never a loop over slots (INV-8). See [`../features/items/equipment-system.md`](../features/items/equipment-system.md) for the slot model and design notes. Implemented (Phase 3 slice 7).

### MobBuilderSystem
**Purpose:** Runtime mob authoring — registers ad-hoc mob templates (`CreateMob` creates no entity) and mutates mob properties **blueprint-keyed** (template + every live world instance, never `PersistentEntity`; returns the instance count) (`Name`, `Description`, `Keywords`, `MobType`, `Protection`). Mirrors `IItemBuilderSystem`: all methods mutate ECS state only; event publication and persistence calls remain in the command (INV-5).
**Location:** `Core/Modules/Mobs/Systems/MobBuilderSystem.cs`
**Dependencies:** `EntityService`, `ITemplateRegistry`, `IAttributeSystem`, `ILogger<MobBuilderSystem>`.
**Interface:** [`IMobBuilderSystem.cs`](../../Core/Modules/Mobs/Systems/IMobBuilderSystem.cs) — `CreateMob(name) → MobCreationResult(BlueprintId, Template)` (template only; `mkmob` adds a count-1 room rule) / `SetMobName` / `SetMobDescription` / `SetMobKeywords` / `SetMobType` / `SetAttribute(blueprintId, property, value)` (live-instance pool maxima go through `IAttributeSystem.SetMax`, so current clamps to the effective cap) / `SetMobProtection(blueprintId, flags)` / `SetMobTier` / `SetMobBand` / `SetMobXpScale` / `SetMobShop`. Every setter takes a blueprint id and updates the template plus every live world instance (never `PersistentEntity`), returning the instance count (`-1` = no such template); never publishes or persists (INV-5). Implemented (Phase 3 slices 8, 8-a, 12b, prog-2/3b/6; blueprint-keyed fan-out spawn-authoring).

### MobContentWriter
**Purpose:** Serializes a `MobTemplate` to YAML at `{contentDirectory}/mobs/{blueprintId}.yaml` using an atomic write (tmp → rename). Mirrors `IItemContentWriter`.
**Location:** `Core/Modules/Mobs/Systems/MobContentWriter.cs`
**Dependencies:** `IConfiguration`.
**Interface:** [`IMobContentWriter.cs`](../../Core/Modules/Mobs/Systems/IMobContentWriter.cs) — `WriteAsync(MobTemplate, CancellationToken)`. YAML DTO: `blueprintId`, `name`, `description`, `keywords`, `type` (no spawn location since spawn-authoring); extended in slice 8-a with `level`, `maxHp`, attributes; updated in slice 9-d to `mind`/`body`/`spirit`/`attunement` + pool fields; slice 12b (WP-2) added `protection` (list of `ProtectionFlags` enum names, omitted when `None`). See [`../features/mobs/mob-system.md`](../features/mobs/mob-system.md) for the full YAML shape. Implemented (Phase 3 slices 8, 8-a, 9-d, 12b).

### AdminAuthorizer
**Purpose:** Policy seam for admin command authorization. Each admin `ICommand.Execute` calls `IsPrivileged` as its first line; non-privileged sessions get a single rejection line and the command body short-circuits.
**Location:** `Core/Modules/Admin/Systems/AdminAuthorizer.cs`
**Dependencies:** `EntityService`, `IConfiguration`.
**Interface:** [`IAdminAuthorizer.cs`](../../Core/Modules/Admin/Systems/IAdminAuthorizer.cs) — `IsPrivileged(ISession)` / `IsPrivileged(uint playerEntityId)`. **Layered authorization model:** bootstrap layer reads `Admin:PrivilegedNames` from `IConfiguration` and matches against `PlayerComponent.DisplayName`; persisted layer (deferred — see [`../implementation-plans/admin-privilege-elevation.md`](../implementation-plans/admin-privilege-elevation.md)) adds `AdminPrivilegeComponent` (`[Persistent]`). Settings is the floor — always admin if in the list, even without the component. See [`../features/admin-authoring/admin-commands.md`](../features/admin-authoring/admin-commands.md) for the privilege gate pattern. Implemented (Phase 3 slice 2; component layer deferred).

### AttributeSystem
**Purpose:** Read/write seam for `AttributesComponent` and `PoolsComponent`, and the single owner of each pool's **effective cap** (base max + `<Pool>Max` modifiers, floored at 1 when base > 0). Getters are the surface combat and the stat system call; setters serve the admin and initialization paths. Never touches the event bus or persistence (INV-5); must never depend on `IStatSystem` (architecture guard).
**Location:** `Core/Modules/Attributes/Systems/AttributeSystem.cs`
**Dependencies:** `EntityService`, `IEffectSystem`, `IOptions<DeathOptions>`.
**Interface:** [`IAttributeSystem.cs`](../../Core/Modules/Attributes/Systems/IAttributeSystem.cs) — getters/setters for `Level` + four attributes (`Mind`/`Body`/`Spirit`/`Attunement`) + four pools; `GetBaseMaxX` (stored base), clamped `GetCurrentX`, and the `ResourceType`-keyed cap seam: `GetEffectiveMax` / `GetCurrent` (clamped read) / `SetCurrent` (clamps to `[floor, cap]`; floor `Death:HpFloor` for HP, 0 otherwise) / `SetMax` (writes the base, clamps current to the effective cap) / `RestoreToFraction` / `RestoreAllToFraction` / `ReconcilePools` / `ReconcileAllPools`. The typed `SetCurrentX`/`SetMaxX` wrap the keyed verbs. All getters return safe defaults when the entity lacks the component. See [`../features/character-stats/attribute-system.md`](../features/character-stats/attribute-system.md) for the full design. Implemented (Phase 3 slices 8a, 9-c, 9-d; pool-cap seam combat-effective-scores).

### EntityStateService
**Purpose:** Centralized transition-rule enforcement for entity state flags. Attaches and removes `EntityStateComponent`; validates flag combinations against a static transition table; returns structured failure reasons to callers. Never touches the event bus or persistence (INV-5).
**Location:** `Core/Modules/EntityState/Systems/EntityStateService.cs`
**Dependencies:** `EntityService`.
**Interface:** [`IEntityStateService.cs`](../../Core/Modules/EntityState/Systems/IEntityStateService.cs) — `TryEnterState` / `ExitState` / `IsInState` / `GetStates`.
`TryEnterState` evaluates the static transition-rule table; on success attaches or OR-assigns the flag. On a blocked transition returns `false` with a caller-displayable `failReason`. `ExitState` AND-NOT clears the flag and removes the component when `ActiveStates == None`. Callers publish `EntityStateChangedEvent` after mutating state; the service never calls `IEventBus` (INV-5). See [`../features/combat/entity-state.md`](../features/combat/entity-state.md) for the transition-rule table and design rationale. Implemented (Phase 3 slice 9-a).

### StatSystem
**Purpose:** Aggregation seam for effective entity stats. Reads base attributes, equipment bonuses, and active effect modifiers to produce ready-to-use values for the combat slice and future consumers. Never publishes events or calls persistence (INV-5). Adding a new modifier source means registering an `IEffectContributor` (INV-24); `StatSystem` stays closed for modification.
**Location:** `Core/Modules/Stats/Systems/StatSystem.cs`
**Dependencies:** `IAttributeSystem`, `IEffectSystem`.
**Interface:** [`IStatSystem.cs`](../../Core/Modules/Stats/Systems/IStatSystem.cs) — typed effective getters for the four attributes + `GetEffectiveAttackPower` / `GetEffectiveDefense` / `GetCurrentHp` / `GetMaxHp` + the generalized `Get(uint entityId, ScoreId score)` seam. Every typed getter is a thin wrapper over `Get`. `Get(AttackPower)` = `max(0, Get(Body) / 2 + modifiers)` and `Get(Defense)` = `max(0, Get(Body) / 4 + modifiers)` — the base derives from **effective** `Body`, so progression, passives, buffs, tier and (via `EquipmentEffectContributor`) worn gear all reach combat. Pool max/current delegate to `IAttributeSystem.GetEffectiveMax`/`GetCurrent`. `Get` folds `IEffectSystem.GetModifiers` for `StatModifier`-kind effects. Declares no setters (architecture guard). `IStatRegistry` (singleton, `Core/Modules/Stats/StatRegistry.cs`) records pool governance metadata (Mana↔Mind, Stamina↔Body, Astra↔Attunement). Registered in `StatsModule` as a singleton. See [`../features/character-stats/stat-system.md`](../features/character-stats/stat-system.md) for the full design. Implemented (Phase 3 slices 9-c, 9-d, 9-e; equipment-bonus migration in wearable-equipment-expansion; effective-Body derivation combat-effective-scores).

### EffectSystem
**Purpose:** Core system that manages active effects on entities. Applies/removes individual effects or entire categories; returns active effect lists and per-`ScoreId` stat modifier sums; advances time on each tick, collecting expired and periodic-due effects. Never touches the event bus (INV-5).
**Location:** `Core/Modules/Effects/Systems/EffectSystem.cs` · interface [`IEffectSystem.cs`](../../Core/Modules/Effects/Systems/IEffectSystem.cs) (`Apply` / `Remove` / `RemoveByCategory` / `GetActive` / `GetModifiers` / `AdvanceTick`).
**Dependencies:** `EntityService`.
`Apply` returns `EffectApplyResult` (discriminated union: `Applied(Effect)` or `NotApplied(reason)` where `reason` is `StackingPolicy` or `Immune`). **Gate B — effect immunity:** if the target carries `ProtectionComponent` with `EffectImmune`, `Apply` returns `EffectApplyResult.Immune` before any mutation — for both beneficial and harmful definitions. `EffectApplyResult.StackingBlocked` is returned when `StackPolicy.HighestWins` blocks a weaker re-application (existing effect has equal or greater power). `AdvanceTick` advances elapsed time on timed effects, removes expired ones, and returns `EffectTickResult { DueApplications, Expired }` sorted by `EffectPhase` (Early → Normal → Late). Injects `IEnumerable<IEffectContributor>`; `GetModifiers`/`GetActive` sum stored effects **plus** all registered contributors (INV-24 seam, slice 11-a). Registered via `AddEffectsModule()`. Implemented (Phase 3 slices 9-e, 11-a; Apply return-type changed 12b WP-1).

### EffectRegistry
**Purpose:** Hardcoded read-only catalog of starter `EffectDefinition` records. Pure data — no event bus, no persistence. Now a `DefinitionRegistry<string, EffectDefinition>` subclass (WP-1 retrofit). Promotion to a data file is deferred per the use-case spec (Category-3 balance data).
**Location:** `Core/Modules/Effects/EffectRegistry.cs` (implementation) · interface `IEffectRegistry : IRegistry<string, EffectDefinition>` in the same file.
**Dependencies:** none.
```csharp
public interface IEffectRegistry : IRegistry<string, EffectDefinition> { }
```
Registered entries: `empower` (Body +100, Buff, 30s, HighestWins), `weaken` (Body -100, Debuff, 30s, HighestWins), `regen` (HpCurrent +200/tick, Blessing, 60s, Stack, Early), `poison` (HpCurrent -160/tick, Poison, 30s, Stack, Late), `minor_curse` (Mind -60, Curse, permanent, Stack). Extended in slice 11-a: `kick_damage` (HpCurrent -300, Instant, Replace), `mend_heal` (HpCurrent +400, Instant, Replace), `toughness_passive` (HpMax +400, StatModifier, HighestWins). Magnitudes are at the combat stat scale (×20, gap slice 5e). Registered via `AddEffectsModule()`. Implemented (Phase 3 slice 9-e; extended 11-a; retrofitted 11-d).

### CombatSystem
**Purpose:** Domain system for combat resolution. Handles the attack-eligibility rule, combat state attachment/removal, round resolution, and ability-powered strikes. Pure: no events, no persistence (INV-5, INV-8). Computes attack resolution via `IStatSystem`; applies aspect resolution via `IAspectSystem.Resolve`; mutates HP via `IAttributeSystem.SetCurrentHp`; returns structured `CombatRoundResult` to callers.
**Location:** `Core/Modules/Combat/Systems/CombatSystem.cs`
**Dependencies:** `EntityService`, `IStatSystem`, `IAttributeSystem`, `IAspectSystem`.
**Interface:** [`ICombatSystem.cs`](../../Core/Modules/Combat/Systems/ICombatSystem.cs) — `CanBeAttacked` / `StartCombat` / `EndCombat` / `ExecuteRound` / `ResolveAbilityStrike`.
`CanBeAttacked(targetEntityId)` returns `false` iff the target carries `ProtectionComponent` with `Untargetable` set; `true` otherwise (absent component or `None` flags). **Gate A shared query** — called by ≥2 initiators (`KillCommand` and `AbilityInvocationPipeline`) per INV-19; one method, not duplicated inline reads; `consider` uses it too. Finding the mob is not a combat rule: commands resolve it through `IRoomContentsSystem.TryFindMob` and then ask `CanBeAttacked` (refuse, never skip). `StartCombat`/`EndCombat` add/remove `CombatStateComponent`. `ExecuteRound` resolves hit (`Next(1, HitDieSides + 1) + Get(Body)/2 ≥ HitThresholdBase + Get(Defense)` — `CombatConstants`, d400 vs 181), raw damage (`Next(DamageRollMin, Get(AttackPower) + DamageRollMin + 1)`), and aspect composition — every input an effective score; `ResolveAbilityStrike` skips hit/miss for ability strikes (`max(AbilityStrikeMinDamage, draw − Defense)`). `CombatRoundResult.AspectComposition` is null for untyped damage (point-in-time capture, INV-6). See [`../features/combat/combat-system.md`](../features/combat/combat-system.md) for the round formula and design notes. Implemented (Phase 3 slices 9, 11-a; aspect-resolved 11-d; CanBeAttacked added 12b WP-1; room lookup moved out, ordinal targeting 5b-i).

### DeathSystem
**Purpose:** Domain system owning the HP-threshold evaluation, respawn mutation, and respawn-location management for the player death lifecycle. Pure: never touches the event bus or persistence (INV-5, INV-8). Callers (handlers, initiators) read the returned `DeathTransition` and publish the appropriate events.
**Location:** `Core/Modules/Death/Systems/DeathSystem.cs` (implementation) · `Core/Modules/Death/Systems/IDeathSystem.cs` (interface)
**Dependencies:** `EntityService`, `IEntityStateService`, `IAttributeSystem`, `IEffectSystem`, `ITemplateRegistry`, `WorldConfiguration`, `IConfiguration`, `ILogger<DeathSystem>`.
**Interface:** [`IDeathSystem.cs`](../../Core/Modules/Death/Systems/IDeathSystem.cs) — `OnHpChanged` / `Respawn` / `SetRespawn`.
`OnHpChanged` evaluates HP-threshold crossings and returns `DeathTransition` (`None` / `BecameIncapacitated` / `Died`); only applies to entities with `CharacterComponent`. `Respawn` exits Incapacitated state, relocates to respawn room, strips impermanent effects, then restores each pool to `RespawnPoolPercent` of its **effective** cap (`IAttributeSystem.RestoreAllToFraction`). Configuration: `Death:HpFloor` (default `-200`), `Death:BleedPerTick` (default `20`), `Death:RespawnPoolPercent` (default `0.25`). See [`../features/combat/death-system.md`](../features/combat/death-system.md) for the full lifecycle and design rationale. Registered via `AddDeathModule()`. Implemented (Phase 3 slice 10).

### AbilitySystem
**Purpose:** Domain system managing the full ability lifecycle for players and mobs. Handles learn/teach, multi-cost atomic activation (entity-state/cooldown/cost checks → spend costs → apply effects via `IEffectSystem` → set cooldown → return result), per-ability cooldown tracking, and batch cooldown advancement on each heartbeat tick. Pure: returns results, never touches the event bus or persistence (INV-5).
**Location:** `Core/Modules/Abilities/Systems/AbilitySystem.cs` (implementation)
**Dependencies:** `EntityService`, `IAbilityRegistry`, `IEffectSystem`, `IAttributeSystem`, `IEntityStateService`.
**Interface:** [`IAbilitySystem.cs`](../../Core/Modules/Abilities/Systems/IAbilitySystem.cs) — `Activate` / `IsOffensive` / `GetFixedTarget` / `Learn` / `Teach` / `GetKnown` / `IsKnown` / `GetCooldownRemaining` / `GetCooldowns` / `AdvanceCooldowns`. See [`../features/abilities/ability-system.md`](../features/abilities/ability-system.md) for the full activation pipeline, cost atomicity rules, and the `resolveOffensiveExternally` branch.
Registered via `AddAbilitiesModule()`. Implemented (Phase 3 slices 11-a, 11-b).

### AspectRegistry
**Purpose:** Hardcoded read-only catalog of `AspectDefinition` records. Born on `DefinitionRegistry<AspectId, AspectDefinition>` (the fourth consumer that anchored the generic extraction). Pure data — no event bus, no persistence. Aspected abilities reference `AspectId` keys validated at startup by `RegistryValidationBootstrap`.
**Location:** [`Core/Modules/Aspects/AspectRegistry.cs`](../../Core/Modules/Aspects/AspectRegistry.cs) (implementation · interface `IAspectRegistry : IRegistry<AspectId, AspectDefinition>` in same file)
**Dependencies:** none.
Starter vocabulary: `Fire`, `Ice`, `Lightning` (Elemental); `Nature` (Primal); `Void`, `Light` (Arcane). Registered via `AddAspectsModule()`. See [`../features/aspects/aspect-system.md`](../features/aspects/aspect-system.md) for the registry key-type rationale and startup validation. Implemented (Phase 3 slice 11-d).

### AspectSystem / IAspectSystem
**Purpose:** Core system: generic aspect math with no game-semantic branching (no FireSystem, no per-aspect switch). Three responsibilities: `Resolve` (apply affinity boost + independent resist); `Affinity` (entity's outgoing composition); `Resist` (entity's effective resistance to one aspect, compute-on-read INV-24). Pure: no events, no persistence, no game rules (INV-2, INV-5).
**Location:** [`Core/Modules/Aspects/Systems/IAspectSystem.cs`](../../Core/Modules/Aspects/Systems/IAspectSystem.cs) (interface) · [`AspectSystem.cs`](../../Core/Modules/Aspects/Systems/AspectSystem.cs) (implementation)
**Dependencies:** `EntityService`.
Registered via `AddAspectsModule()`. Composed by `CombatSystem`: called in both `ExecuteRound` (melee affinity) and `ResolveAbilityStrike` (ability `Aspect` field). See [`../features/aspects/aspect-system.md`](../features/aspects/aspect-system.md) for the resolution formula, affinity/resistance model, and design rationale. Implemented (Phase 3 slice 11-d).

### AbilityRegistry
**Purpose:** Hardcoded read-only catalog of `AbilityDefinition` records. Pure data — no event bus, no persistence. Now a `DefinitionRegistry<string, AbilityDefinition>` subclass (WP-1 retrofit). Promotion to a data file is a future content concern.
**Location:** `Core/Modules/Abilities/AbilityRegistry.cs` (implementation · interface `IAbilityRegistry : IRegistry<string, AbilityDefinition>` in same file)
**Dependencies:** none.
```csharp
public interface IAbilityRegistry : IRegistry<string, AbilityDefinition> { }
```
Starter set: `toughness` (Skill/Passive/Self — `toughness_passive` effect), `kick` (Skill/Active/Target — 200 stamina, `kick_damage`), `empower` (Spell/Active/Self — 200 mana, `empower`), `mend` (Spell/Active/Self — 300 mana, `mend_heal`), `blood_pact` (Spell/Active/Self — 200 hp + 300 mana, `empower`). `AbilityDefinition.Aspect` is now `AspectComposition?` (migrated from `string?` stub). Registered via `AddAbilitiesModule()`. Implemented (Phase 3 slice 11-a; retrofitted 11-d).

### AbilityEffectContributor
**Purpose:** Implements the `IEffectContributor` seam (INV-24). Derives `WhileKnown` passive ability effects into `EffectSystem.GetModifiers`/`GetActive` at read time. Each tick of `GetModifiers`, this contributor returns the stat modifiers implied by any `Passive` abilities the entity knows and that have `WhileKnown` effects in `IEffectRegistry`. No domain types are referenced from core; the adapter owns the translation.
**Location:** `Core/Modules/Abilities/AbilityEffectContributor.cs` · implements the core port [`IEffectContributor.cs`](../../Core/Modules/Effects/Systems/IEffectContributor.cs) (`GetModifiers` / `GetActive`).
**Dependencies:** `EntityService`, `IAbilityRegistry`, `IEffectRegistry`.
Registered via `AddAbilitiesModule()` as `IEffectContributor` (DI-collected by `EffectSystem`). Implemented (Phase 3 slice 11-a).

### EquipmentEffectContributor
**Purpose:** Implements the `IEffectContributor` seam (INV-24). Derives each worn item's authored `ItemDataComponent.StatBonuses` into `EffectSystem.GetModifiers`/`GetActive` at read time as `WhileEquipped` `StatModifier` effects — never stored. Reads the wearer's `EquipmentComponent.Slots`, deduping items that occupy more than one slot (a two-hand weapon fills `MainHand` + `OffHand` but counts once). No domain dependency enters core; the adapter owns the translation.
**Location:** `Core/Modules/Items/EquipmentEffectContributor.cs` · implements the core port [`IEffectContributor.cs`](../../Core/Modules/Effects/Systems/IEffectContributor.cs) (`GetModifiers` / `GetActive`).
**Dependencies:** `EntityService`.
Registered via `AddItemsModule()` as `IEffectContributor` (DI-collected by `EffectSystem`). Implemented (wearable-equipment-expansion).

---

## Argument Resolvers

Resolvers implement `IArgumentResolver` and are injected into `CommandArgument` schema entries. They return a candidate list for prefix matching at parse time — read-only, no events, no mutations (INV-5). **Non-entity names only:** entity targets are `TargetSpec` arguments resolved by the command through a domain finder ([Targeting](../features/commands/command-framework.md#targeting)); `TargetingGuardTests` fails on an entity resolver. (`AbilityVerbResolver` is a dispatcher seam, not an `IArgumentResolver`.)

### AbilityVerbResolver

**Purpose:** Resolves a typed input verb against all known Active Skills of the invoking player. Used by `CommandDispatcher` Phase 3 to detect bare skill invocations (e.g. `kick`, `ki`) that don't match any registered command.
**Location:** [`Core/Modules/Abilities/AbilityVerbResolver.cs`](../../Core/Modules/Abilities/AbilityVerbResolver.cs) · interface `IAbilityVerbResolver` in same file.
**Dependencies:** `IAbilitySystem`, `IAbilityRegistry`.
`TryResolve` prefix-matches the verb against the invoker's known Active Skills. `GetInvocableVerbs` returns the full invocable verb list (tab-completion seam). Registered via `AddAbilitiesModule()`. Implemented (Phase 3 slice 11-b / WP-2).

### KnownSpellResolver

**Purpose:** Resolves a spell name/id token against the invoker's known Active Spells for use in the `cast` command. Implements `IArgumentResolver`.
**Location:** `Core/Modules/Abilities/Resolvers/KnownSpellResolver.cs`
**Dependencies:** `IAbilitySystem`, `IAbilityRegistry`.

Returns two `ResolvedCandidate` entries per known Active Spell — one for the ability id and one for the display name — both sharing the same canonical value (the ability id). The parser prefix-matches the player's input against these candidates and substitutes the ability id into the `"spell"` argument slot. Registered via `AddAbilitiesModule()`. Implemented (Phase 3 slice 11-b / WP-3).

---

### SpawnSystem
**Purpose:** Rule-keyed spawn slots — the single spawn truth for world mobs and found items. Slots key on `(room, rule id, ordinal)`; on `WorldContentReadyEvent` (State 10) rebuilds the tracker and immediately fills every slot (never claims an existing entity); `MobDiedEvent`/`ItemPickedUpEvent` vacate one slot; `HeartbeatTickEvent` respawns due slots (skipping a room that lost its `RoomComponent`). Tracker guarded by one private lock (INV-31). No events published; no persistence (INV-5, INV-8).
**Location:** `Core/Modules/Spawn/Systems/SpawnSystem.cs`
**Dependencies:** `EntityService`, `ITemplateRegistry`, `IClock`, `ILogger<SpawnSystem>`.
**Interface:** [`ISpawnSystem.cs`](../../Core/Modules/Spawn/Systems/ISpawnSystem.cs) — `SyncRoom(roomEntityId) → SpawnSyncResult(SpawnedEntityIds, SlotsAdded, SlotsDetached)` (reconcile after an admin mutation: new/increased → spawn now; decreased/removed → drop vacant first, detach occupants) / `DescribeRoom(roomEntityId) → IReadOnlyList<SpawnRuleStatus>`. See [`../features/world/spawn-system.md`](../features/world/spawn-system.md) for the slot model, event subscription table, and respawn execution. Implemented (persistence reform Stage C; rule-keyed rewrite spawn-authoring).

---

### RegenerationSystem
**Purpose:** Applies baseline out-of-combat resource regeneration to all entities with a `PoolsComponent` on each heartbeat tick. State-based rate: `InCombat` → suppressed entirely; `Resting` → `+RegenAmount` every tick; idle (neither) → `+RegenAmount` every `IdleIntervalTicks`-th tick (global `tickId % IdleIntervalTicks` cadence — no per-entity timer needed). Writes deltas through `IAttributeSystem`'s clamped pool setters (HP/Mana/Stamina/Astra). Never publishes events or touches persistence (INV-5). See [`../features/character-stats/regeneration-system.md`](../features/character-stats/regeneration-system.md) for the full design. Implemented (slice 11-c).
**Location:** `Core/Modules/Regeneration/Systems/RegenerationSystem.cs`
**Dependencies:** `EntityService`, `IEntityStateService`, `IAttributeSystem`.
**Interface:** [`IRegenerationSystem.cs`](../../Core/Modules/Regeneration/Systems/IRegenerationSystem.cs) — `ApplyTickRegen(long tickId)`.
**Constants (Category-3):** `RegenAmount = 20`, `IdleIntervalTicks = 3`. Promotion to configuration deferred to the dedicated regeneration use-case.
### PromptComposerSystem
**Purpose:** Domain-aware implementation of `IPromptSource`. Reads entity state and resource pools on each buffer flush to build a fresh `PromptMessage` (compute-on-read — no cache, no dirty flag, no `PromptChangedEvent`). Lives in `Core/Modules/Prompt/` rather than `Core/Output/` because it depends on domain types; it is joined to the core buffer through the core-owned `IPromptSource` port (INV-2, INV-24).
**Interface:** `IPromptSource` (located at `Core/Output/IPromptSource.cs`)
**Location:** `Core/Modules/Prompt/Systems/PromptComposerSystem.cs`
**Dependencies:** `IEntityStateService`, `IStatSystem`.

Logic on each `GetPrompt(playerEntityId)` call:
1. Returns `null` when `playerEntityId == 0` (unbound session).
2. Calls `IEntityStateService.GetStates(entityId)` — maps flags to a state label with Incapacitated taking priority over InCombat over Resting; no label when no flags are set.
3. For each pool pair `{HpCurrent/HpMax, ManaCurrent/ManaMax, StaminaCurrent/StaminaMax, AstraCurrent/AstraMax}`: calls `IStatSystem.Get(entityId, scoreId)` for current and max; skips the pool if `max == 0`.
4. Returns `new PromptMessage(stateLabel, pools)`.

Registered as `services.AddSingleton<IPromptSource, PromptComposerSystem>()` in `Server/CompositionRoot.Register` (replaces the WP-A `NullPromptSource` stub). Implemented (Phase 3, prompt-and-output-batching WP-B).

---

## Background Services / Initiators

Initiators drive the tick loop or startup; they are not "systems" in the domain-logic sense but are catalogued here because they publish events that domain handlers subscribe to.

### SessionEntry
**Purpose:** Transport-neutral Initiator for "a character is created / enters / leaves the world". `CreateCharacterAsync(accountId, name, newAccountUsername)` calls `IAccountSystem.CreateCharacterAsync`, saves character then account (INV-22 category 1, crash-safety order), then publishes `AccountCreatedEvent` (registration only) and `CharacterCreatedEvent`. `EnterWorldAsync(session, accountId, name)` registers the bound session **before** publishing `PlayerConnectedEvent`, then flushes. `LeaveWorldAsync(session, name)` publishes `PlayerDisconnectedEvent`, then unregisters (no-op when unbound). The telnet `LoginFlow`/`TelnetSession` and playtest bots (`BotSession`) all use it, so a bot runs the exact creation → arrival code a telnet player does.
**Location:** [`Core/Modules/Session/SessionEntry.cs`](../../Core/Modules/Session/SessionEntry.cs) · interface `ISessionEntry`
**Dependencies:** `IAccountSystem`, `IPersistenceSystem`, `IEventBus`, `ISessionManager`, `IOutputWriterFactory`. Registered in `CompositionRoot.Register` beside `PlayerSessionHandler`. Implemented (PT-1 WP1).

### EventBus — subscription inspection
`EventBus.GetSubscriptions()` (concrete type only; `IEventBus` unchanged) returns an `(EventType, HandlerType, Priority)` snapshot under the lock, in dispatch order per event type. A read-only seam for composition guards: every gameplay subscription is made by `CompositionRoot.SubscribeGameplayHandlers`, and guards compare containers through this method. Implemented (PT-1 WP1).

### PlaytestWorld / PlaytestWorldFactory / PlaytestTickDriver (Playtest module)
**Purpose:** Many isolated, headless, seeded engine worlds in one process, playable only through the player command path ([Flow 34](../architecture/flows/flow-34-playtest-world.md)). `PlaytestWorldFactory.CreateAsync(PlaytestWorldOptions)` copies the source content to a scratch directory, opens a unique shared-cache in-memory SQLite database, and composes the world through `IPlaytestEngineComposer` (Core seam; `Server/Playtest/PlaytestEngineComposer` builds `Register` + overrides + `AddWorldBootstrapHostedServices`, subscribes `SubscribeGameplayHandlers`, and boots like the generic host). `PlaytestWorld` is the world API — `AddBotAsync(name)` (enters through `SessionEntry` on a `BotSession`, transport `playtest`), `Enqueue(bot, line)`, `StepAsync(steps)`, `Drain(bot)` → `Observation(Tick, Seq, Json)`, `GetStatus(bot)` (harness metadata only), `RunSetupAsync(lines)` (privileged setup session), `Tick`, `TickFaults`, `DisposeAsync`, and the **runner-only measurement surfaces** `Record`/`RecordSince(seq)` (the recorder's fact snapshot and tail), `Probe(blueprintId)` (a `DefinitionProbe`: kind, name, keyword, tier/band, and a room's spawned entity id), `Info` (start room, tick interval, seed, the booted world's `PlaytestExpectations`), `SpawnStatus(roomEntityId)` (every spawn slot in the room as `PlaytestSpawnSlot`s, each with whether it is refilling) and `RoomBlueprintId(entity)`, plus the write-only `AppendHarnessFact` (accepts only the `Stuck` kind). Bots and policies see only observations (R4); the runner alone reads the measurement surfaces (entity ids for harness correlation only); tests read world state through `CapturingEngineComposer`, never a new accessor. Every member enters a re-entrancy guard (concurrent entry throws; INV-31). `PlaytestTickDriver` is the world's single writer and the second `HeartbeatTickEvent` publisher: dispatch up to `CommandsPerBotPerStep` queued lines per bot in creation order → `SteppedClock.Advance(interval)` → publish the tick (catch-and-log, counted in `TickFaults`). Kept out of any `*.Systems` namespace (it publishes).
**Location:** `Core/Modules/Playtest/` · `Server/Playtest/PlaytestEngineComposer.cs`
**Dependencies:** the world container's `ICommandDispatcher`, `IEventBus`, `IAccountSystem`, `ISessionEntry`, `IConfiguration`; `SteppedClock`, `SeededRandom`. `PlaytestWorldFactory` is registered in `AddPlaytestModule`; per world it registers the recorder seams (`IPlaytestTickSource`, `IPlaytestBotRegistry`, `PlaytestRecordBuffer`, `PlaytestRecorder`) in the world's overrides, and copies the run's one standards file into the scratch tree (`Balance:StandardsPath` points there). Implemented (PT-1 WP2; measurement surfaces PT-2 WP2).

### PlaytestRunner (Playtest module)
**Purpose:** The playtest run's Initiator ([Flow 34](../architecture/flows/flow-34-playtest-world.md)): `RunAsync(scenario, referencedIds, PlaytestRunOptions)` creates the world, probes every referenced id (all misses and wrong kinds in one `PlaytestScenarioContentException`, before any bot enters), runs setup, adds the bots, then loops drain → `IBotPolicyRun.Next` → enqueue → `StepAsync(1)` until every bot is `Done` or the scenario budget is spent, tracking phase spans (leaf and `repeat` container, keyed `(index, visit)`, each with its `PhaseOutcome`) and step expectations, and after each step judging stuck bots through `IPlaytestStuckDetector` (a verdict appends a `Stuck` fact and ends the bot's current phase); then metrics → grade → `PlaytestReportBuilder.Build`. `RunWithFindingsAsync` returns the report with its findings (`IPlaytestFindingsBuilder`); `RunAsync` returns the report alone. `ValidateAsync` boots and probes only. Writes no file (the run mode writes the report).
**Location:** `Core/Modules/Playtest/PlaytestRunner.cs` · `PlaytestRunOptions.cs` · `PlaytestModule.cs`
**Dependencies:** `PlaytestWorldFactory`, `IEnumerable<IBotPolicy>`, `IPlaytestMetricsSystem`, `IPlaytestGrader`, `PlaytestReportBuilder`, `IPlaytestStuckDetector`, `IPlaytestFindingsBuilder`. Registered in `AddPlaytestModule`; driven by `Server/PlaytestRunMode` (`playtest` CLI). Implemented (PT-2 WP3).

### RegistryValidationBootstrap
**Purpose:** Startup Initiator (hosted service) that runs a fail-fast referential-integrity sweep after registries are populated and world content is ready. The validation rules now live in `IContentValidator`; this bootstrap owns only the host policy — read `CharacterDefaults:StartingAbilities`, call `IContentValidator.ValidateRegistry`, and on any failure log a full report and throw, aborting boot (INV-10, fail-fast). Publishes nothing — closed mechanical sweep (INV-10).
**Location:** `Server/RegistryValidationBootstrap.cs`
**Dependencies:** `IContentValidator`, `IConfiguration`, `ILogger`.
**Startup ordering:** Registered after `WorldContentBootstrap` (registries are populated at DI-construction time, but the ordering guarantees world content spawning is complete before the sweep). Implemented (Phase 3 slice 11-d; validation logic factored to `IContentValidator` in content-tooling WP-1).

### HeartbeatBackgroundService (TimeModule)
**Purpose:** Shared game clock. Fires a `PeriodicTimer` at `Heartbeat:IntervalMs` (default 2000 ms) and publishes `HeartbeatTickEvent { TickId, Timestamp, Elapsed }` on each tick. No game logic — downstream handlers (combat, mob AI, effect expiry) subscribe independently. The `TimeModule` (`Core/Modules/Time/TimeModule.cs`) is the Core-side anchor; the hosted-service registration lives in `CompositionRoot.AddGameplayHostedServices`. A playtest world never registers it; its `PlaytestTickDriver` is the second `HeartbeatTickEvent` publisher.
**Location:** `Server/HeartbeatBackgroundService.cs` (service) · `Core/Modules/Time/Events/HeartbeatTickEvent.cs` (event) · `Core/Modules/Time/TimeModule.cs` (DI module)
**Dependencies:** `IEventBus`, `IOptions<HeartbeatOptions>`, `ILogger<HeartbeatBackgroundService>`.
**Configuration:** `Heartbeat:IntervalMs` (Category 1 operational key, default 2000). `TickId` starts at 1; `TickId = 0` is an unambiguous "no tick has fired" sentinel.
**Startup ordering:** Registered last in the hosted-service queue (after `TelnetServer`) so the first tick cannot land before the world is fully seeded. `PeriodicTimer` does not drift on handler overrun. See [`../features/world/time-system.md`](../features/world/time-system.md) for the full tick loop design, handler priority table, and thread-safety acknowledgment.
Implemented (Phase 3 slice 9-b).

### CurrencyRegistry / ICurrencyRegistry (Economy module)
**Purpose:** Registry of all known currency families, keyed by `CurrencyId` (enum). Each `CurrencyDefinition` holds a display name and a denomination ladder (e.g. copper=1, silver=10, gold=100). Ladder validation (strictly ascending, base unit = 1) runs at construction; a bad row throws `ArgumentException` immediately. Follows the `StatRegistry`/`AspectRegistry` `DefinitionRegistry<TKey,TDef>` precedent. Launch row: `CurrencyId.Coin` (copper/silver/gold). New currency families are added as registry rows — no code change beyond a new `CurrencyId` member.
**Location:** `Core/Modules/Economy/CurrencyRegistry.cs` · `Core/Modules/Economy/CurrencyId.cs` · `Core/Modules/Economy/CurrencyDefinition.cs`
**Dependencies:** `DefinitionRegistry<CurrencyId, CurrencyDefinition>` (core infrastructure); none at domain level.
```csharp
public interface ICurrencyRegistry : IRegistry<CurrencyId, CurrencyDefinition> { }
```
Registered as a singleton in `EconomyModule.AddEconomyModule`. Implemented (currency-foundation WP-1).

### WalletSystem / IWalletSystem (Economy module)
**Purpose:** Single wallet-mutation seam for all currency flows. Owns all reads and mutations of `WalletComponent`. Creates `WalletComponent` on first deposit. INV-5: pure — returns results only; never touches the event bus or persistence.
**Location:** `Core/Modules/Economy/Systems/WalletSystem.cs` · `IWalletSystem.cs`
**Dependencies:** `EntityService`.
```csharp
public interface IWalletSystem
{
    long GetBalance(uint entityId, CurrencyId currency);
    IReadOnlyDictionary<CurrencyId, long> GetBalances(uint entityId);
    bool Deposit(uint entityId, CurrencyId currency, long amount);   // false if amount < 0
    bool TryWithdraw(uint entityId, CurrencyId currency, long amount);
    bool CanAfford(uint entityId, CurrencyId currency, long amount);
    bool Transfer(uint from, uint to, CurrencyId currency, long amount); // atomic; self-transfer no-op
    void SetBalance(uint entityId, CurrencyId currency, long amount);    // throws on amount < 0
}
```
The wallet is entity-keyed: any holder (player, vendor till, bank vault, guild treasury) is a `WalletComponent` carrier — authorization of which entities may transact lives in the calling command/handler (INV-8), not here. Registered as a singleton in `EconomyModule.AddEconomyModule`. Implemented (currency-foundation WP-1).

### CurrencyLootSystem / ICurrencyLootSystem (Economy module)
**Purpose:** Pure domain system that resolves a mob's currency loot roll. Reads the mob's `CurrencyLootComponent`; for each configured currency rolls a uniform inclusive `[min, max]` amount via the injected `IRandom` seam (INV-26). Returns a `CurrencyLootResult` (`CurrencyId → baseAmount`; only non-zero entries). Absent component or zero range → empty result (opt-in default). Never touches the event bus (INV-5).
**Location:** `Core/Modules/Economy/Systems/CurrencyLootSystem.cs` · `ICurrencyLootSystem.cs` · `CurrencyLootResult.cs`
**Dependencies:** `EntityService`, `IRandom`.
```csharp
public interface ICurrencyLootSystem
{
    CurrencyLootResult RollLoot(uint mobEntityId);
}
public sealed record CurrencyLootResult(IReadOnlyDictionary<CurrencyId, long> Awards);
```
Registered as a singleton in `EconomyModule.AddEconomyModule`. Implemented (currency-foundation WP-2).

### ShopSystem / IShopSystem (Shopping module)
**Purpose:** Pure domain system for all shopping rules: price computation, buy/sell validation, buy-back pricing, restock planning, and expiry detection. Composes `IWalletSystem` and `IItemSystem` for affordability and inventory queries; uses `IClock` for all time-dependent decisions (INV-26). Never touches the event bus or persistence (INV-5). Prices are computed on read from `ItemDataComponent.Value × ratio` — never stored.
**Location:** `Core/Modules/Shopping/Systems/ShopSystem.cs` · `IShopSystem.cs` · `ShopResults.cs`
**Dependencies:** `EntityService`, `IWalletSystem`, `IItemSystem`, `IClock`, `IOptions<ShopOptions>`, `IRoomContentsSystem`, `IPerceptionSystem`.
```csharp
public interface IShopSystem
{
    ShopListing GetListing(uint observerEntityId, uint shopEntityId);   // stacked rows, list order
    bool TryFindStockItem(uint observerEntityId, uint shopEntityId, TargetSpec spec, out uint itemEntityId);
    bool TryFindShopkeeper(uint observerEntityId, uint roomEntityId, out uint shopEntityId);
    ShopBuyResult TryResolveBuy(uint playerEntityId, uint shopEntityId, uint itemEntityId);
    ShopSellResult TryResolveSell(uint playerEntityId, uint shopEntityId, uint itemEntityId);
    IReadOnlyList<(string BlueprintId, int Shortfall)> PlanRestock(uint shopEntityId);
    IReadOnlyList<uint> FindExpired(uint shopEntityId, DateTime nowUtc);
    void SeedTill(uint shopEntityId);
}

// Result records (ShopResults.cs):
public sealed record ShopListingRow(uint ItemEntityId, string Name, long BuyPrice, CurrencyId Currency, bool IsAcquired, int Count = 1);
public sealed record ShopListing(uint ShopEntityId, CurrencyId Currency, IReadOnlyList<ShopListingRow> Rows);
public sealed record ShopBuyResult(bool Success, long Price, CurrencyId Currency, string? FailureReason);
public sealed record ShopSellResult(bool Success, long Price, CurrencyId Currency, DateTime? ExpiresAt, string? FailureReason);
```
Buy-back pricing: `Acquired` items (sold by a player) cost `Value × SellRatio` on buy-back (what the shop paid), not `Value × BuyRatio`. `TryResolveSell` carries the clock-derived `ExpiresAt` so the calling command stamps it onto `ShopStockComponent` (INV-8). `PlanRestock` ignores `Acquired` items (top-up semantics). `FindExpired` uses `<= nowUtc` boundary. `GetListing` stacks identical rows (blueprint + name + price + shelf) with a `Count`, the row's `ItemEntityId` being the first member's; `TryFindStockItem` counts the expanded listing order. `TryFindShopkeeper` is the one "first shopkeeper in the room" rule `buy`/`sell`/`list` share (first perceived `ShopComponent` mob in room-view order). Registered as a singleton in `ShoppingModule.AddShoppingModule`. Implemented (shopping slice 12c WP-2; stacked listing and finders, ordinal targeting 5b-i).

### ProgressionSystem / IProgressionSystem (Progression module)
**Purpose:** Use-driven per-track XP accrual and threshold-improvement resolution (gameplay-model Spine E). Tracks are keyed by `ProgressionTrack` — one vocabulary spanning score tracks (`ScoreId`) and ability tracks (ability id), over one engine. `AwardUseExperience` is the single entry point every XP source flows through: it looks up the source's `AdvancementRule` via `IAdvancementRuleRegistry`, evaluates the rule's `AdvancementEligibility` against the `UseAwardContext`, builds the candidate track list, rolls a rank-decayed chance per candidate, and on a pass draws and scales the base amount (`GlobalXpScalar` × `SourceScale` × content scale × anti-grind). **Anti-grind is a caller-supplied input:** `UseAwardContext.OpponentPowerRatio` (`double?`) is the opponent ÷ earner **effective**-power ratio, gathered by the caller through `IRelativePowerSystem` (`AdvancementHandler` live, `ProgressionScenarioExecutor` in the sandbox). A rule flagged `AppliesAntiGrindPowerRatio` — all three rows (`CombatKill`, `AbilityUse`, `DamageTaken`) — applies it only when it is non-null: `null` = no opponent (no ratio, draws as without anti-grind); `0.0` = opponent named but unreadable ⇒ ineligible; otherwise `ratio < AntiGrindFloorRatio` (or non-finite) ⇒ ineligible, else the scale is `min(ratio, AntiGrindCap)`. `AwardExperience` adds to cumulative XP (no-op if ≤ 0); `TryImprove` loops while cumulative XP ≥ the next cumulative threshold (`ThresholdBase + improvementCount × ThresholdIncrement`), incrementing once per crossing. `AwardCombatExperience(killer, victim, double opponentPowerRatio)` is a thin wrapper over the `CombatKill` row that takes the caller-gathered victim ÷ killer ratio and resolves the victim's `MobDataComponent.XpScale` internally so live and sandbox kills cannot drift. **Draw contract (INV-26):** a chance of `>= 1.0` short-circuits with no `IRandom` call and an ineligible candidate (including a below-floor or unreadable opponent on any row) consumes zero draws; a use with no opponent draws exactly what it drew before anti-grind covered the use rows. INV-5: returns result records only; never touches the event bus.
**Location:** `Core/Modules/Progression/Systems/IProgressionSystem.cs` · `ProgressionSystem.cs` · `Core/Modules/Progression/ProgressionConstants.cs` (knobs **and** the `Rules` table) · `ProgressionTrack.cs` · `AdvancementRule.cs` · `AdvancementEligibility.cs`
**Dependencies:** `EntityService`, `IRandom`, `IAdvancementRuleRegistry`.
```csharp
public interface IProgressionSystem
{
    UseAwardResult AwardUseExperience(uint entityId, XpSource source, UseAwardContext context);
    AwardOutcome AwardExperience(uint entityId, ProgressionTrack track, int amount, XpSource source);
    int TryImprove(uint entityId, ProgressionTrack track);
    CombatAwardResult AwardCombatExperience(uint killerEntityId, uint victimEntityId, double opponentPowerRatio);
    int GetXp(uint entityId, ProgressionTrack track);
    int GetImprovementCount(uint entityId, ProgressionTrack track);
    int GetXpToNextThreshold(uint entityId, ProgressionTrack track);
    IReadOnlyList<ScoreId> GetTrackedScores(uint entityId);       // score tracks only — feeds the power fold
    IReadOnlyList<ProgressionTrack> GetTrackedTracks(uint entityId);
}
```
Every read also has a `ScoreId` overload delegating to the `ProgressionTrack` form, so existing call sites are unchanged.
`UseAwardContext(string? SubjectAbilityId, ScoreId? SubjectAttributeTrack, double ContentScale = 1.0, int Magnitude = 0, double? OpponentPowerRatio = null)` — `OpponentPowerRatio` replaced the former `OpponentEntityId`, whose only consumer was the retired raw-attribute proxy.
**Stat-free, power-free:** `ProgressionSystem` depends on none of `IStatSystem`, `IEffectSystem`, `IRelativePowerSystem` or `IPowerBudgetSystem` (architecture-guard-tested) — going through `IStatSystem` would close a DI cycle back through `ProgressionEffectContributor` (below), which itself depends on `IProgressionSystem`, so the ratio is gathered by the caller instead. It owns only what the ratio *does* to an award (floor ⇒ ineligible, cap). Registered as a singleton in `ProgressionModule.AddProgressionModule`. Implemented (progression-substrate slice prog-1; anti-grind moved to a caller-supplied effective-power ratio across all three rows in the relative-power slice).

### AdvancementRuleRegistry / IAdvancementRuleRegistry (Progression module)
**Purpose:** Lookup over the advancement table — one `AdvancementRule` per `XpSource`, sourced from `ProgressionConstants.Rules` (compiled rows, configuration Category 3; promotion to a data file is deferred because the values are pinned by CI simulation goldens). A rule carries its candidate tracks, its `AdvancementEligibility`, its base award range, its `BaseChance`/`ChanceDecayPerImprovement`, and its `SourceScale`. An `XpSource` with no row is a no-op, not an error. Immutable after construction (INV-31). Implements `IRegistry<XpSource, AdvancementRule>` over `DefinitionRegistry`, mirroring `AbilityRegistry`.
**Location:** `Core/Modules/Progression/Systems/IAdvancementRuleRegistry.cs` · `AdvancementRuleRegistry.cs`
**Dependencies:** none.

### RelativePowerSystem / IRelativePowerSystem (Progression module)
**Purpose:** The shared relative-power read: how strong a target is relative to a subject, on **effective** power for both sides. `GetEffectivePower` snapshots every `ScoreId` through `IStatSystem.Get` (gear, progression, effects, and a player's tier via the ascension contributor) and estimates it with the core oracle at tier = `MobDataComponent.Tier` (mobs) or 0 (players — tier already folded; a live mob never carries `AscensionComponent`, so tier is never counted twice). `Relate` divides target ÷ subject, reads the band-step distance and the **rung distance** (band steps + the target scale's offset, `ScaleOffset(Mob)` for a mob), and maps them to a `RelativePowerLabel` (`Trivial, Easy, Even, Dangerous, Deadly`) — the label rule lives here, not in any consumer (INV-1/INV-8). The entity overload delegates to a power-keyed overload, built now for later cell-anchor consumers. Consumers: `PowerCommand`'s live readout and mob relation line; `ConsiderCommand` (the player-facing danger label); and the anti-grind gather in `AdvancementHandler` (live) and `ProgressionScenarioExecutor` (sandbox, via `SandboxWorld.RelativePower`). Design: [`../features/progression/relative-power-system.md`](../features/progression/relative-power-system.md). Stateless and pure — no `IRandom`/`IClock`, publishes nothing (INV-5, INV-26).
**Readability contract:** `IStatSystem` never reports "missing" (`AttributeSystem` returns reference defaults), so `Relate` checks explicitly. A reading is **unreadable** when either entity lacks `AttributesComponent`, or subject power is `<= 0`: `IsReadable false`, `Ratio 0.0`, `Label null` (`RelativePowerReading.Unreadable`) — never a divide-by-zero, never a plausible ratio for a destroyed entity; at `0.0` the anti-grind floor makes an award ineligible. `GetEffectivePower` itself stays **ungated** (it is `power`'s readout).
**Label rule:** inclusive lower bounds in `ProgressionConstants` — *trivial* on the **ratio** `< AntiGrindFloorRatio` (0.25; the trivial boundary **is** the anti-grind floor, never a copy); otherwise on the **rung distance**: even `>= RelativeEvenFloorRung` (1), dangerous `>= RelativeDangerousFloorRung` (2), deadly `>= RelativeDeadlyFloorRung` (3), else easy. The hunting offset is read from the oracle at label time, never copied into a constant (balance-calibration).
**Location:** `Core/Modules/Progression/Systems/IRelativePowerSystem.cs` (interface + `RelativePowerReading`) · `RelativePowerSystem.cs` · `Core/Modules/Progression/RelativePowerLabel.cs` · `Core/Modules/Progression/ProgressionConstants.cs` (rung boundaries)
**Dependencies:** `EntityService`, `IStatSystem`, `IPowerBudgetSystem` — exactly these (ctor-shape guard-tested). Never `IProgressionSystem`, and `ProgressionSystem` must not depend on it: nothing on the `IStatSystem → IEffectSystem → contributors → IProgressionSystem` chain depends on the read, so there is no DI cycle (INV-24).
```csharp
public readonly record struct RelativePowerReading(
    bool IsReadable, int SubjectPower, int TargetPower, double Ratio, RelativePowerLabel? Label,
    double BandStepDistance = 0.0,    // (target − subject) in band steps
    double RungDistance = 0.0);       // BandStepDistance + ScaleOffset(target scale) — selects the label

public interface IRelativePowerSystem
{
    int GetEffectivePower(uint entityId);                                  // ungated
    RelativePowerReading Relate(uint subjectEntityId, uint targetEntityId); // mob target ⇒ PowerScale.Mob
    RelativePowerReading Relate(uint subjectEntityId, int targetPower, PowerScale targetScale); // negative clamps to 0
    RelativePowerLabel Classify(double ratio, double rungDistance);
}
```
Registered as a singleton in `ProgressionModule.AddProgressionModule`. Implemented (relative-power-consider).

### PreferenceSystem / IPreferenceSystem (Preferences module)
**Purpose:** Reads and writes a character's configurable settings, resolving unset preferences to their `PreferenceRegistry` default. The store (`PlayerConfigurationComponent`) is sparse — only explicitly-set preferences are persisted, so changing a shipped default takes effect for every player who never touched it and adding a preference needs no migration. `IsEnabled` never attaches the component; only `Set` does. INV-5: returns values, publishes nothing — `ConfigCommand` publishes `PreferenceChangedEvent`.
**Location:** `Core/Modules/Preferences/Systems/IPreferenceSystem.cs` · `PreferenceSystem.cs` · `Core/Modules/Preferences/PreferenceRegistry.cs` · `PreferenceId.cs`
**Dependencies:** `EntityService`.
```csharp
public interface IPreferenceSystem
{
    bool IsEnabled(uint entityId, PreferenceId preference);
    void Set(uint entityId, PreferenceId preference, bool enabled);
    IReadOnlyList<PreferenceState> GetAll(uint entityId);
}
```
See [`../features/preferences/preference-system.md`](../features/preferences/preference-system.md). Registered as a singleton in `PreferencesModule.AddPreferencesModule`.

### PowerBudgetSystem / IPowerBudgetSystem (Core/Systems — core-tier)
**Purpose:** Generic, core-tier (INV-2) power-budget oracle: given a caller-supplied `PowerSnapshot` (`ScoreId → int`, never an entity id, never an internal `IStatSystem` call), `Estimate` returns a weighted-sum power scalar over `PowerBudgetTunables.Weights` plus (when `tier` is positive) the tier-baseline contribution for `PowerBudgetTunables.TrackedScores` (mirrors the Ascension tier baseline). `Classify` returns a two-axis `PowerBand(Tier, Band)`: `Tier` (0–`PowerBudgetTunables.MaxTier`) is the highest tier whose `BandAnchor` is at or below the power (the shipped tier-boundary `BandSpan` overlap, retained); `Band` (1–3, never 0 — that value is exclusively the authored "unbanded" tag) buckets the position within that tier's span into thirds via the within-tier partition. `TargetRange(tier, band, scale)` inverts a cell to its `PowerRange(MinPower, MaxPower)` — bands partition a tier's span with no overlap, and band 3's max abuts the next tier's band-1 min; throws `ArgumentOutOfRangeException` for an out-of-range cell. **Power scales** (balance-calibration): `Classify` and `TargetRange` take a **required** `PowerScale` (`Character`, `Mob`), a plain data key like `ContributionKind`. `Classify(p, s) == Classify(p + ScaleShift(s), Character)`, and `TargetRange(t, b, s)` is the character window lowered by `ScaleShift(s)` — `PowerBudgetTunables.ScaleShift` (`round-half-away(ScaleOffsets[s] × BandStep())`) is the single home for the shift. Every mob-cell consumer passes `Mob` (the audit's and fitter's mob branches, `IMobPowerReadoutSystem`, `power <mob>`, `powerband`'s mob column, `SimulationPrefill.ForMob`); characters pass `Character`. The mob offset (the **hunting offset**) is calibrated: 1.7 band steps at the compiled defaults (re-measured by gap slice 5e). `BandSteps(power)` and `ScaleOffset(scale)` are facade reads (the relative-power read's band-step distance and the rung distance its labels classify). Pure, deterministic math; no `IRandom`/`IClock` seam needed (INV-26). Revised prog-3b (Tier×Band); tunables promoted to injected plain data in sim-1 — see [`../design/power-model.md`](../design/power-model.md) for the snapshot-only extensibility rule. **Wholes vs. parts** (power-contribution-budget): `Estimate`/`Classify`/`TargetRange` judge a *whole* stat block on its power scale — they serve mobs, characters and live entities (`IMobPowerReadoutSystem` → `MobEditor`/`POST /api/power/mob`, the self/mob `power` readout, `powerband`'s target column, the audit's and fitter's mob branches, and `IRelativePowerSystem`, the effective-power read `consider` and anti-grind share, INV-19). A *part* — an item's own bonuses (later an ability's estimated contribution) — is measured by `MeasureContribution(kind, part, share)`: its weighted sum with **no tier baseline**, the same value in band steps (`Power / BandStep()`), and its cell on that kind's **contribution ladder** at the part's **share** of the whole budget (cell *k* by `GlobalBandIndex` covers `[k·w·s·step, (k+1)·w·s·step)`, `w = ContributionLadder[kind]`, `s` = the caller-supplied share in (0, 1] — for items `GearBudget.Share(slots)`; clamped to (0,1) below zero and to the top cell above it). `ContributionRange(kind, tier, band, share)` inverts a cell to its half-open contribution range (bounds derived so every integer in range classifies back into the cell, even for a fractional rung). Items reach it through `IItemPowerReadoutSystem` (`ItemEditor`, `power <item>`), the audit's and fitter's item branches, `powerband`'s item column, and `SimulationPrefill.ForItem`'s unbanded fallback. A part is never `Classify(Estimate(part, tier))`d — an architecture guard (`No_item_snapshot_is_estimated_on_the_character_scale`) scans `Core/` and `Hedron.Web/` for it. `ContributionKind` is a plain data key (INV-2); both contribution members throw `ArgumentOutOfRangeException` for a kind missing from the ladder, a non-positive rung, or a share that is not finite and > 0.
**Location:** `Core/Systems/IPowerBudgetSystem.cs` · `PowerBudgetSystem.cs` · `PowerBudgetMath.cs` · `PowerBudgetTunables.cs` · `PowerSnapshot.cs` · `PowerBand.cs` · `PowerRange.cs` · `ContributionKind.cs` · `ContributionReading.cs` · `PowerScale.cs`
**Dependencies:** exactly one constructor parameter — `PowerBudgetTunables`, a plain-data record (no service/domain type). The oracle still imports no `Core/Modules/<Feature>/` domain type beyond the allowlisted `Stats` (`ScoreId`) — never a reference into the domain `Account` or `Ascension` modules directly (INV-2). `PowerBudgetTunables.Default` is the compiled fallback (pre-sim-1 constant values); production composes the tunables from the `IBalanceStandardsRegistry` instead (sim-1). `PowerBudgetTunables` also carries `ContributionLadder` (`ContributionKind → double`, an optional trailing constructor parameter; `null` normalizes to `DefaultContributionLadder` = `{ Item: 0.5 }` — the full gear set's share of each band, gap slice 5d decision 22; a part classifies on that rung × its caller-supplied `share`), `BandStep()` (`TierSpan() / BandsPerTier` — the single home for that division, guard-tested by `Band_step_is_computed_only_in_PowerBudgetTunables`), `CellAt(index)` (the clamped inverse of `GlobalBandIndex`), `ScaleOffsets` (`PowerScale → double` band steps, optional trailing ctor parameter; `null` normalizes to `DefaultScaleOffsets` = `{ Character: 0, Mob: 1.7 }` — the calibrated hunting offset), `ScaleShift(scale)`, and `UniformTrackedGainBandSteps(points)` (`points × BandsPerTier / TierBaselineStep` — the band steps a gain of `points` in every tracked score is worth, weight-independent; calibration's yardstick, balance-calibration).
```csharp
public interface IPowerBudgetSystem
{
    int Estimate(PowerSnapshot snapshot, int tier = 0);
    PowerBand Classify(int power, PowerScale scale);                    // scale is required
    PowerRange TargetRange(int tier, int band, PowerScale scale);
    double BandSteps(int power);
    double ScaleOffset(PowerScale scale);
    int BandAnchor(int tier);
    ContributionReading MeasureContribution(ContributionKind kind, PowerSnapshot part, double share);   // no tier, by design
    PowerRange ContributionRange(ContributionKind kind, int tier, int band, double share);   // share: part ÷ kind's whole budget (5d)
}
public enum ContributionKind { Item }
public enum PowerScale { Character, Mob }
public readonly record struct ContributionReading(int Power, double BandSteps, PowerBand Cell);
```
**`PowerBudgetMath` — the pure split** (authoring-api-surface WP1). The formulas themselves are `public static` methods over a *caller-supplied* `PowerBudgetTunables`: `Estimate(tunables, snapshot, tier)` · `Classify(tunables, power, scale)` · `TargetRange(tunables, tier, band, scale)` · `BandAnchor(tunables, tier)` · `MeasureContribution(tunables, kind, part, share)` · `ClassifyContribution(tunables, kind, power, share)` · `ContributionRange(tunables, kind, tier, band, share)` · `BandSteps(tunables, power)` · `LadderRung(tunables, kind)` (the whole-budget rung width `w · BandStep()` and its validity rule — a part's rung is it × share — the Standards page's "one item step" line reads it). `PowerBudgetSystem` is a thin instance facade that binds them to the snapshot the host composed at startup, so there is one home per formula (INV-27) and the interface above is unchanged. Call `PowerBudgetMath` directly **only** when evaluating against tunables other than the composed ones, or inside a pure static that takes its tunables as an argument — the balance-standards editor previewing an unsaved candidate document per (Tier, Band) cell (it hoists the tunables composition out of the per-cell loop), and calibration's pure `CalibrationPlanner` (the reference spacing's expected band steps, over the registry's tunables; balance-calibration). This is deliberately *not* an `IPowerBudgetSystem` overload: such a member would ignore instance state on every implementation and force a caller with no use for the composed snapshot to inject the singleton anyway. It also leaves the composed instance's ctor-injected snapshot semantics untouched (a recorded decision — see [backlog.md](../roadmap/backlog.md) §Live balance-standards reload). An architecture guard forbids `new PowerBudgetSystem(` inside `Hedron.Web/`.

Registered as a singleton in `BalanceInspectionModule.AddBalanceInspectionModule` (called from `CompositionRoot`, not `Program.cs`, so the `Hedron.Web` host can resolve it for the editor readout). Implemented (power-budget-inspector slice prog-3; Tier×Band revision + recalibration prog-3b; tunables-as-injected-data promotion sim-1; pure `PowerBudgetMath` split authoring-api-surface WP1; contribution ladder power-contribution-budget).

### ItemPowerProjectionSystem / IItemPowerProjectionSystem (Items module)
**Purpose:** Domain-tier shared projection seam (INV-19): turns an authored `ItemTemplate` or a live `ItemDataComponent` into the `PowerSnapshot` `IPowerBudgetSystem` estimates from — both overloads key on `StatBonuses`, the item's only power-relevant data. Replaces three previously hand-rolled inline builds (`PowerCommand`'s item path, `ItemEditor`, the audit). `PowerCommand` and `ItemEditor` now reach it through `IItemPowerReadoutSystem`; the audit, the fitter and `SimulationPrefill.ForItem` call it directly — and every consumer feeds the result to `MeasureContribution(Item, …)`, never `Estimate`.
**Location:** `Core/Modules/Items/Systems/IItemPowerProjectionSystem.cs` · `ItemPowerProjectionSystem.cs`
**Dependencies:** none.
Registered as a singleton in `ItemsModule.AddItemsModule`. Implemented (power-model-revision slice prog-3b).

### MobPowerProjectionSystem / IMobPowerProjectionSystem (Mobs module)
**Purpose:** Domain-tier shared projection seam (INV-19): turns an authored `MobTemplate` into the `PowerSnapshot` `IPowerBudgetSystem` estimates from (attrs/pools plus the `IStatSystem`-mirroring derivations `AttackPower = Body/2`, `Defense = Body/4`). Template-sourced only — `PowerCommand`'s live self/mob path measures through `IRelativePowerSystem.GetEffectivePower` (the effective-score snapshot shared with `consider` and anti-grind), a distinct correct projection not folded in here. Consumed by `MobEditor` and `IBalanceAuditSystem`.
**Location:** `Core/Modules/Mobs/Systems/IMobPowerProjectionSystem.cs` · `MobPowerProjectionSystem.cs`
**Dependencies:** none.
Registered as a singleton in `MobsModule.AddMobsModule`. Implemented (power-model-revision slice prog-3b).

### MobPowerReadoutSystem / IMobPowerReadoutSystem (BalanceInspection module)
**Purpose:** The **per-template** counterpart to `IBalanceAuditSystem`'s corpus sweep: `Read(MobTemplate)` composes the shared mob projection seam, the core-tier oracle (on the **mob scale** — the computed cell and the authored target range both pass `PowerScale.Mob`; balance-calibration), and the standards registry's drift tolerance into the single `MobPowerReadout` an editor renders beside an authored stat block — estimated `Power`, the `Computed` (Tier, Band) cell, the authored tier/band echoed back, the authored cell's `AuthoredTargetRange`, and `DriftsFromAuthoredCell`. Template-sourced only; pure — returns a result, writes nothing, publishes nothing (INV-5/INV-12).

`AuthoredTargetRange` is `null` when the authored cell has no window: band `0` (unbanded, the default) or a tier/band outside the standards table — a readout is a display, not a place to surface the oracle's fail-fast `ArgumentOutOfRangeException`. `DriftsFromAuthoredCell` is always `false` for an unbanded mob: authored band `0` is "unbanded", not "band zero", and makes no claim to compare against — the same exclusion `IBalanceAuditSystem`'s sweep applies.

**Location:** `Core/Modules/BalanceInspection/Systems/IMobPowerReadoutSystem.cs` · `MobPowerReadoutSystem.cs`
**Dependencies:** `IPowerBudgetSystem`, `IMobPowerProjectionSystem`, `IBalanceStandardsRegistry`.
```csharp
public interface IMobPowerReadoutSystem
{
    MobPowerReadout Read(MobTemplate template);
}
public sealed record MobPowerReadout(
    int Power, PowerBand Computed, int AuthoredTier, int AuthoredBand,
    PowerRange? AuthoredTargetRange, bool DriftsFromAuthoredCell);
```
**Why it exists:** two surfaces now show that readout — `MobEditor.razor` and the authoring API's `POST /api/power/mob` — and a second hand-composition of oracle + projection + tolerance in an entry-point surface is exactly the duplication INV-19 exists to stop. Registered as a singleton in `BalanceInspectionModule.AddBalanceInspectionModule`. Implemented (authoring-api-surface WP2).

### ItemPowerReadoutSystem / IItemPowerReadoutSystem (BalanceInspection module)
**Purpose:** The item counterpart of `IMobPowerReadoutSystem` (power-contribution-budget): `Read(ItemTemplate)` and `Read(ItemDataComponent)` compose the shared item projection seam, the oracle's contribution measure and the standards registry's drift tolerance into one `ItemPowerReadout` — the item's `Contribution` (power with no tier baseline, band steps, item-ladder cell), the authored tier/band, the authored cell's `AuthoredTargetRange` (its `ContributionRange(Item, …)`, the "build toward" target) and `DriftsFromAuthoredCell` (`GlobalBandIndex` distance past `BandDriftTolerance`, the audit's rule). A template and a component with equal bonuses/tags read identically. Pure — returns a result, writes nothing, publishes nothing (INV-5).

`AuthoredTargetRange` is `null` for band `0` (unbanded) or an out-of-table authored cell (a display never surfaces the oracle's fail-fast exception); `DriftsFromAuthoredCell` is always `false` when unbanded. The ItemEditor flags `DriftsFromAuthoredCell`; `power <item>` keeps the admin readout's exact-match `MISMATCH` rule (the same split the mob surfaces have).

**Location:** `Core/Modules/BalanceInspection/Systems/IItemPowerReadoutSystem.cs` · `ItemPowerReadoutSystem.cs`
**Dependencies:** `IPowerBudgetSystem`, `IItemPowerProjectionSystem`, `IBalanceStandardsRegistry`.
```csharp
public interface IItemPowerReadoutSystem
{
    ItemPowerReadout Read(ItemTemplate template);
    ItemPowerReadout Read(ItemDataComponent component);
}
public sealed record ItemPowerReadout(
    ContributionReading Contribution, int AuthoredTier, int AuthoredBand,
    PowerRange? AuthoredTargetRange, bool DriftsFromAuthoredCell);
```
**Why it exists:** two item surfaces show the readout — `ItemEditor.razor` and `power <item>` — and the editor's drift arithmetic previously lived untested in Razor. Registered as a singleton in `BalanceInspectionModule.AddBalanceInspectionModule`. Implemented (power-contribution-budget).

### BalanceAuditSystem / IBalanceAuditSystem (BalanceInspection module)
**Purpose:** Bulk band-drift audit: `Audit()` enumerates every authored item/mob template (`ITemplateRegistry.AllBlueprintIds`), projects each via the shared item/mob power-projection seam, classifies via `IPowerBudgetSystem` — a mob as a whole block on the **mob scale** (`Classify(Estimate(project(mob), mob.Tier), PowerScale.Mob)`; balance-calibration), an item as a part on the item contribution ladder (`MeasureContribution(Item, project(item), GearBudget.Share(item.WornSlots)).Cell`, no tier baseline; power-contribution-budget, gap slice 5d) — and returns a `BalanceAuditReport` — every item/mob whose global band-index drift (`|index(authored) − index(computed)|`, `index(T,B) = T·BandsPerTier + (B−1)`, computed by `PowerBudgetTunables.GlobalBandIndex`) exceeds its injected `bandDriftTolerance` (authored `Band = 0` excluded from drift, but still bucketed), plus counts bucketed by computed `(Tier, Band)` (items at their contribution cell and mobs at their whole-block cell, in one table — the cell is the shared vocabulary). Recomputed on demand, never cached/persisted (INV-24 spirit); a soft/advisory tool consumed by the Blazor Integrity page — never a build/reload gate on authored content; its one CI use is the committed game-world fixture (`GameWorldConformanceTests.Band_drift_audit_is_clean` — every shipped mob and item in-cell, no allow-list).
**Location:** `Core/Modules/BalanceInspection/Systems/IBalanceAuditSystem.cs` · `BalanceAuditSystem.cs` · `BalanceAuditReport.cs`
**Dependencies:** `ITemplateRegistry`, `IPowerBudgetSystem`, `IItemPowerProjectionSystem`, `IMobPowerProjectionSystem`, `PowerBudgetTunables`, `int bandDriftTolerance`, `GearBudget` (an item is measured at its slot share — gap slice 5d) (the last three plain-data constructor params, sourced from `IBalanceStandardsRegistry` by the DI factory — see below; formerly the standalone `BalanceAuditConstants`, retired sim-1).
Registered as a singleton in `BalanceInspectionModule.AddBalanceInspectionModule`. Implemented (power-model-revision slice prog-3b; tolerance/index math moved onto the standards registry sim-1).

### TemplateConformanceSystem / ITemplateConformanceSystem (BalanceInspection module)
**Purpose:** The fitter (sim-5) that closes the balance workbench's observation→correction loop `IBalanceAuditSystem` opens: `Preview(kind, blueprintId)` loads a template **from disk** via `IContentDefinitionCatalog.Load` (never the audit's boot-time registry), and — unless it already classifies on its authored (Tier, Band) target — computes a closed-form uniform scale factor toward the target range's midpoint (`k = (targetMid − tierTerm) / variablePower`, exploiting the oracle's weighted-sum linearity), rounds each field half-away-from-zero, then **verifies with the real projection seam** and applies a bounded ±1 largest-measured-contribution correction (cap 8 iterations) if the rounded result still misses the target cell. Returns `Fitted` (with a per-field before/after diff), `AlreadyInRange`, or `NotFittable` (`ZeroWeightedPowerVector` / `UnbandedTemplate` / `RoundingDidNotConverge`) — never invents a stat block from a range (scaling, not synthesis). `ApplyAsync` **re-derives the fit from disk** (idempotent — never trusts a prior `Preview`) and, only for `Fitted`, calls `IContentDefinitionCatalog.SaveAsync` (the identical validate-then-write, warn-but-allow path the offline editors use). `PreviewFlagged`/`ApplyFlaggedAsync` loop the single-item path over `IBalanceAuditSystem.Audit().Drifted` — one code path for single and bulk (INV-19). The scale/verify/correct loop is generic over a per-kind measure and tier term (power-contribution-budget): a **mob** is measured by `Estimate(…, tier)` + `Classify(…, Mob)` and targets the **mob-scale** `TargetRange(tier, band, Mob)` midpoint with its tier baseline as the tier term (balance-calibration); an **item** is measured by `MeasureContribution(Item, …, share)` and targets `ContributionRange(Item, tier, band, share)` at its slot share (`GearBudget.Share(WornSlots)`) with tier term 0 — `PowerBefore`/`PowerAfter` are contributions for items. Item knobs: `StatBonuses` magnitudes only. Mob knobs: `Mind`/`Body`/`Spirit`/`Attunement`/`MaxHp`/`MaxMana`/`MaxStamina`/`MaxAstra` — exactly the fields the item/mob power-projection seams read; derived `AttackPower`/`Defense` follow scaled `Body` through the real projection. YAML-side only — no live entity, `EntityService`, `PersistentEntity`, or bus publish anywhere (INV-5/12/21/22/23); live worlds pick up a conformed template on the existing `reload` step.
**Location:** `Core/Modules/BalanceInspection/Systems/ITemplateConformanceSystem.cs` · `TemplateConformanceSystem.cs` · `Core/Modules/BalanceInspection/ConformanceReport.cs` (`ConformancePreview`/`ConformanceFieldChange`/`ConformanceApplyResult`/`ConformanceBulkResult`/`ConformanceStatus`/`ConformanceNotFittableReason`)
**Dependencies:** `IContentDefinitionCatalog`, `IPowerBudgetSystem`, `IItemPowerProjectionSystem`, `IMobPowerProjectionSystem`, `IBalanceAuditSystem`, `GearBudget` (immutable data; items fit to their slot-share range, gap slice 5d) — exactly these six (ctor-shape guard-tested; precedent `PowerBudgetSystem_has_no_domain_module_dependency`).
Registered as a singleton in `BalanceInspectionModule.AddBalanceInspectionModule`. Consumed by the Blazor Integrity page (per-row and bulk preview/apply). Implemented (conformance-tooling slice sim-5).

### IBalanceStandardsStore / BalanceStandardsStore (BalanceInspection module — Standards)
**Purpose:** Domain-tier (may legally import `Ascension`/`Account`/`Abilities`, unlike the core-tier oracle) YAML load/validate/save for the balance-standards document (Spine F registry backing store, sim-1): `Load()` reads `Balance:StandardsPath` (default `data/balance/standards.yaml`), falls back to `BalanceStandardsDefaults.Document` if absent, runs structural fail-fast validation (unknown score id, out-of-range/duplicate cell, `BandSpan` calibration violation, a `BandStep()` ≤ 0, a non-positive or non-finite `tunables.contributionLadder` fraction, an unknown contribution kind, an unknown/non-finite/negative `tunables.scaleOffsets` entry or a non-zero `character` offset, a structurally invalid `huntingLadder` (duplicate offset, a bound outside [0,1], `min > max`, a target outside its window, a rung with no bound, no offset-0 rung with a target), negative tolerance, a `playtestExpectations` threshold with neither bound, a non-finite bound, `min > max`, an unknown metric, a banded-only metric in `global` or a global-only one in a band row, an out-of-range or duplicate band row — throws `InvalidOperationException` naming the file and violation), then mirror-drift validation against `AscensionConstants`/`CharacterDefaultsOptions` and unknown-ability-kit-id checks against `IAbilityRegistry` (returns warnings, never silently absorbed). `SaveAsync(document)` re-validates structurally (refuses the write on failure, no partial file) then writes atomically (tmp → rename), returning the same warning set on a structural pass (warn-but-allow). Deliberately outside `IContentDefinitionCatalog` (seed OQ1) — a single-document criteria file doesn't fit the catalog's per-blueprint `IEntityTemplate`/spawn/delete-cascade semantics — but mirrors its validate-then-write posture. The document's `tunables.contributionLadder` map (lower-case kind keys, e.g. `item: 0.5`) merges sparsely over the compiled default — an omitted kind inherits its default, so the merged ladder is always complete (power-contribution-budget). `tunables.scaleOffsets` merges the same way (balance-calibration). The `huntingLadder` section (rungs `{offset, target?, min?, max?}`) defaults to `BalanceStandardsDefaults.HuntingLadder` when absent, and a window that rises with the offset is a warning. A cell's `gearBonuses` is presence-significant: absent means the reference is **derived**, present (even `{}`) **overrides** it — the store omits the key when the domain value is `null` so the distinction round-trips. **Storage (help-topics WP1):** reads and writes through the shared `YamlDocumentFile` (`Core/Systems/Definitions/`); unparseable YAML rethrows the original YamlDotNet exception from `YamlReadResult.Fault`, so `Load`'s throw contract is unchanged (characterization-tested).
**Location:** `Core/Modules/BalanceInspection/Standards/IBalanceStandardsStore.cs` (interface + `BalanceStandardsSaveResult`) · `BalanceStandardsStore.cs` (implementation) · `BalanceStandardsDocument.cs` (`BalanceStandardsDocument`/`BalanceStandard`/`ReferenceBuildDefinition`/`OutcomeTolerances`) · `HuntingLadder.cs` (`HuntingLadder`/`LadderRung`) · `ReferenceLadder.cs` · `BalanceStandardsDefaults.cs` (incl. `HuntingLadder`, `ReferenceStepMix`)
**Dependencies:** `IOptions<BalanceOptions>`, `IOptions<CharacterDefaultsOptions>`, `IAbilityRegistry`.
```csharp
public interface IBalanceStandardsStore
{
    (BalanceStandardsDocument Document, IReadOnlyList<string> Warnings) Load();
    Task<BalanceStandardsSaveResult> SaveAsync(BalanceStandardsDocument document, CancellationToken ct = default);
}
```
Registered as a singleton in `BalanceInspectionModule.AddBalanceInspectionModule`. Consumed by the `IBalanceStandardsRegistry` load-once factory (boot) and the Blazor Standards page (author/save). Implemented (balance-standards-registry slice sim-1).

### CalibrationAdoption (BalanceInspection module — Standards, pure static)
**Purpose:** Applies one adopted calibration-report row to a `BalanceStandardsDocument`, returning a **new** document with exactly that one field changed (the input is never mutated) — balance-calibration R11. `CalibrationAdoptionChoice` is closed: `Weight(ScoreId, measured)` (rounded half-away to an int, floored at 0 — a negative measurement is shown in the report, never adopted as negative), `MobOffset(measured)` (`ScaleOffsets[Mob]`, rounded to 0.05 via `RoundOffset`, floored at 0) or `ItemFraction(value)` (`ContributionLadder[Item]`, taken as given — the store validates it). Nothing is applied automatically: the Standards page (WP3) calls it on an explicit Adopt, then saves through `IBalanceStandardsStore.SaveAsync`; the change takes effect on restart. Lives beside the store because it edits only the standards document.
**Location:** `Core/Modules/BalanceInspection/Standards/CalibrationAdoption.cs`
Implemented (balance-calibration WP2).

### GearBudget (BalanceInspection module — Standards, immutable data)
**Purpose:** The gear budget's slot weighting (gap slice 5d, decision 24) and the one home that turns an item's worn slots into the `share` `IPowerBudgetSystem.MeasureContribution`/`ContributionRange` take (INV-19): `Share(slots)` = the distinct slots' units ÷ `TotalUnits` (an item with no slot, or only unpriced slots, reads on the full-set rung: share 1). Built from the standards document's `GearSlotUnits` (compiled default `BalanceStandardsDefaults.GearSlotUnits`, 8 units); unit sums are rounded to 9 places so decimal tables (0.1 × 5) don't nudge a rung past an integer. Exposed as `IBalanceStandardsRegistry.GearBudget` and registered as a DI singleton projected from it; consumed by the audit, item readout, conformance fitter, simulation prefill and calibration planner.
**Location:** `Core/Modules/BalanceInspection/Standards/GearBudget.cs`
Implemented (balance-calibration WP3b).

### IBalanceStandardsRegistry / BalanceStandardsRegistry (BalanceInspection module — Standards)
**Purpose:** The loaded, dense-filled balance-standards table — the criteria seam every consumer reads. `IRegistry<PowerBand, BalanceStandard>` over every (Tier, Band) cell in `[0, Tunables.MaxTier] × [1, Tunables.BandsPerTier]`; sparse-authored cells (from the loaded document) fill with a **derived** reference build and the global outcome tolerances at construction (seed OQ4 — a criteria file need not author every cell). **Reference ladder** (balance-calibration): `ReferenceLadder.Derive(tunables, tier, band)` — one pure static shared by the registry, the Standards preview and the simulator — lands each cell's reference at its cell **floor** on the character scale (band 1: no bonus, so (0,1) stays the fresh character; above it `(band − 1) × BandStep()` power split over the compiled `ReferenceStepMix` power shares (AttackPower, Defense, Body, HpMax), floored through the weights, then topped up on the cheapest mix score to the floor), so adjacent in-tier references are one band step apart. A cell whose `GearBonuses` is present overrides the derivation; `ReferenceBonuses(t, b)` is the resolved map, `IsReferenceOverridden`/`OverriddenCells` report overrides, and `HuntingLadder` exposes the document's ladder. `Tunables` is the `PowerBudgetTunables` the oracle is composed from; `BandDriftTolerance` replaces the former compiled constant; `OutcomesFor(tier, band)` prefers a cell's `OutcomesOverride`, falling back to the document's global tolerances; `PlaytestExpectations` is the document's `playtestExpectations` family (global and per-(tier, band) metric thresholds the playtest grader reads; `PlaytestExpectations.Empty` when none, never a default); `ReferenceSnapshot(tier, band)` = `Tunables.ReferenceBaseScores + ReferenceBonuses(tier, band)` (the tier baseline enters via `IPowerBudgetSystem.Estimate`'s tier argument, exactly as live snapshots do).
**Location:** `Core/Modules/BalanceInspection/Standards/IBalanceStandardsRegistry.cs` · `BalanceStandardsRegistry.cs`
**Dependencies:** none beyond the `BalanceStandardsDocument` passed to its constructor.
```csharp
public interface IBalanceStandardsRegistry : IRegistry<PowerBand, BalanceStandard>
{
    PowerBudgetTunables Tunables { get; }
    int BandDriftTolerance { get; }
    OutcomeTolerances OutcomesFor(int tier, int band);
    HuntingLadder HuntingLadder { get; }
    GearBudget GearBudget { get; }                                            // slot units → an item's share (5d)
    IReadOnlyDictionary<ScoreId, int> ReferenceBonuses(int tier, int band);   // override, else derived
    bool IsReferenceOverridden(int tier, int band);
    IReadOnlyList<PowerBand> OverriddenCells { get; }
    PowerSnapshot ReferenceSnapshot(int tier, int band);
}
```
Registered as a singleton **load-once factory** in `BalanceInspectionModule.AddBalanceInspectionModule`: resolves `IBalanceStandardsStore.Load()` exactly once, logs returned warnings, and is the composition source for the `PowerBudgetTunables` singleton `PowerBudgetSystem` and `BalanceAuditSystem` are constructed from. Eagerly resolved at boot via `RegistryValidationBootstrap`'s constructor dependency (both hosts) — see [Flow 1](../architecture/flows/flow-01-server-startup.md). Implemented (balance-standards-registry slice sim-1).

### ProgressionEffectContributor (Progression module)
**Purpose:** The INV-24 contribute-on-read fold for progression power — a third registrant on the core-owned `IEffectContributor` port alongside `EquipmentEffectContributor` and `AbilityEffectContributor`. `GetModifiers` returns `PowerPerImprovement × improvementCount(score)`, pulled fresh from `IProgressionSystem` on every call — never stored, never cached. `GetActive` yields a synthetic `WhileKnown` effect per improved track for display parity.
**Location:** `Core/Modules/Progression/ProgressionEffectContributor.cs`
**Dependencies:** `IProgressionSystem`.
Registered as a singleton `IEffectContributor` in `ProgressionModule.AddProgressionModule`; folded automatically by `EffectSystem.GetModifiers`/`GetActive` with **no interface change** to `IStatSystem` or `EffectSystem`. Implemented (progression-substrate slice prog-1).

### AscensionSystem / IAscensionSystem (Ascension module)
**Purpose:** Character-wide tier state and the ascend gate (gameplay-model R1). `GetTier` returns 0 for an entity with no `AscensionComponent` (safe default, creates nothing). `CanAscend` returns a structured `AscendEligibility` (`Eligible` or a typed reason, e.g. `AtMaxTier`) — the seam a future player-facing Ascension-Objective gate will call; the admin path bypasses it in this slice. `TryAscend` creates `AscensionComponent` lazily, increments `Tier` (clamped `[0, MaxTier]`), and records the new tier's configured unlock ids onto `GrantedUnlocks` idempotently (the unlock table is empty in prog-2 — nothing recorded yet). INV-5: returns result records only; never touches the event bus.
**Location:** `Core/Modules/Ascension/Systems/IAscensionSystem.cs` · `AscensionSystem.cs` · `Core/Modules/Ascension/AscensionConstants.cs`
**Dependencies:** `EntityService` only — **never** `IStatSystem`/`IEffectSystem` (the additive baseline this system's own contributor computes is a pure function of raw `Tier`; going through the stat pipeline here would recreate the DI cycle `IStatSystem` → `IEffectSystem` → contributors → backing system → `IStatSystem`, the same guardrail `ProgressionSystem` observes).
```csharp
public interface IAscensionSystem
{
    int GetTier(uint entityId);
    AscendEligibility CanAscend(uint entityId);
    AscendResult TryAscend(uint entityId);
    IReadOnlyList<string> GetGrantedUnlocks(uint entityId);
}
```
Registered as a singleton in `AscensionModule.AddAscensionModule`. Implemented (ascension slice prog-2).

### AscensionEffectContributor (Ascension module)
**Purpose:** The INV-24 contribute-on-read fold for the character-wide tier's additive power baseline — a fourth registrant on the core-owned `IEffectContributor` port alongside `EquipmentEffectContributor`, `AbilityEffectContributor`, and `ProgressionEffectContributor`. `GetModifiers` returns `TierBaselineStep × GetTier(entityId)` for each score in `AscensionConstants.TrackedScores`, pulled fresh from `IAscensionSystem` on every call — never stored, never cached. `GetActive` yields a synthetic `WhileKnown` effect per tracked score when tier > 0, for display parity.
**Location:** `Core/Modules/Ascension/AscensionEffectContributor.cs`
**Dependencies:** `IAscensionSystem`.
Registered as a singleton `IEffectContributor` in `AscensionModule.AddAscensionModule`; folded automatically by `EffectSystem.GetModifiers`/`GetActive` with **no interface change** to `IStatSystem` or `EffectSystem`. Implemented (ascension slice prog-2).

### ISimScenarioStore / SimScenarioStore (Simulation module)
**Purpose:** YAML load + fail-fast structural validation of a `ScenarioDefinition` (kind, name, seed, iterations, maxTicksPerRun, sides→combatants, + a kind-gated `progression:` section). Posture mirrors `BalanceStandardsStore`: validate-then-use, every violation named in one thrown `InvalidOperationException`. `Validate` is also callable directly on an in-memory definition (the sim-3 editor and a future generator candidate-check reuse it without a disk round-trip). The known-policy-id set is DI-collected from `IEnumerable<ISimCombatantPolicy>`, never a hardcoded list — **sim-4:** policy-id validation is Combat-only (a `progressionRate` side never chooses actions; `policyId` may be omitted). **sim-3 addition:** `SaveAsync` validates then atomically writes a scenario as camelCase YAML into `Simulation:ScenarioDirectory` (upsert by sanitized name — a re-save with the same `Name` overwrites its file); `List` enumerates saved scenario files for the editor's load dropdown. A page-saved scenario is `simulate --scenario <path>`-runnable with no changes — one store, one YAML dialect. **sim-4 addition:** for `ScenarioKind.ProgressionRate`, `progression:` is required (missing → named violation) and validated — `targetTrack` must be one of `ProgressionConstants.CombatTracks`, `targetImprovements`/`maxKillsPerRun` must be positive, `ticksPerKill` (when present) must be positive; the section is rejected on a `Combat` scenario. Both shipped kinds require exactly 2 sides of exactly 1 combatant each. **Storage (help-topics WP1):** reads, lists and writes through the shared `YamlDefinitionDirectory` (sanitized-name upsert, `fallbackName: "scenario"`); a missing file still throws `FileNotFoundException`, unparseable YAML rethrows the original exception, an empty file still throws `InvalidOperationException("scenario YAML is empty.")` (characterization-tested).
**balance-calibration:** a third kind, `Calibration` — exactly one side holding one `ReferenceBuild` combatant (the anchor; its policy id is validated, since calibration batches are combat runs) plus a required `calibration:` section (`items`, optional `marginalBandSteps` 0.5, `offsetGridStep` 0.25, `offsetGridMax` 2.0 — each > 0, max ≥ step, no blank item id); the section is invalid on any other kind. The DTO omits a null `calibration:` key, so saving a combat/progression scenario stays byte-identical to its earlier shape.
**Location:** `Core/Modules/Simulation/Systems/ISimScenarioStore.cs` · `SimScenarioStore.cs` · `Core/Modules/Simulation/ScenarioDefinition.cs` (`ProgressionSettings`, sim-4; `CalibrationSettings`, balance-calibration)
**Dependencies:** `IEnumerable<ISimCombatantPolicy>` (for policy-id validation only), `IOptions<SimulationOptions>` (`ScenarioDirectory`, sim-3).
Registered as a singleton in `SimulationModule.AddSimulationModule`. Implemented (simulation-engine-core slice sim-2; save/list extended sim-3; `progression:` section extended sim-4; `calibration:` kind balance-calibration).

### ISandboxWorldFactory / SandboxWorldFactory (Simulation module)
**Purpose:** Hand-builds one isolated `SandboxWorld` per run — a fresh `EntityService` plus the full combat/stats/effects/aspects/abilities/entity-state/regeneration/progression/ascension/relative-power system graph, mirroring `Hedron.Tests`' harness composition (resolved decision: no per-run scoped DI container). Never touches the host's live world — uses no process-global world (there is none), never resolves the host `EntityService` (INV-12 nuance, guard-tested). Shares only immutable, `EntityService`-free singletons across every world it creates (`IAbilityRegistry`, `IEffectRegistry`, `IPowerBudgetSystem`, `IOptions<DeathOptions>`). `ProgressionSystem` is constructed **without** the oracle (it is stat- and power-free); the oracle feeds the world's own `RelativePowerSystem(ecs, stats, powerBudget)`, exposed as `SandboxWorld.RelativePower` — the same read the live host composes, so the sandbox gathers the anti-grind ratio exactly as `AdvancementHandler` does (SR11, parity-tested).
**Location:** `Core/Modules/Simulation/Systems/ISandboxWorldFactory.cs` · `SandboxWorldFactory.cs` · `SandboxWorld.cs`
**Dependencies:** `IAbilityRegistry`, `IEffectRegistry`, `IPowerBudgetSystem`, `IOptions<DeathOptions>`.
Registered as a singleton in `SimulationModule.AddSimulationModule`. Implemented (simulation-engine-core slice sim-2).

### ISimCombatantFactory / SimCombatantFactory (Simulation module)
**Purpose:** Two-phase combatant resolution over the three day-one `CombatantSpec` sources — an authored mob-template id (via `IContentDefinitionCatalog`), a sim-1 standards reference build (via `IBalanceStandardsRegistry.ReferenceSnapshot`/`Get` — the registry's resolved reference: the cell's override, else the derived build), or an inline stat block. Each `ResolvedCombatant` records its `Source` (`CombatantSourceKind`), so grading can tell a mob (mob scale) from a reference or inline build (character scale). `Resolve` reads the catalog/registry once per scenario (never per run); `Materialize` stamps the resolved scores/ability-kit/tier into a specific run's `SandboxWorld`. Gear-equivalent bonuses on computed scores (`AttackPower`/`Defense`, which `StatSystem` derives from effective `Body` rather than storing directly; the residual is taken against raw `Body` so the tier's `Body` adds on top) fold through a synthetic permanent `StatModifier` effect via `IEffectSystem.Apply` — the same seam worn gear rides, so `IStatSystem.Get` is the only path a value reaches the combatant. `Materialize` ends by filling every pool to its effective cap (`IAttributeSystem.RestoreAllToFraction(…, 1.0)`) after tier, residuals and the ability kit are attached. Fails fast on an unresolvable mob-template id, unknown ability id, or undefined score id. **sim-3 addition:** for a `MobTemplate` source, an authored `Band >= 1` tag still wins as the verdict cell; when the template is unbanded, the scenario spec's own `Tier`/`Band` annotation (if present) resolves as the verdict cell instead — so a hand-authored or editor-composed scenario against an unbanded mob gets verdicts rather than always skipping.
**Location:** `Core/Modules/Simulation/Systems/ISimCombatantFactory.cs` · `SimCombatantFactory.cs`
**Dependencies:** `IContentDefinitionCatalog`, `IBalanceStandardsRegistry`, `IAbilityRegistry`.
Registered as a singleton in `SimulationModule.AddSimulationModule`. Implemented (simulation-engine-core slice sim-2; verdict-cell fallback extended sim-3).

### ISimCombatantPolicy + built-ins (Simulation module)
**Purpose:** "What does this actor do this round" — a pure, stateless decision seam (no mutable instance state; a policy instance is shared across every concurrently-running sandbox world, so any per-actor memory derives from the passed `roundIndex`, never stored on the policy). Three built-ins ship day one: `MeleeOnlyPolicy` (always melee), `RoundRobinPolicy` (cycles known abilities by `roundIndex % count`, melee on an empty kit), `CooldownFirstPolicy` (first known ability that is off cooldown, `Activation.Active`, affordable and not a partly wasted pure heal; melee otherwise). `MeleeAttack` means swing only; `UseAbility` means use the ability, then swing. A future `IAISystem` adapter binds behind this same seam (already backlogged, not built).
**Location:** `Core/Modules/Simulation/Systems/ISimCombatantPolicy.cs` · `MeleeOnlyPolicy.cs` · `RoundRobinPolicy.cs` · `CooldownFirstPolicy.cs`
**Dependencies:** `CooldownFirstPolicy` takes `IAbilityRegistry` and `IEffectRegistry`; the other two, none.
DI-collected as `IEnumerable<ISimCombatantPolicy>` in `SimulationModule.AddSimulationModule`, keyed by `PolicyId` where consumed (`SimScenarioStore`, `SimulationRunner`). Implemented (simulation-engine-core slice sim-2).

### ISimulationRunner / SimulationRunner (Simulation module)
**Purpose:** Runs a validated `ScenarioDefinition` end to end: kind dispatch to one of two executors (`Combat` → `CombatScenarioExecutor`; `ProgressionRate` → `ProgressionScenarioExecutor`, sim-4 — a two-way branch, rule-of-three; a third kind lands the executor-strategy seam, backlogged), one-time combatant pre-resolution, parallel fan-out across isolated `SandboxWorld` instances, deterministic index-ordered reduce, and verdict attachment via `ISimOutcomeEvaluator`. The `Combat` reduce produces `DistributionStats` (mean/median/p10/p90/min/max; `Core/Systems/Statistics/`, shared with the playtest sweep through its double-valued sibling `DoubleDistributionStats`) for time-to-kill and per-side damage; the `ProgressionRate` reduce (sim-4) produces kills/XP-to-target distributions, per-milestone mean kill counts, and — when the scenario authors `ticksPerKill` — a `TicksToTarget` distribution, leaving the combat scalar fields at empty defaults. Publishes nothing (INV-5). Per-run seeds derive from `SimSeeds.DeriveRunSeed(scenarioSeed, runIndex)` — a stable SplitMix64-style mix, never `HashCode.Combine`/`Random.Shared` (INV-26) — so a fixed (scenario, seed) pair reproduces byte-identically regardless of `maxParallelism` or scenario kind. **sim-3 additive seams:** an optional `CancellationToken` (wired straight to the underlying `Parallel.For`'s `ParallelOptions.CancellationToken` — an already-canceled token throws before any run executes; cancellation mid-batch is checked cooperatively between per-iteration runs) and an optional `onRunCompleted` callback invoked once per completed iteration from worker threads (thread-safe, cheap, non-throwing contract; carries no data, so it cannot perturb seeds/scheduling/report content). Both default to inert — `SimulateRunMode` and every sim-2 call site are unchanged.
**balance-calibration:** a third leg, `Calibration`, and `PlannedRuns(scenario)` (the progress total — `Iterations` for combat/progression-rate, `CalibrationPlanner.Count × Iterations` for calibration; `onRunCompleted` fires exactly that many times; resolves no item). The combat batch loop is one private `RunBatch` shared by the `Combat` and `Calibration` legs. The calibration leg plans the matchups (`CalibrationPlanner.Plan` over the registry, items through `ICalibrationItemSource.Find`), resolves every inline challenger/opponent through `ISimCombatantFactory.Resolve` before any run (ability ids validated; the anchor's policy on both sides and its reference ability kit on character sides), runs each matchup's batch on the **scenario seed** (common random numbers; cancellation checked between batches and runs), and analyzes the `BatchCounts` into `SimulationReport.Calibration` with no verdicts. See [flow-33](../architecture/flows/flow-33-simulation-run.md), calibration leg.
**Location:** `Core/Modules/Simulation/Systems/ISimulationRunner.cs` · `SimulationRunner.cs` · `CombatScenarioExecutor.cs` · `ProgressionScenarioExecutor.cs` (sim-4) · `SimSeeds.cs`
`CombatScenarioExecutor`'s synthetic round runs initiative → abilities → effects → cooldowns → swings → regen → pool reconcile ([executor design](../features/simulation/simulation-engine.md#the-executor--a-synthetic-heartbeat-with-no-bus)). One round advances timed state by the `HeartbeatOptions` interval, read once per combat batch; a progression run never reads it. Only character sides carry a calibration anchor's ability kit; the offset grid's opponent carries none.
**Dependencies:** `ISimCombatantFactory`, `ISandboxWorldFactory`, `IEnumerable<ISimCombatantPolicy>`, `ISimOutcomeEvaluator`, `IBalanceStandardsRegistry` (calibration planning/analysis), `ICalibrationItemSource` (calibration items), `IClock` (report timestamp only — never run outcomes), `IOptions<HeartbeatOptions>` (round length), `IAbilityRegistry` (strike aspect).
Registered as a singleton in `SimulationModule.AddSimulationModule`. Implemented (simulation-engine-core slice sim-2; cancellation + progress callback extended sim-3; `ProgressionRate` kind extended sim-4; `Calibration` kind + `PlannedRuns` balance-calibration).

### CalibrationPlanner / CalibrationAnalysis (Simulation module — pure statics)
**Purpose:** The calibration leg's two pure halves (balance-calibration). `CalibrationPlanner.Plan(scenario, registry, itemLookup)` builds the inline matchups from the anchor's resolved reference `R` (`IBalanceStandardsRegistry.ReferenceSnapshot` — override, else derived): baseline `R` vs `R`; the yardstick `R + d` on every tracked score (`YardstickPoints` = the whole `d` whose `PowerBudgetTunables.UniformTrackedGainBandSteps(d)` is nearest one band step); one marginal per weighted score except the `*Current` pools (`MarginalDelta` = `max(1, round-half-away(marginalBandSteps × BandStep ÷ max(w, 1)))`; a score the reference snapshot lacks is not measured); the reference spacing (next cell's reference vs `R`, omitted at the top cell; its expected band steps via `PowerBudgetMath.Estimate`/`BandSteps` over the registry's tunables); the hunting-offset grid (`GridPoints` — distinct whole-point losses `k ≥ 1` nearest each grid gap; opponent `R − k` on every tracked score, clamped ≥ 1); one item matchup per listed item (`ReferenceComposition.Wearing(R, part)` vs `R`; an unresolvable item fails fast); and, when any item is listed, the **gear set** (`GearSetMatchup`: `R` wearing one listed item per slot — ordinal id order, an item taken when none of its slots is filled, slotless items skipped — with its budget `(k + 1) · ContributionLadder[Item] · units ÷ GearBudget.TotalUnits` band steps in `ExpectedBandSteps`; gap slice 5d WP3b). `Count(scenario, registry)` gives the matchup count without resolving items (`PlannedRuns`; +1 for the set when items are listed). `CalibrationAnalysis.Analyze(scenario, plan, counts, tunables, ladder, overriddenCells, totalSlotUnits)` → `CalibrationResult`: logit-space comparisons on continuity-corrected decisive rates (`BatchCounts.Corrected` = `(wins + ½) ÷ (decisive + 1)`); `steps = y × (L(p) − L(p₀)) ÷ (L(p_Y) − L(p₀))`; raw implied weight `= steps × BandStep ÷ Δ` (`RawImpliedWeight`), the suggestion `ImpliedWeight` = raw × `NormalizationFactor` (`Σ_tracked configured ÷ Σ_tracked raw`, on the result as `WeightNormalization`; null — and no weight suggested — when a tracked score is unmeasured), so the tracked sum (the band step) holds and adoption converges; `IsNoise` (`|p − p₀| < 2·√(2·p̄(1 − p̄) ÷ N)`, N = the smaller decisive count) flags no measurable effect, as does a negative implied weight (shown, never clamped); an unmeasurable yardstick (outside [0.05, 0.95] or within noise of `p₀`) suppresses every band-step figure and suggestion; the offset crossing `g*` of the in-cell rung's target (logit-interpolated, the baseline as gap 0) → suggested offset `CalibrationAdoption.RoundOffset(g* + ½)`, with a non-monotonic-grid note; item rows (measured steps beside the contribution reading) and the item-fraction check (`BalanceStandardsDefaults.GearShareOfBand` = the reference mix's gear share, 0.5 — a full set carries half of each band — beside the current fraction and the measured `CalibrationGearSet`: its items, slot units, measured steps, summed reading and budget; the set, not single items, is the cross-check because one item's budget is below the noise floor). The planner and analysis take the registry's tunables explicitly so they stay pure; neither divides by bands per tier (the yardstick's single home is `PowerBudgetTunables`).
**Location:** `Core/Modules/Simulation/Systems/CalibrationPlanner.cs` (`CalibrationMatchup`, `CalibrationMatchupKind`, `CalibrationItem`) · `CalibrationAnalysis.cs` (`BatchCounts`) · `Core/Modules/Simulation/CalibrationResult.cs` (`CalibrationResult` + row records)
**Dependencies:** none (pure statics over their arguments).
Implemented (balance-calibration WP2).

### ICalibrationScenarioComposer / CalibrationScenarioComposer · ICalibrationItemSource / CalibrationItemSource (Simulation module)
**Purpose:** `ICalibrationScenarioComposer.Compose(anchor, seed, iterations)` builds the canonical `Calibration` scenario — `calibration.t{T}b{B}`, the anchor's `ReferenceBuild` on `melee-only`, `maxTicksPerRun` 100, and `calibration.items` = `ICalibrationItemSource.ShopUpgradesAt(anchor)` — so `simulate --calibrate` and the Standards page's Run calibration measure the same thing for the same seed (R8 parity). `ICalibrationItemSource` reads the **last-saved** content through `IContentDefinitionCatalog`: `ShopUpgradesAt(cell)` = every item in any shop mob template's base stock that is banded, authored at `cell` and carries a non-zero stat bonus, distinct, ordinal-sorted; `Find(id)` = the item's projected part (`IItemPowerProjectionSystem`) and its contribution reading (`IItemPowerReadoutSystem`), or `null` for a non-item.
**Location:** `Core/Modules/Simulation/Systems/ICalibrationScenarioComposer.cs` · `CalibrationScenarioComposer.cs` · `ICalibrationItemSource.cs` · `CalibrationItemSource.cs`
**Dependencies:** composer: `ICalibrationItemSource`. Item source: `IContentDefinitionCatalog`, `IItemPowerProjectionSystem`, `IItemPowerReadoutSystem`.
Both registered as singletons in `SimulationModule.AddSimulationModule`. Implemented (balance-calibration WP2).

### LadderGradeSummary · ReferenceComposition (Simulation module — pure)
**Purpose:** `LadderGradeSummary.From(reports, tunables)` rolls every `huntingLadder` verdict's `LadderGrade` into lines plus each reference cell's mean win rate over its **graded** mobs (descriptive rows excluded), from (0,1) up to the highest graded reference cell — a cell with none is listed "no mobs (ungraded)", never passed. Reads only the structured grade, never verdict prose; shared by `simulate --all` and (WP3) the Standards page's Ladder grading panel (INV-19). `ReferenceComposition.Wearing(reference, part)` is the one home for "a reference wearing a part" (per-score sum) — `SimulationPrefill.ForItem` and calibration's item matchups both compose through it.
**Location:** `Core/Modules/Simulation/LadderGradeSummary.cs` (`LadderGradeLine`, `LadderCellMean`) · `ReferenceComposition.cs`
Implemented (balance-calibration WP2).

### ProgressionScenarioExecutor (Simulation module)
**Purpose:** Drives one `ProgressionRate` run to completion (sim-4): a kill-event loop that gathers `ratio = world.RelativePower.Relate(subjectId, victimId).Ratio` **once per kill** (the subject's effective power grows as it improves) and calls `IProgressionSystem.AwardCombatExperience(subjectId, victimId, ratio)` directly — the live award path minus the bus, mirroring how `CombatScenarioExecutor` mirrors `AbilityInvocationPipeline`. No combat rounds run per kill; the victim is never destroyed (one award models one kill of a fresh identical spawn). Records a milestone kill-count on every threshold crossing of the scenario's `TargetTrack`, terminating when `TargetImprovements` is reached or at the `MaxKillsPerRun` cap. Returns a `ProgressionRunRecord` (reached/not, kill count, per-milestone kill counts, final per-`CombatTracks` XP/improvement counts) — no bus (INV-5).
**Location:** `Core/Modules/Simulation/Systems/ProgressionScenarioExecutor.cs`
**Dependencies:** none (stateless; operates on the `SandboxWorld` passed to `ExecuteRun` — the ratio through `SandboxWorld.RelativePower`, chance through the world's injected `IRandom` via `IProgressionSystem`).
Instantiated per run by `SimulationRunner`, not DI-registered (mirrors `CombatScenarioExecutor`). Implemented (sim-4).

### ISimOutcomeEvaluator / SimOutcomeEvaluator (Simulation module)
**Purpose:** Pure aggregation over caller-supplied counts — no run execution, no I/O. `Evaluate` dispatches on the **pairing** (balance-calibration; `ResolvedCombatant.Source` — a `MobTemplate` side is mob-scale, a reference or inline side character-scale). **Character vs mob** (either order): one `huntingLadder` verdict — the mob's global band-index offset from the character side's cell selects a rung of `IBalanceStandardsRegistry.HuntingLadder`, graded on the character side's decisive win rate against the rung's inclusive window, carrying `SimVerdict.Grade` (`LadderGrade(ReferenceCell, MobCell, Offset, WinRate, RungMin, RungMax)`); no rung → descriptive (`Passed = null`, a grade with null bounds); all draws or a missing cell → skipped. **Character vs character** (the oracle honesty check, names and math unchanged): an equal-cell win-rate check when both sides share a (Tier, Band) cell, a one-band-higher win-rate-floor check when their global band indexes differ by exactly one, or a skipped-with-reason verdict otherwise (no cell, no decisive runs, or an undefined band-index gap). **Mob vs mob** is skipped. Win rate excludes draws from the ratio (decisive-run share). **sim-4:** `EvaluateProgressionRate` produces two verdicts for every progression-rate report — `targetReached` (a real, standards-free pass = every run reached the target before the cap; reason carries the reached share) and `progressionRateExpectation` (always skipped, naming the not-yet-authored standards tolerance family — descriptive-first by design, since no designer has ever stated a progression-rate expectation). Reads the same tolerances the CLI, the sim-3 editor, and the promoted CI invariants all read (INV-19 — the math can never fork per surface).
**Location:** `Core/Modules/Simulation/Systems/ISimOutcomeEvaluator.cs` · `SimOutcomeEvaluator.cs` · `Core/Modules/Simulation/SimulationReport.cs` (`SimVerdict`, `LadderGrade`)
**Dependencies:** `IBalanceStandardsRegistry`.
Registered as a singleton in `SimulationModule.AddSimulationModule`. Implemented (simulation-engine-core slice sim-2; `EvaluateProgressionRate` extended sim-4; pairing dispatch + hunting ladder balance-calibration).

### ISimReportWriter / SimReportWriter (Simulation module)
**Purpose:** Serializes a `SimulationReport` (schema version 1; additive fields never bump it) to a JSON artifact — a third durable class deliberately outside SQLite (INV-14 is for live entity state) and world YAML, the same posture as the `generate` run-mode's output. Atomic tmp→rename write into the configured `Simulation:ReportDirectory`; filename is `{yyyyMMdd-HHmmss}Z-{scenarioName}-{seed}.json`. Run history is the reports directory listing. Its `JsonSerializerOptions` are extracted into internal `SimReportJson` (sim-3) so the reader below shares the identical camelCase/enum convention rather than forking a second dialect. **balance-calibration:** additive `SimulationReport.Calibration` (`CalibrationResult?`) and `SimVerdict.Grade` (`LadderGrade?`) — schema stays 1, and a pre-calibration artifact without them still reads (`null`). **sim-4:** the report carries an additive optional `ProgressionRateResult? ProgressionRate` — `null` on combat reports, populated (with the combat scalar fields at empty defaults) on progression-rate reports; a pre-sim-4 artifact with no `progressionRate` property still deserializes.
**Location:** `Core/Modules/Simulation/Systems/ISimReportWriter.cs` · `SimReportWriter.cs` · `SimReportJson.cs` · `Core/Modules/Simulation/SimulationOptions.cs`
**Dependencies:** `IOptions<SimulationOptions>`.
Registered as a singleton in `SimulationModule.AddSimulationModule`. Implemented (simulation-engine-core slice sim-2).

### ISimReportReader / SimReportReader (Simulation module)
**Purpose:** Read-side counterpart to `ISimReportWriter` (sim-3) — `List()` enumerates every file in `Simulation:ReportDirectory` newest-first, each row carrying just enough (`GeneratedAt`, `ScenarioName`) to render a history list without a second full parse; a file that fails to deserialize is flagged `Readable: false` with an `Error` message rather than aborting the whole listing. `Read(path)` fully deserializes one report. Shares `SimReportJson` with the writer, so a report reads back identically whether the CLI or the editor wrote it (one artifact class, two producers). **balance-calibration:** a summary row carries the report's `Calibration` section (already parsed), so the history list shows a calibration report's one-liner without a second read.
**Location:** `Core/Modules/Simulation/Systems/ISimReportReader.cs` · `SimReportReader.cs`
**Dependencies:** `IOptions<SimulationOptions>`.
Registered as a singleton in `SimulationModule.AddSimulationModule`. Implemented (sim-3).

### SimulationRunService (`Hedron.Web/Services/`)
**Purpose:** Singleton FIFO background-run registry for the Simulation page (sim-3; see [`../architecture/08-blazor.md`](../architecture/08-blazor.md) "Background tooling jobs"). `Enqueue` validates immediately (`ISimScenarioStore.Validate` — nothing is queued on a structural violation) and returns a run id; a single background drain loop runs one batch at a time via `ISimulationRunner.Run` (never concurrent — the engine already saturates cores per batch), tracks `Queued → Running → Completed/Failed/Canceled` plus a progress counter (its total is `ISimulationRunner.PlannedRuns(scenario)`, fixed at enqueue — a calibration run is many batches; balance-calibration), and calls `ISimReportWriter.WriteAsync` on success. `Snapshot()` is the poll target; `Cancel(id)` marks a queued run canceled in place or signals a running run's per-run `CancellationToken` (a canceled batch writes no report). Bounded retention (~50) evicts the oldest *terminal* entries only — durable history lives in the report directory. No bus events, no `IHostedService` (INV-5/INV-10 — this is web-host UI state, not a live-world fact).
**Location:** `Hedron.Web/Services/SimulationRunService.cs`
**Dependencies:** `ISimulationRunner`, `ISimScenarioStore`, `ISimReportWriter`, `IClock` (status timestamps).
Registered as a singleton in `Hedron.Web/Program.cs` (web-host-only — not the shared `CompositionRoot`). Implemented (sim-3; `PlannedRuns` total balance-calibration).

### StandardsCalibration (`Hedron.Web/Services/`)
**Purpose:** The Standards page's calibration and ladder-grading helpers (balance-calibration WP3) — pure statics, selection and preview only; every number comes from Core (INV-19). `LatestCalibration(newestFirst, read)` = the newest readable report carrying a calibration section; `LatestPerScenario(newestFirst, read, names)` = each named scenario's newest report (the `LadderGradeSummary.From` input); `LoadCommitted(store)` = every combat/progression scenario in `Simulation:ScenarioDirectory` (what `simulate --all` runs; calibration files skipped, an invalid file named, not thrown — **Re-run committed scenarios** enqueues these); `Offers(result)` = the adoption choices a `CalibrationResult` offers (a measurable implied weight that differs once rounded; a suggested mob offset that differs once rounded; the item fraction when it differs and at least one in-cell item was measured); `IsAdopted(document, choice)` (the page shows "adopted (restart to apply)" instead of the button); `Preview(before, after)` → `AdoptPreview` (band step before/after and the largest move of any cell's anchor on each scale, via `PowerBudgetMath.TargetRange`); `Headline(result)` = the Simulation page's one-line calibration-report summary.
**Location:** `Hedron.Web/Services/StandardsCalibration.cs`
**Dependencies:** none (pure statics; `LoadCommitted` takes the store as an argument).
Implemented (balance-calibration WP3).

### BaselineSweep (`Hedron.Web/Services/`)
**Purpose:** Static scenario composer for the Standards page's "Re-run baseline sweep" affordance (sim-3) — scenario *selection*, not verdict math (the engine's validation/verdicts are reused untouched). `Compose(tunables)` builds one equal-cell scenario per (Tier, Band) cell and one adjacent-pair scenario per consecutive global-band-index pair, at fixed defaults (`seed 1234`, `iterations 200`, `maxTicksPerRun 100`, `policyId cooldown-first`) — deterministic names/seeds. Enqueued through `SimulationRunService`, the same run path the composer page uses.
**Location:** `Hedron.Web/Services/BaselineSweep.cs`
**Dependencies:** none (pure function of `PowerBudgetTunables`).
Static class, no DI registration. Implemented (sim-3).

### SimulationPrefill (`Hedron.Web/Services/`)
**Purpose:** Static composer for the "Simulate vs reference" entry points on `MobEditor`/`ItemEditor` (sim-3) — kept out of the razor pages so the prefill decision logic is independently testable. `ForMob` prefills the authored mob (as a `MobTemplate` source) against a `ReferenceBuild` of its authored (Tier, Band) cell, falling back to the computed cell (`IPowerBudgetSystem.Classify`/`IMobPowerProjectionSystem.Project`) when unbanded. `ForItem` composes an `Inline` source whose scores are the per-score sum of `IBalanceStandardsRegistry.ReferenceSnapshot(cell)` and `IItemPowerProjectionSystem.Project(template)` — "a baseline character of this cell wearing this item" — against a bare `ReferenceBuild` of the same cell; no weight/band/verdict math is re-derived, only summed — through the Core `ReferenceComposition.Wearing`, which calibration's item matchups also use (balance-calibration). An unbanded item resolves its cell on the item contribution ladder (`IPowerBudgetSystem.MeasureContribution(Item, …).Cell`, no tier baseline — power-contribution-budget). Reads the **last-saved** template via the catalog (matching every other cross-page editor link); prefill is navigation-only and never auto-runs. **sim-4 addition:** `TicksPerKillFrom(SimulationReport)` — a pure static prefill for the progression-rate composer's `ticksPerKill` field, returning a decisive `Combat` report's `TicksToKill.Mean` or `null` (wrong kind, or zero decisive runs); the engine never reads report files as input, so this stays an editor-side convenience only. `ProgressionSettingsForm` (same directory) is the kind + `ProgressionSettings` ↔ form composer the Simulation page's progression fields round-trip through.
**Location:** `Hedron.Web/Services/SimulationPrefill.cs` · `ProgressionSettingsForm.cs` (sim-4)
**Dependencies:** none (pure functions taking `IPowerBudgetSystem`/`IMobPowerProjectionSystem`/`IItemPowerProjectionSystem`/`IBalanceStandardsRegistry` as parameters).
Static class, no DI registration. Implemented (sim-3).

### IPlaytestScenarioStore / PlaytestScenarioStore (Playtest module)
**Purpose:** Loads and validates playtest scenario YAML ([playtest run](../features/playtest/playtest-run.md#scenario-schema)); `ExpandBots(scenario, copies)` (1–26) is the pure `--bots` transform (letter-suffixed copies carrying `BaseName`; an over-long or duplicate expanded name is an aggregated error). `Load(path, seedOverride?)` reads any path through the shared `YamlDefinitionDirectory` and folds a missing, malformed or empty file and every model error (schema version, name, budget, bot names 2–16 letters and unique, known `policy` from `IEnumerable<IBotPolicy>`, per-phase required fields, `repeat` goal/children/budget rules, `untilHp`/`untilCoin`/`stuckWindow` ranges; `bots[].recoverFromDeath`, with every movement step then needing `movedTo`; a written `recover` phase or `poll` expectation is refused) into **one** `InvalidOperationException`, so `--validate` reports every problem at once. `world:` and `standards:` resolve against the scenario file's directory. `List(directory?)` → `PlaytestScenarioSummary(Path, FileName, Name, Error)` (default `Playtest:ScenarioDirectory`; never throws — an unparseable file lists with its `Error`). `ReferencedBlueprintIds(scenario)` is the sorted set of every id a plan names (repeat children and goal items included), for the runner's content probe. Read-only: no `SaveAsync` (the editor is PT-5).
**Location:** `Core/Modules/Playtest/Systems/IPlaytestScenarioStore.cs` · `PlaytestScenarioStore.cs` · `Core/Modules/Playtest/PlaytestScenario.cs` (the model)
**Dependencies:** `IEnumerable<IBotPolicy>` (policy ids only), `IOptions<PlaytestOptions>`.
Registered as a singleton in `PlaytestModule.AddPlaytestModule`. Implemented (PT-2 WP1).

### IPlaytestMetricsSystem / PlaytestMetricsSystem (Playtest module, pure)
**Purpose:** Turns one run's trace — `PlaytestRunTrace(Record, Bots, Phases, Expectations, Info, TicksRun)` — into per-bot `BotMeasurements`: the global metrics (`PlaytestMetricId`, game-time seconds from the step tick × `TickInterval`), per-(tier, band) fights / kills / losses / lossRate / deaths / deathsPerHour attributed from the walker's phase spans (kills and consider labels from the killed template's band; a mismatch is a warning), and the A1–A8 achievements ([definitions](../features/playtest/playtest-run.md#acceptance-criteria)). A metric with no data is `Value = null`, never 0; `stuckEvents` counts the `Stuck` facts (0 when none) and A8 is achieved iff there are none; `failedCommandRate` leaves a refused `poll` out of both numbers; A7 compares Band 3's loss rate with Band 1's and keeps the highest consider labels rising; `repeat` container spans are skipped when attributing bands. Facts of one event published by handlers that run before the recorder (kill XP and coin, a death's respawn) land earlier in the same tick, so A2/A6 compare ticks, never append order. Publishes nothing; reads no clock.
**Location:** `Core/Modules/Playtest/Systems/PlaytestMetricsSystem.cs` · `PlaytestMeasurements.cs`
**Dependencies:** none. Registered as a singleton in `AddPlaytestModule`. Implemented (PT-2 WP2).

### IPlaytestGrader / PlaytestGrader (Playtest module, pure)
**Purpose:** Grades `BotMeasurements` against the world's `PlaytestExpectations` and the scenario's criteria scope: one `PlaytestVerdict(Bot, Name, Passed?, Reason)` per criterion A1–A8 (`null` = out of scope or unavailable) and one per stated threshold (`failedCommandRate`, banded `lossRate[T0B1]`), the reason quoting the bound. A limit on a criterion-linked metric is graded only when a criterion linking it at that scope (global or per band) is in scope; a limit no criterion links is always graded. No expectations → no threshold verdicts (never a compiled default).
**Location:** `Core/Modules/Playtest/Systems/PlaytestGrader.cs`
**Dependencies:** none. Registered as a singleton in `AddPlaytestModule`. Implemented (PT-2 WP2).

### PlaytestReportBuilder (pure) · IPlaytestReportWriter / PlaytestReportWriter (I/O) (Playtest module)
**Purpose:** `PlaytestReportBuilder.Build` assembles the entity-free, name-free `PlaytestReport` (schema version, scenario echo, status `completed`/`budgetExhausted`, ticks, game time, tick faults, per-bot metrics/bands/achievements/phases (with visit and outcome)/stuck events/action log/warnings, verdicts; schema 2); `Summarize` renders the markdown summary. `PlaytestReportJson` is the one serializer (indented camelCase, string enums), so the same run serializes byte-identically. `PlaytestReportWriter.WriteAsync(report, writtenAtUtc)` writes `<stem>.json` and `<stem>.summary.md` atomically into `Playtest:ReportDirectory`, stem `yyyyMMddTHHmmssZ-<name>-<seed>`; the timestamp is passed in, never read from a clock. `WriteAsync(PlaytestRunResult, writtenAtUtc, directory?, fileStem?)` also writes `<stem>.findings.json`; a sweep passes its own directory and a seed-named stem (no timestamp).
**Location:** `Core/Modules/Playtest/Systems/PlaytestReport.cs` · `PlaytestReportBuilder.cs` · `PlaytestReportJson.cs` · `IPlaytestReportWriter.cs` · `PlaytestReportWriter.cs`
**Dependencies:** writer: `IOptions<PlaytestOptions>`, `PlaytestReportBuilder`. Registered as singletons in `AddPlaytestModule`. Implemented (PT-2 WP2).

### IPlaytestFindingsBuilder / PlaytestFindingsBuilder (Playtest module, pure)
**Purpose:** Turns a run's `PlaytestReport` plus its `PlaytestRunTrace` into a `PlaytestFindingsFile` (`schemaVersion: 1`): scripted findings for a stuck event, an unmet step expectation, an in-scope criterion not achieved, a failed threshold, an exhausted or unobservable phase or run, a tick fault and a band mismatch. A finding's id `<category>:<botBase>:<phase>:<location>` names where in the plan, never when (no seed, tick or `--bots` copy suffix), so it dedupes across seeds; same-id findings in one run merge with `occurrences`; each carries a replay line. The expectation and band-mismatch judgements are the same `PlaytestTraceRules` the metrics read (INV-19). Reads no clock, publishes nothing.
**Location:** `Core/Modules/Playtest/Systems/PlaytestFinding.cs` · `PlaytestFindingsBuilder.cs` · `PlaytestTraceRules.cs`
**Dependencies:** none. Registered as a singleton in `AddPlaytestModule`; called by `PlaytestRunner.RunWithFindingsAsync`. Implemented (PT-3 WP3).

### IPlaytestSweepAggregator / PlaytestSweepAggregator · PlaytestSweepWriter (Playtest module)
**Purpose:** `Aggregate(scenario, botCopies, runs)` folds a sweep's per-seed `PlaytestSweepRun`s (any order; sorted by seed first) into a `PlaytestSweepSummary`: criteria achieved over graded bot-runs, per-metric `n`/min/median/max over non-null values (`DoubleDistributionStats`; band metrics keyed `T0B1.lossRate`), threshold pass counts, findings deduplicated by id (summed occurrences, the seeds they occurred in) and the failed runs. Carries no path, timestamp or parallelism value, so a given scenario, seeds, bot count and content serialize byte-identically whatever `--parallel` was. `PlaytestSweepWriter` (I/O) renders `Summarize` markdown and writes `sweep.json` and `sweep.summary.md` atomically into the sweep directory.
**Location:** `Core/Modules/Playtest/Systems/PlaytestSweepAggregator.cs` · `PlaytestSweepSummary.cs` · `PlaytestSweepWriter.cs`
**Dependencies:** none. Registered as singletons in `AddPlaytestModule`. Implemented (PT-3 WP3).

### PlaytestSweepRunner (Playtest module, Initiator)
**Purpose:** Runs one scenario once per seed (`RunAsync(scenario, referencedIds, options, firstSeed, lastSeed, maxParallel, runSeed?)`). It validates once through `PlaytestRunner.ValidateAsync` (a content miss throws `PlaytestScenarioContentException` before any run), then runs the seeds under `Parallel.ForEachAsync` bounded by `maxParallel`; each task owns one `PlaytestRunner.RunWithFindingsAsync` call and so one world, and captures its own exception into its seed's slot (`failed` plus the error) so one throwing seed never cancels or hides the others. Results come back in seed order. The per-seed delegate `runSeed` is the test seam. Reads no clock and does no I/O: the degree of parallelism arrives as an argument, and aggregation and every file write happen on the caller after the join (INV-31). Kept out of any `*.Systems` namespace.
**Location:** `Core/Modules/Playtest/PlaytestSweepRunner.cs`
**Dependencies:** `PlaytestRunner`. Registered as a singleton in `AddPlaytestModule`; driven by `Server/PlaytestRunMode` (`--seeds`, `--parallel`). Implemented (PT-3 WP3).

### IPlaytestStuckDetector / PlaytestStuckDetector (Playtest module, pure)
**Purpose:** Judges whether a bot has stalled (A8). `Start(startingRoom, tick)` → a `StuckState`; `Fold(state, facts)` advances it from a tick's new facts (progress: a move into a new room, XP or coin awarded, a kill, a sale or purchase, a pickup, an improvement); `Judge(state, StuckContext(Tick, PhaseKind, TargetRefilling, Window))` → `StuckVerdict?` when `tick − quietSince ≥ Window`. A `wait`/`rest`/`recover` phase is exempt (derived from `PhaseKind`); a respawn moves the current room without counting as progress; `TargetRefilling` (a hunt/seekDeath target absent while its spawn slot refills) is supplied by the runner, so the detector never reads the world. Reads no clock; publishes nothing.
**Location:** `Core/Modules/Playtest/Systems/PlaytestStuckDetector.cs`
**Dependencies:** none. Registered as a singleton in `AddPlaytestModule`. Implemented (PT-3 WP2).

### IBotPolicy + built-ins (Playtest module)
**Purpose:** "What does this bot type next" — `IBotPolicy.Start(BotPolicyContext(Spec, Resolved))` returns a per-bot `IBotPolicyRun` whose `Next(observations)` returns a `BotDecision` (`Command(Line, Expect?)`, `Wait`, `Done`), whose `CurrentPhase` (`PolicyPhase`: index, kind, tier/band, visit, container) lets the runner attribute facts to phases, whose `EndCurrentPhase(outcome)` lets the runner end a stuck phase, and whose `TakeEndedPhases()` returns each finished `PhaseEnd(index, visit, outcome)`. A policy sees only its bot's observations (R4; it reads typed fields through `ObservationView`, never the rendered `text` — guard G5) and a names-only `PolicyDefinition` for each id its plan names (never the runner's `DefinitionProbe`). One built-in: `AcceptanceWalkerPolicy` (`acceptanceWalker`), a plan executor over the scenario's phases ([phase table](../features/playtest/playtest-run.md#acceptance-walker)); its hunt phases consider-probe ordinals (`consider rat`, `consider 2.rat`, …) until a `considerNarration` names the target, then `kill` that ordinal. The plan is a tree: `rest` (to `untilHp`, read from the typed `prompt` pools) and `repeat` (children looped until a goal judged from `BotObservedState`: `untilImprovement`, `untilCoin`, `untilAffordable`) are the PT-3 endurance phases; `WalkerPlanCursor` walks the tree. Its own `consider` probes and `get`s are marked `poll`. For a bot with `recoverFromDeath`, an unplanned respawn interrupts the phase and a generated `recover` phase (at most `RecoveryMaxSteps` decisions) rests and replays `BotTrail` (the pure, `internal` route of `movedTo` steps) before the phase resumes ([recovery](../features/playtest/playtest-run.md#recovery-from-a-death)).
**Location:** `Core/Modules/Playtest/Policies/IBotPolicy.cs` · `BotDecision.cs` · `ObservationView.cs` · `AcceptanceWalkerPolicy.cs` · `BotTrail.cs`
**Dependencies:** none. DI-collected as `IEnumerable<IBotPolicy>` in `AddPlaytestModule`, keyed by `PolicyId` where consumed (`PlaytestScenarioStore`, `PlaytestRunner`). Implemented (PT-2 WP3).
