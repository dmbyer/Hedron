# Single game world (completed)

> Implemented on branch `claude/bot-roadmap-pt1-pt4-4dcac8`, 2026-12-15. Living docs: [content ownership](../../features/world/world-content.md#content-ownership--one-game-world) · [configuration](../../architecture/05-configuration.md#data-locations--one-rule) · [INV-33](../../architecture/checklist.md).

## Outcome

Hedron is now **one game**: the engine plus its single committed world. The generic dev-world was absorbed unchanged as that world at `content/world/` (lore now allowed), and a plain `dotnet run` boots it. The shipped base `appsettings.json` (Server and Web) points content, scenarios and standards there, and the `DevWorld` launch profile is gone. `data/` holds runtime state only. A new invariant, INV-33, keeps the engine content-agnostic: `Core/` never names a world blueprint id, and an architecture guard enforces it. The policy reversed; the plumbing (configurable content path, layered help, `DataPaths`' one rule) did not change.

## Behavior digest

- **World moved.** `git mv content/dev-world content/world`. Every blueprint id, name, description and number is unchanged. The two example sim scenarios moved from `data/sim/scenarios/` into `content/world/sim/`, and `/data/` is now fully gitignored with no carve-outs.
- **Base configuration names the world.** Both hosts set `World:ContentDirectory = content/world/`, `World:StartingRoomBlueprintId = room.hub.square`, `Simulation:ScenarioDirectory = content/world/sim`, `Playtest:ScenarioDirectory = content/world/playtest` and `Balance:StandardsPath = content/world/balance/standards.yaml`. The database still derives to `<data>/hedron.db`. Overriding `Paths:DataDirectory` moves the database while the world stays put (an explicit location beats the data directory).
- **Main flow.** `RunModeConfiguration` layers `appsettings.json`; `appsettings.{env}.json` is optional, so a stale `DOTNET_ENVIRONMENT=DevWorld` is harmless. `DataPaths` resolves the explicit keys against the Hedron root. `WorldContentLoader` loads `content/world/`, and the manifest's `startingRoomId` wins over the identical config fallback. Character creation learns `[kick, empower]` exactly once. `Hedron.Web` run with no environment (so `Production`) serves its static web assets.
- **No compiled world id.** `WorldOptions.StartingRoomBlueprintId` compiles empty; the `StartingRoomResolver` chain is unchanged (manifest → config → `room.void` → ordinal-least).
- **Hard break:** local saves from the old private world are wiped (the maintainer discarded `data/content/`).

## Shipped pieces

| Surface | Location |
|---|---|
| The game world (moved, unchanged) | `content/world/` (was `content/dev-world/`) |
| Example sim scenarios (moved) | `content/world/sim/example-*.yaml` |
| `.gitignore`: `/data/` fully ignored | `.gitignore` |
| Base config names the world; `DevWorld` profile deleted | `Server/appsettings.json`, `Hedron.Web/appsettings.json`, both `.csproj` files |
| Static assets outside `Development` | `Hedron.Web/Program.cs` (`!IsDevelopment()` → `UseStaticWebAssets()`) |
| `hedron-web-devworld` launch config removed | `.claude/launch.json` |
| `PlaytestOptions.DefaultWorldPath = "content/world"` | `Core/Modules/Playtest/PlaytestOptions.cs` |
| `CharacterDefaultsOptions.StartingAbilities` compiles empty | `Core/Modules/Account/CharacterDefaultsOptions.cs` |
| `WorldOptions.StartingRoomBlueprintId` compiles empty | `Core/Modules/World/WorldOptions.cs` |
| Neutral example ids in doc comments and admin help | `Core/Systems/IEntityTemplate.cs`, `SpawnCommand.cs`, `TeleportCommand.cs` (`room.example`) |
| INV-33 (content-agnostic engine) | `docs/architecture/checklist.md` §D; CLAUDE.md ground rule 14 |
| Single-world policy (one home) | `docs/features/world/world-content.md#content-ownership--one-game-world` |
| Conversion guides moved to history | [`spawn-authoring`](spawn-authoring.md#conversion-guide-pre-slice-2-worlds) / [`combat-stat-scale`](combat-stat-scale.md#conversion-guide-pre-5e-worlds) |

## Tests shipped

- **Architecture guard (new):** `ContentAgnosticEngineGuardTests`. It covers `No_world_blueprint_id_literals_in_core` and a self-test of the matcher (world ids are flagged; prefixes, comments and near-misses are not). It also checks that the reserved id is allowed only in its home file, that the `Core/` directory is found, that every allowlist entry still occurs, and that the guard's kinds cover every `ContentKind`. A deliberate `room.crossroads` re-insertion into `WorldOptions` made it fail, which was then reverted.
- **Config tier (rewritten):** `GameWorldConfigurationTests` (from `DevWorldProfileTests`). It checks that Server and Web settings agree, that the base settings point into `content/world`, and that the profile is gone. It also checks that `data/` is fully ignored, that shipped settings resolve every location into the world, and that a machine data directory moves only the database. Finally, it checks that the config fallback matches the manifest start.
- **System unit (new):** `AccountSystemTests.Configured_starting_abilities_are_learned_once_without_warning` binds the real configuration binder and expects exactly `[kick, empower]` with no warning.
- **Hardened:** `AuthoringApiFactory` pins every location into its temp directory. Its guard asserts that none resolves inside the repo, except the install-relative `Playtest:DefaultWorld`. `AppsettingsParityTests` asserts the compiled list is empty and the bound list is exactly `[kick, empower]`, where before it excluded the field.
- **Renamed one-for-one (same rules, assertions and case counts):**
  - `GameWorldContentFixture`, `GameWorldFixtureTests` and `GameWorldConformanceRules(Tests)`;
  - `GameWorldConformanceTests`, `GameWorldLadderTests` and `GameWorldHubSmokeGolden`;
  - harness helpers `TestComposition.GameWorldDirectory()`, `FindRepositoryRoot()` and `CopyDirectory()`.
- `dotnet build` and `dotnet test` are green: 2,556 passed, 0 failed. The OpenAPI document regenerates with no drift. Manual smoke:
  - a plain `dotnet run --project Server` boots the world (31 spawn slots, no warnings);
  - a plain `dotnet run --project Hedron.Web` serves `blazor.web.js` and `app.css` (200).

## Decisions

- **One game, not an engine product** (user, 2026-12-15). Rejected: keeping the engine/world split for other operators. The repository is public, and the world is committed to it, lore included.
- **Dev-world absorbed unchanged**, not re-authored, and not kept beside a separate tiny generic fixture. The tuned Band 1–2 content, its guards, scenarios and goldens carry over as-is. Re-theming is the content-generation skill's job. The maintainer's former private rooms were discarded.
- **Reverse the policy, not the plumbing.** The defaults moved into base `appsettings.json` (promoting the profile's keys) with no `DataPaths` code change. Because an explicit location beats the data directory, a machine that still sets `HEDRON_Paths__DataDirectory` still boots the committed world. The code-level fallback (`<data>/content`) stays for compositions that bind no configuration, so tests never reach into the repo by accident. Rejected: install-relative world resolution in code. It is shaped for later with the Docker backlog entry (the world as an install artifact).
- **Content-agnostic engine as an invariant with a guard (INV-33)**, not a doc sentence. Coupling the repo to one world makes hardcoding tempting, and the content skill is about to rename every Band 1–2 id. The guard matches whole string literals `"<ContentKind>.<seg>(.<seg>)*"` in `Core/*.cs`, building its kinds from the enum. It skips comment lines, and a catalog prefix ending in `.` can't match. The allowlist is `room.void` only. Known limits: interpolated fragments and block comments are not scanned, and `Server/`/`Hedron.Web/` are out of scope.
- **The compiled `WorldOptions` default had to go.** Writing `room.hub.square` there would itself violate INV-33, so the fallback is configuration-only.
- **Starting abilities (OQ1, user: keep `[kick, empower]`).** The backlog's diagnosis was wrong:
  - `kick` and `empower` are code-defined in `AbilityRegistry`.
  - The "Unknown starting ability" warning came from the configuration binder **appending** a bound array onto the non-empty initializer (`[kick, empower, kick, empower]`), so the second `Learn` of each returned `false`.
  - Base `[]` alone would not have helped, because the JSON provider yields a null key and the initializer survives.
  - The fix empties the compiled initializer, so configuration owns the list. `TestComposition.BaseSettings` supplies `[kick, empower]` so harness compositions match the hosts.

  This closes the backlog entry "DevWorld character creation logs unknown starting abilities".
- **Static web assets: `!IsDevelopment()`, not "always".** `Development` already auto-wires them, and a second call would stack a duplicate file provider. With no `launchSettings.json`, a plain `dotnet run` runs as `Production`, which is why the old `DevWorld` branch existed.
- **Breaking changes migrate the world in the same PR.** The hand-conversion guides left the living docs; they are kept as history in the `spawn-authoring` and `combat-stat-scale` records.
- **Docs: policy- and instruction-bearing docs now, the rest on touch.** Slice-name provenance (`dev-world-foundation`) and calibration notes ("DevWorld seed 42") stay. Phase 5 program decisions 2, 3 and 5 and R1–R2 are marked superseded, not deleted. The playtest program drops portability and records the PT-3 slimming. The content-drops plan now targets the game world for B3.
- **Roadmap re-sequenced:** this slice → content-generation skill `/refine` → slimmed PT-3 `/refine` → B3 in the game world, checked by bots → acceptance golden.

## Deviations / Follow-ups

- **Deviation:** the admin help text of `spawn` and `teleport` named `room.crossroads` as an example. The guard can't see it because it is not a whole literal, and the room does not exist. It was changed to `room.example`.
- **Deviation:** `world-content.md`'s `x`/`y`/`z` paragraph sat inside the deleted pre-slice-2 guide section. It moved to the end of "Content file shape".
- **Follow-ups:** the content-generation skill `/refine` (writing preferences, lore, theme, review and approval); a slimmed PT-3 `/refine`. The Docker backlog entry now carries the install-artifact note. Narrative "dev-world" mentions in other living docs are corrected on touch.
- **Machine note:** delete any old `data/hedron.db` holding characters from the discarded private world. A stale `DOTNET_ENVIRONMENT=DevWorld` can stay set; it is now harmless.
