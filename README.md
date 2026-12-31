# Hedron

Hedron is a C# **MUD (Multi-User Dungeon)** on **.NET 8**: one game, its engine plus its committed world. It serves a live, event-driven world over a telnet listener, with content authored as YAML data files and editable through an in-process Blazor web UI. The codebase is under active rebuild — see [`CLAUDE.md`](CLAUDE.md) and [`docs/`](docs/) for architecture and roadmap.

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- Any OS supported by the .NET 8 runtime (developed on Windows)

## Project structure

| Project | Output | Responsibility |
|---|---|---|
| [`Core/`](Core/) | library | The engine: ECS components, systems, handlers, events, commands, and the content/persistence modules. No transport or hosting. |
| [`Server/`](Server/) | console exe | Telnet host. Owns DI composition (`CompositionRoot`) and the headless `generate`/`simulate` run-modes. |
| [`Hedron.Web/`](Hedron.Web/) | web app | Blazor Server **content-authoring UI** (browse / create / edit YAML content). Boots the same engine via `Server`'s composition root; loopback-only by default. |
| [`Hedron.Tests/`](Hedron.Tests/) | xUnit | System / handler / flow / persistence / architecture-guard test suite. |

Persistence (SQLite) and content loading currently live inside `Core/` modules; a standalone test bot is deferred. See [`docs/roadmap/plan.md`](docs/roadmap/plan.md).

## The game world

