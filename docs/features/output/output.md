# Output

> How the game talks to the player — typed messages, ANSI color, the status prompt, and per-session output batching so many sources flush as one coherent response. **Status:** live (slices 4, 12-a WP-A/B/C).

## What it is

Every line the player sees — a room description, a combat round, a help entry, a status prompt — is a typed `IOutputMessage` value. Commands and systems produce shapes; a formatter pipeline converts them to transport-correct strings; the TCP stream delivers bytes. No command or handler ever constructs a raw terminal string.

The output feature has three cooperating pieces at the orchestration level:

- **The formatter pipeline** (`Core/Output/`) converts typed messages to transport-encoded strings. For telnet it applies a four-role ANSI palette and inline `<role>text</role>` color markers. A future SignalR formatter is a registration, not a rewrite.
- **The session buffer** (`Core/Output/`) coalesces messages from all sources — the player's own command, room broadcasts, combat rounds, effect ticks — into one session-scoped queue, then flushes as a batch at defined boundaries (command-end, chat-immediate, or tick-end). One prompt trails each flush.
- **`BroadcastSystem`** (`Core/Systems/`) fans typed messages to rooms or all sessions, rendering per recipient through their own formatter so a future mixed-transport world works without callers changing.

## How it works

A command writes `context.Output.WriteAsync(IOutputMessage)`. `SessionBufferedOutputWriter` enqueues the message and checks `CategoryFlushPolicy`: `Chat` category triggers an immediate flush; all other categories batch. At a flush boundary (`CommandDispatcher` `finally` block, `OutputFlushTickHandler` at heartbeat priority 85, or a Chat-immediate), `ISessionOutputBuffer.FlushAsync` atomically drains the queue, formats each message through `IOutputFormatterRegistry.Resolve(session)`, writes each to `session.SendLineAsync`, then appends one `PromptMessage` composed by `IPromptSource`.

The full rendering model — pipeline shape, buffer threading guarantees, flush boundaries, broadcaster fan-out — is the [output-framework design doc](output-framework.md). The prompt source design is the [prompt system doc](prompt.md).

## Systems

| System | Role |
|---|---|
| [`output-framework.md`](output-framework.md) | Formatter pipeline, session buffer, flush policy, broadcast model, message shape catalog, ANSI palette |
| [`prompt.md`](prompt.md) | Prompt composition — `IPromptSource`, `PromptComposerSystem`, state labels, pool display |

## Surfaces

