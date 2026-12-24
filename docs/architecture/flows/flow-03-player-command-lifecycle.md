# Flow 3 — Command journey

> [Back to flows index](README.md)

**Summary.** A line of input arrives on a session's read stream; the dispatcher runs a three-phase verb lookup (exact → prefix → ability-verb fallback), checks the incapacitation gate, checks authorization, parses arguments, invokes `ICommand.ExecuteAsync`, publishes `CommandExecutedEvent`, and flushes the session buffer — all inside a `try/finally` so output always reaches the client.

**Trigger.** A line of input arrives on a session's read stream.

**Source:** [`../../features/commands/commands.md`](../../features/commands/commands.md)

```mermaid
sequenceDiagram
    participant Client
    participant Sess as TelnetSession
    participant Loop as GameLoop
    participant CD as CommandDispatcher
    participant ESS as IEntityStateService
    participant Auth as IAuthorizationChecker
    participant Cmd as ICommand impl
    participant Bus as IEventBus
    participant Buf as ISessionOutputBuffer

    Client->>Sess: input line
    Sess->>Loop: post "command {verb}" (awaited)
    Loop->>CD: DispatchAsync(session, input)
    Note over CD,Buf: try { ... } finally { output.FlushAsync() }
    CD->>CD: phase 1 exact / phase 2 prefix / phase 3 ability-verb
    alt no match
        CD->>Buf: unknown-command or ambiguity message [enqueue]
        CD->>Bus: CommandExecutedEvent(ParseFailed)
    else matched
        CD->>ESS: incapacitation gate
        alt blocked
            CD->>Buf: incapacitation rejection [enqueue]
            CD->>Bus: CommandExecutedEvent(Refused)
        else clear
            CD->>Auth: RequiredPrivileges loop
            alt unauthorized
                CD->>Buf: authorization rejection [enqueue]
                CD->>Bus: CommandExecutedEvent(Unauthorized)
            else authorized
                CD->>CD: ICommandArgumentParser.Parse
                alt parse failed
                    CD->>Buf: reason + help hint [enqueue]
                    CD->>Bus: CommandExecutedEvent(ParseFailed)
                else parsed
                    CD->>Cmd: ExecuteAsync(CommandContext)
                    Cmd->>Buf: WriteAsync(IOutputMessage) [enqueue]
                    alt command threw
                        CD->>Buf: generic error [enqueue]
                        CD->>Bus: CommandExecutedEvent(Threw)
                    else refused via RefuseAsync (sink marked)
                        CD->>Bus: CommandExecutedEvent(Rejected)
                    else ran
                        CD->>Bus: CommandExecutedEvent(Success)
                    end
                end
            end
        end
    end
    CD->>Buf: FlushAsync() [finally — drain + prompt]
    Buf->>Sess: formatted messages + PromptMessage
    Sess-->>Client: writer task drains the outgoing queue
```

**Steps.**

1. `TelnetSession` reads a line, posts `CommandDispatcher.DispatchAsync(session, input)` to the game loop and awaits it before reading the next, so a session has at most one command outstanding and its commands run in typed order. Steps 2–9 run inside that item.
2. The dispatcher obtains an `IOutputWriter` via `IOutputWriterFactory.Create(session)`. The entire dispatch body runs inside `try { ... } finally { await output.FlushAsync() }`.
3. **Three-phase verb lookup.** Phase 1: exact match (name + aliases). Phase 2 on miss: prefix resolution across `Partial`-mode commands sorted A–Z. Phase 3 on miss: `IAbilityVerbResolver.TryResolve` for bare skill verbs. Unknown or ambiguous → enqueue error, publish `CommandExecutedEvent(ParseFailed)`, return.
4. **Incapacitation gate.** `IEntityStateService.IsInState(Incapacitated)`. Blocked + `!UsableWhileIncapacitated` → rejection, `CommandExecutedEvent(Refused)`, return.
5. **Privilege gate.** `IAuthorizationChecker.IsSatisfied` per `RequiredPrivileges` entry. Any failure → rejection, `CommandExecutedEvent(Unauthorized)`, return.
6. **Argument parse.** `ICommandArgumentParser.Parse(schema, rawTail, resolverContext)`. An entity-target argument binds a `TargetSpec` through `TargetSpec.Parse` (`2.rat` → ordinal 2, keyword `rat`) — syntax only, no resolver, so it can never fail as ambiguous; `IArgumentResolver` runs only for non-entity names (a spell). Failure → reason + `"Type 'help <verb>'"`, `CommandExecutedEvent(ParseFailed)`, return.
   - **Target resolution (inside step 7).** The command resolves its `TargetSpec` through its domain finder with the invoker as observer: finder → the observer's ordered, perceived, stacked view → `OrdinalSelector` over the view's expanded order → the command's own eligibility check through its domain system. An ineligible pick is refused (`CommandRefusalMessage`), never skipped to the next match; a miss (including `0.rat` or an ordinal past the last match) gets the command's usual not-found text. [Targeting](../../features/commands/command-framework.md#targeting).
7. **Execute.** `command.ExecuteAsync(CommandContext)`. Output enqueues in the session buffer. A command refusing the request writes its typed `CommandRefusalMessage` through `CommandContext.RefuseAsync`, which also marks the dispatch's own `CommandOutcomeSink`. Uncaught exceptions are caught, logged with stack trace, a generic `PlainMessage` is enqueued, and `CommandExecutedEvent(Threw)` is published.
8. **Publish.** `CommandExecutedEvent(outcome, canonicalVerb)` after `ExecuteAsync` returns: `Success`, or `Rejected` when the sink was marked.
9. **Flush (`finally`).** `output.FlushAsync()` drains the buffer, formats and sends each message via `session.SendLineAsync`, then appends one `PromptMessage` from `IPromptSource`.
10. **Socket write.** `SendLineAsync` only enqueues on the session's bounded outgoing queue (1,024 lines). The session's writer task does the socket write, off the loop. A full queue disconnects the client through the normal leave path.

**Cross-references.**
- [`Core/Commands/CommandDispatcher.cs`](../../../Core/Commands/CommandDispatcher.cs) · [`Core/Commands/ICommand.cs`](../../../Core/Commands/ICommand.cs)
- [`Core/Commands/Authorization/IAuthorizationChecker.cs`](../../../Core/Commands/Authorization/IAuthorizationChecker.cs) · [`Core/Commands/CommandArgumentParser.cs`](../../../Core/Commands/CommandArgumentParser.cs)
- [`Core/Commands/Events/CommandExecutedEvent.cs`](../../../Core/Commands/Events/CommandExecutedEvent.cs) · [`Core/Commands/CommandOutcome.cs`](../../../Core/Commands/CommandOutcome.cs)
- [`features/commands/command-framework.md`](../../features/commands/command-framework.md) — full command framework design
- [`features/output/output-framework.md`](../../features/output/output-framework.md) — output framework and buffer model
- [`../reference/handlers.md`](../../reference/handlers.md) — handler priority tiers