Hedron is one game, and its world is committed in [`content/world/`](content/world/), lore and setting included. A plain `dotnet run --project Server` boots it; the editor, the simulator, the playtest bots and CI all run on it. [`content/help/`](content/help/) holds general how-to-play help topics (shipped with the binaries; `content/world/help/` layers world and lore topics over them), and [`content/profiles/`](content/profiles/) holds example generation profiles. `data/` (gitignored) holds runtime state only. See [content ownership](docs/features/world/world-content.md#content-ownership--one-game-world).

## Build & test

```bash
dotnet build Hedron.sln
dotnet test Hedron.sln
```

## Running

### Game server (telnet)

```bash
dotnet run --project Server
```

Listens on `Server:BindAddress`:`Server:Port` (default `0.0.0.0:4000`). Connect with any telnet client, e.g. `telnet localhost 4000`.

### Content-authoring web UI

```bash
dotnet run --project Hedron.Web
```

Serves the Blazor authoring editor at `Web:BindUrl` (default `http://127.0.0.1:5050`, loopback only). Edits write YAML to the content directory; use the editor's **Apply** action (or restart the game server) to load changes into a live world. The editor's **Simulation** page (`/simulation`) composes, launches, and inspects batch combat or progression-rate runs in the background — the same engine and report artifact the headless `simulate` run-mode below produces — with "Simulate vs reference" entry points on the mob/item editors and a "Re-run baseline sweep" affordance on the Standards page. The **Standards** page (`/standards`) also runs weight calibration and adopts its suggestions (restart-to-apply), and grades the committed scenarios on the hunting ladder.

> **The same port also serves an unauthenticated JSON API at `/api`** — mob create/save/delete plus read-only area/room lookups, over the same content catalog. There is no authentication; the protection is loopback binding plus a same-origin/JSON-content-type filter, so **any process on your machine can write content while this host is running**. Do not bind it to a non-loopback address. Its contract is published at [`Hedron.Web/Hedron.Web_authoring.json`](Hedron.Web/Hedron.Web_authoring.json).
>
> That document is **generated on every `dotnet build` of `Hedron.Web` and checked in**, so editing an API DTO leaves the file dirty in your working tree — commit it. CI regenerates it and fails the build on any difference.

### Bulk content generation (headless)

Generate a swath of areas / rooms / mobs / items from a profile — for testing and scaling work — without starting the listener or heartbeat:

```bash
dotnet run --project Server -- generate --profile <path-to-profile.yaml> [--seed N]
```

- `--profile <path>` (**required**) — a generation profile (see [`content/profiles/example.yaml`](content/profiles/example.yaml)).
- `--seed N` (optional) — overrides the profile's seed; a fixed seed produces identical output (reproducible test worlds).

Writes validated YAML under the content directory and exits `0` on success, non-zero on a validation or I/O failure.

### Balance simulation (headless)

Run a deterministic batch of combat scenarios — an isolated sandbox world per run, never the live world — and validate the outcomes against the balance-standards registry, without starting the listener or heartbeat:

```bash
dotnet run --project Server -- simulate --scenario <path-to-scenario.yaml> [--seed N]
dotnet run --project Server -- simulate --calibrate [--anchor T,B] [--seed N] [--iterations N]
dotnet run --project Server -- simulate --all [--seed N]
```

Exactly one mode per run:

- `--scenario <path>` — one scenario definition (see [`content/world/sim/example-equal-cell.yaml`](content/world/sim/example-equal-cell.yaml)).
- `--calibrate` — the weight-calibration report for an anchor cell (default `0,1`; `--iterations` = runs per measured point, default 400; seed default 42): implied weights, reference spacing, the suggested hunting offset and item evidence. Advisory — adopt values on the Standards page.
- `--all` — every combat/progression scenario in `Simulation:ScenarioDirectory` (calibration files are skipped), then the hunting-ladder summary per cell.
- `--seed N` (optional) — overrides the seed; a fixed seed reproduces byte-identical results regardless of parallelism.

Prints a summary (win rates/time-to-kill/verdicts, or the calibration table) and writes a JSON report artifact per run under `Simulation:ReportDirectory` (default `data/sim/reports/`). Exits `0` on a clean run (FAIL verdicts are advisory), `1` on an engine failure, `2` on a usage or scenario-validation error.

### Playtest (headless)

Let bots play a world through the real command pipeline — an isolated, seeded, stepped engine world per run, never the live world — and grade the player experience:

```bash
dotnet run --project Server -- playtest --scenario content/world/playtest/hub-smoke.yaml [--seed N] [--bots N]
dotnet run --project Server -- playtest --scenario <path> --seeds A-B [--bots N] [--parallel N]
dotnet run --project Server -- playtest --validate --scenario <path> [--content <world-dir>]
dotnet run --project Server -- playtest --list [--dir <directory>]
```

- `--scenario <path>` — a scenario YAML (bots, their walker plan, the acceptance criteria in scope); paths inside it are relative to the scenario file. `--content` overrides the world it names; the default world is `content/world`.
- `--seeds A-B` — a sweep: one run per seed (up to 1000), `--parallel N` worlds at a time (default `min(processors, 4)`); `--bots N` runs N copies of each scenario bot in the same world.
- `--validate` — load, boot and check that every id the scenario names exists, without running.
- `--list` — the scenarios in a directory (default `Playtest:ScenarioDirectory`, `data/playtest/scenarios/`).

Prints a summary and writes a JSON report, a markdown summary and a findings file (`.findings.json`) under `Playtest:ReportDirectory` (default `data/playtest/reports/`); a sweep writes a directory of per-seed files plus `sweep.json` and `sweep.summary.md`. Exits `0` when the run completes or exhausts its budget (FAIL verdicts are advisory; a sweep exits `0` unless every run failed), `1` on an engine failure, `2` on a usage error, an invalid scenario or standards file, or missing content.

**Standards source:** a run is graded against the scenario's `standards:` file, else the world's own `<world>/balance/standards.yaml` — never your configured `Balance:StandardsPath`. For a world that keeps its standards elsewhere, name it in the scenario (`standards: ../balance/standards.yaml`). Details: [playtest run](docs/features/playtest/playtest-run.md).

## Configuration

Each host reads its own `appsettings.json` — [`Server/appsettings.json`](Server/appsettings.json) (the telnet host and the `generate`/`simulate` run modes) and [`Hedron.Web/appsettings.json`](Hedron.Web/appsettings.json). Settings are grouped by section:

| Section | Controls |
|---|---|
| `Server` | Telnet listener port |
| `Web` | Web host bind URL (`Hedron.Web`) |
| `Paths` | `DataDirectory` — where all data lives (see below) |
| `World` | Starting room blueprint (the fallback behind a world's `world.yaml`); optional content-directory override |
| `Persistence` | Flush interval; optional database-path override |
| `Playtest` | Optional `ScenarioDirectory` / `ReportDirectory` overrides; `DefaultWorld` (default `content/world`, relative to the Hedron root) |
| `Help` | Optional `EngineTopicDirectory` override for the engine help topics (default `content/help`, relative to the Hedron root — not under the data directory) |
| `Heartbeat` | Game-loop tick interval |
| `Admin` | Privileged account names |
| `CharacterDefaults` · `Death` · `Output` · `Logging` · `Shop` | Starting stats/abilities, death tuning, output color, log levels, shop buy/sell ratios |

The concrete keys and defaults live in the `appsettings.json` files and are not duplicated here.

**Where data lives — one setting.** Runtime state (the player database, simulation and playtest reports) lives under `Paths:DataDirectory`, default `data`. The shipped base `appsettings.json` points the world content, sim and playtest scenarios and balance standards at the committed `content/world/` explicitly, and an explicit location wins. A relative path resolves against the Hedron root: your checkout when run from source, the install folder when published. It never depends on the working directory or launcher.

| Situation | Set |
|---|---|
| Local development | nothing — the game world boots from `content/world/`, and runtime state lives in the checkout's gitignored `data/` |
| Runtime state elsewhere on this machine | `HEDRON_Paths__DataDirectory=C:\hedron-data` (holds `hedron.db` and reports; the world stays in `content/world/`) |
| A different content directory | `HEDRON_World__ContentDirectory=<path>` (plumbing, not a supported second world) |
| A deployment / container | `HEDRON_Paths__DataDirectory=/var/hedron`, mounted as one volume |

**Overrides.** `appsettings.{Environment}.json` (selected by `DOTNET_ENVIRONMENT`) layers over `appsettings.json`, and any setting can be overridden with a `HEDRON_`-prefixed environment variable (`__` separates sections), which wins over every file. Full rules: [`05-configuration.md`](docs/architecture/05-configuration.md#data-locations--one-rule).

## Learn more

- [`CLAUDE.md`](CLAUDE.md) — entry point for contributors and agents; architecture ground rules.
- [`docs/`](docs/) — architecture, reference catalogs, use cases, and the roadmap.
- [Using a local LLM](docs/deployment/local-llm.md) — optional; run the agent tooling on your own machine instead of a paid subscription.

## Community

Discussion and development chat: [Discord](https://discord.gg/BafNmpK).
