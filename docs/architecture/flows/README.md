# Canonical Flows

> Living catalog of end-to-end runtime flows in Hedron. The static architecture lives in [00-overview.md](../00-overview.md) through [05-configuration.md](../05-configuration.md); the inventory of components/systems/handlers lives under [`../reference/`](../../reference/). **This file traces what actually happens at runtime** — the dynamic call chains a developer or designer needs to understand "if I do X, what executes, and in what order?"
>
> **Update rule.** Every slice's PR must add or update the relevant flow file(s) to reflect the as-built code for any flow it introduces, modifies, or extends. CLAUDE.md ground rule 9 makes this a merge gate; the architecture-reviewer agent verifies the doc matches the diff.

---

## Index

| # | Flow | Trigger | Slice introduced |
|---|---|---|---|
| 1 | [Server startup](flow-01-server-startup.md) | `dotnet run --project Server` | Phase 2 (extended in slice 2; balance-standards composition added sim-1; content reload participants added help-topics) |
| 2 | [Player connection](flow-02-player-connection.md) | TCP client connects on the configured port | Phase 2 |
| 3 | [Command journey](flow-03-player-command-lifecycle.md) | Player sends a line of input | Phase 2 (replaced by slice 3 command framework; output leg updated in slice 4; prefix resolution added in slice 3a); source: [../../features/commands/commands.md](../../features/commands/commands.md) |
| 4 | [Persistence flush cycle](flow-04-persistence-flush-cycle.md) | `PersistenceFlushTimer` ticks, or shutdown | Phase 3 slice 1 |
| 5 | [Content reload](flow-05-content-reload.md) | Privileged session sends `reload` | Phase 3 slice 2 (gate moved to dispatcher in slice 3; content reload participants + diagnostics added help-topics) |
| 6 | [Output journey](flow-06-output-rendering.md) | A command/system writes a typed `IOutputMessage` | Phase 3 slice 4; source: [../../features/output/output.md](../../features/output/output.md) |
| 7 | [Login journey](flow-07-login-character-flow.md) | TCP client connects, new or returning player | Phase 3 slice 5; source: [../../features/accounts/accounts.md](../../features/accounts/accounts.md); extended combat-effective-scores |
| 8 | [Admin authoring journey (dig · mkitem · mkmob · mkarea · areaset · spawnrule · list · startroom)](flow-08-admin-room-creation.md) | Privileged session issues a builder verb | Phase 3 slices 5a, 6, 8, admin-area-authoring; startroom added dev-world-foundation; spawnrule + rule-authoring mk* added spawn-authoring; source: [../../features/admin-authoring/admin-authoring.md](../../features/admin-authoring/admin-authoring.md) |
| 9 | [Items journey (pickup · drop · inventory)](flow-09-item-pickup.md) | Player sends `get`/`drop`/`inventory` | Phase 3 slice 6; updated persistence reform Stage C; source: [../../features/items/items.md](../../features/items/items.md) |
| 13 | [Equipment journey (wear · remove)](flow-13-wear-item.md) | Player sends `wear`/`remove` | Phase 3 slice 7; source: [../../features/items/items.md](../../features/items/items.md); extended combat-effective-scores |
| 16 | [Heartbeat tick](flow-16-heartbeat-tick.md) | `PeriodicTimer` fires in `HeartbeatBackgroundService` | Phase 3 slice 9-b; extended combat-effective-scores |
| 17 | [Combat journey (judge the fight · initiation · round pulse · flee)](flow-17-kill-mob-combat-initiation.md) | Player sends `consider <mob>` (read-only pre-initiation leg) or `kill <mob>`; heartbeat drives rounds; `flee` exits | Phase 3 slice 9; `consider` leg added relative-power-consider; source: [../../features/combat/combat.md](../../features/combat/combat.md); extended combat-effective-scores |
| 20 | [Death & respawn journey (mob death · incapacitation · bleed-out · player death/respawn)](flow-20-mob-death-respawn.md) | Mob or player HP reaches zero | Phase 3 slices 9, 10; source: [../../features/combat/combat.md](../../features/combat/combat.md); extended combat-effective-scores |
| 21 | [Effects journey (apply · tick · expire)](flow-21-effect-tick.md) | An effect is applied, then ticked/expired on `HeartbeatTickEvent` | [effects](../../features/effects/effects.md) feature; extended combat-effective-scores |
| 24 | [Abilities journey (activation · bare-verb skill invocation · offensive-opens-combat)](flow-24-ability-activation.md) | Admin sends `useability`; player sends `cast`/skill verb; offensive ability opens combat | Phase 3 slices 11-a, 11-b; source: [../../features/abilities/abilities.md](../../features/abilities/abilities.md) |
| 29 | [Content-tooling journey (bulk generate · offline edit · world manifest · standards editing · conformance fitter · visual grid editor · help topics)](flow-29-bulk-content-generation.md) | `dotnet run --project Server -- generate --profile <path>` or designer edits in `Hedron.Web` | content-tooling platform (T1, T2; Standards page added sim-1; conformance fitter added sim-5; visual grid area editor added world-editor-grid; World page added dev-world-foundation; Help topics page added help-topics; item contribution ladder added power-contribution-budget; hunting ladder, mob-scale fitter, derived reference preview, calibration + Adopt and gear slot units added balance-calibration; playtest expectations added PT-2); source: [../../features/admin-authoring/admin-authoring.md](../../features/admin-authoring/admin-authoring.md) |
| 30 | [Shopping journey (list · buy · sell · buy-back; restock & expiry sweeps)](flow-30-shopping.md) | Player sends `list`/`buy`/`sell`; heartbeat drives restock + buy-back expiry | Phase 3 slice 12c; source: [../../features/economy/shop-system.md](../../features/economy/shop-system.md) |
| 31 | [Progression journey (XP award · challenge gating · threshold improve · contribute-on-read)](flow-31-progression-award.md) | `MobDiedEvent` (kill), `AbilityActivatedEvent` (ability use), `CombatRoundEvent` / `AbilityStrikeResolvedEvent` (damage taken) | Phase 3 slice prog-1; use-based rows progression-use-based-xp; challenge gating on effective power relative-power-consider; source: [../../features/progression/progression.md](../../features/progression/progression.md) |
| 32 | [Ascension journey (tier-up · unlock-record · baseline fold)](flow-32-ascension.md) | Privileged session issues `ascend` | Phase 3 slice prog-2; source: [../../features/progression/progression.md](../../features/progression/progression.md); extended combat-effective-scores |
| 33 | [Simulation run journey](flow-33-simulation-run.md) | `dotnet run --project Server -- simulate --scenario <path>` / `--calibrate` / `--all` **or** the Simulation page in `Hedron.Web` | Phase 3 slice sim-2; editor legs sim-3; source: [../../features/progression/power-budget-system.md](../../features/progression/power-budget-system.md); extended combat-effective-scores; calibration leg + hunting-ladder grading balance-calibration |
| 34 | [Playtest run journey (compose · boot · probe · setup · loop · stuck · record · grade · report · sweep)](flow-34-playtest-world.md) | `dotnet run --project Server -- playtest --scenario <path>` (tests: `PlaytestWorldFactory.CreateAsync`) | PT-1 playtest-world-substrate; run journey PT-2; stuck judging, findings and sweeps PT-3; death recovery and limit scoping with the acceptance golden; feature: [../../features/playtest/playtest.md](../../features/playtest/playtest.md) |

Flows that don't yet exist (mob wander tick, etc.) get added by the slice that introduces them.

---

## Adding a new flow

When a slice introduces a recurring runtime call chain (combat round, player death, item pickup, mob wander tick, save-on-mutation pulse, etc.), create a new file `flow-NN-<slug>.md` in this directory following the format of the existing files:

1. **Summary** (1–3 sentences)
2. **Trigger**
3. **Mermaid sequence diagram** — keep participants to ≤ 7 boxes; if the flow is too wide for that, you're describing two flows
4. **Steps** — numbered prose with file references
5. **Cross-references** — links to the relevant systems, handlers, and use cases

Then add a row to the index table above.

The implementation-planner agent surfaces flow additions as part of its workflow; the architecture-reviewer agent verifies the doc matches the diff. Drift between code and this file is a merge gate.
