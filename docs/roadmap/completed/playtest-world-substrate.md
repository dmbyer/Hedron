# Playtest PT-1 — Playtest world substrate (completed)

> Implemented on branch `claude/b3-roadmap-priority-806a8b`, 2026-12-13 (commits b1eddd9, 60599ea, 8233816, c4b47e3, 9ad097a). Living docs: [`features/playtest/playtest.md`](../../features/playtest/playtest.md) · [`playtest-world.md`](../../features/playtest/playtest-world.md) · [Flow 34](../../architecture/flows/flow-34-playtest-world.md). Program: [`playtest-automation-program.md`](../../implementation-plans/playtest-automation-program.md) (covers R2–R6, R27–R28).

## Outcome

The real engine now boots as many isolated, headless, seeded worlds in one process, played only through the player command path. A test (and, from PT-2, the `playtest` CLI) creates a world from a scratch copy of any content directory, adds bots that enter exactly as telnet players do, steps game time deterministically, and reads each bot's output as structured JSON. The bot-critical narration and refusals are typed messages whose telnet rendering is byte-identical to the old prose, and agents may now launch playtest runs and sweeps (with humans deciding every change a finding implies).

## Behavior digest

*As specified (present truth: the feature docs and Flow 34).*

- **Preconditions:** the program brief settled; all 73 gameplay subscriptions in `Program.cs` `Main`; `CompositionRoot.Register` pure DI except `EcsManager.SetWorld`; `AccountSystem` already on `IClock`; `TemplateRegistry.AllBlueprintIds()` and `WorldContentLoader` enumeration in hash/filesystem order; dev-world-foundation shipped.
- **Postconditions:**
  1. `Program.cs` has no `Subscribe`; `CompositionRoot.SubscribeGameplayHandlers` subscribes every registered handler.
  2. A world's bus holds the same `(event, handler, priority)` set as the live composition.
  3. No mutable static in `Core`/`Server`; `EcsManager` deleted; reviewed allowlist for immutable `static readonly`.
  4. `AllBlueprintIds()` and content-file loading are ordinal.
  5. `IAccountSystem` owns name/password rules, shared by `LoginFlow` and bots; an invalid bot name is an `ArgumentException` before any entity.
  6. `SessionEntry` create/enter/leave ordering (save character → account; register before `PlayerConnectedEvent`; disconnect before unregister).
  7–8. Scratch content copy (source untouched; deleted on dispose unless kept); unique in-memory DB, no file at the base DB path.
  9. Bots enter through `SessionEntry` on a `BotSession` (`playtest`, deterministic ids), landing in the starting room.
  10. One step: dispatch ≤ N lines per bot → advance clock by the interval → publish the tick (faults caught, counted) → stamp output.
  11. Setup via a privileged setup session; bots are never privileged.
  12. Same seed + script → identical logs; different seed differs; concurrent = sequential.
  13. Concurrent entry into one world throws.
  14. Agent formatter shape; no `*EntityId` property; unserializable → `{type, category, error}`; telnet stays the fallback.
  15. Every converted site emits its typed message to the same audience with unchanged `Text`; telnet byte-identical.
  16. R28 log scopes; the R27 rule in `design/balance.md`, cited by `balance-tuning`, with a superseded pointer on the 2026-07-17 record.
- **Main flow:** compose (scratch copy, overlay, composer) → boot (Register + overrides + bootstraps, subscribe, construct-all-then-start) → bot entry → optional setup → enqueue → step → drain → dispose. See Flow 34.

## Shipped pieces

| Surface | Location |
|---|---|
| `CompositionRoot.SubscribeGameplayHandlers`, `AddWorldBootstrapHostedServices` | `Server/CompositionRoot.Subscriptions.cs`, `Server/CompositionRoot.cs` |
| `SessionEntry` / `ISessionEntry` (transport-neutral create/enter/leave) | `Core/Modules/Session/` |
| `IAccountSystem` validators (username, password, character name) | `Core/Modules/Account/Systems/` |
| `EventBus.GetSubscriptions()` (inspection) | `Core/Events/` |
| `EcsManager` removed; `AttributeSystem` defaults per instance; ordinal `AllBlueprintIds()` / content loading | `Core/` |
| `SteppedClock` | `Core/Systems/SteppedClock.cs` |
| `PlaytestWorld`, `PlaytestWorldFactory`, `PlaytestWorldOptions`, `PlaytestTickDriver`, `BotSession`, `IPlaytestEngineComposer`, records (`BotId`, `Observation`, `BotStatus`) | `Core/Modules/Playtest/` |
| `PlaytestEngineComposer` | `Server/Playtest/PlaytestEngineComposer.cs` |
| `AgentOutputFormatter` (`playtest` transport); `RoomDescriptionMessage.RoomEntityId` `[JsonIgnore]` | `Core/Output/` |
| `NarrationMessage` + `NarrationPerspective`, `CommandRefusalMessage` + `RefusalKind`, telnet `NarrationMessage` case | `Core/Output/` |
| `CombatNarrationMessage`, `DeathNarrationMessage`, `ProgressionNarrationMessage`, `ConsiderNarrationMessage`, `CurrencyAwardedMessage`, `ShopTransactionMessage`, `ShopListingMessage`, `ItemNarrationMessage` (~61 converted sites, 24 typed refusals) | `Core/Modules/{Combat,Death,Progression,Economy,Shopping,Items}/` |
| R27 "Agent autonomy" | `docs/design/balance.md`, `balance-tuning` skill |

## Tests shipped

All plan rows T1–T34 present; `dotnet test` green at **2433/2433**, build 0 warnings (INV-25).

