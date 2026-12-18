# Content-writing skill — world prose agent (playtest-program step 5b) (completed)

> Implemented 2026-12-16 → 2026-12-17: WP1–WP2 in [#182](https://github.com/dmbyer/Hedron/pull/182), WP3 in [#184](https://github.com/dmbyer/Hedron/pull/184) (branch work on `master`, ordinal targeting [#183](https://github.com/dmbyer/Hedron/pull/183) landed between them). Living docs: [world prose standard](../../design/world-prose-standards.md) · [`write-world-prose` skill](../../../.claude/skills/write-world-prose/SKILL.md) · [`content/world/style/`](../../../content/world/style/) · [world content ownership](../../features/world/world-content.md#content-ownership--one-game-world).

## Outcome

The game world's prose is now written to one documented standard, by a repo skill, with a committed record of the world's voice. The craft rules (hard rules H1–H8, the onboarding exemption, the precedence order, names and keywords, the character set and the banned-phrase list) live in [`docs/design/world-prose-standards.md`](../../design/world-prose-standards.md). The procedure (`/write-prose`: a world-bible interview, area briefs, and a draft → per-item approval → apply flow) lives in `.claude/skills/write-world-prose/`. This world's own choices live in `content/world/style/` (`world.md` plus one brief each for the hub, Band 1 and Band 2). Approved text lands only through the builder verbs, driven over telnet by a reusable PowerShell session module, and a structural field guard proves nothing but `name`, `description` and `keywords` changed.

The first job ran in full: the maintainer settled the setting through the interview (Faenhold, the East Fields, Greywood), and all **31 rooms, 3 areas, 9 mobs and 14 items** of the hub, B1 and B2 were drafted, self-checked, approved item by item and applied (106/106 rows, 31/31 room `look` checks). **Blueprint ids are unchanged.** There was no `Core/`, `Server/` or `Hedron.Web/` change, so no engine behavior moved.

## Behavior digest

**Requirements (R1–R18, as approved; the durable rule text now lives in the standard under H1–H8):**
- **Hard rules (non-overridable).** H1 voicing: prose never states what the player thinks or feels, and never uses second person except for fixed physical facts. H2 static only: no mobs, items, players, time or weather. H3 orientation: no facing assumptions, and exits are never contradicted. H4 accessibility: plain sentences, key fact first, 2–4 word title-case room names unique in their area. H5 brevity: about 35–45 words, with a ceiling near 65 for brief-marked important rooms. H6 mechanics honesty: boundary rooms keep a plain danger cue. H7 show over tell: at least two senses, no banned cliché. H8 consistency with the world lexicon.
- **Onboarding exemption.** A brief may mark rooms *onboarding*: a themed scene sentence that obeys H1–H8, then the D6 verb hints, up to about 80 words. A re-theme preserves every hint and its meaning.
- **Precedence.** Hard rules, then world lexicon and lore, then the area brief, then the per-run override, then personal style (diction, rhythm and imagery only), then skill defaults. A conflicting lower-layer instruction is dropped and named in the draft header.
- **Workflow.** Interview mode writes the world guide only on approval. A run produces a draft set (id, current text, proposed text, word count, per-rule check) before anything changes. Each item is approved, edited or rejected, and only approved or edited items are applied, through the tooling (D19). The agent then verifies the world still loads and tests pass.

**Postconditions (all met):**
1. The standard exists and `output-standards.md` links to it and back.
2. The skill and the `/write-prose` command exist and link the standard by H-id without restating it (INV-27).
3. The skill, command and doc map are indexed (`.claude/README.md`, `00-overview.md`, `09-documentation.md`, `world-content.md`).
4. `content/world/style/world.md` and `areas/area.{hub,b1,b2}.md` exist and are approved, each brief opening with `important`/`onboarding` front matter; the loader ignores them.
5. All 31 rooms, 3 areas, 9 mobs and 14 items were decided by the maintainer; rejected items are byte-for-byte unchanged.
6. Ids are unchanged and no non-prose field changed, checked structurally by `FieldGuard.ps1` (a YAML deep-equal outside `name`, `description` and `keywords`, not a line diff).
7. Every applied room passes H1–H8 (or the onboarding exemption); every D5 danger cue and D6 verb hint survives.
8. Room names are unique per area; mob and item names are article-led; the first keyword is the name's head noun and need not be unique.
9. Every change went through a builder verb in a live admin session, confirmed in the driver's `result.json`; nothing was hand-edited in YAML.
10. The world README, `hub-smoke.yaml` comments and in-flight plans use the new names (with a crosswalk in the drops plan); completed records are left as history.
11. `dotnet build` and `dotnet test` green on the re-themed world (2654 tests at WP3 close-out).
12. No personal-style content is in the repo.

**Main flow (one re-theme run per area):** invoke → load layers in precedence order → read the area read-only from content (deriving boundary rooms and co-spawn sets) → draft and self-check into `data/prose-drafts/` → per-item approval writes an `apply.json` → `apply.ps1` teleports and sets each field, then runs `look` to confirm → stop the host, run `FieldGuard.ps1`, reboot and run tests → report.

## Shipped pieces

| Surface | Location |
|---|---|
| World prose standard (H1–H8, onboarding exemption, precedence, names and keywords, character set, banned phrases, rationale, sources) | `docs/design/world-prose-standards.md` |
| Skill: modes, layering, self-check, approval, apply, report | `.claude/skills/write-world-prose/SKILL.md`, `interview.md`, `draft-format.md` |
| Reusable telnet session module (connect, login, prompt wait, ANSI strip, loopback guard) for any scripted agent walk | `.claude/skills/write-world-prose/apply/HedronTelnet.psm1` |
| Prose apply plan (login as `Admin`, `teleport` then `set` / `areaset` / `setmob` / `setitem`, `look` check, `result.json`) | `.claude/skills/write-world-prose/apply/apply.ps1` |
| Structural field guard | `.claude/skills/write-world-prose/apply/FieldGuard.ps1` |
| Driver procedure and safety rules | `.claude/skills/write-world-prose/apply/README.md` |
| Thin command wrapper | `.claude/commands/write-prose.md` |
| World style guide and area briefs | `content/world/style/world.md`, `content/world/style/areas/area.{hub,b1,b2}.md` |
| Re-themed prose (ids unchanged) | `content/world/{rooms,areas,mobs,items}/*.yaml` (57 files, via the driver only) |
| Characterization test pinning `RestOfLine` parsing | `Hedron.Tests/Commands/CommandArgumentParserTests.cs` |
| Doc touches | `output-standards.md` scope link, `world-content.md` ownership row and lore bullet, `09-documentation.md` fact rows, `00-overview.md` doc map, `.claude/README.md`, `content/world/README.md` (Style files section, new names), `hub-smoke.yaml` comments, `phase-5-content-drops.md` names crosswalk, `architecture-reviewer.md` pointer |

## Tests shipped

- **New:** `CommandArgumentParserTests` (unit/characterization) pins `RestOfLine`: apostrophes, commas, semicolons, double quotes and `<item>` placeholders come back verbatim; leading whitespace is skipped and trailing whitespace trimmed; a `Token, Token, RestOfLine` schema (the `setitem` shape) binds the id, property and full sentence. This is the driver's contract, and no test covered it before.
- **Existing guards that proved no drift:** `GameWorldFixtureTests` (rooms, coordinates, connectivity; `style/` ignored), `GameWorldConformanceTests` and `GameWorldLadderTests` (values, bands, coin, ladder unchanged), `GameWorldHubSmokeGolden` and the playtest tests (the walker resolves the first keyword and name from the template at run time, so re-themed keywords are exercised end to end), `SimulateRunModeTests`.
- **Procedure checks (manual, recorded in the PRs):** the dry-run stream; the WP1 live idempotence smoke (9/9 with `git diff content/world` empty, on both the register and authenticate paths); failure-path and refusal checks; field-guard positive and negative cases; per-area `result.json` all-success; a telnet `look` spot check of every onboarding and boundary room.
- **Skipped on purpose:** prose quality and wording (the skill's self-check plus maintainer approval; the CI guard is deferred), the driver's socket I/O (outside the engine suite), the `keywords` split (thin plumbing over already-tested builder methods), and the inert style files.
- `dotnet test` green: 2567 at WP1, 2654 after the re-theme. A review pass after this sync is the only thing not re-run here; the sync itself changes docs only.

## Decisions

**Maintainer decisions (do not relitigate):**
1. **Scope:** all world prose (rooms, areas, mobs, items; names, descriptions, keywords). Help bodies are out.
2. **Apply path:** draft → per-item approval → apply through tooling (D19). Rejected: draft-only with manual apply; direct apply reviewed in the git diff.
3. **Config home:** a committed world style guide plus per-area briefs, universal rules in the standard, per-run overrides in the prompt.
4. **Personal style:** an optional, uncommitted layer below the hard rules and the world lexicon.
5. **First job:** interview, then re-theme the hub, B1 and B2 **keeping blueprint ids**. Rejected: renaming ids in the same slice.
6. **Rules H1–H8:** length revised by the maintainer to a 35–45-word target with a 65-word ceiling for important rooms. Rejected: an absolute ban on "you".
7. **Lore source:** a skill-guided world-bible interview. The agent does not invent the setting.
8. **Checks:** a skill-side self-check only. A CI prose guard is deferred.
9. **Onboarding rooms:** a brief-marked exemption (scene sentence plus verb hints, about 80 words). Rejected: deferring hub rooms for an engine hint field.
10. **Advisor:** the rules get their own design doc; the apply path is builder verbs over telnet with a shipped driver; personal style is a user-level skill found by the name `personal-writing-style`.
11. **Planner forks:** identity drift is allowed and flagged; the driver is PowerShell; keywords are single lowercase words with the head noun first, and **first-keyword uniqueness was rejected** in favor of ordinal targeting, which made ordinal targeting ([record](ordinal-targeting.md)) a prerequisite for WP3.

**Design rationale (absorbed from the plan's Design Notes):**
- **Three homes, one fact each (INV-27, INV-30).** The rules change with the craft, the procedure with the tooling, and a world's choices with the world. The standard owns the rules and the skill links to them by H-id, never restating them, or the two copies would drift. The world's setting, lexicon and area briefs are world content, so they live in `content/world/style/`.
- **Style files are inert text.** `WorldContentLoader` reads only the kind folders and the help participant reads only `help/`, so no engine code reads `style/` (INV-33 untouched, INV-18 n/a because it isn't gameplay state). The brief front matter lists only what can't be derived (`important`, `onboarding`), so a future guard can read per-room exemptions without parsing prose. Boundary rooms are **derived** from exits and `areaId` and never listed, keeping one fact in one place.
- **The apply path is the existing builder verbs, with no new write seam.** Every in-scope field already has a verb; each updates the template and live instances (INV-21) and writes YAML through the content writers, and each publishes a `*PropertySetByAdminEvent` that `AdminAuditHandler` records. All four verbs take `RestOfLine`, verbatim and unquoted, so values must be sent unquoted (a wrapping quote would be stored literally). `keywords` splits on single spaces and replaces the whole list. The authoring JSON API writes only mobs by design (client-tier bakeoff), and widening it was deferred rather than smuggled into a tooling slice.
- **The telnet session core became reusable (INV-19).** B1 and B2 each wrote a throwaway walker, and the prose driver would have been a third copy, so the session logic shipped as `HedronTelnet.psm1` for any agent walk, including B3's D27 walk. Scripted builder verbs are real tooling under D19; D19 excluded scripted *editor* driving, not the game's own verbs.
- **Driver safety.** Credentials come from environment variables, never config or output (the password is replaced by a placeholder in reports and dry runs). It refuses a non-loopback host without `-AllowRemote`, because the committed `Admin:PrivilegedNames ["admin"]` makes `Admin` privileged anywhere. It refuses to run while `Hedron.Web`'s port is listening, because the editor catalog is a second writer of the same YAML (INV-31). The Server host must be started from the checkout being re-themed.
- **Admin identity is the bootstrap allowlist.** B1 and B2 authored in the Blazor editor and never had an admin telnet driver. The driver registers or authenticates a local `Admin` character in `data/hedron.db`; the persisted `AdminPrivilegeComponent` layer is still deferred ([admin-privilege-elevation](../../implementation-plans/admin-privilege-elevation.md)).
- **Personal style is a user-level skill, found by name.** It sits outside every checkout, so it is visible in git worktrees, which a gitignored repo-local file would not be. It is used only at the personal-style layer (diction, rhythm, imagery) and never as a source of world facts.
- **Keyword continuity needed no alias or re-pin.** `hub-smoke.yaml` pins blueprint ids only, and the walker types the template's first keyword at run time, so a re-theme exercises it end to end. Old keywords are not kept as aliases by default, because a stale noun on a re-themed creature misleads players.
- **Drafts live in `data/prose-drafts/`** (gitignored, survives across sessions, which matters when approval for one area spans sittings). Entity grouping comes from content (an entity belongs to the area of the rooms that place it; shop stock to the area hosting the shop), never from id prefixes.
- **Character set.** H4 is concretized as plain ASCII punctuation: straight quotes, no em dash or ellipsis character, and no `<`/`>` outside onboarding verb-hint placeholders, because telnet clients vary in charset and screen readers voice typographic symbols inconsistently.

## Deviations / Follow-ups

**Deviations from the plan:**
- **Friction folded into the standard during WP3:** the first keyword of a measure phrase is the thing measured ("boots", not "pair"); and preserved onboarding verb hints are exempt from the banned-phrase list.
- **Code-mode review (2026-12-17): approve with nits, no INV violations.** `FieldGuard.ps1` now treats a comment-only YAML change to another world file (`hub-smoke.yaml`) as info rather than a failure, and the CI-guard backlog entry records that the guard must exempt bearing phrases and hints.
- **Identity drift: none.** No entity's head noun stopped matching its id, so the deferred id-rename entry has no drift map to inherit yet.
- **The mob-name capitalization deviation the plan meant to log was retired instead.** The plan expected to add "mob names start a room-view sentence in lowercase" to `output-standards.md` Known deviations. The ordinal-targeting slice reworked the room view (one capitalized sentence per row), so there is nothing left to log.
- **The ordinal-targeting prerequisite shipped as its own slice** ([record](ordinal-targeting.md)), merged between WP2 and WP3 as planned.
- **No `world-content.md` "World style files" section** was added beyond the ownership row and the lore bullet; the rationale is in the standard and in this record.

**Follow-ups and debt (all in [`../backlog.md`](../backlog.md)):**
- Widen the authoring JSON API to rooms, areas and items, if the telnet apply driver becomes real friction or the client-tier gate resolves toward a JSON-backed editor.
- A CI prose guard over the game world (word ceilings per front-matter class, banned phrases, symbol runs, duplicate room names, directions with no exit), which must exempt bearing phrases and onboarding hints. The brief front matter was shaped for it.
- Re-theme the Band 1–2 blueprint ids. B3 is the natural boundary: author it with themed ids from the start, then rename B1–B2 to match.
- **Next in sequence:** B3's area name and prose come from a brief written with this skill, ahead of the content drop. PT-3 (scripted bots) still runs before B3.
