# Flow 7 — Login journey

> [Back to flows index](README.md)

**Summary.** The `LoginFlow` Initiator (`Server/Sessions/LoginFlow.cs`) drives the interactive wizard that runs between TCP accept and the main I/O loop. It covers account registration or authentication, then character selection or creation, and ends with the character entering the world. Source: [`../../../docs/features/accounts/accounts.md`](../../features/accounts/accounts.md).

**Trigger.** `TelnetSession.RunAsync` after TCP accept (see [Flow 2](flow-02-player-connection.md) step 2).

```mermaid
sequenceDiagram
    participant Client
    participant LF as LoginFlow
    participant AccSys as IAccountSystem
    participant SE as SessionEntry
    participant PSys as IPersistenceSystem
    participant Bus as IEventBus
    participant TS as TelnetSession

    LF->>Client: banner + "new account?" prompt
    Client->>LF: yes / no

    alt registration path
        LF->>AccSys: UsernameExists / CreateAccountAsync
        LF->>SE: CreateCharacterAsync(account, name, newAccountUsername)
        SE->>AccSys: CreateCharacterAsync
        SE->>PSys: SaveEntityAsync(character) then SaveEntityAsync(account)
        SE->>Bus: AccountCreatedEvent, CharacterCreatedEvent
        LF-->>TS: LoginResult
    else authentication path
        LF->>AccSys: AuthenticateAsync (up to 3 attempts)
        alt character selection
            LF->>AccSys: GetCharacterList
            LF-->>TS: LoginResult
        else new character
            LF->>SE: CreateCharacterAsync(account, name, null)
            SE->>AccSys: CreateCharacterAsync
            SE->>PSys: SaveEntityAsync(character) then SaveEntityAsync(account)
            SE->>Bus: CharacterCreatedEvent
            LF-->>TS: LoginResult
        end
    end

    TS->>SE: EnterWorldAsync
    SE->>Bus: PlayerConnectedEvent
```

**Steps.**

1. **Banner.** `LoginFlow` writes the welcome banner via `IOutputWriter` and prompts for account status. Yes/y/login → authentication path; anything else → registration.
2. **Registration.** Validates username (3–20 chars, alphanumeric + underscore — `IAccountSystem.ValidateUsername`; case-insensitive uniqueness) and password (≥6 chars — `ValidatePassword`; not echoed, confirmed). Calls `IAccountSystem.CreateAccountAsync` → `AccountEntityId`. Falls through to character creation.
3. **Authentication.** Up to 3 rounds of username + password. `IAccountSystem.AuthenticateAsync` verifies via `IPasswordHasher` (PBKDF2-SHA256, constant-time). On success → character selection. On exhaustion → `null` return; session exits.
4. **Character selection.** `GetCharacterList(accountId)` returns the roster. Player picks a number (or `new`) subject to `Account:MaxCharactersPerAccount` (default 5). Picking an existing character returns `LoginResult` immediately.
5. **Character creation.** Validates name (2–16 letters, globally unique — `IAccountSystem.ValidateCharacterName`, the same rule a playtest bot's name must pass). `SessionEntry.CreateCharacterAsync` then runs the creation tail: `IAccountSystem.CreateCharacterAsync` allocates the entity and attaches `CharacterComponent`, `LocationComponent`, `AttributesComponent`, `PoolsComponent`, `RespawnComponent`, `AbilitiesComponent`, `AspectAffinitiesComponent`, and `PersistentEntity`; `LocationComponent` (entity + blueprint id) and `RespawnComponent.RoomBlueprintId` are seeded from **one** read of the resolved `WorldConfiguration.StartingRoom` snapshot. After the starting abilities are learned, every pool is filled to its effective cap (`IAttributeSystem.RestoreAllToFraction(…, 1.0)`), so a passive max bonus starts full. (A returning character's pools load as stored — there is no load-time clamp; a current above the base max is legitimate when a persistent `<Pool>Max` source covers it.) `SessionEntry` saves character-first, then account (INV-22 category 1, crash-safety ordering), then publishes `AccountCreatedEvent` (registration only) and `CharacterCreatedEvent`. Returns `LoginResult`.
6. **World entry.** `TelnetSession` sets `PlayerEntityId = characterEntityId`, then `SessionEntry.EnterWorldAsync` registers the session and publishes `PlayerConnectedEvent` ([Flow 2](flow-02-player-connection.md)). `PlayerSessionHandler` attaches transient `PlayerComponent`, broadcasts arrival and sends the room description. Main I/O loop starts.

**Cross-references.**
- [`Server/Sessions/LoginFlow.cs`](../../../Server/Sessions/LoginFlow.cs) · [`Server/Sessions/TelnetSession.cs`](../../../Server/Sessions/TelnetSession.cs) · [`Core/Modules/Session/SessionEntry.cs`](../../../Core/Modules/Session/SessionEntry.cs)
- [`Core/Modules/Account/Systems/IAccountSystem.cs`](../../../Core/Modules/Account/Systems/IAccountSystem.cs) · [`Core/Sessions/ISessionManager.cs`](../../../Core/Sessions/ISessionManager.cs)
- [`../../features/accounts/accounts.md`](../../features/accounts/accounts.md) — holistic feature view and session lifecycle
- [`../../features/accounts/login-flow.md`](../../features/accounts/login-flow.md) — `LoginFlow` design doc