- **Guards:** no `Subscribe` in `Program.cs` (T1); every registered handler subscribed (T2); `No_mutable_static_state_in_engine_assemblies` with reviewed allowlist (T4); host composition and DI smoke extended (T9, T10a/b); playtest bus = live bus (T18); every `IOutputMessage` serializes for agents with no `*EntityId` (T21); simulation guard retargeted (T30).
- **System-unit:** `EventBus.GetSubscriptions` (T3), ordinal templates (T5), account validators (T6), `SteppedClock` (T11), agent formatter (T20), formatter registry order (T22), `BotSession` (T23), tick-fault resilience (T33), telnet narration parity for every `NarrationMessage` type with a coverage check (T26).
- **Handler / initiator:** `SessionEntry` create/enter/leave ordering (T7, T8); **on-touch characterization** — new `CombatHandlerTests`, `DeathNarrationHandlerTests`, `ShopInteractionHandlerTests`, `ItemInteractionHandlerTests` (item + equipment), `CurrencyAwardNarrationHandlerTests`, extended `ProgressionNarrationHandlerTests` (T27); `ConsiderCommandTests` retargeted (T34).
- **Flow (playtest worlds):** entry and invalid names (T12, T32), stepping and respawn in stepped time (T13), scratch isolation (T14), setup and privilege (T15, plus the setup-name rule), determinism and concurrent isolation (T16, T17), in-memory persistence (T19), confinement (T24), dev-world boot smoke (T25), all 24 refusal sites table-driven (T28a), bot JSON observations for kill/list/buy/wear/get/consider (T28b), ordinal content loading (T31).
- **Harness:** `RecordingBroadcastSystem.RoomAudiences` (audience filters), `NarrationAssert`, playtest helpers (`PlaytestFixtureContent`, `CapturingEngineComposer`, `PlaytestHarness`). The capturing composer is the deliberate test-only inspection seam (R4 forbids state on the world API).
- **Manual:** DevWorld telnet smoke — refusals, list/buy/sell/wear, consider, a full kill (engaged/hit/miss/slain, currency, progression lines) render with unchanged text.

## Decisions

- **Full per-world container, not a hand-built sandbox.** A content-booting world needs the whole graph; hand-building it would be the second copy INV-19 forbids. Hence the two extractions first (subscriptions, session entry), so live host and playtest worlds share one definition.
- **Composition seam in Core, implementation in Server.** `IPlaytestEngineComposer` passes only abstractions; Core takes no Hosting/DI-container package. Boot constructs every hosted service before starting any, mirroring the generic host.
- **No process-global state.** `EcsManager` deleted (no production reader; two containers would race on it); mutable statics forbidden by guard; the one mutable static found at refresh (`AttributeSystem` defaults) fixed rather than allowlisted.
- **Determinism inputs pinned:** seeded `IRandom`, `SteppedClock`, ordinal template/content enumeration, index-derived session ids.
- **Single writer + re-entrancy guard** instead of locks: a world is confined; parallelism is across worlds (INV-31).
- **Setup through a privileged session dispatching ordinary admin verbs** (R6), not a state API — bots never privileged.
- **Perception = telnet perception (R4).** Agent JSON carries a message's public properties; entity ids are `[JsonIgnore]`, guarded by reflection. `NarrationMessage.Text` stays canonical prose, so telnet parity holds by construction and LLM personas still read words.
- **Output structuring ratchet.** Only the bot-critical set converted (derived from Phase 5 A1–A8); the ~170 remaining `PlainMessage` sites convert on touch. `AbilityStrikeHandler` excluded; `consider` converts its label sites only (user, 2026-12-13).
- **`RefusalKind` is a closed framework enum with domain words** — an accepted smell, with a stated trigger (a module outside the seven commands needs one, or ~20 values) to move to module-owned namespaced codes with a stable wire form.
- **Combat audience quirk preserved byte-for-byte** (miss to whole room; mob hit to all but the mob), pinned by T27, fix scheduled before PT-3.
- **R27:** agents may launch playtest runs and sweeps and report; humans decide every resulting change.
- **R28:** transport tag + per-world log scope now; the account-level automation marker deferred to when bots touch a live server.

## Deviations / Follow-ups

- `ShopTransactionMessage.Price`/`Currency` are **nullable**, set only on the actor's line (the others line does not show the price — R4), versus the plan's non-null fields.
- T28(b)'s kill leg asserts the hit's `damage` fact instead of `progressionNarration xpAwarded`: the fixture rat is trivial for a fresh character, so anti-grind awards no XP. The xpAwarded line is pinned at the handler (T27). The `sell:Declined` refusal row empties the keeper's till through the inspection seam.
- T13 asserts respawn on the fixture's found-item rule (pickup → vacancy → respawn after the delay in stepped time), as noted in the plan.
- Code review (approve with nits) added: setup-name validation, engine disposal on construction failure, catalog/link fixes. Diagram-level mentions of the second tick publisher / `playtest` leg live in Flow 34 rather than flows 16/06 mermaid.
- **Backlog parked:** account-level automation marker; builder-verb id minting through `IRandom` (before PT-4); **combat round-narration audience fix (before PT-3)**; output structuring ratchet. Pre-existing `WearCommand`/`RemoveCommand` `SaveEntityAsync` debt untouched.
- **Unlocks:** PT-2 ([`playtest-run-mode`](playtest-run-mode.md) — recorder, grader, scenarios, CLI, `AddPlaytestModule`).
- **Checklist amended after review (user decision, 2026-12-13):** INV-12 restated as "one world model per composition; no process-global world" (many isolated worlds per process, no mutable static); new **INV-32** (agent perception = player perception; `NarrationMessage` telnet parity and the ratchet).
