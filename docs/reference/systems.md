<!-- Generated; do not edit. Regenerate: python .claude/skills/manage-docs/gen_catalogs.py systems -->
# Systems Reference

Every public interface under `Core/`, by folder. Behavior and design live in the [feature docs](../features/README.md); designs not yet built are in [`systems-planned.md`](systems-planned.md).

## Core/Commands

| Interface | Summary |
|---|---|
| [`IAbilityVerbResolver`](../../Core/Commands/IAbilityVerbResolver.cs) | Read-only lookup used by `CommandDispatcher` Phase 3 to route a verb token to a known Active Skill ability before falling back to "Unknown command". |
| [`IArgumentResolver`](../../Core/Commands/IArgumentResolver.cs) | Resolves a typed argument token against a dynamic candidate list, enabling prefix matching on game-world strings (entity names, inventory items, room exits, etc.). |
| [`ICommand`](../../Core/Commands/ICommand.cs) | A single player-facing verb. |
| [`ICommandArgumentParser`](../../Core/Commands/ICommandArgumentParser.cs) | Parses the raw tail of a command input line against a command's declarative schema. |
| [`ICommandDispatcher`](../../Core/Commands/ICommandDispatcher.cs) | Routes a raw input line to the matching `ICommand`. |
| [`IVerbRegistry`](../../Core/Commands/IVerbRegistry.cs) | Read-only view of the registered command namespace. |

## Core/Commands/Authorization

| Interface | Summary |
|---|---|
| [`IAuthorizationChecker`](../../Core/Commands/Authorization/IAuthorizationChecker.cs) | Evaluates whether a session satisfies a single `IAuthorizationRequirement`. |
| [`IAuthorizationRequirement`](../../Core/Commands/Authorization/IAuthorizationRequirement.cs) | Marker for a single privilege requirement. |

## Core/ECS

| Interface | Summary |
|---|---|
| [`IArchetypeRegistry`](../../Core/ECS/IArchetypeRegistry.cs) | Validation and detection gateway for entity archetypes. |
| [`IComponent`](../../Core/ECS/IComponent.cs) | Base interface for all ECS components |

## Core/Events

| Interface | Summary |
|---|---|
| [`IEvent`](../../Core/Events/IEvent.cs) | Marker interface for all domain events published on the event bus. |
| [`IEventBus`](../../Core/Events/IEventBus.cs) | In-process event bus. |
| [`IEventHandler<in TEvent>`](../../Core/Events/IEventHandler.cs) | Handles a specific event type. |

## Core/Modules/Abilities

| Interface | Summary |
|---|---|
| [`IAbilityRegistry`](../../Core/Modules/Abilities/AbilityRegistry.cs) | — |

## Core/Modules/Abilities/Systems

| Interface | Summary |
|---|---|
| [`IAbilitySystem`](../../Core/Modules/Abilities/Systems/IAbilitySystem.cs) | — |

## Core/Modules/Account/Systems

| Interface | Summary |
|---|---|
| [`IAccountSystem`](../../Core/Modules/Account/Systems/IAccountSystem.cs) | Domain system for account and character lifecycle: creation, authentication, character roster management, and logout recording. |

## Core/Modules/Admin/Systems

| Interface | Summary |
|---|---|
| [`IAdminAuthorizer`](../../Core/Modules/Admin/Systems/IAdminAuthorizer.cs) | Policy seam for admin command authorization. |
| [`IAreaBuilderSystem`](../../Core/Modules/Admin/Systems/IAreaBuilderSystem.cs) | Domain system for runtime area authoring. |
| [`IRoomBuilderSystem`](../../Core/Modules/Admin/Systems/IRoomBuilderSystem.cs) | Domain system for runtime room authoring. |

## Core/Modules/Ascension/Systems

| Interface | Summary |
|---|---|
| [`IAscensionSystem`](../../Core/Modules/Ascension/Systems/IAscensionSystem.cs) | Character-wide tier state and the ascend gate for the ascension substrate (gameplay-model R1). |

