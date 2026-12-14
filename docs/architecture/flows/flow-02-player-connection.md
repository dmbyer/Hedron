# Flow 2 — Player connection

> [Back to flows index](README.md). **Trigger:** inbound TCP connection on `Server:Port` (default 4000).

## Summary

`TelnetServer` accepts the connection and spawns a per-session task. The session delegates to `LoginFlow` (the interactive register/authenticate/character-select state machine — see [Flow 7](flow-07-login-character-flow.md)) and awaits a `LoginResult`. On success, it binds `PlayerEntityId` and calls `SessionEntry.EnterWorldAsync`, which registers the session and then publishes `PlayerConnectedEvent`; `PlayerSessionHandler` attaches `PlayerComponent`, announces arrival and sends the room description. Playtest bots (`BotSession`) enter and leave through the same `SessionEntry` calls ([flow-34](flow-34-playtest-world.md)). The session then enters its main I/O loop (see [Flow 3](flow-03-player-command-lifecycle.md)). On disconnect, `PlayerSessionHandler` records logout, saves the character entity immediately (without waiting for the flush cycle), removes `PlayerComponent`, and broadcasts departure. The character entity is not destroyed.

```mermaid
sequenceDiagram
    participant Client
    participant TS as TelnetServer
    participant Sess as TelnetSession
    participant LF as LoginFlow
    participant SE as SessionEntry
    participant Bus as IEventBus
    participant PSH as PlayerSessionHandler

    Client->>TS: TCP connect
    TS->>Sess: spawn session task
    Sess->>LF: RunAsync → LoginResult
    Sess->>SE: EnterWorldAsync (bind first)
    SE->>Bus: Register session, then Publish(PlayerConnectedEvent)
    Bus->>PSH: attach PlayerComponent + announce arrival + SendRoomDescriptionAsync
    loop main I/O loop
        Client->>Sess: input line → DispatchAsync (Flow 3)
    end
    Client--xSess: disconnect
    Sess->>SE: LeaveWorldAsync
    SE->>Bus: Publish(PlayerDisconnectedEvent), then unregister
    Bus->>PSH: RecordLogout + SaveEntityAsync + RemoveComponent + departure broadcast
```

## Steps

1. **Accept.** `TelnetServer` spawns a fire-and-forget `TelnetSession` task. `PlayerEntityId` is 0 until login completes; the command dispatcher guard prevents premature dispatch.
2. **Login.** `LoginFlow.RunAsync` drives the full interactive state machine and returns a `LoginResult` (or `null` on disconnect/timeout). See [Flow 7](flow-07-login-character-flow.md).
3. **Session bind.** On a valid result, the session sets `PlayerEntityId`, then calls `SessionEntry.EnterWorldAsync`: it registers the session with `SessionManager` **before** publishing `PlayerConnectedEvent` (so handlers can resolve it), then flushes the session's output.
4. **Arrival.** `PlayerSessionHandler` (priority `Domain`) attaches `PlayerComponent { DisplayName, Session }`, broadcasts the arrival message and sends the room description to the connecting player.
5. **I/O loop.** Each input line is forwarded to `CommandDispatcher.DispatchAsync`.
6. **Disconnect.** The session's `finally` calls `SessionEntry.LeaveWorldAsync`, which publishes `PlayerDisconnectedEvent` and then unregisters (a no-op if no character was bound). `PlayerSessionHandler` calls `IAccountSystem.RecordLogout`, immediately calls `IPersistenceSystem.SaveEntityAsync(characterEntityId)`, removes `PlayerComponent`, and broadcasts departure.

## Where to look

- [`Server/Sessions/TelnetServer.cs`](../../../Server/Sessions/TelnetServer.cs) · [`Server/Sessions/TelnetSession.cs`](../../../Server/Sessions/TelnetSession.cs) · [`Server/Sessions/LoginFlow.cs`](../../../Server/Sessions/LoginFlow.cs) · [`Core/Modules/Session/SessionEntry.cs`](../../../Core/Modules/Session/SessionEntry.cs)
- [`docs/reference/handlers.md`](../../reference/handlers.md) — `PlayerSessionHandler`
- [Flow 7](flow-07-login-character-flow.md) — login state machine · [Flow 3](flow-03-player-command-lifecycle.md) — command dispatch
- [`docs/features/accounts/accounts.md`](../../features/accounts/accounts.md) — accounts feature
