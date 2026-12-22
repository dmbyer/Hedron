# Phase 5 content drops B1 → B2 → B3 (completed)

> Shipped 2026-11 to 2026-12-20. Living docs: [world README](../../../content/world/README.md) · [world content](../../features/world/world-content.md). Per-drop records: [B1](phase-5-content-drop-b1.md) · [B2](phase-5-content-drop-b2.md) · [B3](phase-5-content-drop-b3.md).

## Outcome

Slices 6–8 of the [Phase 5 program](phase-5-content-baseline.md) turned a three-room hub skeleton into the Tier-0 baseline region: a finished hub and three hunting areas chained hub → B1 → B2 → B3. This file keeps the shared requirements and checklist (the D-numbers the per-drop records cite). "Dev-world" means the game world.

## Behavior digest

### Scope

**In scope:**
- **B1 drop (slice 6):** finishes the hub (onboarding path, shop, gate toward B1) and adds the B1 area, B1 mobs, B1 found items, the B1 shop rows and the CI conformance guard (D1–D20).
- **B2 drop (slice 7):** adds the B2 area, mobs, found items and shop rows, chained beyond B1.
- **B3 drop (slice 8):** adds the B3 area, mobs, found items and shop rows, chained beyond B2.
- **Per-drop closure:** the drop checklist (D21–D27), including the authoring-friction log and the band's target numbers recorded in prose.