## Core/Modules/Aspects

| Interface | Summary |
|---|---|
| [`IAspectRegistry`](../../Core/Modules/Aspects/AspectRegistry.cs) | — |

## Core/Modules/Aspects/Systems

| Interface | Summary |
|---|---|
| [`IAspectSystem`](../../Core/Modules/Aspects/Systems/IAspectSystem.cs) | Core system: generic aspect math with no game-semantic branching (no FireSystem, no per-aspect switch). |

## Core/Modules/Attributes/Systems

| Interface | Summary |
|---|---|
| [`IAttributeSystem`](../../Core/Modules/Attributes/Systems/IAttributeSystem.cs) | Read/write seam for `AttributesComponent` and `PoolsComponent`, and the single owner of a pool's effective cap. |

## Core/Modules/Authoring/Contracts

| Interface | Summary |
|---|---|
| [`IContentDefinitionMapper<TDto>`](../../Core/Modules/Authoring/Contracts/IContentDefinitionMapper.cs) | Maps one content kind between its `ContentDefinition` (the authored template) and a flat, transport-shaped DTO. |

## Core/Modules/Authoring/Systems

| Interface | Summary |
|---|---|
| [`IAreaDesignationAudit`](../../Core/Modules/Authoring/Systems/IAreaDesignationAudit.cs) | Catalog-backed out-of-designation findings for the web host (the area editor's list and the Integrity page's category, R7/R12): `AreaPlacementCheck` over a `CatalogPlacementSource`, so it reflects disk without a reload. |
| [`IAreaLayoutSystem`](../../Core/Modules/Authoring/Systems/IAreaLayoutSystem.cs) | Deterministic auto-layout for an area's rooms that lack authored `X/Y/Z` coordinates — the visual grid editor's ghost-cell proposal and its "Apply layout" bulk write. |
| [`IContentDefinitionCatalog`](../../Core/Modules/Authoring/Systems/IContentDefinitionCatalog.cs) | The single backing for offline content authoring: read / list / load / create / validate / write / delete over the YAML content-definition families (area, room, item, mob). |
| [`IContentGenerationSystem`](../../Core/Modules/Authoring/Systems/IContentGenerationSystem.cs) | Composes the existing per-kind content writers + `*Template` types to emit a swath of world-content YAML from a `GenerationProfile` — the bulk-generation track of the content-tooling platform. |
| [`IContentReferenceIndex`](../../Core/Modules/Authoring/Systems/IContentReferenceIndex.cs) | Declared-edge reference model over the on-disk YAML definition set. |
| [`ISpawnRuleAuthoring`](../../Core/Modules/Authoring/Systems/ISpawnRuleAuthoring.cs) | Editor-side authoring of room spawn rules — the single spawn truth for mobs and found items. |
| [`IWorldManifestAuthoring`](../../Core/Modules/Authoring/Systems/IWorldManifestAuthoring.cs) | Editor-side authoring of the world's `world.yaml` manifest. |

## Core/Modules/BalanceInspection/Standards

