# Architecture Overview

Hedron is a C# MUD engine targeting .NET 8. The engine (`Core/` — ECS, systems, handlers, events, commands) is composed by `Server/CompositionRoot.Register` (pure DI), which **three compositions** boot: `Server/` — a generic-host console app that runs the telnet listener and the heartbeat (`AddGameplayHostedServices`); and `Hedron.Web/` — an in-process `Microsoft.NET.Sdk.Web` Blazor Server host for offline content authoring that runs **bootstraps only** (`AddContentBootstrapHostedServices` — content load + registry validation, no telnet/heartbeat/persistence), binds loopback-only, and writes YAML via `IContentDefinitionCatalog` (never mutating the live world); and the **playtest world** — many isolated, headless, seeded worlds in one process, each its own container built by `Server/Playtest/PlaytestEngineComposer` (world bootstraps only, a stepped tick driver instead of the heartbeat; [playtest](../features/playtest/playtest.md)). Hosted services are composed **per-host**, not in `Register`. The architecture is **event-driven, ECS-based, and layered**.

> **Note on idealized API.** The architecture docs describe the target API (e.g. an injected `EntityService`, `IEventBus`). There is **no process-global world accessor**: inject `EntityService`, because many worlds (playtest worlds, sim sandboxes) may share one process (INV-12 nuance). The codebase is being rebuilt against this target — see [docs/roadmap/plan.md](../roadmap/plan.md) for the phase sequence. **Write new code against the idealized API; legacy code outside the keep list is reference material only.**

---

## The Four Layers

```
┌─────────────────────────────────────────────────────────────┐
│                     Event Handlers                          │
│  Thin orchestrators that respond to events by calling       │
│  domain systems. Grouped by cohesion.                       │
├─────────────────────────────────────────────────────────────┤
│                     Domain Systems                          │
│  Game-specific rules and semantics. Encode designer         │
│  intent like "stealth beats perception unless true sight."  │
├─────────────────────────────────────────────────────────────┤
│                      Core Systems                           │
│  Mechanically generic systems. Resolution mechanics         │
│  without game-specific knowledge.                           │
├─────────────────────────────────────────────────────────────┤
│                   Components / World                        │
│  ECS components and world state held by `EntityService`.    │
└─────────────────────────────────────────────────────────────┘
```

Dependencies flow **downward only**. See [01-layers.md](01-layers.md) for full detail.

---

## Design Principles

1. **Events are thin facts.** Past-tense, immutable, no logic. They describe *what happened*, not *what to do*.
2. **Handlers orchestrate, systems compute.** Handlers call domain systems; handlers own the event-publishing decisions.
3. **Domain systems encode game rules.** They know game concepts (stealth, magic, crafting) and compose core systems.
4. **Core systems are reusable mechanics.** They answer *how does X work?*, not *when should we do X?* — they could work in a different game.
5. **Dependencies flow downward only.** No upward arrow in the system dependency graph.
6. **One world, authored content via templates.** Every live entity lives in `EntityService`. Authored content is spawned from `TemplateRegistry`; bespoke entities are built by the feature that owns them.
7. **Persistence is a two-level opt-in.** `PersistentEntity` (zero-data marker) opts an entity in. `[Persistent]` on a component type controls which of that entity's components are included in the snapshot. Neither alone is sufficient. See [06-persistence.md](06-persistence.md).
8. **Modules group cohesion.** Feature slices live under `Core/Modules/<Feature>/` (services, handlers, events, components together).

---

## Where things live

Rows marked *(target)* describe locations that are rebuilt as part of Phase 2. They do not exist in the current tree yet — see [../roadmap/plan.md](../roadmap/plan.md) for the keep list and phase sequencing.

| Concept | Location |
|---|---|
| Components (pure data) | `Core/ECS/Components/` *(target)* |
| Archetypes (validation + detection) | `Core/ECS/ArchetypeRegistry.cs`, `EntityArchetype.cs` *(target)* |
| Template registry (authored-content spawn) | `Core/ECS/TemplateRegistry.cs` *(target)* |
| Feature modules | `Core/Modules/<Feature>/` *(target)* |
| Core (cross-cutting) systems | `Core/Systems/<X>System.cs` *(target)* |
| Domain (feature) systems | `Core/Modules/<Feature>/Systems/<X>System.cs` *(target)* |
| Event handlers | `Core/Modules/<Feature>/Handlers/` *(target)* |
| Event records | `Core/Modules/<Feature>/Events/` *(target)* |
| Player commands | `Core/Modules/<Feature>/Commands/` (feature-owned) or `Core/Commands/` (cross-cutting) *(target)* |
| Telnet / DI host | `Server/` |
| ECS primitives (kept from pre-Phase-1) | `Core/ECS/EntityService.cs`, `ComponentRepository.cs`, `IComponent.cs` |

