# Command Framework

> The dispatcher-backed pipeline that turns a raw input line into a typed `CommandContext`, enforces the structural privilege gate, resolves and parses arguments, invokes the matching `ICommand`, and publishes a `CommandExecutedEvent` for every outcome. **Authoring checkpoint:** slice 3 (command framework); slice 3a (prefix matching, `IVerbRegistry`, argument resolver wiring). Living document.

## What it is / does

The command framework sits **between the session transport and the domain layer**. A raw input line in → a resolved, authorized, argument-parsed command execution out. No command body ever calls `session.SendLineAsync` or branches on verb strings — INV-11.

```
TelnetSession.ReadLine()
    ↓  raw input string
CommandDispatcher.DispatchAsync(session, input)
    ↓  IOutputWriterFactory.Create(session)  [try { ... } finally { output.FlushAsync() }]
    ↓  trim + split → verb, rawTail
Phase 1: exact lookup (_byVerb by name + alias)
Phase 2: prefix resolution (Partial-mode commands, A–Z sort)
Phase 3: IAbilityVerbResolver.TryResolve (bare skill verbs, fallback only)
    ↓  IEntityStateService: incapacitation gate
    ↓  IAuthorizationChecker: RequiredPrivileges loop
    ↓  ICommandArgumentParser.Parse(schema, rawTail, resolverContext)
    ↓  ICommand.ExecuteAsync(CommandContext)
    ↓  IEventBus.Publish(CommandExecutedEvent)
    ↓  finally: output.FlushAsync() → session buffer drain + prompt
```

## How it works

### ICommand shape

Every player-facing verb is an `ICommand`. The interface requires: `Name`, `Aliases`, `Category` (`Player | Admin | System`), `ShortDescription`, `LongDescription`, `Usage`, `RequiredPrivileges` (empty = public), `ArgumentSchema`, `MatchingMode` (`Partial | Full`), and `Task ExecuteAsync(CommandContext)`.

See [`Core/Commands/ICommand.cs`](../../../Core/Commands/ICommand.cs).

`CommandContext` carries `ISession`, `InvokerEntityId`, `ParsedArguments`, `IOutputWriter`, and `IServiceProvider`. Read typed args via `context.Args.Get<T>(name)`; write output via `context.Output.WriteAsync(IOutputMessage)`. `Services` is an escape hatch — prefer constructor injection.

See [`Core/Commands/CommandContext.cs`](../../../Core/Commands/CommandContext.cs).

### Verb resolution (three-phase lookup)

| Phase | Condition | Action |
|---|---|---|
| 1 — Exact | Primary name or declared alias in `_byVerb` | Dispatch; static aliases (`d` → `down`) always win here |
| 2 — Prefix | Phase 1 missed; `MatchingMode == Partial`; `Name.StartsWith(verb)` | Zero → unknown-command error; 2+ → ambiguity error listing all matches; 1 → dispatch |
| 3 — Ability verb | Both phase 1 and 2 missed; `IAbilityVerbResolver.TryResolve` | Routes to `SkillInvocationCommand` (not an `ICommand`; not enumerable by `help`/`commands`) |

`CommandMatchingMode.Partial` — prefix resolution enabled; use for player commands. `CommandMatchingMode.Full` — exact match required; default for admin commands where misfiring a prefix is dangerous.

`IVerbRegistry` (implemented by `CommandDispatcher`) exposes the read-only command namespace for `HelpCommand` and future tab-completion without coupling to dispatcher internals.

See [`Core/Commands/IVerbRegistry.cs`](../../../Core/Commands/IVerbRegistry.cs) · [`Core/Commands/CommandDispatcher.cs`](../../../Core/Commands/CommandDispatcher.cs).

### Argument schema

Each command declares a `CommandArgumentSchema`: an ordered list of `CommandArgument(name, type, kind, required, description)`.

| `CommandArgumentKind` | Meaning |
|---|---|
| `Token` | One whitespace-delimited token (or double-quoted group) |
| `RestOfLine` | Everything from current position to end-of-line |
| `Quantified` | Leading count + token (deferred; not used in slice 3) |

