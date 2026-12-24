# Canonical Flows

> Living catalog of end-to-end runtime flows in Hedron. The static architecture lives in [00-overview.md](../00-overview.md) through [05-configuration.md](../05-configuration.md); the inventory of components/systems/handlers lives under [`../reference/`](../../reference/). **This file traces what actually happens at runtime** — the dynamic call chains a developer or designer needs to understand "if I do X, what executes, and in what order?"
>
> **Update rule.** Which flows are kept current, and when to add one, is [INV-17](../checklist.md).

---

## Index

| # | Flow | Trigger | Slice introduced |
|---|---|---|---|
| 1 | [Server startup](flow-01-server-startup.md) | `dotnet run --project Server` | Phase 2 (extended in slice 2; balance-standards composition added sim-1; content reload participants added help-topics) |
| 3 | [Command journey](flow-03-player-command-lifecycle.md) | Player sends a line of input | Phase 2 (replaced by slice 3 command framework; output leg updated in slice 4; prefix resolution added in slice 3a); source: [../../features/commands/commands.md](../../features/commands/commands.md) |
| 4 | [Persistence flush cycle](flow-04-persistence-flush-cycle.md) | `PersistenceFlushTimer` ticks, or shutdown | Phase 3 slice 1 |
| 5 | [Content reload](flow-05-content-reload.md) | Privileged session sends `reload` | Phase 3 slice 2 (gate moved to dispatcher in slice 3; content reload participants + diagnostics added help-topics) |
| 16 | [Heartbeat tick](flow-16-heartbeat-tick.md) | `PeriodicTimer` fires in `HeartbeatBackgroundService` | Phase 3 slice 9-b; extended combat-effective-scores |
| 17 | [Combat journey (judge the fight · initiation · round pulse · flee)](flow-17-kill-mob-combat-initiation.md) | Player sends `consider <mob>` (read-only pre-initiation leg) or `kill <mob>`; heartbeat drives rounds; `flee` exits | Phase 3 slice 9; `consider` leg added relative-power-consider; source: [../../features/combat/combat.md](../../features/combat/combat.md); extended combat-effective-scores |

## Retired flows

Older records cite these numbers. Each now lives in its feature doc.

| # | Title | Feature doc |
|---|---|---|
| 2 | Player connection | [accounts](../../features/accounts/accounts.md) |
| 6 | Output journey | [output](../../features/output/output.md) |
| 7 | Login journey | [accounts](../../features/accounts/accounts.md) |
| 8 | Admin authoring journey | [admin authoring](../../features/admin-authoring/admin-authoring.md) |
| 9 | Items journey | [items](../../features/items/items.md) |
| 13 | Equipment journey | [items](../../features/items/items.md) |
| 20 | Death and respawn journey | [combat](../../features/combat/combat.md) |
| 21 | Effects journey | [effects](../../features/effects/effects.md) |
| 24 | Abilities journey | [abilities](../../features/abilities/abilities.md) |
| 29 | Content-tooling journey (leg A is the `generate` run mode) | [content tooling](../../features/admin-authoring/content-tooling.md) |
| 30 | Shopping journey | [shop system](../../features/economy/shop-system.md) |
| 31 | Progression journey | [progression](../../features/progression/progression.md) |
| 32 | Ascension journey | [progression](../../features/progression/progression.md) |
| 33 | Simulation run journey | [simulation](../../features/simulation/simulation.md) |
| 34 | Playtest run journey | [playtest](../../features/playtest/playtest.md) |
