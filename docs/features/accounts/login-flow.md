# Login Flow

> `LoginFlow` — the session-layer Initiator that drives the interactive wizard between TCP accept and the main game I/O loop. **Authoring checkpoint:** slice 5. Living document.

## What it is / does

`LoginFlow` is a **session-layer Initiator** (`Server/Sessions/LoginFlow.cs`). It is transport-coupled — it reads raw lines and never echoes passwords — so it lives in `Server/Sessions/`, not `Core/`. The transport-agnostic domain logic (create account, authenticate, character roster, entity allocation) lives in `IAccountSystem`. If a SignalR session replaces telnet, only `LoginFlow` is rewritten; `IAccountSystem` is unchanged.

`LoginFlow` keeps only the transport-bound wizard: banner, prompts, attempt limits, roster rendering and password confirmation. Validation rules live on `IAccountSystem`; the creation tail (save character, save account, publish `AccountCreatedEvent` + `CharacterCreatedEvent`) and world entry live on the transport-neutral `SessionEntry` (`Core/Modules/Session/`), which playtest bots also use, so a bot exercises exactly the creation → arrival code a telnet player does.

## How it works

### Construction

`LoginFlow` is constructed by `TelnetSession` with the raw `StreamReader` (so it can read lines before the session is registered) and `IOutputWriterFactory` (so prompts are rendered through the formatter pipeline). It receives `IAccountSystem`, `ISessionEntry`, `IGameLoop` and `IPasswordHasher`; it holds no event bus or persistence reference.

### Off the game loop

`LoginFlow` reads lines, writes prompts and hashes passwords off the game loop, and posts only the steps that read or change the world. A client sitting at a prompt, or a password being hashed, delays nobody. Character creation is one item (name check, slot check on a fresh roster, creation), so two logins cannot both win a name or the last slot.

### Banner

Writes `"Welcome to Hedron.\nDo you have an existing account? (yes/no)"` via `IOutputWriter`. Any yes/y/login answer → authentication path; anything else → registration path.

### Registration path

Prompts for username; validates via `IAccountSystem.ValidateUsername` (3–20 chars, alphanumeric + underscore); calls `UsernameExists` and rejects if taken. Prompts for password (`ValidatePassword`: ≥6 chars, not echoed) with confirmation. Hashes the password, then calls `IAccountSystem.TryCreateAccount` → returns `AccountEntityId`. If the name was taken during the password step, the taken-name refusal is shown and the username prompt returns. `AccountCreatedEvent` is **deferred** until after both entities are saved (step below). Falls through to character creation.

### Authentication path

Up to `MaxLoginAttempts` (3) rounds of username + password (not echoed). Calls `IAccountSystem.FindCredentials`, then `IPasswordHasher.Verify`. On success → character selection. On exhaustion → writes rejection and returns `null` (session exits without entering the I/O loop).

### Character selection

Calls `GetCharacterList(accountId)`. If empty → falls through to character creation. Otherwise renders a numbered roster + "new" option. Validates input; enforces `Account:MaxCharactersPerAccount` (default 5). Picking a number returns `LoginResult` immediately.

### Character creation

Prompts for a name; validates via `IAccountSystem.ValidateCharacterName` (2–16 letters only, globally unique). If the name is refused, the prompt repeats; if the account reached its character limit meanwhile, the limit line is followed by the refreshed roster. Otherwise calls `ISessionEntry.CreateCharacterAsync(accountId, name, newAccountUsername)` — the transport-neutral creation tail, which `IAccountSystem.CreateCharacterAsync` allocates the character entity for (see [account-system.md](account-system.md) for the full component list), then:

1. `IPersistenceSystem.SaveEntityAsync(characterEntityId)` — character saved first.
2. `IPersistenceSystem.SaveEntityAsync(accountEntityId)` — account saved second.

Crash-safety ordering: an orphaned character file is recoverable; a dangling account pointer to a missing character is not.

3. If registration path: `IEventBus.Publish(AccountCreatedEvent { AccountEntityId, Username })`.
4. Always: `IEventBus.Publish(CharacterCreatedEvent { CharacterEntityId, AccountEntityId, CharacterName })`.
5. Returns `LoginResult(CharacterEntityId, AccountEntityId, CharacterName)`.

### Back in `TelnetSession`

On non-null `LoginResult`: sets `PlayerEntityId = characterEntityId`, then `SessionEntry.EnterWorldAsync` registers the session and publishes `PlayerConnectedEvent { PlayerEntityId, Name, AccountEntityId }`. `PlayerSessionHandler` attaches transient `PlayerComponent`, broadcasts arrival and sends the room description. The main I/O loop starts.

On `null` return (aborted login): no leave step is posted, because no character was bound.

## Interface

- [`LoginFlow.cs`](../../../Server/Sessions/LoginFlow.cs) — the full state machine; not an interface (transport-coupled; not injected).
- [`TelnetSession.cs`](../../../Server/Sessions/TelnetSession.cs) — the caller; sets `PlayerEntityId` and calls `SessionEntry.EnterWorldAsync` after `LoginFlow` returns.
- [`SessionEntry.cs`](../../../Core/Modules/Session/SessionEntry.cs) — the transport-neutral creation tail and world entry/exit.

## Related

- [`accounts.md`](accounts.md) — holistic feature view and session lifecycle.
- [`account-system.md`](account-system.md) — `IAccountSystem`, `CharacterHydrationHandler`, the entity and component model.
- [`../../roadmap/completed/slice-5-account-character-creation.md`](../../roadmap/completed/slice-5-account-character-creation.md) — as-built history including spec-review provenance and the `PlayerComponent` attachment ownership clarification.