Type coercion supports `string`, `int`, `uint`, any `enum`, and `TargetSpec`. Enum coercion uses prefix matching (`n` → `North`). A `TargetSpec` argument (a `Token` or a `RestOfLine`) binds the typed target syntax — `2.rat` → ordinal 2, keyword `rat` — with an opening double quote read up to its closing one, and never runs a resolver; see [Targeting](#targeting). `Token string` arguments that declare a non-null `IArgumentResolver` have prefix matching applied against the candidate list; that path is for **non-entity names only** (today `KnownSpellResolver`). No-arg commands use `CommandArgumentSchema.Empty`.

See [`Core/Commands/CommandArgumentParser.cs`](../../../Core/Commands/CommandArgumentParser.cs) · [`Core/Commands/CommandArgumentSchema.cs`](../../../Core/Commands/CommandArgumentSchema.cs).

### Resolver model (non-entity names)

`IArgumentResolver` resolves a **name that is not an entity in the world** — a spell (`KnownSpellResolver`). Entity targets never use it: they are `TargetSpec` arguments resolved by the command ([Targeting](#targeting)), and `TargetingGuardTests` fails on any other resolver.

`IArgumentResolver.GetCandidates(context)` returns `IReadOnlyList<ResolvedCandidate>?` where each `ResolvedCandidate(string MatchString, string CanonicalValue)` allows keyword aliases to map to a canonical value. The parser deduplicates by `CanonicalValue` after prefix matching so multiple keyword aliases for the same entity do not produce false ambiguity.

`CommandArgumentResolverContext` carries `ISession`, `InvokerEntityId`, `IServiceProvider`. It is constructed inside the parser before `CommandContext` exists, so resolvers fetch room/inventory context via `IServiceProvider`.

See [`Core/Commands/IArgumentResolver.cs`](../../../Core/Commands/IArgumentResolver.cs).

### Targeting

How a command finds the entity a player names (`kill rat`, `get 2.sword`, `look 3.rat`). Shipped by the ordinal-targeting slice; record: [completed/ordinal-targeting.md](../../roadmap/completed/ordinal-targeting.md). Player help: `help targeting`.

**Three questions, three homes.**

| Question | Owner | Shared across commands? |
|---|---|---|
| **Syntax** — what did the player type? (`2.sword` → ordinal 2, keyword `sword`) | the parser, binding a `TargetSpec(Keyword, Ordinal)` | yes — one grammar |
| **Perception + order** — what can *this observer* see in this place, in what order, stacked how? | each domain's ordered view, through the shared `OrdinalSelector` and `EntityStacker` (`Core/Systems/Selection/`) | yes — the same view feeds the listing *and* the ordinal |
| **Eligibility** — will *this command* accept the picked entity? (untargetable, not wearable, unaffordable…) | the command, calling its domain system | no — per command, per domain |

**The parser owns syntax only; commands own semantics.** `TargetSpec.Parse` reads a leading run of digits and a dot as the ordinal (`2.rat`); anything else is a keyword with ordinal 1. It cannot fail as "ambiguous": a bare keyword means the first match. `0.rat`, an ordinal past the last match, and an empty keyword (`2.`) are ordinary misses that get the command's existing not-found text. Each command resolves its targets through its domain finder — `IItemSystem.TryFindItemInRoom/InInventory`, `IEquipmentSystem.TryFindEquippedItem`, `IRoomContentsSystem.TryFindMob/Player/Item`, `IShopSystem.TryFindStockItem`, `ILookSystem.TryFindTarget` — passing the invoker as the observer. That keeps multi-argument and dependent targets (`put 2.sword in 3.bag`, resolving the bag first) ordinary command code rather than parser machinery. Skill verbs bypass the schema and call the same `TargetSpec.Parse` on their raw tail.

**Ordinals index what the observer perceives, never what the command accepts.** A hidden entity takes no ordinal for an observer who can't see it (it isn't in their listing either). An ineligible entity still takes its ordinal and the command **refuses** it ("…is not something you can fight."), never silently skipping to the next match. So two commands over the same candidate set mean the same entity by the same ordinal (`kill 2.rat` and `consider 2.rat` both count room mobs), eligibility never renumbers anything, and an ordinal never leaks a hidden presence. Commands whose candidate sets differ can count differently: `look` counts players → mobs → room items → carried → worn, so `look 2.rat` and `kill 2.rat` agree only when no player matches `rat` ahead of the mobs. A command that searches several places concatenates their views in its search order and counts straight through (`power`: inventory → room items → room mobs).

**Listing and targeting read one ordered view.** Stacking reorders instances (rat#1, field rat#2, rat#3 lists as `(x2) a rat`, `a field rat`, so ordinals run 1, 3, 2). The listing and the finder both consume the same per-domain view and the selector counts its **expanded** instance order, so `2.rat` is always the second rat the player's own list shows. Stack key: `BlueprintId` + displayed name (a shop row also keys on price and shelf); players and blueprint-less entities never stack ([stack rule](../../design/output-standards.md#stacks-and-ordinals)).

**The order rule.** Room contents: entity id ascending (stable spawn order). Held collections (inventory, shop stock): their list order. Equipment: `WornSlot` enum order, the order the `equipment` readout uses; an item worn in several slots counts once, at its first slot. Each instance counts once however many of its words match.

**The match rule.** Typed text matches an entity when it is a case-insensitive prefix of its name or any keyword (a player's display name). Text of **several words** also matches when each typed word begins a word of the name or a keyword, so the name a list shows works without its article or in short: `kill field rat`, `2.field rat`, `wear hide boots` for "a pair of hide boots". Text that opens with `a`, `an` or `the` asks for the name as shown (`a rat` is not "a field rat"). A single word never matches on the name's inner words: `horn` would otherwise match "a horn-studded cap" and shift the ordinal of everything called `horn`; one-word targeting stays with the authored keywords. An entity target that ends its command is therefore `RestOfLine`; a `Token` would drop every word after the first (`buy leather cap` meaning the first `leather`).

**Finding a mob is not a combat rule.** Room lookup lives in the core-tier `IRoomContentsSystem`; combat keeps only the eligibility rule (`ICombatSystem.CanBeAttacked`). The shopkeeper `buy`/`sell`/`list` deal with is chosen by one shared rule, `IShopSystem.TryFindShopkeeper` (the first perceived `ShopComponent` mob in room-view order).

**Perception is state, never a per-view roll.** Every view passes each entity through one choke point, `IPerceptionSystem.CanPerceive(observer, entity)` — true for everything today. When stealth, darkness or invisibility arrive ([backlog](../../roadmap/backlog.md)), a skill check must set lasting state ("has noticed X") that the check reads, never roll on each `look`; otherwise the line a player read and the entity `2.rat` hits could differ between two commands.

**Guard.** `TargetingGuardTests` (architecture tier) fails on a `Player`-category (or `power`) `string` argument outside its (command, argument) allowlist of non-entity names, on a final entity target that isn't `RestOfLine`, on a `TryFind*` finder that takes a raw `string`, and on any `IArgumentResolver` other than the non-entity ones.

### Privilege gate

`RequiredPrivileges` is a required interface member; empty list = public. The dispatcher iterates the list and calls `IAuthorizationChecker.IsSatisfied(req, session)` for each before invoking `ExecuteAsync`. Never put authorization checks inside a command body. Slice 3 ships one requirement type, `AdminRequirement` (delegates to `IAdminAuthorizer`). Future requirement types register new `IAuthorizationRequirement` implementations without touching the dispatcher.

See [`Core/Commands/Authorization/IAuthorizationChecker.cs`](../../../Core/Commands/Authorization/IAuthorizationChecker.cs) · [`Core/Commands/Authorization/IAuthorizationRequirement.cs`](../../../Core/Commands/Authorization/IAuthorizationRequirement.cs).

### Incapacitation gate

After verb resolution, the dispatcher calls `IEntityStateService.IsInState(session.PlayerEntityId, Incapacitated)`. If the player is incapacitated and `command.UsableWhileIncapacitated` is `false` (the default), the dispatch short-circuits with a rejection message and publishes `CommandExecutedEvent(Refused)`. Commands explicitly opting in (`help`, `commands`, `score`) bypass this gate. Incapacitation is a transient entity state, not a privilege — this gate lives in the dispatcher, not in `IAuthorizationChecker`.

### Audit event

`CommandExecutedEvent(InvokerEntityId, Verb, ArgsSummary, CommandOutcome)` is published on every dispatch path. <a id="command-outcomes"></a>The outcomes:

| Outcome | Meaning |
|---|---|
| `Success` | The command ran and did not refuse. |
| `ParseFailed` | Unknown or ambiguous verb, or the arguments did not parse; the command never ran. |
| `Unauthorized` | The invoker lacks the privilege; the command never ran. |
| `Threw` | The command threw; the dispatcher logged it and wrote a generic error. |
| `Refused` | The dispatcher's **incapacitation gate** stopped it; the command never ran. |
| `Rejected` | The command **ran and refused** the request, writing a typed `CommandRefusalMessage` through `context.RefuseAsync(...)` (any `RefusalKind`, `Declined` included). |

`RefuseAsync` writes the refusal and marks the dispatch's own `CommandOutcomeSink` (one per dispatch, carried on `CommandContext.OutcomeSink`); after `ExecuteAsync` returns the dispatcher publishes `Rejected` instead of `Success` when the sink is marked. A refusal still written with `Output.WriteAsync(new PlainMessage(...))` reports `Success` until it is converted (the output structuring ratchet). The playtest harness counts `Rejected` as a failed command. The `Verb` field always carries the **resolved canonical name** (e.g. `look`), never the raw typed prefix (`lo`). `CommandLoggingHandler` (priority 80, [`Core/Handlers/CommandLoggingHandler.cs`](../../../Core/Handlers/CommandLoggingHandler.cs)) writes one structured-log line per dispatch.

**Known gap:** `ArgsSummary` is truncated at 200 chars with no redaction. Tracked in [`../../roadmap/backlog.md`](../../roadmap/backlog.md) ("Command-arg log redaction").

See [`Core/Commands/Events/CommandExecutedEvent.cs`](../../../Core/Commands/Events/CommandExecutedEvent.cs) · [`Core/Commands/CommandOutcome.cs`](../../../Core/Commands/CommandOutcome.cs).

### AbilityInvocationPipeline

An **initiator-tier shared helper** called exclusively by `CastCommand` and `SkillInvocationCommand`. It handles target resolution (Self / explicit `TargetSpec` via `IRoomContentsSystem.TryFindMob` / in-combat opponent / `"whom?"` prompt), combat entry for offensive abilities, `IAbilitySystem.Activate`, event publication, and `ICombatSystem.ResolveAbilityStrike` for offensive abilities. Holds no domain logic — all decisions are delegated to systems.

See [`Core/Modules/Abilities/Commands/AbilityInvocationPipeline.cs`](../../../Core/Modules/Abilities/Commands/AbilityInvocationPipeline.cs).

## Dispatch table

| Step | Actor | Outcome path |
|---|---|---|
| Trim + split verb / rawTail | `CommandDispatcher` | Always |
| Phase 1 exact + Phase 2 prefix + Phase 3 ability verb | `CommandDispatcher` / `IAbilityVerbResolver` | On miss: unknown-command or ambiguity error → `CommandExecutedEvent(ParseFailed)` |
| Incapacitation gate | `IEntityStateService` | On blocked: rejection → `CommandExecutedEvent(Refused)` |
| Privilege gate | `IAuthorizationChecker` | On fail: rejection → `CommandExecutedEvent(Unauthorized)` |
| Argument parse | `ICommandArgumentParser` | On fail: reason + help hint → `CommandExecutedEvent(ParseFailed)` |
| Execute | `ICommand.ExecuteAsync(CommandContext)` | On exception: generic error logged → `CommandExecutedEvent(Threw)`; refused via `RefuseAsync` → `Rejected`; else `Success` |
| Flush | `output.FlushAsync()` (finally) | Always — drains buffer + appends one `PromptMessage` |

## File placement and registration

```
Core/Modules/<Feature>/Commands/<X>Command.cs   # feature-owned
Core/Commands/<X>Command.cs                     # cross-cutting (look, who, etc.)
```

```csharp
services.AddSingleton<ICommand, MyCommand>();
```

The dispatcher resolves all `IEnumerable<ICommand>` at construction and builds the verb map. Duplicate verbs throw at startup. Use the `add-command` skill (`.claude/skills/add-command/SKILL.md`) for step-by-step guidance.

## Related

- [`commands.md`](commands.md) — holistic feature view and player-facing surfaces.
- [`../../architecture/flows/flow-03-player-command-lifecycle.md`](../../architecture/flows/flow-03-player-command-lifecycle.md) — command journey: input → dispatch → resolve args → execute → output.
- [`../../reference/commands.md`](../../reference/commands.md) — living command catalog.
- [`systems.md`](../../reference/systems.md) — `ICommandDispatcher` and `IArgumentResolver` in the generated indexes.
- [`../../architecture/01-layers.md`](../../architecture/01-layers.md) — Initiators tier; why commands and the dispatcher may publish events.
- [`../../architecture/checklist.md`](../../architecture/checklist.md) — INV-8 through INV-11 govern the command tier.
- [`../../roadmap/completed/slice-3-command-framework.md`](../../roadmap/completed/slice-3-command-framework.md) · [`../../roadmap/completed/slice-3a-command-prefix-matching.md`](../../roadmap/completed/slice-3a-command-prefix-matching.md) — as-built history and design decisions.
