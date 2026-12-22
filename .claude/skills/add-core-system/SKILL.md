---
name: add-core-system
description: Use when adding a core system (DiceSystem, TimeSystem, SkillSystem, etc.) at Core/Systems/ — cross-cutting utilities that multiple domains depend on. Covers the rule that core systems cannot depend on domain systems, and the shape of pure, reusable logic. Invoke when the user asks to add a shared helper system or cross-cutting service like randomness, scheduling, or skill math.
---

# Add a Core System

A core system is cross-cutting — many domains use it, it depends only on other core systems and primitives. Think: dice rolling, scheduling, attribute math, skill improvement rolls, random generation.

Authoritative rules: [docs/architecture/01-layers.md](../../../docs/architecture/01-layers.md) · catalog: [docs/reference/systems.md](../../../docs/reference/systems.md) (core section).

## When is a core system the right call?

Ask:
- Is this logic useful to ≥2 unrelated feature modules? If no → domain system.
- Does the logic know anything about a specific feature (combat, shop, crafting)? If yes → domain system.
- Could this be a pure static function? If yes, consider keeping it as a static helper instead of a system.

Core systems are for genuinely shared, usually-stateful utilities (a scheduler holds timers; a dice system is injectable for testability).

## Shape

```csharp
public interface ISkillSystem
{
    bool TryImprove(uint entityId, SkillId skill, int difficulty);
    int GetLevel(uint entityId, SkillId skill);
}

public class SkillSystem : ISkillSystem
{
    private readonly EntityService _ecs;
    private readonly IDiceSystem _dice;
    // core-only deps
}
```

## Dependency rules

- **Core systems may depend on other core systems** (e.g. `SkillSystem` uses `DiceSystem`).
- **Core systems MUST NOT depend on domain systems.** If a skill calculation needs combat context, the *handler or domain system* gathers that context and passes it in as parameters.
- **Core systems MUST NOT know about handlers or the event bus.**

## Extending a core system without depending on a domain — the contributor seam

Sometimes a core-tier system must aggregate data **owned by domain modules** — e.g. `EffectSystem.GetModifiers` needs passive-ability modifiers (owned by the Abilities domain) and, later, equipment/aura modifiers. It **must not** reference those modules (INV-2), and a synchronous read can't use events. Invert the dependency:

- The core system defines a **contributor port** (e.g. `IEffectContributor`) and DI-collects `IEnumerable<IContributor>`.
- Each domain source ships an **adapter** implementing the port, in *its own* module, and registers it.
- The aggregator sums what is registered and never changes as sources are added (open/closed).
- Contributions are **pulled on read, never materialized** into a stored component (compute-on-read).