---

## Related Documents

| Doc | When to read |
|---|---|
| [01-layers.md](01-layers.md) | Before adding a new system or handler |
| [02-ecs.md](02-ecs.md) | Before adding a component, archetype, or entity operation |
| [03-events.md](03-events.md) | Before defining a new event or subscription |
| [04-pitfalls.md](04-pitfalls.md) | When tempted to shortcut the layering |
| [05-configuration.md](05-configuration.md) | Before wiring any setting to `IConfiguration` or adding a constant |
| [../features/README.md](../features/README.md) | The feature catalog: one folder per player-facing capability, each with one feature doc, with a system doc split out only when it gets too long (commands, output, combat, effects, stats, …) |
| [flows/README.md](flows/README.md) | When tracing a runtime call chain (startup, command lifecycle, persistence flush, content reload, …) |
| [06-persistence.md](06-persistence.md) | Persistence model: `PersistentEntity` marker, `[Persistent]` attribute, three save patterns (save-on-change, area-scoped flush, timestamp/lazy) |
| [07-testing.md](07-testing.md) | Testing strategy: the test tiers, what to test vs. skip, the harness, the determinism seam (INV-25/26) |
| [08-blazor.md](08-blazor.md) | The web/UI tier: the two-host model, Blazor-component discipline (thin, no live-world mutation), hosting/config, the three-suite end-state |
| [checklist.md](checklist.md) | **The authoritative invariant list.** Cite `INV-n` IDs in reviews. Every other doc explains; this one enforces. |
| [09-documentation.md](09-documentation.md) | How the docs + `.claude/` tooling are organized — what each surface owns and the discipline that keeps them current (enforced via `INV-27`–`INV-30`) |
| [../reference/commands.md](../reference/commands.md) | Living catalog of every command |
| [../reference/systems.md](../reference/systems.md) | Catalog of implemented systems (idealized/future designs: `systems-planned.md`) |
| [../reference/handlers.md](../reference/handlers.md) | Catalog of implemented handlers (idealized/future designs: `handlers-planned.md`) |
| [../reference/components.md](../reference/components.md) | Catalog of implemented components (target model: `components-planned.md`) |
| [../reference/archetypes.md](../reference/archetypes.md) | Target archetype catalog (the archetype system is not yet built) |
| [../implementation-plans/](../implementation-plans/) | Transient per-slice build artifacts (behavior spec + build plan); deleted on ship |
| [../design/gameplay-model.md](../design/gameplay-model.md) | Forward design north-star for gameplay systems (Aspects, Abilities, Effects, Scaling, Progression) — feeds the roadmap; draft, not yet built |
| [../design/power-model.md](../design/power-model.md) | The power oracle's snapshot-only extensibility rule — how future power inputs fold in without a domain import |
| [../design/balance.md](../design/balance.md) | Balance catalog: every tunable knob by home, observability surfaces, and the maintenance contract |
| [../design/output-standards.md](../design/output-standards.md) | Output standard: the shape, order and voice of everything the engine says to a player (message archetypes, lexicon, known deviations) |
| [../design/world-prose-standards.md](../design/world-prose-standards.md) | World prose standard: how authored room, area, mob and item prose is written (hard rules H1–H8, onboarding exemption, names and keywords) |
| [../design/client-tier.md](../design/client-tier.md) | The client-tier decision: the editor stays Blazor, the player client is open |
| [../deployment/local-llm.md](../deployment/local-llm.md) | Optional: running the agent tooling, or an agent player, on a local LLM instead of a paid subscription |
| [../roadmap/plan.md](../roadmap/plan.md) | Strategy, end goal, phase summary, current focus |
| [../roadmap/done.md](../roadmap/done.md) | Short ledger of completed phases / slices |
| [../roadmap/completed/](../roadmap/completed/) | Per-slice history: what shipped, the as-built record, and the design decisions (the durable home for shipped-slice rationale) |
| [../roadmap/backlog.md](../roadmap/backlog.md) | Deferred work queue |