| Interface | Summary |
|---|---|
| [`IBalanceStandardsRegistry`](../../Core/Modules/BalanceInspection/Standards/IBalanceStandardsRegistry.cs) | The loaded, dense-filled balance-standards table — the criteria seam every consumer (oracle-tunables composition, `Systems.IBalanceAuditSystem`, `powerband`, both editors' mismatch flags, and the sim-2 engine) reads. |
| [`IBalanceStandardsStore`](../../Core/Modules/BalanceInspection/Standards/IBalanceStandardsStore.cs) | Domain-tier (BalanceInspection) YAML load/validate/save for the balance-standards document. |

## Core/Modules/BalanceInspection/Systems

| Interface | Summary |
|---|---|
| [`IBalanceAuditSystem`](../../Core/Modules/BalanceInspection/Systems/IBalanceAuditSystem.cs) | Domain-tier (BalanceInspection) bulk band-drift audit: sweeps every authored item/mob template, classifies each via the core `IPowerBudgetSystem` oracle (through the shared item/mob power-projection seams), and reports drift plus a computed-cell bucket count. |
| [`IItemPowerReadoutSystem`](../../Core/Modules/BalanceInspection/Systems/IItemPowerReadoutSystem.cs) | Domain-tier (BalanceInspection) single-item readout — the item counterpart of `IMobPowerReadoutSystem`. |
| [`IMobPowerReadoutSystem`](../../Core/Modules/BalanceInspection/Systems/IMobPowerReadoutSystem.cs) | Domain-tier (BalanceInspection) single-template readout — the per-definition counterpart to `IBalanceAuditSystem`'s corpus sweep. |
| [`ITemplateConformanceSystem`](../../Core/Modules/BalanceInspection/Systems/ITemplateConformanceSystem.cs) | Domain-tier (BalanceInspection) fitter (sim-5): scales a template's existing stat vector (ratio-preserving, uniform) until its projected power lands in `IPowerBudgetSystem`'s `TargetRange` for its authored (Tier, Band) — the correction half of the observation→correction loop `IBalanceAuditSystem` opens. |

## Core/Modules/Combat/Systems

| Interface | Summary |
|---|---|
| [`ICombatSystem`](../../Core/Modules/Combat/Systems/ICombatSystem.cs) | Domain system for combat resolution. |

## Core/Modules/Death/Systems

| Interface | Summary |
|---|---|
| [`IDeathSystem`](../../Core/Modules/Death/Systems/IDeathSystem.cs) | Domain system for the player death and respawn lifecycle. |

## Core/Modules/Economy

| Interface | Summary |
|---|---|
| [`ICurrencyRegistry`](../../Core/Modules/Economy/CurrencyRegistry.cs) | Lookup contract for currency family definitions. |

## Core/Modules/Economy/Systems

| Interface | Summary |
|---|---|
| [`ICurrencyLootSystem`](../../Core/Modules/Economy/Systems/ICurrencyLootSystem.cs) | Pure domain system that resolves a mob's currency loot roll. |
| [`IWalletSystem`](../../Core/Modules/Economy/Systems/IWalletSystem.cs) | Single wallet-mutation seam for all currency flows (loot, shopping, admin grants, trade). |

## Core/Modules/Effects

| Interface | Summary |
|---|---|
| [`IEffectRegistry`](../../Core/Modules/Effects/EffectRegistry.cs) | — |

## Core/Modules/Effects/Systems

| Interface | Summary |
|---|---|
| [`IEffectContributor`](../../Core/Modules/Effects/Systems/IEffectContributor.cs) | — |
| [`IEffectSystem`](../../Core/Modules/Effects/Systems/IEffectSystem.cs) | — |

## Core/Modules/EntityState/Systems

| Interface | Summary |
|---|---|
| [`IEntityStateService`](../../Core/Modules/EntityState/Systems/IEntityStateService.cs) | Centralized transition-rule enforcement for entity state flags. |

## Core/Modules/Help/Systems

| Interface | Summary |
|---|---|
| [`IHelpLookupSystem`](../../Core/Modules/Help/Systems/IHelpLookupSystem.cs) | The `help` lookup decision (R5): exact before prefix, verb → topic → ability within each tier, with the visibility gate at every tier. |
| [`IHelpTopicAuthoring`](../../Core/Modules/Help/Systems/IHelpTopicAuthoring.cs) | Authoring for world help topics (INV-18), the editor's thin-caller seam. |
| [`IHelpTopicLayerReader`](../../Core/Modules/Help/Systems/IHelpTopicLayerReader.cs) | Reads the help-topic layers from disk — the engine root, then the world root — through the shared `YamlDefinitionDirectory`. |
| [`IHelpTopicRegistry`](../../Core/Modules/Help/Systems/IHelpTopicRegistry.cs) | The game's current help-topic snapshot (Spine F, string-keyed). |

## Core/Modules/Items/Systems

| Interface | Summary |
|---|---|
| [`IEquipmentSystem`](../../Core/Modules/Items/Systems/IEquipmentSystem.cs) | Query and mutation operations on character equipment slots. |
| [`IItemBuilderSystem`](../../Core/Modules/Items/Systems/IItemBuilderSystem.cs) | Domain system for runtime item authoring. |
| [`IItemContentWriter`](../../Core/Modules/Items/Systems/IItemContentWriter.cs) | Writes `ItemTemplate` definitions to the content store (YAML under `data/content/items/`). |
| [`IItemPowerProjectionSystem`](../../Core/Modules/Items/Systems/IItemPowerProjectionSystem.cs) | Domain-tier (Items) shared projection seam (INV-19): turns an authored/live item into the `PowerSnapshot` the core-tier `IPowerBudgetSystem` estimates from. |
| [`IItemSystem`](../../Core/Modules/Items/Systems/IItemSystem.cs) | Query and mutation operations on item entities. |

## Core/Modules/Mobs/Systems

| Interface | Summary |
|---|---|
| [`IMobBuilderSystem`](../../Core/Modules/Mobs/Systems/IMobBuilderSystem.cs) | Admin mob authoring. |
| [`IMobContentWriter`](../../Core/Modules/Mobs/Systems/IMobContentWriter.cs) | — |
| [`IMobPowerProjectionSystem`](../../Core/Modules/Mobs/Systems/IMobPowerProjectionSystem.cs) | Domain-tier (Mobs) shared projection seam (INV-19): turns an authored mob template into the `PowerSnapshot` the core-tier `IPowerBudgetSystem` estimates from. |

## Core/Modules/Movement/Systems

| Interface | Summary |
|---|---|
| [`IMovementSystem`](../../Core/Modules/Movement/Systems/IMovementSystem.cs) | — |

## Core/Modules/Playtest

| Interface | Summary |
|---|---|
| [`IPlaytestBotRegistry`](../../Core/Modules/Playtest/IPlaytestBotRegistry.cs) | Which character entities are this world's bots. |
| [`IPlaytestEngine`](../../Core/Modules/Playtest/IPlaytestEngineComposer.cs) | A booted world container. |
| [`IPlaytestEngineComposer`](../../Core/Modules/Playtest/IPlaytestEngineComposer.cs) | The inversion point between the playtest harness (Core) and the composition root (Server). |
| [`IPlaytestTickSource`](../../Core/Modules/Playtest/IPlaytestTickSource.cs) | The playtest step tick that facts and observations are stamped with. |

## Core/Modules/Playtest/Policies

| Interface | Summary |
|---|---|
| [`IBotPolicy`](../../Core/Modules/Playtest/Policies/IBotPolicy.cs) | A playtest bot driver. |
| [`IBotPolicyRun`](../../Core/Modules/Playtest/Policies/IBotPolicy.cs) | One bot's run of a policy. |

## Core/Modules/Playtest/Systems

| Interface | Summary |
|---|---|
| [`IPlaytestFindingsBuilder`](../../Core/Modules/Playtest/Systems/PlaytestFindingsBuilder.cs) | Turns a run into scripted findings (P14–P17). |
| [`IPlaytestGrader`](../../Core/Modules/Playtest/Systems/PlaytestGrader.cs) | Grades measurements against stated expectations and the scenario's criteria (Post. 9). |
| [`IPlaytestMetricsSystem`](../../Core/Modules/Playtest/Systems/PlaytestMetricsSystem.cs) | Derives each bot's metrics and achievements from a run's facts (Post. 7, 8). |
| [`IPlaytestReportWriter`](../../Core/Modules/Playtest/Systems/PlaytestReportWriter.cs) | Writes a report and its summary under `Playtest:ReportDirectory`. |
| [`IPlaytestScenarioStore`](../../Core/Modules/Playtest/Systems/IPlaytestScenarioStore.cs) | Loads playtest scenario YAML through the shared definition store (Post. 1, Post. 2). |
| [`IPlaytestStuckDetector`](../../Core/Modules/Playtest/Systems/PlaytestStuckDetector.cs) | The one definition of "no progress" (R7–R9), judged from the run's recorded facts. |
| [`IPlaytestSweepAggregator`](../../Core/Modules/Playtest/Systems/PlaytestSweepAggregator.cs) | Folds a sweep's per-seed runs into one `PlaytestSweepSummary` (P20, P21). |

## Core/Modules/Preferences/Systems

| Interface | Summary |
|---|---|
| [`IPreferenceSystem`](../../Core/Modules/Preferences/Systems/IPreferenceSystem.cs) | Reads and writes a character's configurable settings, resolving unset preferences to their `PreferenceRegistry` defaults. |

## Core/Modules/Progression/Systems

| Interface | Summary |
|---|---|
| [`IAdvancementRuleRegistry`](../../Core/Modules/Progression/Systems/IAdvancementRuleRegistry.cs) | Lookup over the advancement table — one `AdvancementRule` per `XpSource`. |
| [`IProgressionSystem`](../../Core/Modules/Progression/Systems/IProgressionSystem.cs) | Use-driven experience accrual and threshold-improvement for the progression substrate (gameplay-model Spine E). |
| [`IRelativePowerSystem`](../../Core/Modules/Progression/Systems/IRelativePowerSystem.cs) | The shared relative-power read (Progression module, domain tier): how strong a target is relative to a subject, on effective power for both sides — every score through `IStatSystem.Get` (gear, progression, effects, a player's tier) estimated by the core `IPowerBudgetSystem` oracle. |

## Core/Modules/Regeneration/Systems

| Interface | Summary |
|---|---|
| [`IRegenerationSystem`](../../Core/Modules/Regeneration/Systems/IRegenerationSystem.cs) | Domain system for baseline resource regeneration. |

## Core/Modules/Session

| Interface | Summary |
|---|---|
| [`ISessionEntry`](../../Core/Modules/Session/ISessionEntry.cs) | The transport-neutral "character is created / enters / leaves the world" path. |

## Core/Modules/Shopping/Systems

| Interface | Summary |
|---|---|
| [`IShopSystem`](../../Core/Modules/Shopping/Systems/IShopSystem.cs) | Domain system that owns all shopping rules: listing, buy/sell validation, buy-back pricing, restock planning, and expiry detection. |

## Core/Modules/Simulation/Systems

| Interface | Summary |
|---|---|
| [`ICalibrationItemSource`](../../Core/Modules/Simulation/Systems/ICalibrationItemSource.cs) | Calibration's view of item content (balance-calibration): which shop upgrades sit at a cell, and one item's projected part plus its current contribution reading. |
| [`ICalibrationScenarioComposer`](../../Core/Modules/Simulation/Systems/ICalibrationScenarioComposer.cs) | Builds the canonical `ScenarioKind.Calibration` scenario for an anchor cell (balance-calibration). |
| [`ISandboxWorldFactory`](../../Core/Modules/Simulation/Systems/ISandboxWorldFactory.cs) | Hand-builds one isolated `SandboxWorld` per run — a fresh `ECS.EntityService` plus the full combat/stats/effects/aspects/abilities/ entity-state/regeneration/progression/ascension system graph, mirroring `Hedron.Tests`' harness composition. |
| [`ISimCombatantFactory`](../../Core/Modules/Simulation/Systems/ISimCombatantFactory.cs) | Two-phase combatant resolution: `Resolve` reads the mob-template catalog or the balance-standards registry once per scenario (never per run); `Materialize` stamps a `ResolvedCombatant` into a specific run's `SandboxWorld`. |
| [`ISimCombatantPolicy`](../../Core/Modules/Simulation/Systems/ISimCombatantPolicy.cs) | "What does this actor do this round" — a pure, stateless decision seam (no mutable instance state: a policy instance is shared across every concurrently-running sandbox world, so any per-actor memory must be derived from `roundIndex` or world state, never stored on the policy itself). |
| [`ISimOutcomeEvaluator`](../../Core/Modules/Simulation/Systems/ISimOutcomeEvaluator.cs) | Compares batch outcomes against the sim-1 balance-standards registry's expected-outcome tolerances. |
| [`ISimReportReader`](../../Core/Modules/Simulation/Systems/ISimReportReader.cs) | Read-side counterpart to `ISimReportWriter` — shares its `SimReportJson` serializer options so a report is read back exactly as it was written, whether produced by the CLI `simulate` run-mode or the sim-3 editor. |
| [`ISimReportWriter`](../../Core/Modules/Simulation/Systems/ISimReportWriter.cs) | Serializes a `SimulationReport` to a JSON artifact — a third durable class, deliberately outside SQLite (INV-14 is for live entity state) and world YAML. |
| [`ISimScenarioStore`](../../Core/Modules/Simulation/Systems/ISimScenarioStore.cs) | YAML load + fail-fast structural validation of `ScenarioDefinition`. |
| [`ISimulationRunner`](../../Core/Modules/Simulation/Systems/ISimulationRunner.cs) | Runs a validated `ScenarioDefinition` end to end (combat, progression-rate, or calibration — balance-calibration): kind dispatch, one-time combatant pre-resolution, parallel fan-out across isolated `SandboxWorld` instances, deterministic index-ordered reduce, and verdict attachment. |

## Core/Modules/Spawn/Systems

| Interface | Summary |
|---|---|
| [`ISpawnSystem`](../../Core/Modules/Spawn/Systems/ISpawnSystem.cs) | Tracks rule-keyed spawn slots and schedules respawns for world-content mobs and found items. |

## Core/Modules/Stats

| Interface | Summary |
|---|---|
| [`IStatRegistry`](../../Core/Modules/Stats/IStatRegistry.cs) | — |

## Core/Modules/Stats/Systems

| Interface | Summary |
|---|---|
| [`IStatSystem`](../../Core/Modules/Stats/Systems/IStatSystem.cs) | Aggregation seam for effective entity scores — the only place a raw attribute becomes an effective one. |

## Core/Modules/World/Systems

| Interface | Summary |
|---|---|
| [`IAreaContentWriter`](../../Core/Modules/World/Systems/IAreaContentWriter.cs) | Writes `AreaTemplate` definitions to the content store (YAML under `data/content/areas/`). |
| [`IAreaPlacementSource`](../../Core/Modules/World/Systems/IAreaPlacementSource.cs) | The content the out-of-designation check reads. |
| [`IAreaPlacementSystem`](../../Core/Modules/World/Systems/IAreaPlacementSystem.cs) | Registry-backed out-of-designation queries for in-game surfaces (the `area` verb, spawn-rule authoring). |
| [`IAreaSystem`](../../Core/Modules/World/Systems/IAreaSystem.cs) | — |
| [`IContentValidator`](../../Core/Modules/World/Systems/IContentValidator.cs) | On-demand content validator. |
| [`ILookSystem`](../../Core/Modules/World/Systems/ILookSystem.cs) | Finds and describes what `look <target>` names. |
| [`IRoomContentWriter`](../../Core/Modules/World/Systems/IRoomContentWriter.cs) | Writes `RoomTemplate` definitions to the content store (YAML under `data/content/rooms/`). |
| [`IWorldContentLoader`](../../Core/Modules/World/Systems/IWorldContentLoader.cs) | Domain system that scans the configured content directory, registers authored templates with `ITemplateRegistry`, and seeds room/area entities into the live world (skipping entities that were hydrated from disk by persistence). |
| [`IWorldManifestStore`](../../Core/Modules/World/Systems/IWorldManifestStore.cs) | File store for the world's `world.yaml` manifest, rooted at `World:ContentDirectory`. |

## Core/Output

| Interface | Summary |
|---|---|
| [`IOutputFormatter`](../../Core/Output/IOutputFormatter.cs) | Renders a typed `IOutputMessage` to a transport-encoded string. |
| [`IOutputFormatterRegistry`](../../Core/Output/IOutputFormatterRegistry.cs) | Resolves the correct `IOutputFormatter` for a given session's transport. |
| [`IOutputMessage`](../../Core/Output/IOutputMessage.cs) | Typed message emitted by a command or system. |
| [`IOutputWriter`](../../Core/Output/IOutputWriter.cs) | Sends a typed `IOutputMessage` to a recipient. |
| [`IOutputWriterFactory`](../../Core/Output/IOutputWriterFactory.cs) | Creates an `IOutputWriter` bound to a session. |
| [`IPromptSource`](../../Core/Output/IPromptSource.cs) | — |
| [`ISessionBufferRegistry`](../../Core/Output/ISessionBufferRegistry.cs) | — |
| [`ISessionOutputBuffer`](../../Core/Output/ISessionOutputBuffer.cs) | — |

## Core/Sessions

| Interface | Summary |
|---|---|
| [`ISession`](../../Core/Sessions/ISession.cs) | A live player connection. |
| [`ISessionManager`](../../Core/Sessions/ISessionManager.cs) | Tracks all live sessions. |

## Core/Systems

| Interface | Summary |
|---|---|
| [`IBroadcastSystem`](../../Core/Systems/IBroadcastSystem.cs) | Delivers typed `IOutputMessage` output to one player, a room, or every session. |
| [`IClock`](../../Core/Systems/IClock.cs) | Injectable time seam — the single source of wall-clock time for game logic. |
| [`IComponentSerializer`](../../Core/Systems/IComponentSerializer.cs) | Serializes and deserializes individual `IComponent` instances to/from JSON. |
| [`IComponentTypeRegistry`](../../Core/Systems/IComponentTypeRegistry.cs) | Provides a reflection-built map of every `IComponent` implementor, recording which types carry `[PersistentAttribute]`. |
| [`IContentSerializer`](../../Core/Systems/IContentSerializer.cs) | Designer-write content format. |
| [`IEntityTemplate`](../../Core/Systems/IEntityTemplate.cs) | An authored blueprint that can be applied to a freshly created entity to attach the components an archetype requires. |
| [`IPasswordHasher`](../../Core/Systems/IPasswordHasher.cs) | Hashes and verifies passwords. |
| [`IPersistenceSystem`](../../Core/Systems/IPersistenceSystem.cs) | Cross-cutting system responsible for saving and loading entity state to/from SQLite. |
| [`IPowerBudgetSystem`](../../Core/Systems/IPowerBudgetSystem.cs) | Core-tier (INV-2), generic power-budget oracle. |
| [`IRandom`](../../Core/Systems/IRandom.cs) | Injectable randomness seam — the single source of non-determinism for game logic. |
| [`IRegistry<TKey, TDef>`](../../Core/Systems/DefinitionRegistry.cs) | Uniform lookup contract for definition families. |
| [`ITemplateDeserializer`](../../Core/Systems/ITemplateDeserializer.cs) | Per-kind YAML → `IEntityTemplate` translator. |
| [`ITemplateRegistry`](../../Core/Systems/ITemplateRegistry.cs) | Cross-cutting registry of authored `IEntityTemplate`s, keyed by stable blueprint id. |

## Core/Systems/Definitions

| Interface | Summary |
|---|---|
| [`IContentReloadParticipant`](../../Core/Systems/Definitions/IContentReloadParticipant.cs) | A re-derivable definition family that rebuilds whenever world content loads. |

## Core/Systems/Selection

| Interface | Summary |
|---|---|
| [`IPerceptionSystem`](../../Core/Systems/Selection/IPerceptionSystem.cs) | The single choke point for "can this observer perceive that entity?". |
| [`IRoomContentsSystem`](../../Core/Systems/Selection/IRoomContentsSystem.cs) | The observer-scoped, ordered, stacked view of what is in a room — read by the room listing (`BroadcastSystem`) and by every finder that targets a room entity, so the two never disagree. |