The dependency arrow points domain → core interface — legal. This is **INV-24**; the worked precedent is `IEffectContributor` ([effect-system.md](../../../docs/features/effects/effect-system.md#the-contributor-seam), one of the three [composition shapes](../../../docs/architecture/01-layers.md#the-three-composition-shapes)). Use this whenever a core aggregator needs heterogeneous domain contributions; do **not** reach for a direct domain reference or push derived state into a component.

> Note: a core-*tier* system may itself live inside a feature module (`Core/Modules/<Feature>/Systems/`) when it is that feature's primary mechanic (e.g. `EffectSystem`). Tier is a role, not a path (INV-2); the rules below apply wherever it sits.

## Definition registries

A **definition registry** is a distinct pattern from a general core system: it is a read-only, keyed lookup table of authored definitions (ability descriptions, aspect vocabularies, score registrations). Use `DefinitionRegistry<TKey, TDef>` (in `Core/Systems/DefinitionRegistry.cs`) rather than a hand-rolled dictionary when:

- A module owns a family of authored definitions looked up by a stable key.
- ≥2 call sites need `TryGet`, `Get`, `AllIds`, or `All` on the same data.

**Key-type rule — pick by family nature, not preference:**

| Family character | Key type | Examples | Why |
|---|---|---|---|
| Fixed, code-owned, closed vocabulary | `enum` | `AspectId`, `ScoreId` | Compile-time safety; enum ordinals are never persisted (INV-23) |
| Open, content-authored, persisted by reference | `string` | `AbilityId`, `EffectId` | Data-file extensible; used in player saves (`AbilitiesComponent.Known`) |

**Shape:** pass a `Func<TDef, TKey> keySelector` to the base constructor — this avoids requiring a shared `IHasId<TKey>` interface when families' key property names differ.

```csharp
public interface IAspectRegistry : IRegistry<AspectId, AspectDefinition> { }
public sealed class AspectRegistry : DefinitionRegistry<AspectId, AspectDefinition>, IAspectRegistry
{
    public AspectRegistry() : base(CreateRows(), d => d.Id) { }
    private static IEnumerable<AspectDefinition> CreateRows() { … }
}
```

Precedents: `AspectRegistry` (enum key) · `AbilityRegistry` · `EffectRegistry` (string key) · `StatRegistry` (`ScoreId` enum).

**Companion: startup validation.** Every slice that adds a new definition family should also extend `IContentValidator` (`Core/Modules/World/Systems/ContentValidator.cs`) with the new referential-integrity rule. `RegistryValidationBootstrap` already calls `ValidateRegistry` at boot and will pick it up: a non-empty `ValidationReport.Errors` still fails startup with a full report and aborts boot (INV-10); a rule that should merely advise rather than block (e.g. an authoring-layout collision) belongs in `ValidationReport.Warnings` instead — the bootstrap logs warnings at both hosts without throwing, and `IsValid` stays errors-only (unaffected by `Warnings`). The same rule then runs on-demand for the content-authoring editor and the bulk generator, which call `IContentValidator` directly. **Do not** add validation logic to `RegistryValidationBootstrap` itself — it owns only host fail-fast policy now, and rules trapped there would not run in the editor/generator. **Not every advisory check is a validator rule.** When a warn-only content check needs to run on surfaces that read *different* content (in-game verbs read the template registry; web editors read disk), write it as one pure judgement over a small source seam with a registry adapter and a catalog adapter, and have every surface, `ValidateRegistry` included, call it. Pin the adapters with a parity test. Precedent: `AreaPlacementCheck` / `IAreaPlacementSource` ([area designation](../../../docs/features/world/area-model.md#area-designation)). The generic `defs <family> [id]` admin inspector covers any `IRegistry`-implementing registry automatically (INV-18).

**Content I/O: fail-fast shape errors.** A template deserializer throws `ContentShapeException` (`Core/Systems/`) for a content *shape* error (a legacy or malformed shape) that must be fixed in the content before boot (precedent: legacy spawn keys, malformed spawn rules). The loader's staged read collects every one into a single `ContentLoadException` that aborts boot (both hosts) or refuses `reload` as a whole, before anything is registered or torn down. Ordinary exceptions (e.g. malformed YAML) stay log-and-skip — opt into fail-fast only by throwing `ContentShapeException`. See [`world-content.md`](../../../docs/features/world/world-content.md#startup-phases) and [Flow 5](../../../docs/architecture/flows/flow-05-content-reload.md).

**Content I/O: the second posture — warn-only re-derivation.** A *definition family* that must rebuild whenever world content loads (help topics today) implements the core-owned `IContentReloadParticipant` port (`Core/Systems/Definitions/`). Participants run **after** the world swap and starting-room resolution, only on a successful load, in every host; they **report** `ContentDiagnostic`s and **never refuse** — the opposite of staged fail-fast. Use fail-fast for world content the game cannot run without; use a participant for families whose problems should be visible but must never block a reload. See [`world-content.md`](../../../docs/features/world/world-content.md#content-reload-participants).

**YAML definition families build on the shared store.** A new YAML-authored definition family (not a world-content template) reads and writes through `YamlDocumentFile<TDto>` (single document) or `YamlDefinitionDirectory<TDto>` (one file per definition) in `Core/Systems/Definitions/` — never its own `DeserializerBuilder`/`SerializerBuilder` (guard-tested). The family keeps its mapping, validation and warnings; `DefinitionValidation.Failed` builds the shared "failed validation" exception text.

## Steps

1. Create `Core/Systems/<X>System.cs` + interface `I<X>System.cs`.
2. Register as a singleton in the shared engine DI composition (`Server/CompositionRoot.Register`, or a dedicated `Add*Module(IServiceCollection)` extension it calls). **`Register` is pure DI and is the single composition every host boots** — the telnet `Server`, the Blazor authoring `Hedron.Web`, and each playtest world (`PlaytestEngineComposer`). Register the system once here and every host gets it; do **not** add it per-host. (Only *hosted services* are composed per-host — `AddGameplayHostedServices` for `Server` (which composes `AddWorldBootstrapHostedServices`), `AddContentBootstrapHostedServices` for `Hedron.Web`, `AddWorldBootstrapHostedServices` alone for a playtest world — never in `Register`. A plain core system is not a hosted service.) **No mutable static state:** many worlds share a process (playtest worlds, sim sandboxes), so a static field must be `const` or `readonly`, and a `static readonly` of a non-immutable type needs an entry in `No_mutable_static_state_in_engine_assemblies`'s allowlist with a one-line rationale. A mutable class instance (a component, a list) is never allowlisted — make it an instance field.
3. Add signature to [docs/reference/systems.md](../../../docs/reference/systems.md) under the **Core systems** heading.
4. **Does this system affect power, and how does its contribution enter the snapshot?** If it's tempted to reference `IPowerBudgetSystem`'s internals or hand it a domain concept directly, stop — the oracle is snapshot-only by design. Route the contribution through a `ScoreId` the caller weights, or a caller-summed estimated contribution (mirrors `IEffectContributor`). See [`docs/design/power-model.md`](../../../docs/design/power-model.md). A *part* judged on its own (gear; later an ability's estimated contribution) is measured through the contribution seam (`IPowerBudgetSystem.MeasureContribution`) under a `ContributionKind` key — never a domain type in the oracle, and never `Estimate(part, tier)`. A *whole* judged on a non-character scale (a mob) passes a `PowerScale` key to `Classify`/`TargetRange` — never a hand-applied offset.

## Anti-patterns

- **Core system that knows about combat, inventory, or shop concepts.** Move it to that feature's domain system, or split out a core helper that's feature-agnostic (e.g. "range formula" not "combat range formula").
- **Core system that publishes events.** Never. Core is pure computation; events are a domain/handler concern.
- **Core system with a `switch` over feature enums.** Indicates the logic belongs in the feature, not in core.
- **No world blueprint ids in engine code (INV-33).** Never hardcode a world room, mob, item or area id (`"room.hub.square"`, `"mob.east_fields.rat"`) in `Core/`, not even as a compiled default; take it from content (`world.yaml`, templates) or configuration. `ContentAgnosticEngineGuardTests` fails the build otherwise.

See domain-leaking-to-core in [docs/architecture/04-pitfalls.md](../../../docs/architecture/04-pitfalls.md).