**Out of scope (confirmed):**
- **All program-level exclusions** ([program Scope](phase-5-content-baseline.md#scope)): Tier 1+, mob AI and aggro, mob item drops, death penalties, new abilities, a tutorial zone, and so on.
- **World help overlays.** The engine layer already meets program R18 (D18).
- **Starting gear.** Characters start with no items and zero coin (D15).
- **Tuning changes inside a drop.** Oracle, standards, constants, the anti-grind floor and the XP-cost curve are out of drop scope; each tuning need found becomes its own R30 slice under `balance-tuning` (D25).
- **Bot verification of drops.** PT-2 hasn't shipped. Bots start checking drops when it lands; it isn't a drop prerequisite.
- **Thresholds in the `playtestExpectations` standards family.** That family ships with PT-2. Drops record targets in prose (D24), and PT-2 or slice 9 ports them.
- **Hand-written YAML** as the authoring path (D19).

### Behavioral requirements

**A. Region topology (all drops)**
- **D1.** The region totals **about 45 rooms**: hub about 10 (the existing 3 plus an onboarding path of about 5, the shop room, and a gate room toward B1), B1 about 10, B2 about 12, B3 about 12. Every room has grid coordinates (`x`/`y`/`z`) placed through the grid editor.
- **D2.** The areas form a **chain**: hub → B1 → B2 → B3. The only way into B2 is through B1, and the only way into B3 is through B2. The distance gradient (program R4) follows from the geography.
- **D3.** **Full connectivity** (program R6). Every room is reachable from `room.hub.square` and has a path back. There are no one-way exits and no dead ends without a return.
- **D4.** Area names were authored **functional** (`Band 1 Field`, `Band 2 Woods`). *Superseded 2026-12-17:* the content-writing skill re-themed the hub, B1 and B2 into the world's setting (Faenhold, the East Fields, Greywood), so B3's name comes from its brief in `content/world/style/areas/`, written with the [`write-world-prose`](../../../.claude/skills/write-world-prose/SKILL.md) skill. Each hunting area carries the designation `Tier 0, Band n–n` ([area designation](../../features/world/area-model.md#area-designation)). The hub stays undesignated, `pvp: false`, with no hostile spawns (program R3).
- **D5.** Room descriptions at each area boundary say plainly that the next area is more dangerous. The descriptions are generic, with no lore (program R1).

**B. Hub (B1 drop)**
- **D6.** The **onboarding path** is a short sequence of hub rooms starting at `room.hub.square`. Its descriptions name the core verbs in context: `look`/movement, `help`, `score`/`progress`, `inventory`/`wear`, `consider`/`kill`, `list`/`buy`/`sell`, and what happens on death. It leads the player toward the B1 gate (program R17).
- **D7.** A **General Store** room in the hub holds one shopkeeper mob. The shopkeeper:
  - has `protection: untargetable, effectimmune`;
  - has a `shop:` block in the default currency;
  - stocks the per-band base rows (D13);
  - buys any item with `Value > 0` (existing sell behavior).
- **D8.** The world start and the default respawn point stay `room.hub.square`. `world.yaml` is unchanged (program R15).

**C. Mobs (each drop, for its band)**
- **D9.** Each drop adds **at least 3 mob templates** in its (Tier 0, Band n) cell. Each is `type: creature` and tagged with its Tier and Band, and the band-drift audit reports it in-cell (program R7, R23).
- **D10.** Mob names are **generic creature nouns with no band in the name** (e.g. "rat", "wolf"). The band is telegraphed by `consider`, the area name and the descriptions. Each mob has usable keywords for `kill` and `consider` targeting.
- **D11.** Every hunting mob has a **currency-loot range** that rises by band per kill (B3 > B2 > B1, program R8). No hub mob is hostile, and no mob starts combat (program R10; no aggro mechanic exists).
- **D12.** Hunting mobs are placed by **room spawn rules** with respawn delays. One player hunting an area must never leave it permanently empty during a session (program R9).

**D. Items and economy (each drop, for its band)**
- **D13.** The General Store sells **one weapon and one armor piece per band**, each tagged in that band's cell. Each is priced so that the band-n pair is affordable from band-n hunting within the band's stated coin-to-upgrade target (D24; program R11).
- **D14.** Each hunting area has **room spawn slots for found items** (program R12):
  - mostly **junk** with `Value > 0` and no Tier/Band tag;
  - **1–2 gear slots** of modest in-cell gear on longer respawn delays.
- **D15.** **B1 found items include a basic weapon**, so a fresh character with no starting gear and zero coin (program R13) has a free first weapon before the first store upgrade. Characters receive no starting items.
- **D16.** Every authored item that carries power is tagged with its Tier/Band and in-cell under the audit (program R14). Every found item and every shop item has `Value > 0`.

**E. Numbers (each drop)**
- **D17.** The agent **proposes every concrete number** in the drop PR, with its derivation. The derivation uses the oracle's `TargetRange(tier, band)` for mobs and gear, and the band's coin-to-upgrade target for loot ranges and prices. The numbers covered are: mob stats, XP scale, coin ranges, item values and stats, shop prices (derived from Value), spawn counts, respawn delays and densities. **The maintainer approves the numbers before merge.**

**F. Help**
- **D18.** **No world help overlays.** The engine topics (`getting-started`, `combat`, `death`, `shops`, `progression`) meet program R18. Each drop checks that they still read correctly against the real layout. If a topic reads wrong, that is fixed in the engine topic (if it is generic) or flagged. It is not papered over with a world overlay.

**G. Authoring method (each drop)**
- **D19.** The agent authors **only through the real tooling**, never by hand-writing YAML: the Blazor editor and grid editor (driven in the browser pane), the builder verbs on a plain host, and the authoring API. If the tooling can't author a needed field, the agent logs the gap (D23) and either works around it through another real surface or spins out an R30 slice (program R30, R31).
- **D20.** **CI conformance guard** (B1 drop). the game world's fixture tests are extended so that every PR checks:
  - each designated hunting area has ≥3 mobs in its cell;
  - every hunting mob has a currency-loot range, and the ranges rise by band;
  - every found or shop item has `Value > 0`;
  - every hunting area is designated;
  - the band-drift audit and the out-of-designation check report no findings;
  - connectivity holds (already guarded).

  The rules must be written so the B2 and B3 drops satisfy them without editing the guard. The test shape is the planner's call.

**H. Drop checklist (closes each drop's PR)**
- **D21.** The band-drift audit and the out-of-designation check come back **clean** (program R23).
- **D22.** The **baseline sim sweep** has run against the drop's mobs, and its report is reviewed in the PR (program R24).
- **D23.** The drop's `completed/` record carries an **authoring-friction log**: time spent, tooling pain points, multi-step workarounds, editor defects, and the R30 slices spun out. Entries are tagged **agent-observed**.
- **D24.** The band's **target numbers are recorded in prose** in the drop's `completed/` record and the game world README. The targets are time to first kill, kills per track improvement, coin to first upgrade, deaths per hour, and a fresh character's win rate. Each number is either stated or explicitly marked "descriptive". PT-2 (or slice 9) ports them into the `playtestExpectations` family when it lands (program R25).
- **D25.** Any **tuning need** the drop surfaces (the *trivial* floor, `consider` cut-points, the XP-cost curve, oracle weights) is filed as an R30 slice or backlog entry. It is not changed in the drop.
- **D26.** **Connectivity and the CI guard pass**, and `dotnet build` and `dotnet test` are green (INV-25).
- **D27.** A **manual smoke walk** on the plain host walks the band's part of the loop: reach the area, `consider` a mob, kill it, loot coin, collect and sell a found item, and (from B1 on) buy and wear the band's upgrade. The B3 drop also covers dying in B3 and respawning in the hub. The walk is recorded in the PR.

### Edge cases & failure behavior

- **Area temporarily cleared:** spawn rules refill it on their delays (D12). The smoke walk and later bots treat this as waiting, not stuck.
- **Fresh character walks straight to B3:** this is allowed. The chain forces them through B1/B2, and boundary descriptions (D5) plus `consider` are the warning.
- **Death deep in B3:** the character respawns at `room.hub.square` and walks back through B1/B2. Nothing is lost, since there is no aggro.
- **Player sells their B1 found weapon:** this is allowed. The buy-back shelf protects the mistake (existing shop behavior).
- **Shopkeeper targeted:** `kill`/`consider` refusal per `untargetable`. The till-seeding debt ([backlog](../backlog.md)) can't be reached.
- **The B1 gear pair is affordable before any B1 kill:** this can't happen, since characters start with zero coin.

## Decisions

### Resolved decisions

*(Confirmed by the user on 2026-11-01. Do not relitigate.)*

1. **Authoring:** the agent authors through the real tooling (editor in the browser pane, builder verbs, authoring API) and never hand-writes YAML. The maintainer reviews. Rejected: the maintainer authors by hand; agent-written YAML plus a human editor pass.
2. **Topology:** a chain, hub → B1 → B2 → B3. Rejected: spokes off the hub with corridors.
3. **Thresholds:** recorded in prose per drop, and ported when PT-2's family lands. Rejected: blocking drops on PT-2; deferring all thresholds to slice 9.
4. **Seed shape:** one file with per-drop scope. Rejected: three seed files.
5. **Defaults approved as proposed:**
   - B1 builds the whole hub;
   - about 45 rooms;
   - a weapon and an armor piece per band;
   - no starting gear;
   - generic mob names without the band;
   - junk plus 1–2 gear found-item slots;
   - no world help overlays;
   - tuning moves become R30 slices;
   - a CI conformance guard.
6. **Numbers:** the agent proposes them with derivations, and the maintainer approves before merge. Rejected: the maintainer states them up front.
7. **Friction evidence:** the agent's log is tagged *agent-observed*. The maintainer adds a human-pass note on at least one drop before the Phase 5 → 6 client-tier gate. Rejected: treating agent friction as sufficient on its own.

## Design notes

*(Durable rationale. It survives into each drop's `completed/` record and the game world README.)*

- **The drops are content, not a feature.** They add no component, system, event or persistent state, so most of the checklist has nothing to bite on. That is why B2 and B3 skip the plan template. Only B1 carries non-content work (the guard, the profile key, the scenario convention), and that is all it puts through `/new-plan`.
- **The game-world conformance guard is policy, not an engine rule.** "≥3 mobs per cell, coin rising by band, every found item worth more than 0" describes what the game world promises as the baseline. It is not something every world must satisfy, so it lives in the game-world fixture tests, beside connectivity, and not in `IBalanceAuditSystem` or `AreaPlacementCheck`. The guard reuses the engine's own judgements (the band-drift audit, `AreaPlacementCheck.Sweep`) for "in-cell" and "in-designation". It never re-derives them, so it can't drift from what the editor shows.
  - **Shaped for later:** if coverage checks are ever wanted as an engine check, the game-world rules promote to an authorable "content coverage" check in BalanceInspection, with the game world's thresholds as one configuration. The guard's rules are written as named predicates over loaded templates so that move is a refactor, not a rewrite. No backlog entry is added: nobody has asked for it.
- **Sim scenarios are world content.** A scenario naming game-world mobs by blueprint id belongs to the game world, just as PT-2 places playtest scenarios in `content/world/playtest/`. They live in `content/world/sim/`, and the base configuration points `Simulation:ScenarioDirectory` there. Then the editor's sim page, the `simulate` run mode and balance closure all see the same committed set. `WorldContentLoader` reads only `areas/`/`rooms/`/`items/`/`mobs/`, so the folder is never loaded as templates. Reports stay under `data/` (gitignored, run output).
  - **Convention per band:** one `Combat` scenario per mob (the cell's reference build vs. the mob, graded by the existing outcome tolerances), plus one `ProgressionRate` scenario per band. The kill-only blind spot for use-based XP stays a known gap ([balance.md](../../design/balance.md#known-gaps-tracked-in-backlogmd)).
- **The authoring surface is the Blazor editor, on purpose.** The client-tier gate decides Blazor vs. React from authoring-friction evidence ([client-tier.md](../../design/client-tier.md#decision-gate)), so the agent authors through the editor in the browser pane, and its pain points are exactly the evidence the gate needs. The authoring JSON API stays as narrow as it is (mobs only, scoped to the bakeoff). Widening it to make agent authoring cheaper would trade away the evidence and expand a surface the gate hasn't decided on.
- **Playing the game before PT-1 exists is a throwaway telnet script.** The agent drives a plain Server through a small TCP client kept in its scratchpad, never committed, for builder verbs and the D27 smoke walk. The transcript goes in the PR. This is deliberately not a harness: PT-1/PT-2 are the harness, and once PT-2 ships, a drop's walk can become a committed playtest scenario.

### Resolved decisions (advisor intake)

*(Confirmed by the user on 2026-11-01. Do not relitigate.)*

1. **Game driver:** a throwaway, uncommitted telnet script in the agent's scratchpad, used for builder verbs and the D27 walk, with the transcript in the PR. All authoring goes through the Blazor editor in the browser pane, and the JSON API is not widened. Rejected: the maintainer walks each drop; blocking drops on PT-2.
2. **Sim scenarios:** committed in `content/world/sim/` (per mob: combat vs. the cell reference build; per band: progression rate), with the base configuration pointing `Simulation:ScenarioDirectory` there. Rejected: uncommitted scenarios under `data/`.
3. **Cadence:** `/new-plan` and the spec gate for the B1 drop only. B2 and B3 run off the D21–D27 checklist, each with a code gate on its PR. Rejected: a plan per drop; no plans at all.
4. **Guard scope:** a game-world fixture test only, reusing the engine's audit and placement judgements. Promotion to an engine check is shaped for later, with no backlog entry. Rejected: a reusable engine coverage check now.

**Advisor calls** *(cheap to veto at planning)*:
- **A gap that blocks a drop parks the drop's branch.** The R30 slice lands on master first, and the drop rebases onto it. A gap with a real-surface workaround is logged and the drop continues.
- **The guard derives its band list from designated hunting areas.** It doesn't hard-code B1–B3. B1 passes alone, and B2/B3 pass without editing the guard.

## Deviations / Follow-ups

- B1 stopped on a gear-banding gap, closed by gap slices [5c](power-contribution-budget.md), [5d](balance-calibration.md) and [5e](combat-stat-scale.md). Its executed plan is summarised in the [B1 record](phase-5-content-drop-b1.md).
- B3-OQ3 (`consider` probes inflating `failedCommandRate`) is resolved: the [acceptance golden](acceptance-golden.md) counts a refused poll as waiting.
- The maintainer's own authoring-friction note, meant for one drop before the client-tier gate, was not written.
