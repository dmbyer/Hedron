---
name: add-command
description: Use when adding a new player or admin command (wear, drink, cast, craft, buy, etc.). Covers the ICommand shape, argument schema, privilege declaration, output via IOutputWriter, and how it connects to the dispatcher and event pipeline. Invoke when the user asks to add a command, wire up a verb, or extend the command dispatcher.
---

# Add a Command

A command is the thinnest possible layer: it declares its argument schema and privilege requirements, then delegates to a domain system or publishes an event. It does **not** contain gameplay logic and does **not** call `session.SendLineAsync` directly.

Authoritative rules: [`docs/features/commands/command-framework.md`](../../../docs/features/commands/command-framework.md) · layer discipline: [`docs/architecture/01-layers.md`](../../../docs/architecture/01-layers.md) · avoid god commands: [`docs/architecture/04-pitfalls.md`](../../../docs/architecture/04-pitfalls.md) · comments: [Code comments](../../../docs/architecture/09-documentation.md#code-comments).

## Shape

```csharp
public sealed class DrinkCommand : ICommand
{
    private readonly IItemSystem _items;
    private readonly IPotionSystem _potions;
    private readonly IEventBus _eventBus;

    public string Name => "drink";
    public IReadOnlyList<string> Aliases { get; } = Array.Empty<string>();
    public CommandCategory Category => CommandCategory.Player;
    public CommandMatchingMode MatchingMode => CommandMatchingMode.Partial; // Partial for player; Full for admin
    public string ShortDescription => "Drink a potion from your inventory.";
    public string LongDescription => "Consumes a potion by name from your inventory, applying its effect immediately.";
    public string Usage => "drink <item>";
    public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; } =
        Array.Empty<IAuthorizationRequirement>(); // empty = public
    public CommandArgumentSchema ArgumentSchema { get; } = new(new[]
    {
        // An entity target is a TargetSpec (`2.potion` = the second match), never a raw string.
        new CommandArgument("item", typeof(TargetSpec), CommandArgumentKind.RestOfLine,
            Required: true, "Name or keyword of the potion to drink (2.potion for the second)."),
    });

    public DrinkCommand(IItemSystem items, IPotionSystem potions, IEventBus eventBus)
    {
        _items = items;
        _potions = potions;
        _eventBus = eventBus;
    }

    public async Task ExecuteAsync(CommandContext context)
    {
        var me = context.InvokerEntityId;
        var target = context.Args.Get<TargetSpec>("item");

        // 1. Find: the domain finder counts the observer's ordered view (the `inventory` order).
        if (!_items.TryFindItemInInventory(me, me, target, out var itemId))
        {
            await context.RefuseAsync(new CommandRefusalMessage(
                Name, RefusalKind.NotCarrying, "You aren't carrying that.", OutputSeverity.System)).ConfigureAwait(false);
            return;
        }

        // 2. Eligibility: this command's own rule, through its domain system. Refuse — never skip
        //    to the next match.
        var result = _potions.Drink(me, itemId);
        if (!result.Success)
        {
            await context.RefuseAsync(new CommandRefusalMessage(
                Name, RefusalKind.Declined, result.ErrorMessage ?? "You can't drink that.", OutputSeverity.System)).ConfigureAwait(false);
            return;
        }

        await context.Output.WriteAsync(
            new PlainMessage($"You drink {result.ItemName}.", OutputSeverity.Confirmation, OutputCategory.System))
            .ConfigureAwait(false);

        await _eventBus.PublishAsync(new PotionConsumedEvent(me, itemId))
            .ConfigureAwait(false);
    }
}
```

**Growing past ~30 lines is a smell, not a hard limit.** If the extra lines are game-rule logic, extract them into a domain system. If they're mechanical null-guards or arg validation, the command is still correctly thin.

## Steps

1. **File location:** `Core/Modules/<Feature>/Commands/<X>Command.cs` (feature-owned) or `Core/Commands/<X>Command.cs` (cross-cutting like `look` or `who`).
2. **Implement `ICommand`** — all eight interface members. Use `CommandArgumentSchema.Empty` for no-arg commands.
3. **Argument kinds:**
   - `Token` — single whitespace-delimited token (or double-quoted group). Works for strings, ints, uints, enums and `TargetSpec`.
   - `RestOfLine` — everything after previous tokens. Use for `say`, `tell`, multi-word freeform input, and for an entity target that ends the command: players type whole names (`kill field rat`, `buy short sword`), and a `Token` would drop every word after the first (`TargetingGuardTests` fails on it).
   - `Quantified` — leading count + token. Deferred; not yet used.
   - **Entity targets** (anything in the world a player names — an item, mob, player, shopkeeper) are **always** `typeof(TargetSpec)`. The parser binds syntax only (`2.rat` → keyword `rat`, ordinal 2; bare `rat` → ordinal 1) and never fails as ambiguous. The command then (a) **finds** through its domain finder — `IItemSystem.TryFindItemInRoom/InInventory`, `IEquipmentSystem.TryFindEquippedItem`, `IRoomContentsSystem.TryFindMob/Player/Item`, `IShopSystem.TryFindStockItem`, `ILookSystem.TryFindTarget` — passing the invoker as the observer, sending its existing not-found refusal on a miss; and (b) applies **its own eligibility** through its domain system (`ICombatSystem.CanBeAttacked`, `IEquipmentSystem.GetWornSlots`, …), **refusing an ineligible pick, never skipping** to the next match. A command that searches several places concatenates their views in its search order as one sequence. Rules and rationale: [command-framework.md — Targeting](../../../docs/features/commands/command-framework.md#targeting).
   - `IArgumentResolver` is for **non-entity names only** (a spell name: `KnownSpellResolver`). Never write an entity resolver. `TargetingGuardTests` fails on a `Player`-category (or `power`) `string` argument that is not on its **(command, argument)** allowlist — `(say, message)`, `(help, topic)`, `(cast, spell)`, `(config, name)`, `(config, state)` — on a raw-`string` `TryFind*` finder, and on any entity resolver. Add a genuinely non-entity string argument to that allowlist in the same PR.
4. **Matching mode:**
   - Player command: `MatchingMode => CommandMatchingMode.Partial` — prefix resolution enabled (e.g. `dr` → `drink`).
   - Admin command: `MatchingMode => CommandMatchingMode.Full` — exact match required; prevents accidental prefix dispatch of destructive verbs.
   - This is a required interface member — omitting it is a compile error.
5. **Privilege:**
   - Public command: `RequiredPrivileges = Array.Empty<IAuthorizationRequirement>()`
   - Admin command: `RequiredPrivileges = new IAuthorizationRequirement[] { new AdminRequirement() }`
   - **Never** call `IAdminAuthorizer.IsPrivileged` inside the command body — the dispatcher handles it.
6. **Output:** always write via `context.Output.WriteAsync(IOutputMessage)`. Use `PlainMessage(text, severity, category)` for text — three arguments are required — **unless a bot or structured client must branch on the line**: then write a typed `NarrationMessage` subclass instead — a `CommandRefusalMessage(verb, RefusalKind, text, severity)` for a refusal — written with `await context.RefuseAsync(new CommandRefusalMessage(...))`, never `Output.WriteAsync`, so the dispatch reports `CommandOutcome.Rejected` instead of `Success` — or the feature's narration message for an outcome (the output structuring ratchet, [`output.md`](../../../docs/features/output/output.md#surfaces)). Telnet renders it exactly as the equivalent `PlainMessage`, so the wording rules below are unchanged. Every public property of a typed message is player-visible or `[property: JsonIgnore]` — never an `*EntityId` — because the agent formatter serializes them all (guarded by `AgentOutputCoverageTests`; INV-32). Severity: `Error` (red) only for parse-level errors the dispatcher reports (unknown/ambiguous verb, bad syntax, not authorized); `Confirmation` (uncolored) for in-game refusals and successful actions alike; `System` (cyan) for system notices. Category: `System` for command responses; `Chat` for social messages (triggers immediate flush); `Help` for help content. **Wording** — voice, refusal phrasing (the lexicon), what bystanders see, and line order — follows [`docs/design/output-standards.md`](../../../docs/design/output-standards.md); match the plan's **Player-facing output** transcript when one exists. A refusal or prompt with a lexicon meaning uses that one shared phrasing (and the message catalog once it exists), never a fresh literal.
7. **Register** in the feature module: `services.AddSingleton<ICommand, DrinkCommand>();`
8. **Subscribe** the handler that consumes the event the command publishes (if any) in `CompositionRoot.SubscribeGameplayHandlers` (`Server/CompositionRoot.Subscriptions.cs`).
9. **Docs:** add a row to `docs/reference/commands.md`.
10. **Help-topic collisions:** a verb whose name or alias equals a help topic's id or alias shadows that topic (`help <token>` shows the verb). The topic family warns at load time, and the engine-topic test (`EngineHelpTopicsTests`, zero diagnostics against the real verb set) fails if a new verb collides with an engine topic in `content/help/` — rename one of them.

## Admin commands

```csharp
public string Name => "grant";
public CommandMatchingMode MatchingMode => CommandMatchingMode.Full; // required: exact match for admin commands
public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; } =
    new IAuthorizationRequirement[] { new AdminRequirement() };
```

No `IsPrivileged` call in the body. Privilege is enforced by the dispatcher before `ExecuteAsync` is called. The compiler forces you to declare `RequiredPrivileges` (it is a required interface member); empty list = public.

Admin commands declare `MatchingMode.Full` so they are never accidentally dispatched by a partial prefix — typing `d` reaches `down` (a player command alias), not `dig`.

## Persistence from a command (INV-22)

Two persistence domains exist; which one the command touches determines what it does for durability:

**World content commands (`dig`, `mkitem`, `mkmob`, `set`, `setitem`, `setmob`, `areaset`).**
World entities carry **no** `PersistentEntity` — they are never in the SQLite flush pool. Their sole durable form is the YAML file. A world-content command calls the domain system (which mutates the template plus every live world instance — never a `PersistentEntity`) and writes the YAML template; it never calls `SaveEntityAsync`.

```csharp
// ✅ admin room creation — YAML is the only durable form, no SaveEntityAsync
var result = _roomBuilder.CreateRoom(context.InvokerEntityId, direction);
await _eventBus.PublishAsync(new RoomCreatedByAdminEvent(...));
await _roomContentWriter.WriteAsync(result.Template, ct); // writes <content>/rooms/<id>.yaml
// no SaveEntityAsync — the YAML file is the room's durable state
```

There are **three** permitted `SaveEntityAsync` call categories (INV-22); every other state change relies on the periodic flush.

**1. Account/character construction (`SessionEntry.CreateCharacterAsync`, reached from the telnet `LoginFlow` and from playtest bots; `AccountSystem.CreateCharacterAsync` allocates).**
These create entities that must survive restart. They add `PersistentEntity` to the entity, then call `SaveEntityAsync` **once** to make the ID durable before the flow returns.

```csharp
// ✅ character construction — make the new persistent entity durable before returning
_entityService.AddComponent(entityId, new PersistentEntity());
await _persistence.SaveEntityAsync(entityId, ct);
```

**2. Admin boundary save (`setplayer`, `setrespawn`).**
An admin-gated command that mutates an *already-persistent* entity's state through a domain system may call `SaveEntityAsync` **once** after the mutation, so the deliberate, out-of-band administrative change lands durably without waiting for the next flush. The shape is: mutate via the system → `SaveEntityAsync` → publish an audit event. This applies **only** behind the admin privilege gate — it does not license ordinary gameplay commands or handlers to save runtime mutations.

```csharp
// ✅ admin boundary save — mutate via system, persist, then audit
_deathSystem.SetRespawn(playerEntityId, roomBlueprintId);
await _persistence.SaveEntityAsync(playerEntityId);
await _eventBus.PublishAsync(new PlayerRespawnSetByAdminEvent(...));
```

**3. Session-end boundary save (`quit`, raw disconnect).**
When a player session ends, the player is force-saved **once** so their final state is durable before they leave. The player `quit` command force-saves then disconnects; a raw disconnect is handled by `PlayerSessionHandler`. This is the only save category that legitimately runs in a handler.

```csharp
// ✅ quit command — force-save the player, then disconnect
await _persistence.SaveEntityAsync(context.InvokerEntityId);
await _eventBus.PublishAsync(new PlayerQuitEvent(...)); // the session layer tears down the connection
```

Runtime state changes (movement, HP, inventory) outside these three categories are covered by the `PersistenceFlushTimer` periodic sweep — no command or handler calls `SaveEntityAsync` for them.

See [docs/architecture/06-persistence.md](../../../docs/architecture/06-persistence.md) and INV-22 for the full rules.

## Admin blueprint-authoring commands (INV-21)

When the command creates or mutates a **blueprint** — a template that seeds live entities on startup (rooms, items, mobs) — two responsibilities apply beyond the standard command shape:

**1. Persist the template definition to disk.**
Write the YAML file immediately via the appropriate content writer. Without this the blueprint definition evaporates on restart.

**2. Keep template and live entity in sync on mutation.**
A `set*` command that changes a property must update **the template plus every live world instance (never `PersistentEntity`)** — via a blueprint-keyed domain-system setter that returns the instance count — and the YAML file on disk. Player-owned instances are independent — they were promoted to persistent when picked up and are NOT retroactively updated.

**Spawn-rule mutations.** A command that adds/changes/removes a room spawn rule (`spawnrule`, and the count-1 rule `mkmob`/`mkitem` author) goes builder → template + live `SpawnConfigComponent` + `ISpawnSystem.SyncRoom` (all inside `IRoomBuilderSystem`); the command writes the room YAML and publishes `SpawnRuleAuthoredByAdminEvent` (`SpawnRuleAuthoringOutcome.CompleteAsync`), prints its confirmation, then prints any out-of-designation findings the builder attached to the result (`SpawnRuleAuthoringOutcome.WriteFindingsAsync`). Never judge a placement in the command: the finding comes from `IAreaPlacementSystem` via the builder, and it is advisory output, not part of the audit event. No hand-rolled triple in the command.

**Non-entity world definitions follow the same two-sided rule.** When a command mutates a world-level definition that seeds no entity (precedent: `startroom here` and `world.yaml`), write the definition file, then re-resolve the live derived state through the owning system (e.g. `IWorldContentLoader.ResolveStartingRoom()`); no `SaveEntityAsync`, since no persistent entity changed.

**`BlueprintComponent` is NOT cleared on pickup (INV-21).**
When a player picks up a world-spawn item, `ItemContextHandler` promotes the item entity to persistent by adding `PersistentEntity`. `BlueprintComponent` stays on the entity as an origin record. Spawn-slot vacancy is tracked by `SpawnSystem` via `ItemPickedUpEvent`, not by inspecting `BlueprintComponent` on live entities. Do not remove `BlueprintComponent` from item entities.

```csharp
// ✅ blueprint-authoring command (mkitem): validate the room FIRST, then template → rule → YAML → events
if (!_roomBuilder.TryGetAuthorableRoom(roomId, out _)) { /* error; nothing created */ return; }
var result = _itemBuilder.CreateItem(name);                       // registers the template only
await _itemContentWriter.WriteAsync(result.Template, ct);         // <content>/items/
var rule = _roomBuilder.AddSpawnRule(roomId, result.BlueprintId, 1,
    SpawnRuleLimits.DefaultRespawnDelaySeconds);                  // template + live component + SyncRoom (spawns it)
await _roomContentWriter.WriteAsync(roomTemplate, ct);            // <content>/rooms/
// no SaveEntityAsync — world content is never persistent
await _eventBus.PublishAsync(new ItemCreatedByAdminEvent(..., rule.Sync.SpawnedEntityIds[0], ...));
await _eventBus.PublishAsync(new SpawnRuleAuthoredByAdminEvent(...));
```

## Non-ICommand dispatcher-internal services (Phase 3 pattern)

Some verbs are **not** registered as `ICommand` at all — they are internal services routed by the dispatcher after its two standard command-resolution phases miss. The current example is `SkillInvocationCommand` (slice 11-b).

**When to use this pattern:** A verb is *per-actor* (what a specific player can invoke depends on their state, not a global registry), and registering a global `ICommand` for it would either be impossible (you don't know the verb at startup) or wrong (the verb would show up in `help`/`commands` for all players). Active-Skill bare verbs are the canonical case: `kick` is only a valid verb for a player who has learned it.

**How it works:**
1. `IAbilityVerbResolver` (a core seam, `Core/Commands/`) maps the typed verb to an ability id for the invoking entity at dispatch time.
2. `CommandDispatcher` Phase 3 calls `TryResolve`; on a unique hit it calls `SkillInvocationCommand.InvokeAsync(session, actorId, abilityId, rawTail, output)` directly.
3. `SkillInvocationCommand` is a singleton registered as its concrete type (NOT as `ICommand`): `services.AddSingleton<SkillInvocationCommand>()`.
4. It is not enumerable by `IVerbRegistry` and does not appear in `help`/`commands`. Discovery is via the player-specific `skills` command.

**Shared invocation pipeline:** When two or more commands share non-trivial orchestration (e.g. `CastCommand` and `SkillInvocationCommand` both need target resolution + combat entry + `Activate` + event publication), extract the shared logic into an **initiator-tier helper** (e.g. `AbilityInvocationPipeline`). Register it as a singleton concrete type. It is called exclusively by command-tier code and inherits their event-publish permission. All events it publishes must be unconditional consequences of a sequential step — branch-on-state conditional publishing belongs in a handler.

See [`docs/features/commands/command-framework.md`](../../../docs/features/commands/command-framework.md) for the architectural rationale (command-vs-ability precedence, why registered commands always win).

See [INV-21](../../../docs/architecture/checklist.md) for the full invariant.

## What NOT to do

- **No `session.SendLineAsync` calls.** Use `context.Output.WriteAsync(new PlainMessage(text, severity, category))` — or a typed `CommandRefusalMessage` / `NarrationMessage` subclass where a client must branch (step 6).
- **No gameplay rules in the command.** Rules live in the domain system.
- **No game-rule orchestration inside a command.** If the sequence involves conditional branching based on game state — "if skill check succeeds, publish X, else publish Y" — that logic belongs in a handler/system, not the command. *Exception (INV-8):* a command may publish multiple events when every event is an unconditional, direct consequence of the command's action with no game-rule branch between them. Test: "Would extracting this into a handler reveal game logic, or would the handler just mechanically re-publish?" If the latter, keep it in the command.
- **No `IAdminAuthorizer.IsPrivileged` calls.** Declare `RequiredPrivileges`; the dispatcher checks it.
- **No argument parsing by hand.** Declare `CommandArgumentSchema` and read via `context.Args.Get<T>(name)`.
- **No world blueprint ids in engine code (INV-33).** Never hardcode a world room, mob, item or area id (`"room.hub.square"`, `"mob.east_fields.rat"`) in `Core/`, not even as a compiled default; take it from content (`world.yaml`, templates) or configuration. `ContentAgnosticEngineGuardTests` fails the build otherwise.