- **Message shapes** — `PlainMessage`, `RoomDescriptionMessage`, `MovementMessage`, `HelpIndexMessage`, `HelpEntryMessage`, `HelpTopicMessage`, `HelpTopicIndexMessage`, `HelpTopicOriginMessage`, `PromptMessage`, and the **`NarrationMessage`** family — an abstract base `(Text, Severity, Category)` whose subclasses carry a line's player-visible facts as typed properties: `CommandRefusalMessage(Verb, RefusalKind)` and `NarrationPerspective` (`Self`/`Others`/`Room`/`Target`; `Target` is the line the act's recipient reads, e.g. "the rat hits you") in `Core/Output/`, and per-module `CombatNarrationMessage`, `DeathNarrationMessage`, `ProgressionNarrationMessage`, `ConsiderNarrationMessage`, `CurrencyAwardedMessage`, `ShopTransactionMessage`, `ShopListingMessage`, `ItemNarrationMessage`. Framework shapes live in `Core/Output/`; each is an `IOutputMessage`. See the catalog in [`output-framework.md#message-shape-catalog`](output-framework.md#message-shape-catalog).
- **Stacked listings** — the room view, `inventory` and shop `list` carry rows, not names: `ListingRow(Name, Count)` (`ShopListingLine.Count`), so an agent reads `{ name, count }` and telnet renders `(xN) name`. Rows come from the same ordered view the target finders count, so a listing's expanded order is the order `N.keyword` counts ([stacks and ordinals](../../design/output-standards.md#stacks-and-ordinals)).
- **`IBroadcastSystem`** — `SendToRoomAsync` (with optional audience filter), `SendToEntityAsync` (direct to one player — the intended single-recipient write), `SendToAllAsync`, `SendRoomDescriptionAsync`. See [`../../reference/systems.md`](../../reference/systems.md) for the `BroadcastSystem` catalog row.
- **Formatters** — one per transport, resolved by `ISession.TransportKey`: `TelnetOutputFormatter` (`telnet`; registered first, so it is also the fallback for an unknown key) and `AgentOutputFormatter` (`playtest`; the first non-telnet formatter, used by playtest bots — [Flow 34](../../architecture/flows/flow-34-playtest-world.md)). The agent formatter renders each message as one compact JSON object: a `type` discriminator (the type name, camelCased, minus `Message`) plus the runtime type's public properties in camelCase with enums as camelCase names; `PlainMessage` is `{type:"plain", category, severity, text}`; a message that cannot be serialized becomes `{type, category, error}` and is logged, never thrown.
- **Rule — every public property of a typed message is player-visible or `[JsonIgnore]`** (R4; INV-32). Agents must perceive exactly what a telnet player can; entity ids are never player-visible, so a property ending in `EntityId` carries `[property: JsonIgnore]` (precedent: `RoomDescriptionMessage.RoomEntityId`). Guarded by `AgentOutputCoverageTests` over every `IOutputMessage` in `Core`.
- **Rule — a fact a bot or structured client must branch on is a `NarrationMessage` subclass (the output structuring ratchet; INV-32).** Telnet renders every `NarrationMessage` exactly as the `PlainMessage` it replaced (one `TelnetOutputFormatter` case; pinned per type by `TelnetNarrationParityTests`), so a conversion changes no telnet byte and is a one-type change: keep `Text` identical, put the facts in typed properties, keep the audience. The remaining `PlainMessage` sites (dispatcher refusals, ability-strike prose, arrival/departure, ascension, admin/builder output, convert **on touch** — backlog "Output structuring ratchet".
- **`RefusalKind` evolution.** `RefusalKind` is a closed framework enum holding domain words (`NoShopkeeper`, `NotWearable`, `TargetProtected`) — a known layering smell, accepted while one vocabulary covers the converted commands. **Trigger:** when a command outside the ten converted so far (`kill`, `flee`, `buy`, `sell`, `list`, `wear`, `get`, `consider`, `rest`, `stand`) needs a new **kind**, or the enum passes about 20 values (reusing an existing kind, as `rest`/`stand` reuse `StateBlocked`, does not fire it) `Kind` becomes a namespaced string code (`"shopping.no-shopkeeper"`) owned by each module with constants on the module; today's names map 1:1 onto those codes, so the JSON wire form stays stable.
- **Configuration** — `Output:DefaultColor` (default `true`): initial `SupportsColor` for new telnet sessions. Set `false` to disable ANSI globally.

## Flows

- [Output journey (typed message → formatter → session write)](../../architecture/flows/flow-06-output-rendering.md) — enqueue, flush policy, atomic drain, formatter render, prompt append; includes batching and broadcast fan-out.

## Related

- [`../../design/output-standards.md`](../../design/output-standards.md) — **target standard** for what the player reads: voice, message archetypes, perspective, ordering, lexicon. Plans write expected output against it.
- [`../../architecture/03-events.md`](../../architecture/03-events.md) — handler priorities; `OutputFlushTickHandler` runs at priority 85.
- [`../../architecture/checklist.md`](../../architecture/checklist.md) — INV-2 (no core-tier domain read), INV-24 (contributor seam: `IPromptSource` as the core-owned domain port).
- [`../../roadmap/completed/slice-4-output-framework.md`](../../roadmap/completed/slice-4-output-framework.md) · [`../../roadmap/completed/output-batching.md`](../../roadmap/completed/output-batching.md) — as-built history and design decisions.
- **Commands** (not yet migrated) — `CommandDispatcher.DispatchAsync` owns the command-end flush; see [`../../reference/systems.md`](../../reference/systems.md) for the dispatcher row.
