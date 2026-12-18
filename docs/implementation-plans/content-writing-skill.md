# Content-writing skill — world prose agent

- **Status:** `partial` (requirements seed from `/refine`, 2026-12-16; architecture brief from `/advise`, 2026-12-16; full plan from `/new-plan`, 2026-12-16; spec review 2026-12-16: approve with nits, all applied. **WP1 done 2026-12-16:** standard, skill, command, driver, field guard, doc touches and `CommandArgumentParserTests`. Exit criteria met: dry run; live idempotence smoke 9/9 with `git diff content/world` empty, on both the register and authenticate paths; failure-path and refusal checks; field guard positive and negative cases; `dotnet test` 2567 green. **WP2 done 2026-12-16:** world-bible interview; `content/world/style/world.md` (C1) and the Faenhold, East Fields and Greywood briefs (C2) approved, with the maintainer's personal style layered into the briefs; `dotnet test` green with `style/` present. **WP3 done 2026-12-17:** hub, B1 and B2 drafted, approved per area (C3a/b/c, all items approved) and applied through the driver: 106/106 rows, 31/31 room `look` checks; 57 world files (31 rooms, 3 areas, 9 mobs, 14 items) pass the field guard, ids unchanged; `dotnet test` 2654 green; clean host boot. README, `hub-smoke.yaml` comments and `phase-5-content-drops.md` display names updated. Friction folded into the standard: the keyword head noun of measure phrases, and the hint exemption from the banned list. Identity drift: none. **Code-mode review 2026-12-17:** approve with nits, no INV violations; the field guard now treats a comment-only YAML change (`hub-smoke.yaml`) as info instead of a failure, and the CI-guard backlog entry notes the bearing-phrase exemption. Next: ship (`sync-roadmap`))
- **Actors:** Author (the maintainer or another content author), Writing agent (Claude running the skill), Player (reads the prose), Screen-reader player
- **Module:** **none in `Core/`.** This is a tooling, docs and content slice with three homes:
  - the rules in `docs/design/world-prose-standards.md`;
  - the procedure in `.claude/skills/write-world-prose/`, with a thin `/write-prose` command;
  - the world's own choices in `content/world/style/`.

  No engine or web code changes (see Design notes).
- **Description.** This is the **content-generation skill** that the playtest program schedules as step 5b ([sequencing](playtest-automation-program.md)) and that [single-game-world](../roadmap/completed/single-game-world.md) names as the owner of re-theming. It is a repo skill that writes and re-themes all of the world's authored prose: room names and descriptions, area descriptions, and mob and item names, descriptions and keywords. It works to a researched house standard (voicing, brevity, screen-reader accessibility), which is configured per world and per area by committed style files. An author can also layer a personal writing style on top, from outside version control. The agent drafts, the author approves, and the agent applies approved text through the real authoring tooling. Its first job is to set the game's setting through a world-bible interview, then re-theme the hub and Band 1–2 prose while keeping blueprint ids.

## Requirements

*(In-flight. The planner absorbs this into Preconditions/Postconditions and Main flow. The file disintegrates on ship per the [plan lifecycle](README.md).)*

### User stories

- **Author: set the world's voice.** As an author, I want the skill to interview me about setting, era, tone, taboos and proper nouns and write a world style guide for my approval. Then every later generation run writes in one consistent voice.
- **Author: theme an area.** As an author, I want to write or have drafted a per-area brief (biome, motifs, landmarks, danger cue strength, onboarding rooms). Then the agent can re-theme or newly write that area without me restating it every run.
- **Author: review before anything lands.** As an author, I want to see each proposed text beside the current text, with its rule self-check, and approve, edit or reject it per item. Then nothing reaches the world without my sign-off.
- **Author: bring my own style.** As an author, I want to keep a personal style skill outside the repo that shapes diction, rhythm and imagery whenever I run the content skill. The game's hard rules and lore still win.
- **Writing agent: apply only through tooling.** As the writing agent, I apply approved text only through the authoring API, editor or builder verbs (drop rule D19). The world stays valid and edits show in `git diff`.
- **Player.** As a player, I want room text that sets a scene in a few sentences without telling me how I feel. I read it quickly, and the exits, items and creatures the game lists below it are never contradicted.
- **Screen-reader player.** As a screen-reader user, I want plain prose sentences with the most important fact first and no symbol art. I can skim or skip a description after its first sentence.

**Main scenario (re-theme an area).** The author invokes the skill naming `area.b1` and an optional per-run override ("autumn, more decay"). The agent reads the world style guide, the area brief, the author's personal style (if present), and the area's current rooms, mobs and items with their real exits and spawns. It produces a draft set: for each entity, the current text, the proposed text, word count, and a hard-rule checklist result. The author approves some, edits some and rejects some. The agent applies the approved and edited text through the authoring tooling. It reports what changed, and a validation or audit check confirms the world still loads clean.

### Scope

**In:**
- A repo skill under `.claude/skills/` that holds the procedure and a self-check checklist *(superseded by advisor decision 1: the rules, including H1–H8 and the banned-phrase list, live in `docs/design/world-prose-standards.md`)*. It also has two modes: a **world-bible interview** and **write/re-theme**.
- Committed **world style files** in `content/world/`: one world style guide (setting, voice, lexicon) and per-area briefs.
- An optional, local, **personal style layer**, never committed and never required.
- A draft → approve → apply workflow through the real tooling.
- **First job:** run the interview to produce the world style guide, write briefs for the hub, Band 1 and Band 2, then re-theme all their prose. That covers names, descriptions and keywords of rooms, areas, mobs and items. **Blueprint ids are kept.**

**Out (confirmed):**
- Blueprint-id renames. They touch scenarios, goldens and sims, so they get a separate slice.
- Help-topic bodies. They follow help and output rules.
- Dynamic room descriptions (time and weather tint): a horizon item in [feature-horizon](../design/feature-horizon.md).
- A screen-reader or brief output *mode* in the engine: the horizon/backlog "Color themes / accessibility" item.
- A CI prose-lint guard. Its checks stay skill-side for now; see Open questions.
- An engine "hint" line separate from descriptions. The tutorial-room exemption stands in for it.
- Prose in the `generate` CLI, which stays structural.

### Behavioral requirements

**Hard rules (non-overridable by world config, per-run settings or personal style):**

- **R1 — H1 Voicing.** Prose never states what the player thinks, feels, decides, notices, or does ("you feel uneasy", "you decide", "you shiver", "you notice"). Mood is carried by concrete cause: light, sound, smell, texture, decay. Second person is avoided. Where it is used, it states only a fixed physical fact ("low enough to stoop under"). Exception: onboarding rooms (R10).
- **R2 — H2 Static only.** Room descriptions never mention mobs, items, players, time of day, weather, or any state that spawns, moves or changes. The A8 room view lists those separately ([output-standards A8](../design/output-standards.md#a8--room-view)).
- **R3 — H3 Orientation and exits.** No arrival-direction or facing assumptions ("ahead of you", "behind you"). Exits may appear as landmarks, but the prose never contradicts the room's real exits, never names an exit that doesn't exist, and never presents a listed exit as blocked.
- **R4 — H4 Accessibility.** Plain prose sentences only. No ASCII art, box or rule characters, symbol runs, all-caps emphasis, or meaning carried by layout or color. The most salient fact comes first, so a reader can skip after sentence one. Room names are 2–4 words, title case, and unique within their area.
- **R5 — H5 Brevity.** Room descriptions target **~35–45 words** (about 2–3 sentences). The ceiling is **~65 words**, allowed only for rooms the area brief marks *important* (landmark or anchor rooms). Area descriptions follow the same target. Mob and item descriptions are one sentence, and their names are short article-led noun phrases ("a grey wolf"), per the output-standards article rule.
- **R6 — H6 Mechanics honesty.** Boundary rooms keep a plain danger cue that the next area is more dangerous (drop rule D5). Prose never implies an interactable, exit, item or creature that the world doesn't have.
- **R7 — H7 Show over tell.** Each room description draws on **at least two senses**. It avoids every phrase on the skill's banned-cliché list ("eerie silence", "it is very dark", "you see", "you feel", and so on).
- **R8 — H8 Consistency.** Proper nouns, preferred terms and forbidden words follow the world style guide's lexicon. Anachronisms the guide forbids are refused.

**Configuration and layering:**

- **R9 — Designer settings.** The world style guide and per-area briefs can set:
  - setting, era and tech level;
  - genre and tone palette;
  - reading level;
  - lexicon (proper nouns, preferred terms, forbidden words);
  - biome or climate;
  - recurring motifs and sensory emphasis;
  - length target within R5;
  - danger-cue strength across the band gradient;
  - naming conventions for rooms, mobs and items;
  - aspect-affinity flavoring;
  - per area: landmark and important rooms, onboarding rooms, and how the area connects to its neighbors.

  Any setting can be overridden for a single run from the prompt. Run overrides are not persisted unless the author asks for the brief to be updated.
- **R10 — Onboarding-room exemption.** A per-area brief may mark rooms as *onboarding*. Their descriptions are a short themed scene sentence that obeys R1–R8, followed by the verb hints. The hints may address the player and name commands, and the room may run to **~80 words**. A re-theme preserves every existing D6 verb hint and its meaning.
- **R11 — Precedence.** Hard rules (R1–R8, with R10 as the only sanctioned exception) come first. Then world lexicon and lore. Then the area brief. Then the per-run override. Then the personal style (diction, rhythm, imagery only). Last come the skill's defaults. When a lower layer conflicts with a higher one, the agent drops the lower-layer instruction and says so in the draft.
- **R12 — Personal style layer.** The skill looks for an optional personal style outside version control, at a user-level skill or a gitignored repo-local path; the advisor or planner picks the mechanism. Absent, the skill runs unchanged. Present, the draft header names it as in use. Nothing from it is copied into committed files. *(Advisor and planner: a user-level skill named `personal-writing-style`, including the plugin-namespaced form `<plugin>:personal-writing-style`, or a skill named in the run prompt.)*

**Workflow:**

- **R13 — World-bible interview.** An interview mode asks the author about setting, era, tone, taboos, proper nouns and motifs, in proposal-first rounds. It writes the world style guide only on approval. It can be re-run to revise the guide.
- **R14 — Draft set.** A write or re-theme run produces a reviewable draft before any change, with an entry per entity: the id (for the author), current text, proposed text, word count, and a pass/fail line per hard rule. Drafts are uncommitted working material.
- **R15 — Per-item approval.** The author can approve, edit or reject each item. Only approved or edited items are applied, and rejected items stay unchanged.
- **R16 — Apply through tooling (D19).** Approved text is applied only through the authoring API, Blazor editor or builder verbs, never by hand-editing YAML. If the tooling can't set a field, the agent logs it as a gap and does not work around it by hand.
- **R17 — Post-apply check.** After applying, the agent confirms the world still validates and loads clean (audit/integrity and `dotnet test` green), and reports the changed entities.
- **R18 — Self-check before presenting.** The agent checks every draft against the R1–R8 checklist and fixes violations before showing them. It flags any item it couldn't make compliant rather than hiding it.

### Edge cases & failure behavior

- **No world style guide yet.** Write/re-theme mode refuses and offers to run the interview (R13) first.
- **No brief for the target area.** The agent proposes a brief draft for approval before writing prose.
- **Personal style contradicts a hard rule** (e.g. "lots of 'you feel'"). That instruction is dropped and named in the draft header (R11).
- **Run override contradicts the lexicon** (e.g. a forbidden word). It is refused with the reason, and the rest of the override applies.
- **Exit in prose doesn't match real exits**, for example after a later builder `dig`. This counts as a self-check failure on the next run touching the room. Detecting it world-wide is parked (CI guard).
- **Tooling can't author a field.** The gap is logged and the item is reported as unapplied (R16).
- **A room is both onboarding and a boundary.** R10 and R6 both apply: a scene sentence, the danger cue and the verb hints, within ~80 words.
- **Duplicate room name within an area.** This is a self-check failure, and the agent proposes distinct names.

### Sample output

Room view of a re-themed field room (illustrative wording; A8 frame per [output-standards](../design/output-standards.md#a8--room-view)):

```

Field Center
Long grass closes over a crossing of game trails, the stalks bent
flat where something heavy passes. The air smells of crushed clover
and, faintly, of musk.
Exits: north, south, east, west
a small snake is here.
```

Onboarding room under R10 (scene sentence, then hints):

```

General Store
Shelves of rope, oil and boot leather crowd a low room that smells of
tallow. 'list' shows what is for sale, 'buy <item>' purchases it, and
'sell <item>' trades something you carry for coin.
Exits: west, south
A shopkeeper is here.
```

Draft-set entry the author reviews (agent-side, not player-facing):

```
room.b1.center — Field Center  [important: no]
  current (16w): The middle of the open field. Small animals move through the long grass in every direction.
  proposed (31w): Long grass closes over a crossing of game trails, ...
  checks: H1 ok · H2 ok (animals removed) · H3 ok · H4 ok · H5 31/45 · H6 n/a · H7 sight+smell · H8 ok
  → approve / edit / reject
```

### Content & authoring needs

- A committed **world style guide** and **per-area briefs** under `content/world/`, readable and editable as plain text by an author. The world loader must ignore them, as it does `sim/` and `playtest/`. Their exact location and format are for the advisor and planner.
- The authoring path must be able to set every prose field in scope (names, descriptions, keywords) for rooms, areas, mobs and items. Any gap is logged under R16.
- The world README notes the style files and the re-theme.

### Grounding notes

- **Scheduled as step 5b** of [playtest-automation-program sequencing](playtest-automation-program.md), before PT-3 and drop B3. The [roadmap](../roadmap/plan.md) names "content-generation skill `/refine`" as next.
- **Ownership:** [world-content.md](../features/world/world-content.md#content-ownership--one-game-world) says writing style and lore rules are owned by the content-generation tooling. [output-standards.md](../design/output-standards.md#scope) excludes world voice from the engine standard, and its article and sentence-case rules still apply to names.
- **Re-theme mandate:** [single-game-world](../roadmap/completed/single-game-world.md) says the Band 1–2 content keeps functional names until re-themed and that re-theming is this skill's job. Its note that the skill would "rename every Band 1–2 id" is **superseded by resolved decision 5** (ids kept this slice).
- **Constraints honored:** drop rules D5 (boundary danger cues), D6 (onboarding verbs in hub prose) and D19 (author only through tooling) from [phase-5-content-drops](phase-5-content-drops.md). INV-33 means the engine stays content-agnostic, so this slice must not need `Core/` to name any world id.
- **Neighbors (out):** *Dynamic room descriptions* and *Color themes / accessibility* in [feature-horizon](../design/feature-horizon.md). The `generate` CLI is structural only ([Flow 29](../architecture/flows/flow-29-bulk-content-generation.md)).
- **External standards consulted** (community builder guides, no formal standard):
  - show-don't-tell and ≥2 senses: [AIME writing guide](https://aime.sourceforge.net/writingguide.html);
  - no mood labels or "you stand in…": [CircleMUD builder's manual](https://www.circlemud.org/cdp/building/building-1.html);
  - psychic impressions used sparingly: [Lusternia](https://forums.lusternia.com/discussion/comment/166845);
  - 4–6 lines, "less is more": [AwakeMUD style guide](https://www.github.com/luciensadi/AwakeMUD/wiki/Style-Guide);
  - impersonal voice, no facing assumptions: [Inform manual §51](https://inform-fiction.org/manual/html/s51.html), [Inform 7 Handbook](https://inform-7-handbook.readthedocs.io/en/latest/chapter_2_rooms_&_scenery/creating_your_first_room/);
  - no ASCII art, predictable structure, brief modes: [Mudlet screen-reader manual](https://wiki.mudlet.org/w/Screen_Readers), [django-moo accessibility](https://django-moo.readthedocs.io/en/latest/how-to/accessibility.html), [Materia Magica (VICE)](https://www.vice.com/en/article/materia-magica-blind-players-text-only-rpg).

### Resolved decisions

*(User, 2026-12-16. Do not relitigate.)*

1. **Prose scope:** all world prose: rooms, areas, mobs and items (names, descriptions, keywords). Rejected: rooms and areas only; including help bodies.
2. **Apply path:** draft → per-item approval → apply through tooling (D19). Rejected: draft-only with manual apply; direct apply with review in git diff.
3. **Config home:** committed world style guide plus per-area briefs in `content/world/`, with universal rules in the skill and per-run overrides in the prompt. Rejected: skill-only defaults; per-run-only.
4. **Personal style:** an optional, uncommitted layer below the hard rules and the world lexicon (R11). Rejected: personal style overriding everything; personal style equal to the committed world style.
5. **First job:** a world-bible interview, then a re-theme of the hub and B1–B2 prose, **keeping blueprint ids**. Rejected: renaming ids in the same slice; shipping the skill with no content change.
6. **Hard rules H1–H8 accepted**, with length **revised by the user** to a ~35–45-word target and a ~65-word ceiling for important rooms. Rejected: a looser ceiling; an absolute ban on "you".
7. **Lore source:** a skill-guided world-bible interview. Rejected: the author writes it unaided; the agent invents the setting.
8. **Checks:** a skill-side self-check checklist only, with no CI guard this slice. Rejected: a CI prose guard now; no checks.
9. **Onboarding rooms:** a brief-marked exemption (scene sentence plus verb hints, ~80 words, may address the player). Rejected: strict rules everywhere; deferring hub rooms for an engine hint field.

## Preconditions

- The committed world boots clean from `content/world/` (`dotnet run --project Server`), and `dotnet test` is green on `master` (`GameWorldFixtureTests`, `GameWorldConformanceTests`, `GameWorldLadderTests`, `GameWorldHubSmokeGolden`).
- The builder verbs `teleport`, `set name|description`, `areaset <id> name|description`, `setitem <id> name|description|keywords` and `setmob <id> name|description|keywords` exist, are admin-gated, update template plus live instances (INV-21), and write YAML through the content writers. Each takes its value as `CommandArgumentKind.RestOfLine` (confirmed; see Planner findings).
- `Admin:PrivilegedNames` in `Server/appsettings.json` is `["admin"]`, so a character whose display name is `Admin` (case-insensitive) is privileged on a plain local host.
- The maintainer is available for the world-bible interview and per-item approval (WP2 and WP3 are maintainer-checkpointed).
- **WP3 only:** the ordinal-targeting gap slice is merged: listings stack by blueprint identity, `N.keyword` selects the Nth match, a bare keyword matches the first, and the playtest walker types an ordinal when its probe detects a collision.
- Backlog entries exist for the three deferrals: widen the authoring JSON API, the CI prose guard, and the Band 1–2 id rename ([backlog](../roadmap/backlog.md)).

## Postconditions

*(The coverage contract. Each maps to a verification in the Test plan.)*

1. `docs/design/world-prose-standards.md` exists. It holds the hard rules **H1–H8** (R1–R8 below map 1:1), the onboarding exemption (R10), the precedence order (R11), names-and-keywords rules, the banned-phrase list, rationale and citations. Its Scope excludes engine text and links to `output-standards.md`. `output-standards.md` Scope links back to it.
2. `.claude/skills/write-world-prose/` exists (`SKILL.md`, `interview.md`, `draft-format.md`, `apply/apply.ps1`, `apply/README.md`), and `.claude/commands/write-prose.md` is a thin wrapper. The skill links to the standard by H-id and restates no rule (INV-27).
3. The skill and command are indexed in `.claude/README.md`. The doc map (`00-overview.md` Related Documents) and `09-documentation.md` list the new design doc and the `content/world/style/` surface. `world-content.md`'s ownership table has a `content/world/style/` row.
4. `content/world/style/world.md` and `content/world/style/areas/area.hub.md`, `area.b1.md`, `area.b2.md` exist, approved by the maintainer. Each area brief opens with YAML front matter listing `important` and `onboarding` room ids. The world loader, help participant and conformance tests ignore them: the world boots with the same template counts.
5. Every in-scope entity of the hub, B1 and B2 was drafted, self-checked and decided by the maintainer: **31 rooms, 3 areas, 9 mobs, 14 items**. Approved and edited items are applied. Rejected items are byte-for-byte unchanged.
6. **Blueprint ids are unchanged**, and no non-prose field changed. This is checked **structurally**: `apply/FieldGuard.ps1` parses each changed `content/world` YAML file at `HEAD` and in the working tree, and asserts every key except `name`, `description` and `keywords` is deep-equal. It is not a line diff, because keywords serialize as list items and a long description may serialize as a multi-line scalar.
7. Every applied room description passes H1–H8, or H1–H8 plus the onboarding exemption for brief-marked onboarding rooms. Every D5 danger cue on a boundary room survives. Every D6 verb hint survives with its meaning.
8. Room names are unique within their area. Mob and item names are article-led noun phrases. For every mob and item, the first keyword is a single lowercase word, the name's head noun. **It need not be unique.** Entities that share a keyword are told apart with the game's ordinal targeting (`2.longsword`), which the prerequisite [ordinal-targeting gap slice](#ordinal-targeting-prerequisite-maintainer-decision-2026-12-16) provides. The draft report lists keyword collisions among co-spawned entities as information, not as failures.
9. Every application went through a builder verb in a live admin session. Each change is confirmed in the driver's `result.json`, and each was emitted as a `*PropertySetByAdminEvent`. Nothing was hand-edited in YAML (D19, R16).
10. `content/world/README.md` mentions the style files and the re-theme, and its band-target prose uses the new names. In-flight plans that name hub, B1 or B2 rooms by display name are updated. `hub-smoke.yaml` comments are updated. Completed records are left as history.
11. `dotnet build` and `dotnet test` are green on the re-themed world, including the hub-smoke golden, conformance, ladder and fixture tests.
12. No personal-style content is in the repo. The `personal-writing-style` skill, if present, lives only at user level (`~/.claude/skills/` or a user-installed plugin).

## Main flow

*(One re-theme run per area. The first job runs it three times — hub, B1, B2 — after the world-bible interview.)*

1. **Invoke.** The author runs `/write-prose re-theme area.b1 [override text]`. The skill checks that `content/world/style/world.md` exists (otherwise it offers the interview, R13) and that `style/areas/area.b1.md` exists (otherwise it drafts a brief for approval first).
2. **Layer.** The skill loads its inputs in precedence order (R11): the standard's hard rules, then `world.md`, the area brief, the per-run override, and the `personal-writing-style` user-level skill if one is listed (or one named in the prompt). Any lower-layer instruction that conflicts with a higher one is dropped and recorded for the draft header.
3. **Read the area (read-only).** From `content/world/` YAML, the skill collects the area, its rooms (`areaId`), their real exits, and the mobs and items their `spawnRules` place. Shop-stock items are drafted with the area whose room hosts the shop. It derives **boundary rooms** (an exit into a different area) and **co-spawn sets** (to report keyword collisions, which ordinal targeting resolves). It does not store a boundary list anywhere.
4. **Draft and self-check.** For each entity it proposes a name, description and (for mobs and items) keywords. It checks each against H1–H8 and the onboarding exemption, room-name uniqueness and the keyword rules, fixes what it can and flags what it can't (R18). It writes the draft set to `data/prose-drafts/<area>-<yyyyMMdd-HHmm>.md` (gitignored) in the `draft-format.md` layout.
5. **Approve.** The author approves, edits or rejects each item (R15). The skill writes the approved and edited items only to `data/prose-drafts/<area>-<stamp>.apply.json`, as `{kind, id, field, value}` rows.
6. **Apply.** With only the Server host running against `content/world/`, the agent runs `apply.ps1 -Plan <apply.json>`. The driver logs in as `Admin`. For each room it sends `teleport <roomId>`, then `set name …` and `set description …`. For the area it sends `areaset <areaId> name|description …`, and for each mob or item `setmob|setitem <id> name|description|keywords …`. Each verb's builder system updates the template and live instances, its content writer writes the YAML, and its `*PropertySetByAdminEvent` reaches `AdminAuditHandler`. The driver checks each confirmation line, runs `look` after each room and compares the name and description, and writes a result report next to the plan file.
7. **Verify.** The agent stops the host and runs the structural field guard (`apply/FieldGuard.ps1`, Postcondition 6) in the re-themed checkout. It reboots the host to confirm a clean load and runs `dotnet test`.
8. **Report.** The skill reports the changed entities, any unapplied items with their reasons (R16 gaps), and any dropped instructions. The author commits the YAML with the style files.

## Player-facing output

Room, area, mob and item **prose changes**. No engine-composed line changes, and there is no new archetype or lexicon row. The wording below is illustrative: the real text is whatever the maintainer approves. These are the frames it lands in.

**Room view (A8), `[you]` only.** The room view goes to the viewer alone, so there are no other viewpoints.

```
[you]  A8   Field Northwest                                  ← room name: 2–4 words, title case (H4)
[you]  A8   Long grass closes over a crossing of game trails, the stalks bent
            flat where something heavy passes. The air smells of crushed clover
            and, faintly, of musk.                           ← 35–45 words, ≥2 senses, static (H2, H5, H7)
[you]  A8   Exits: east, south                               ← engine; the prose never contradicts it (H3)
[you]  A8   An old bone lies here.                           ← item name now article-led (H5)
[you]  A8   a field rat is here.                             ← mob name as authored (see deviation below)
```

**Onboarding room (A8, onboarding exemption).** A scene sentence first, then the preserved D6 hints, about 80 words at most:

```
[you]  A8   General Store
[you]  A8   Shelves of rope, oil and boot leather crowd a low room that smells of
            tallow. 'list' shows what is for sale, 'buy <item>' purchases it, and
            'sell <item>' trades something you carry for coin.
[you]  A8   Exits: west, south
[you]  A8   the shopkeeper is here.
```

**Boundary room (A8, H6).** The danger cue that the next area is more dangerous survives in plain words.

**Entity names in existing narration.** Names flow unchanged through every existing line ("You pick up an old bone.", "You have slain a field rat!"). An article-led item name now reads correctly where the bare name ("You pick up old bone.") did not.

**Admin-side (builder verbs, existing).** `Room description set to '…'.`, `Item keywords set to '…' (N live instance(s) updated).`, and so on. Unchanged.

**Deviation found, not fixed here.** The engine prints a mob's authored name at the start of a room-view sentence without capitalizing it ("a field rat is here."), against the output standard's Case rule. This slice adds it to `output-standards.md` Known deviations; the fix is an engine on-touch item. The content rule stays "names are lowercase article-led", because the article rule says the engine, not the author, capitalizes.

## Events fired

**None new.** The apply leg publishes existing events only:

| Event | Publisher | Subscriber |
|---|---|---|
| `PlayerTeleportedByAdminEvent` | `TeleportCommand` | `AdminAuditHandler` |
| `RoomPropertySetByAdminEvent` | `SetCommand` | `AdminAuditHandler` |
| `AreaPropertySetByAdminEvent` | `AreaSetCommand` | `AdminAuditHandler` |
| `MobPropertySetByAdminEvent` | `SetMobCommand` | `AdminAuditHandler` |
| `ItemPropertySetByAdminEvent` | `SetitemCommand` | `AdminAuditHandler` |
| `CommandExecutedEvent` | `CommandDispatcher` | existing subscribers |
| `PlayerConnectedEvent` (and its account/character events on first run) | `SessionEntry` | existing subscribers ([Flow 7](../architecture/flows/flow-07-login-character-flow.md)) |

## Systems / handlers involved

All reused; nothing new in `Core/` or `Hedron.Web/`.

- **Commands (Initiators):** `TeleportCommand`, `SetCommand`, `AreaSetCommand`, `SetMobCommand`, `SetitemCommand`, `LookCommand`.
- **Domain systems:** `IRoomBuilderSystem.SetRoomName` / `SetRoomDescription`; `IAreaBuilderSystem.SetAreaName` / `SetAreaDescription`; `IMobBuilderSystem.SetMobName` / `SetMobDescription` / `SetMobKeywords`; `IItemBuilderSystem.SetItemName` / `SetItemDescription` / `SetItemKeywords`.
- **Content writers:** `IRoomContentWriter`, `IAreaContentWriter`, `IMobContentWriter`, `IItemContentWriter`.
- **Authorization:** `AuthorizationChecker` → `IAdminAuthorizer` (`AdminAuthorizer`, bootstrap `Admin:PrivilegedNames`).
- **Handlers:** `AdminAuditHandler` (the audit trail); `PlayerSessionHandler` (driver connect and disconnect).
- **Login:** `Server/Sessions/LoginFlow.cs` and `SessionEntry` (the driver's admin character).
- **Tests relied on (unchanged):** `GameWorldFixtureTests`, `GameWorldConformanceTests`, `GameWorldLadderTests`, `GameWorldHubSmokeGolden`, `PlaytestCliDeterminismTests`, `SimulateRunModeTests`.

## Implementation plan — work packages

Three packages. WP1 is pure tooling and a sub-agent can do all of it. WP2 is an interview and has to run **in the main thread with the maintainer**. WP3 mixes agent work (drafting, applying, verifying) with maintainer approval at each area checkpoint. The primary agent runs `architecture-reviewer` (code mode) across the combined diff once WP3 lands.

### WP1 — Standard, skill, driver, doc touches (sub-agent; no maintainer needed)

- **Scope.**
  1. Write `docs/design/world-prose-standards.md`:
     - Status banner: "adopted standard", with a graduation clause (INV-30, matching `output-standards.md`). It graduates into `features/world/` once the CI prose guard enforces it.
     - Scope, excluding engine text and linking to `output-standards.md`.
     - Hard rules **H1–H8** with their R1–R8 content.
     - Length targets (~35–45 words, ~65 for important rooms, ~80 for onboarding).
     - Onboarding exemption and precedence order.
     - **Names and keywords:** title-case room names, unique in their area; lowercase article-led mob and item names; keywords as single lowercase words with the first keyword the head noun of the name, discoverable from it; not required to be unique (shared keywords resolve by ordinal targeting).
     - **Character set:** plain ASCII punctuation, so straight quotes, no em dash or ellipsis character, and no `<`/`>` outside onboarding verb-hint placeholders.
     - Banned-phrase list, the R4–R7 rationale, the citations from Grounding notes, and a "Future: dynamic description fragments" placeholder heading.
  2. Write the skill `.claude/skills/write-world-prose/`:
     - `SKILL.md`: modes (interview, brief, write/re-theme), inputs, the layering procedure, how entities are gathered (Main flow step 3), self-check by H-id, draft storage in `data/prose-drafts/`, approval, apply, the post-apply field guard, the report, and the personal-style lookup (`personal-writing-style` by name).
     - `interview.md`: the world-bible rounds, proposal-first.
     - `draft-format.md`: the draft entry layout from Sample output, the header naming the active layers and any dropped instructions, and the `apply.json` row schema.
     - `apply/HedronTelnet.psm1` (the reusable session module), `apply/apply.ps1` (the prose apply plan), `apply/FieldGuard.ps1` (the structural field guard) and `apply/README.md` (below).
  3. Write `.claude/commands/write-prose.md` as a thin wrapper, like `advise.md`.
  4. Doc touches:
     - `output-standards.md`: Scope link, plus a new Known deviations line for lowercase mob names at the start of the room-view sentence.
     - `world-content.md`: an ownership table row for `style/`, and a note in the "Lore is allowed" bullet that rules live in the standard.
     - `09-documentation.md`: a fact-table row ("world prose rules → `design/world-prose-standards.md`; a world's style choices → `content/world/style/`").
     - `00-overview.md` doc map: a row for the new design doc. Add the missing `output-standards.md` row too.
     - `.claude/README.md`: skill and command rows, plus a row pointing at `apply/HedronTelnet.psm1` as the shared telnet driver for agent walks.
     - `phase-5-content-drops.md`: retarget the "telnet script stays a scratchpad tool" line (Authoring environment) to the shared module, and add one sentence that scripted builder verbs are real tooling under D19.
     - `docs/roadmap/backlog.md`: the two entries that link this plan are retargeted to `design/world-prose-standards.md` and the skill folder, with H-ids, so nothing links into a plan that is deleted on ship.
     - Optional (INV-20): a one-line pointer in `.claude/agents/architecture-reviewer.md` to `world-prose-standards.md` for diffs that change `content/world` prose.
     - `content/world/README.md`: a "Style files (`style/`)" section.
  5. Add the characterization test (see Test plan).
- **Driver spec (`apply.ps1`).**
  - **Runtime:** Windows PowerShell 5.1 and pwsh 7, standard library only (`System.Net.Sockets.TcpClient`). The session logic lives in `HedronTelnet.psm1`, and `apply.ps1` holds only the prose plan.
  - **Parameters:** `-Plan <apply.json>`, `-HostName localhost`, `-Port 4000`, `-DryRun`.
  - **Credentials:** from `HEDRON_PROSE_ADMIN_USER` / `HEDRON_PROSE_ADMIN_PASSWORD`, never committed or echoed.
    - The password never appears in `<plan>.result.json`, any transcript or the `-DryRun` stream; a placeholder stands in for it.
    - On first run the driver registers the account and creates the character `Admin`; on later runs it authenticates and picks `Admin`.
    - If registration replies that the character name is already taken (character names are globally unique, so another account in `data/hedron.db` already owns `Admin`), it fails with a message telling the operator to point the env vars at that account.
    - `apply/README.md` states the account is **local-dev only** and its password must not be reused anywhere.
  - **Loopback only:** it refuses a non-loopback `-HostName` unless `-AllowRemote` is given. Telnet is cleartext, and the committed `Admin:PrivilegedNames ["admin"]` makes `Admin` privileged on any host.
  - **Preflight (INV-31):** it refuses to run while the Hedron.Web host's port is listening, because the editor's catalog is a second writer of the same YAML. The README requires starting the Server host **from the checkout being re-themed** (`DataPaths` resolves content against the binaries' own checkout), and checking `git status` in that checkout afterwards.
  - **Output handling:** strips ANSI escapes and waits for prompts by known text (`Username:`, `Password:`, …).
  - **Sending:** groups rooms so each needs one `teleport`. It sends values unquoted on one line, and rejects a value that contains a line break.
  - **Checking:** it treats `… set to …` as success and any other reply as failure. After each room it sends `look` and compares the name and description lines.
  - **Report and exit:** writes `<plan>.result.json`, and exits non-zero on any failure.
  - **Dry run:** `-DryRun` prints the command stream without connecting.
  - `README.md` documents the procedure: boot only the Server host, then run the driver, stop the host, field-guard, test.
- **Files.** `docs/design/world-prose-standards.md` (new), `.claude/skills/write-world-prose/**` (new, including `apply/HedronTelnet.psm1`, `apply.ps1`, `FieldGuard.ps1` and `README.md`), `.claude/commands/write-prose.md` (new), `Hedron.Tests/Commands/CommandArgumentParserTests.cs` (new), plus the touched docs listed above.
- **Dependencies.** None.
- **Out of scope.** Any `Core/`, `Server/` or `Hedron.Web/` source change. Any `content/world/` YAML change. The style files' *content* (WP2).
- **Exit criteria.**
  - `dotnet build` and `dotnet test` are green.
  - `apply.ps1 -DryRun` on a sample plan prints the expected stream.
  - **Live idempotence smoke:** a plan that sets one room's, one mob's and one item's name, description and keywords to their *current* values runs clean against a local host and leaves `git diff content/world` empty, and `FieldGuard.ps1` passes. This proves the login, the privilege, verb parsing of punctuation-heavy values, and writer round-trip stability.

### WP2 — World bible and area briefs (main thread, maintainer interactive)

- **Scope.**
  1. Run the skill's interview mode with the maintainer: setting, era, tech level, tone palette, reading level, taboos, lexicon, proper nouns, motifs and naming conventions. Proposal-first rounds.
  2. **Checkpoint C1:** the maintainer approves `content/world/style/world.md`.
  3. Draft the three area briefs. Each has front matter (`important`, `onboarding` ids) and prose: biome, motifs, landmarks, danger-cue strength, neighbors, aspect flavor. Starting proposals, for the maintainer to adjust:
     - `area.hub`: onboarding `room.hub.square`, `room.hub.north`, `room.hub.training_yard`, `room.hub.outfitting_lane`, `room.hub.general_store`, `room.hub.market_lane`, `room.hub.south`; important `room.hub.square`, `room.hub.gate`.
     - `area.b1`: onboarding `room.b1.entrance`; important `room.b1.entrance`, `room.b1.center`, `room.b1.far_edge`.
     - `area.b2`: onboarding none; important `room.b2.entrance`, `room.b2.center`, `room.b2.deep`, `room.b2.far_edge`.
  4. **Checkpoint C2:** the maintainer approves the three briefs.
- **Files.** `content/world/style/world.md`, `content/world/style/areas/area.{hub,b1,b2}.md`.
- **Dependencies.** WP1 (the skill and standard drive the interview).
- **Out of scope.** Any prose applied to the world.
- **Exit criteria.** Four files approved and committed. `dotnet test` is green, which shows the loader ignores `style/`.

### WP3 — Re-theme hub → B1 → B2 (agent drafts and applies; maintainer approves per area)

- **Scope.** For each area in order **hub, B1, B2**:
  1. Draft: a sub-agent can do this given the approved style files.
  2. **Checkpoint C3a/b/c:** the maintainer decides each item.
  3. Apply with the driver: an agent can do this given the `apply.json`.
  4. Field-guard and test.

  After all three areas:
  - Update the `content/world/README.md` band-target prose to the new names.
  - Update the `hub-smoke.yaml` comments.
  - Update display-name references in the in-flight plans `phase-5-content-drops.md` and `playtest-automation-program.md`.
  - Fold any skill or driver friction found while dogfooding back into WP1's files.
- **Files.** `content/world/{rooms,areas,mobs,items}/*.yaml` (via the driver only), `content/world/README.md`, `content/world/playtest/hub-smoke.yaml` (comments only), in-flight plans, `.claude/skills/write-world-prose/**` (refinements).
- **Dependencies.** WP2, **and the ordinal-targeting gap slice merged** (maintainer decision, 2026-12-16; see [below](#ordinal-targeting-prerequisite-maintainer-decision-2026-12-16)). That slice is implemented ([record](../roadmap/completed/ordinal-targeting.md)): shared keywords are targetable by `N.keyword` and listings stack by blueprint. WP1 and WP2 didn't wait for it.
- **Out of scope:**
  - Id renames.
  - Help bodies.
  - Any non-prose YAML field.
  - Completed roadmap records.
  - Content added beyond the existing entities.
- **Exit criteria.** Postconditions 5–11 hold. The field guard is clean, `dotnet test` is green, and the host boots clean.

## Content tooling impact

- **New content surface (not gameplay state; INV-18 n/a):** `content/world/style/`.
  - `world.md` and `areas/<areaId>.md` are markdown. The area briefs carry YAML front matter with `important: [roomId…]` and `onboarding: [roomId…]`.
  - Authored by the skill's interview and brief modes, with maintainer approval. Editable as plain text.
  - No engine code reads them. `WorldContentLoader` scans only the kind subfolders, and the help participant reads only `help/`. `PlaytestWorldFactory`'s scratch copy duplicates them harmlessly.
  - No `TemplateRegistry` entry.
- **Authoring path for prose:** the existing builder verbs, driven by `.claude/skills/write-world-prose/apply/apply.ps1` on the new reusable telnet session module `apply/HedronTelnet.psm1`. The Blazor editor stays usable for one-off edits. Widening the JSON API is deferred ([backlog](../roadmap/backlog.md)).
- **Inspection:** `look` in game (room view), the editor, and `git diff content/world`. The `AdminAuditHandler` log records each applied change.
- **No new admin command, data-file kind, schema field or template entry.**
- **Agent tooling:** the skill `write-world-prose`, the command `/write-prose`, and the driver. Indexed per INV-20.

## Cross-cutting surfaces stressed

| Surface | Classification | Why |
|---|---|---|
| Commands | **Adequate** | Every prose field has a builder verb taking its value as `RestOfLine`, verbatim apart from trailing-whitespace trim, so prose punctuation passes. `keywords` splits on single spaces and replaces the whole list. No verb gap. |
| Output | **Adequate** (one deviation logged) | Authored text is framed, never rewritten. Article-led item names now render correctly. Lowercase mob names at the start of a room-view sentence are an existing engine deviation, logged in `output-standards.md` Known deviations for on-touch fixing. |
| Persistence | **Adequate** | No entity construction or component change (L1–L3 below). |
| Event bus | **Adequate** | Only the existing `*PropertySetByAdminEvent` / `PlayerTeleportedByAdminEvent` publishes from command Initiators. `AdminAuditHandler` already subscribes. |
| ECS queries · broadcast · time · modules | **Not exercised** | — |
| Content templates | **Adequate** | Builders update template plus live world instances (INV-21). Writers persist YAML. Player-owned item copies keep their old names by design. |
| Content schema (style files) | **Adequate** | A new author-facing, non-loaded markdown surface. Its shape is documented in the skill and `world-content.md`. Front matter is shaped for a future guard. |
| Configuration | **Adequate** | Bootstrap admin via `Admin:PrivilegedNames` (`["admin"]`). Driver credentials come from env vars, never config. |
| Sessions / concurrency (INV-31) | **Adequate** | The driver is an ordinary telnet session through the established session path. No new thread, initiator or shared state. The procedure requires only the Server host to be running during apply, because two hosts writing one content directory would lose updates. |
| Agent tooling: telnet session core (INV-19, third copy) | **Gap closed in slice** | Shipped as the reusable `HedronTelnet.psm1` session module (any agent walk, including B3's D27 walk) plus `apply.ps1` and `FieldGuard.ps1` on top (WP1), not a third throwaway. |
| Batch authoring API for rooms, areas and items | **Acknowledged debt** | Backlog: "Widen the authoring JSON API to rooms, areas and items". |
| Prose enforcement | **Acknowledged debt** | Backlog: "CI prose guard over the game world" (resolved decision 8). |
| Id/name drift after re-theme | **Acknowledged debt** | Backlog: "Re-theme the Band 1–2 blueprint ids" (resolved decision 5). |

**Persistence opt-in audit.**
- **L1 (entity domains).** No construction path added or changed. Rooms, areas, mobs and world-spawn items are world content and stay without `PersistentEntity`. The driver's `Admin` character is a persistent player created by the existing login flow into `data/hedron.db` (runtime, gitignored).
- **L2 (components).** No component introduced or touched beyond existing `RoomComponent` / `AreaComponent` / name-description-keyword data written by existing builders. All are world content, so none are `[Persistent]` for these entities.
- **L3 (save-on-change).** No `SaveEntityAsync` added. World prose is durable through the YAML writers only.

## Flows introduced or modified

**None.** Exercised unchanged:
- [Flow 7 — Login journey](../architecture/flows/flow-07-login-character-flow.md): the driver's admin login.
- [Flow 3 — Command journey](../architecture/flows/flow-03-player-command-lifecycle.md): each builder verb.
- [Flow 8 — Admin authoring journey](../architecture/flows/flow-08-admin-room-creation.md): `teleport`, `set`, `areaset`, `setmob`, `setitem`.
- [Flow 34 — Playtest run journey](../architecture/flows/flow-34-playtest-world.md): the hub-smoke golden on the re-themed world.

The skill and driver are agent tooling, not a runtime call chain, so they get no flow.

## Test plan / Verification

Per [07-testing.md](../architecture/07-testing.md). The slice adds or changes no system, persistence shape, validation or engine Main Flow, so INV-25 requires no new tests. The gate is **`dotnet test` green on the re-themed world**.

| Tier | Target | Asserts | Postcondition |
|---|---|---|---|
| Unit / characterization (new; command-framework plumbing, extended later by the ordinal-targeting slice) | `CommandArgumentParser`, `RestOfLine` | A value with apostrophes, commas, semicolons, double quotes and `<item>` placeholders comes back verbatim. Leading whitespace after the preceding token is skipped and trailing whitespace trimmed. A schema `Token, Token, RestOfLine` (the `setitem` shape) binds `blueprintId`, `property` and the full sentence. | 6, 9 (pins the driver's contract; no test covers `RestOfLine` today) |
| Flow / golden (existing) | `GameWorldHubSmokeGolden`, `PlaytestCliDeterminismTests`, `PlaytestRunModeTests` | The onboarding walk, rat kill, bone pickup and sale still complete. The walker resolves the **first keyword and name from the template at run time**, so a re-themed keyword is exercised end to end. | 8, 11 |
| World fixture (existing) | `GameWorldFixtureTests` | Same rooms, coordinates and connectivity, and `style/` is ignored. | 4, 6 |
| World conformance (existing) | `GameWorldConformanceTests`, `GameWorldLadderTests`, `SimulateRunModeTests` | Values, bands, coin and ladder rates are unchanged, which shows no non-prose drift. | 6 |
| Procedure (manual, recorded in the PR) | Driver | Dry-run stream, live idempotence smoke (WP1), per-area `result.json` all-success. | 5, 9 |
| Procedure (scripted) | Field guard (`apply/FieldGuard.ps1`) | Every changed world file is deep-equal outside `name` / `description` / `keywords`. | 6 |
| Procedure (manual) | Telnet spot check | `look` in every onboarding room and boundary room: hints and danger cues present, plain text, no symbol art. | 7 |
| Procedure (skill) | Self-check | Each applied draft entry shows all-pass H-checks, word count within target, and any co-spawn keyword collisions listed (informational). | 7, 8 |

**Skipped, and why:**
- **Prose quality and exact wording:** a presentation concern, covered by the skill self-check and maintainer approval. The CI prose guard is deferred (decision 8).
- **The driver script:** telnet/socket I/O and agent tooling, outside the engine suite (07-testing skips socket I/O).
- **`setitem`/`setmob` `keywords` split:** thin command plumbing. The builder `Set*Keywords` methods are already system-tested.
- **Style files:** inert, non-loaded markdown.

**Testability gaps:** none. No randomness, wall-clock or I/O seam is involved.

## Planner findings (resolved planner-tier open questions)

1. **Verb value parsing.** `set`, `areaset`, `setitem` and `setmob` all declare `value` as `CommandArgumentKind.RestOfLine`. `CommandArgumentParser` takes `rawTail[pos..].TrimEnd()`: verbatim, unquoted, single line, with no length cap in the parser or in `TelnetSession`'s UTF-8 `ReadLineAsync`. `CommandExecutedEvent`'s args summary truncates at 200 characters, but the `*PropertySetByAdminEvent` carries the full value. `keywords` is `value.Split(' ', RemoveEmptyEntries)`, so keywords are single words and the list is replaced wholesale. The driver must therefore send values **unquoted**, because a wrapping quote would be stored literally. **No gap fix is needed.** One characterization test pins the contract.
2. **Admin identity.** B1 and B2 did **not** use an admin telnet driver. They authored everything in the Blazor editor, and their "throwaway scratchpad telnet script" walked the loop as a player. So there's no driver mechanism to reuse. Privilege is the bootstrap allowlist: `AdminAuthorizer` matches `PlayerComponent.DisplayName` case-insensitively against `Admin:PrivilegedNames`, and `Server/appsettings.json` ships `["admin"]`. The driver creates or authenticates a local account and a character named `Admin` in `data/hedron.db`, with credentials from env vars. The persisted `AdminPrivilegeComponent` layer is still deferred ([admin-privilege-elevation](admin-privilege-elevation.md)).
3. **Keyword continuity.** `hub-smoke.yaml` pins **blueprint ids only** (`target: mob.b1.rat`, `item: item.b1.old_bone`). `AcceptanceWalkerPolicy.Keyword` types the template's **first keyword** via `PlaytestWorld.Probe` → `FirstKeyword`, and matches narration by the probed **name**. A re-theme therefore needs **neither an alias nor a re-pin**. *(Superseded in part by the maintainer, 2026-12-16.)* The planner originally required the first keyword to target its entity uniquely, for example the rat and the bone in `room.b1.northwest`. The maintainer rejected a uniqueness rule. Naming conflicts are a normal part of the game, and players resolve them with ordinal targeting (`1.x`, `2.x`). Today the parser fails a shared keyword as ambiguous (`CommandArgumentParser.Coerce`: more than one distinct canonical value returns null), and identical names collapse to one candidate. So the ordinal-targeting gap slice is a prerequisite for WP3, and that slice also teaches the walker to type an ordinal when its probe sees a collision. Old keywords are **not** kept as aliases by default, because a stale noun on a re-themed creature misleads players; the skill keeps one only where the noun is unchanged. **No test or golden pins room names or description text.** `GameWorld*Tests` and the playtest tests assert ids, structure and numbers, and `ConsiderCommandTests`/`ProtectionTests` use synthetic `TestWorld` entities. Display names appear only in `content/world/README.md`, the `hub-smoke.yaml` comments, item descriptions ("general store") and in-flight and completed plans; WP3 updates all but the completed records.
4. **Skill and command names:** kept as `write-world-prose` and `/write-prose`.

## Design notes

*(Durable seam rationale. This section survives into the shipped docs per INV-28.)*

**Disintegration on ship.**
- Seam rationale (three homes, inert style files, builder-verb apply path, personal-style layer) → `features/world/world-content.md` (the `style/` row and a short "World style files" section) and the rationale section of `docs/design/world-prose-standards.md`.
- Decisions, the friction log and the noun/id drift map → `roadmap/completed/content-writing-skill.md`.
- **No flow or reference-catalog rows.** No runtime path changes, and the skill and driver are agent tooling, indexed in `.claude/README.md`.

- **Three homes, one fact each (INV-27, INV-30).** The prose standard has three parts that change at different rates and for different readers, so each gets its own home:
  - **The rules** (hard rules H1–H8, the onboarding exemption, the precedence order, the banned-phrase list, their rationale and the research citations) live in **`docs/design/world-prose-standards.md`**. It is a design standard, the sibling of [`output-standards.md`](../design/output-standards.md). Output-standards owns *engine* text and explicitly excludes world voice; this doc owns world voice. Each excludes the other in its Scope, with a link.
  - **The procedure** (interview, brief drafting, draft-set format, self-check, apply, post-apply check) lives in the **skill**, which links to the rules and never restates them. If the skill copied the rules, the two copies would drift.
  - **This game's choices** (setting, lexicon, tone, per-area briefs) live in **`content/world/style/`**. They are world content: they change when the world is re-themed, not when the craft standard changes.
- **Style files are author-and-agent text, not engine data.** `content/world/style/` holds markdown: a world guide (`world.md`) and one brief per area (`areas/<areaId>.md`). No engine code reads it. `WorldContentLoader` reads only the kind subfolders and the help participant reads only `help/`, so a new folder is inert. INV-33 is untouched, and INV-18 doesn't apply because this isn't gameplay state.
  - **Shaped for later:** each area brief carries a small YAML front-matter block listing its `important` and `onboarding` room ids. The rest of the brief is free prose. A future CI prose guard can then read the per-room exemptions (the H5 ceiling, the onboarding exemption) without parsing prose. Nothing reads the front matter yet.
- **The apply path is the existing builder verbs. No new write seam.**
  - Every in-scope field already has a verb: `set name|description` for the current room (reached by `teleport`), `areaset … name|description`, and `setitem`/`setmob … name|description|keywords`.
  - Each verb updates the template and the live instances (INV-21), and writes YAML through the content writers, so D19 holds and the changes show in `git diff`.
  - The authoring JSON API writes only mobs. It was deliberately narrow, for the client-tier bakeoff ([authoring-api-surface](../roadmap/completed/authoring-api-surface.md)). Widening it to the other three kinds would be the cleaner batch path, but it is a Hedron.Web code package. It is **deferred** (backlog) rather than smuggled into a tooling slice.
- **The telnet session layer becomes reusable (INV-19).** The pattern repeated three times is the **telnet session core**: connect, log in, wait for a prompt, send and expect. B1 and B2 wrote throwaway *player-loop* walkers (D27), and this slice would write a third, admin-side copy. The slice therefore splits the driver:
  - `apply/HedronTelnet.psm1` is the reusable session module: connect, login and character select, prompt wait, send and expect, ANSI strip, loopback guard.
  - `apply/apply.ps1` is the prose apply plan built on it.
  - `apply/FieldGuard.ps1` is the structural field guard.

  `apply/README.md` documents the module as **the telnet driver for any agent walk**, including B3's D27 walk. Scripted *builder verbs* count as real tooling under D19 (advisor decision 2). The D19 note in `phase-5-content-drops.md` excluded scripted *editor* driving (Playwright), not the game's own verbs. That plan's "telnet script stays a scratchpad tool" line is retargeted to the module in WP1.
- **Personal style is a user-level skill, found by name.** The author's style lives in `~/.claude/skills/`, outside every checkout, so it is visible in git worktrees. A gitignored file in the main checkout would not be. The content skill invokes a skill named **`personal-writing-style`** if one is listed, or a skill the author names in the run prompt. It applies that skill only at the personal-style layer of the precedence order. The repo holds no copy of it and no pointer to its contents. **Lookup matches the bare name or any plugin-namespaced `<plugin>:personal-writing-style`.** The maintainer's skill exists today as `personal-writing-style:personal-writing-style`. Its own description covers fiction, worldbuilding and lore sources; the content skill uses it only at the personal-style layer (diction, rhythm, imagery). It never uses it as a source of world facts, because those come from `content/world/style/`.
- **The skill is agent tooling, so INV-20 applies.** The skill and command are indexed in `.claude/README.md`. The [documentation map](../architecture/09-documentation.md) gains the new design doc and the `content/world/style/` surface, and [world-content.md](../features/world/world-content.md#content-ownership--one-game-world)'s ownership table gains a `style/` row.
- **Durable rule ids are H1–H8, not R-ids (planner).** The R-numbers are local to this plan and vanish when it is deleted on ship. The standard numbers its hard rules **H1–H8**, matching the requirement titles: R1 is H1 and so on through R8 and H8. The onboarding exemption and the precedence order are named sections. The skill, draft checks and reviews cite H-ids.
- **Boundary rooms are derived, not listed (planner).** A room whose exits lead into a different area is a boundary room (H6, D5). The skill derives this from exits and `areaId`, so the area-brief front matter carries only what can't be derived (`important`, `onboarding`). This keeps one fact in one home.
- **Names, keywords and character set are spelled out in the standard (planner).** Keywords are in scope (decision 1) but had no rule. The standard adds rules that follow from the engine's targeting and from H4/H5:
  - keywords are single lowercase words, because `setmob`/`setitem` split on spaces;
  - the first keyword is the name's head noun, so a player can guess it from the name. It is **not** required to be unique (maintainer, 2026-12-16): conflicts are resolved by ordinal targeting.

  It also concretizes H4 as **plain ASCII punctuation**: straight quotes, no em dash or ellipsis character, and no `<`/`>` outside onboarding verb-hint placeholders. Telnet clients vary in charset, and screen readers voice typographic symbols inconsistently. These are additions to confirm at spec review, not relitigations.
- **Drafts live in `data/prose-drafts/` (planner).** R14 makes drafts uncommitted working material. `data/` is the gitignored home for runtime and editor scratch. Unlike the session scratchpad, it survives across sessions, which matters when approvals for one area span sittings.
- **Entity grouping (planner).** A mob or item belongs to the area of the rooms whose `spawnRules` place it. Shop-stock items belong to the area whose room hosts the shop, which today is the hub. The grouping comes from content, never from id prefixes (INV-33 spirit).
- **Driver runtime is PowerShell (planner; confirmed by the maintainer).** The maintainer's primary platform is Windows, and the re-theme needs a maintainer-present local session. `apply.ps1` targets Windows PowerShell 5.1 and pwsh 7 using only `System.Net.Sockets`, so it needs no install. See Open questions if a Linux-only agent session must run it.

## Architecture brief

*(In-flight; trimmed on ship.)*

**Placement.** There is no `Core/` module, system, component, event or handler. The deliverables:

| Deliverable | Home | Owns |
|---|---|---|
| World prose standard | `docs/design/world-prose-standards.md` | H1–H8, onboarding exemption and precedence rules and their rationale; banned-phrase list; citations |
| Skill | `.claude/skills/write-world-prose/SKILL.md` (+ `interview.md`, `draft-format.md`, `apply/` telnet driver) | R9, R12–R18 procedure; links to the standard |
| Command | `.claude/commands/write-prose.md` | thin wrapper, like `refine.md` and `advise.md` |
| World style guide | `content/world/style/world.md` | setting, era, tone, lexicon, naming conventions (R8, R9) |
| Area briefs | `content/world/style/areas/area.hub.md`, `area.b1.md`, `area.b2.md` | front matter: `important`/`onboarding` room ids; prose: biome, motifs, landmarks, danger cue, neighbors |
| Re-themed prose | `content/world/{rooms,areas,mobs,items}/*.yaml` via builder verbs | names, descriptions, keywords; ids unchanged |
| Doc touches | `output-standards.md` Scope link, `world-content.md` table, `09-documentation.md`, `.claude/README.md`, `content/world/README.md` | — |

**Family and future disposition.**

| Concern | Disposition | Note |
|---|---|---|
| Prose standard as a design doc | **Build now** | Same family as `output-standards.md`; makes the H-ids citable in review. |
| Reusable telnet session module (`HedronTelnet.psm1`) + apply plan | **Build now** | The third copy of the hand-rolled telnet session core hits the INV-19 bar (spec review). |
| Machine-readable room lists in brief front matter | **Shape for later** | Lets a future prose guard read exemptions. |
| Widen the authoring JSON API to rooms, areas and items | **Defer → backlog** | The generic `MapWritableKind<TDto>` already exists; each kind needs only a DTO and mapper, plus OpenAPI regen and tests. Batch-friendly, but out of scope for a tooling slice. |
| CI prose guard over `content/world` | **Defer → backlog** | Decision 8. Candidates: length ceilings per front-matter class, banned phrases, symbol runs, duplicate room names in an area, and prose naming a direction with no exit. |
| Band 1–2 blueprint-id re-theme rename | **Defer → backlog** | Decision 5. Touches scenarios, goldens, sims and fixture tests. The single-game-world record's "rename every id" note is superseded here. |
| Dynamic room descriptions (time, weather, aspect tint) | **Already on the horizon** | H2 keeps static text free of transient state. When fragments arrive, they get their own rules section in the same design doc, not a new doc. |
| Screen-reader output mode in the engine | **Already backlog/horizon** | R4 makes the content ready for it; the engine mode is separate. |
| Engine room hint line (replacing R10's exemption) | **Note only** | The user parked it. If wanted later, it's a horizon entry. |

**Observers and contributors.** Nothing new. The builder verbs already publish their `*PropertySetByAdminEvent` events, and `AdminAuditHandler` already records them. That audit trail is the authoritative record of what the agent applied. No power, balance or progression contribution: the slice changes names, descriptions and keywords, never numbers.

**Ordering and timing.** No heartbeat or handler-order impact. There is one sequencing constraint inside the slice: **keyword and name changes can break playtest scenarios.** The `hub-smoke.yaml` golden targets a rat and a bone by keyword. The re-theme has to either keep the targeted keywords among each entity's keyword list, or re-pin the scenario in the same PR (world README rule: content re-pins, never the engine). The simplest safe default is to keep the old keyword as an extra alias. The sim scenarios reference blueprint ids, which are unchanged. *(Planner, 2026-12-16: superseded. The walker resolves the first keyword from the template at run time, so neither an alias nor a re-pin is needed, nor first-keyword uniqueness; shared keywords resolve by ordinal targeting (prerequisite slice). See Planner findings 3.)*

**Invariants in tension.**
- **INV-27, INV-30.** The rules must not be restated in the skill. The skill links to H-ids.
- **INV-19.** The apply driver ships as reusable tooling, not a throwaway.
- **INV-20.** Index the skill and command; the documentation map is updated.
- **INV-21.** The apply path goes only through builder verbs that update both template and instances.
- **INV-25.** No system changes, so no new unit tests. The gate is `dotnet test` green after the re-theme: fixture, conformance, hub-smoke golden and sims all pass on the re-themed world.
- **INV-33.** Unaffected; there is no `Core/` change.
- **INV-31.** Not engaged: no new thread, initiator or shared state. The driver is an ordinary telnet session.

**Resolved decisions (advisor intake, user, 2026-12-16; do not relitigate):**
1. **Rules home:** a new design doc, `docs/design/world-prose-standards.md`. The skill holds procedure and links to it, and world choices live in `content/world/style/`. Rejected: rules inside the skill folder.
2. **Apply path:** builder verbs over telnet, with a reusable driver shipped in the skill. Widening the JSON API is deferred to the backlog. Rejected: widening the API in this slice; the Blazor editor as the primary path. The editor stays usable for one-off edits.
3. **Personal style:** a user-level skill in `~/.claude/skills/`, found by the convention name `personal-writing-style` or named in the run prompt. Rejected: a fixed user-level file; a gitignored repo-local file, which is invisible in worktrees.

## Open questions

*Resolved by the planner (see Planner findings).* Verb value parsing: all four verbs take `RestOfLine`, so there's no gap. Admin identity: the bootstrap `Admin:PrivilegedNames` `["admin"]` plus a local `Admin` character; B1 and B2 had no admin driver to reuse. Keyword continuity: the walker resolves keywords at run time, so there is neither an alias nor a re-pin; first-keyword uniqueness was rejected by the maintainer in favour of ordinal targeting (see below). Names: `write-world-prose` and `/write-prose` are kept.

### Planner-fork decisions (maintainer, 2026-12-16; do not relitigate)

1. **Identity drift is allowed and flagged.** A re-theme may change *what* an entity is while its id stays the same (`mob.b1.rat` becomes "a field vole"), decided per item at approval. The skill's report lists every entity whose head noun no longer matches its id, which gives the deferred id-rename backlog entry its map. Rejected: voice-only re-theming.
2. **The driver is PowerShell** (`apply.ps1`, Windows PowerShell 5.1 and pwsh 7, standard library only). Rejected: Python; a C# console tool.
3. **Keyword and punctuation rules are accepted, except uniqueness.**
   - Kept: keywords are single lowercase words; the first keyword is the name's head noun; punctuation is plain ASCII under H4.
   - **Rejected: first-keyword uniqueness.** The game must let players target among naming conflicts by ordinal, by the order things appear (`1.longsword`, `2.longsword`). Same-blueprint instances still stack in listings, and a bare keyword matches the first (see below).

#### Ordinal targeting prerequisite (maintainer decision, 2026-12-16)

**Ordinal targeting does not exist today.**
- `CommandArgumentParser.Coerce` collects candidates by keyword or name prefix, then de-duplicates them by canonical *name*.
- More than one distinct name means ambiguous, and the parse fails. Two entities with identical names collapse into one candidate, and the command takes whichever it finds first.
- No `N.` prefix is parsed.

**Decided:** ordinal targeting ships as its **own Core command-framework gap slice**, run through `/refine` → `/advise` → `/new-plan` → spec review, and **merged before WP3**. WP1 and WP2 proceed now.

**Behavior decided by the maintainer (2026-12-16; that slice's `/refine` starts from these and does not relitigate them):**
1. **Stacking is kept, but keyed by identity, not name.** Entities that are the *same base entity* collapse into one line wherever they're listed (room view, inventory, equipment, shop and similar lists). "The same base entity" means instances of the same blueprint, such as several spawns of one longsword or one mob. Today's collapse-by-*name* is replaced: two different blueprints that happen to share a name or keyword no longer merge.
2. **Explicit ordinal targeting.** `N.keyword` (`1.longsword`, `2.longsword`) selects the Nth match in the order the matches are displayed.
3. **No ordinal means match the first.** A bare keyword that matches several entities targets the first in display order. It no longer fails as ambiguous, as `CommandArgumentParser.Coerce` does today.

**Still open for that slice's intake (proposed defaults, not decided):**
- **What an ordinal counts.** Does it count individual instances, so a stack of three longswords answers `1.`–`3.` (the classic MUD convention, and the proposed default), or one number per stack?
- **What "same base entity" means once instances diverge.** Default: blueprint id plus the displayed name, so a player-owned copy that kept an old name after a re-theme (INV-21) lists separately.
- **How a stack renders**, e.g. `(x3) a longsword` vs. `a longsword [3]`, under output-standards.
- Which commands take ordinals: everything that resolves a target through `IArgumentResolver`.
- The `N.token` grammar edge cases: `0.x`, an `N` past the end, and keywords that contain a dot.
- **Resolvers return entity identity rather than names.** This is a prerequisite for rule 1.
- The playtest walker typing an ordinal when its probe sees a collision (INV-32).
- How this relates to the backlog's "Subtype-based argument matching" entry.

- **Future engine hint line** (user, later). Should onboarding verb hints eventually move out of descriptions into a separate room line? R10 stands in for it until then.

## Related

- [playtest-automation-program](playtest-automation-program.md): step 5b sequencing. PT-3 and drop B3 follow this slice.
- [phase-5-content-drops](phase-5-content-drops.md): drop rules D5, D6 and D19. B3 should be authored to this standard.
- [admin-privilege-elevation](admin-privilege-elevation.md): the deferred persisted admin layer (the driver uses the bootstrap allowlist).
- [single-game-world](../roadmap/completed/single-game-world.md): the re-theme mandate. Its id-rename note is superseded.
- [output-standards](../design/output-standards.md): the engine-text sibling standard (article and case rules, A8 room view).
- [world-content](../features/world/world-content.md#content-ownership--one-game-world): content ownership.
- [Flow 8](../architecture/flows/flow-08-admin-room-creation.md) and [Flow 34](../architecture/flows/flow-34-playtest-world.md): the exercised runtime paths.
- [backlog](../roadmap/backlog.md): widen the authoring JSON API; the CI prose guard; the Band 1–2 id rename.
