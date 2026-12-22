---
name: write-world-prose
description: Use when writing, rewriting or re-theming the game world's authored prose — room and area names and descriptions, mob and item names, descriptions and keywords — or when setting up the world's voice. Runs the world-bible interview, drafts area briefs, drafts prose against the world prose standard (H1–H8) for per-item author approval, and applies approved text only through the builder verbs with the committed telnet driver. Invoke for "/write-prose", "re-theme area X", "write room descriptions for…", "set the world's tone/setting", or any new content that needs player-facing prose.
---

# Write World Prose — draft, approve, apply

You write the world's prose: what a player reads in the room view and in item and mob names. You
work in three layers that each have one home. **Never restate a layer's content here or in a draft;
link to it.**

| Layer | Home | What it owns |
|---|---|---|
| **The rules** | [`docs/design/world-prose-standards.md`](../../../docs/design/world-prose-standards.md) | hard rules H1–H8, onboarding exemption, precedence, names/keywords, character set, banned phrases |
| **This procedure** | this skill (+ [`interview.md`](interview.md), [`draft-format.md`](draft-format.md), [`apply/`](apply/README.md)) | how a run goes |
| **This world's choices** | `content/world/style/world.md` and `content/world/style/areas/<areaId>.md` | setting, era, tone, lexicon, naming conventions; per-area biome, motifs, landmarks, `important`/`onboarding` rooms |

Read the standard **at the start of every run**. It is the source of truth for every check you make.

## Modes

| Mode | Invocation | Output |
|---|---|---|
| **Interview** | `/write-prose interview` (or offered when `world.md` is missing) | `content/world/style/world.md`, written only on approval. Procedure: [`interview.md`](interview.md) |
| **Brief** | `/write-prose brief <areaId>` (or offered when the area has no brief) | `content/world/style/areas/<areaId>.md`, written only on approval |
| **Write / re-theme** | `/write-prose re-theme <areaId> [override text]` or `/write-prose write <areaId> …` | a draft set → per-item approval → applied YAML via the driver |

Write and re-theme refuse to run without `world.md`; offer the interview instead. Without the area's
brief, draft one for approval first.

## Inputs and layering

Load the layers in [precedence order](../../../docs/design/world-prose-standards.md#precedence):

1. The hard rules (the standard).
2. `content/world/style/world.md`.
3. The area brief.
4. The per-run override from the prompt. Not persisted unless the author asks to update the brief.
5. **Personal style, if present.** Look in the available-skills list for a skill named
   `personal-writing-style`, bare or plugin-namespaced (`<plugin>:personal-writing-style`), or use a
   skill the author names in the prompt. If found, invoke it and take from it **only diction, rhythm
   and imagery**. Never take world facts, proper nouns or lore from it: those come from layer 2. If
   none is found, carry on without one. **Never copy personal-style content into any committed
   file**, and never name its contents in a draft beyond "personal style: <skill name>".
6. Your own defaults.

When a lower layer conflicts with a higher one (personal style asks for "you feel", an override
uses a word the lexicon forbids), drop the lower instruction, apply the rest of that layer, and
record the dropped instruction for the draft header.

## Gather the area (read-only)

Read the YAML under `content/world/` directly. Reading is fine; **writing YAML by hand never is**.

- **Area:** `areas/<areaId>.yaml`.
- **Rooms:** every `rooms/*.yaml` whose `areaId` matches. Note each room's real `exits` and the area
  each exit leads into.
- **Mobs and items:** those placed by the rooms' `spawnRules`. Shop-stock items go with the area
  whose room hosts the shop. Group by content, never by id prefix.
- **Boundary rooms:** any room with an exit into another area. Work this out from the exits each
  run; don't store a list.
- **Co-spawn sets:** entities that spawn in the same room or in the same inventory. You report their
  keyword collisions as information; ordinal targeting (`2.wolf`) resolves them.
- **Onboarding verb hints:** for each `onboarding` room, list the existing verb hints. A rewrite
  must keep every one of them, with its meaning.

## Draft and self-check

For each entity, propose a name, a description and, for mobs and items, keywords. Then self-check
every proposal **before** you show it:

- **H1–H8**, one line each, citing the H-id. Count words for H5 against the room's class: normal,
  `important` (from the brief) or `onboarding`.
- The **onboarding exemption** for brief-marked rooms: scene sentence first, then every preserved
  hint.
- **Names and keywords:** room names unique within the area; article-led lowercase mob and item
  names; the first keyword is the name's head noun; single lowercase words.
- **Character set:** plain ASCII, single line.
- **Identity drift:** if the head noun no longer matches the id (`mob.east_fields.rat` becomes "a field
  vole"), that's allowed, but flag it. The report lists every such entity, so
  the maintainer can decide whether to rename its id.

Fix what you can. Flag anything you couldn't make compliant; never hide it. Write the draft set to
`data/prose-drafts/<areaId>-<yyyyMMdd-HHmm>.md` (gitignored, survives across sessions) in the
[draft format](draft-format.md). Show the author the draft entries in the conversation too.

## Approve

The author approves, edits or rejects each item. Rejected items stay byte-for-byte unchanged.
Re-check edited text against the standard and tell the author about any failure, but their edit
stands if they insist; note it in the report. Write **only** approved and edited items to
`data/prose-drafts/<areaId>-<stamp>.apply.json` ([row schema](draft-format.md#applyjson)).

## Apply (D19: real tooling only)

Apply through the builder verbs with the committed driver. Procedure, safety rules and credentials:
[`apply/README.md`](apply/README.md). In short:

1. Stop the Hedron.Web host, then start only the Server host **from this checkout**.
2. `apply.ps1 -Plan <apply.json> -DryRun` and read the command stream.
3. `apply.ps1 -Plan <apply.json>`. It must exit 0, with every row `ok` in `<plan>.result.json`.
4. Stop the Server host.
5. `FieldGuard.ps1` must pass: nothing changed but `name`, `description` and `keywords`.
6. `dotnet test Hedron.sln` must be green. It includes the playtest golden: the walker targets a mob by its **first keyword**, so a changed first keyword on a mob or item that a `content/world/playtest/*.yaml` scenario names can turn it red. Re-pin per the **playtest-coverage** skill; never revert approved prose to make it pass. Boot the Server once more to confirm a clean load.

If a field can't be set by any builder verb, **log the gap and report the item as unapplied**. Never
work around it by editing YAML.

## Report

End every write or re-theme run with:
- the entities changed (from `result.json`);
- the unapplied items and why;
- the dropped lower-layer instructions;
- identity-drift entities (head noun vs id);
- keyword collisions within co-spawn sets (informational);
- the field-guard and `dotnet test` results.

The author commits the YAML, together with any style-file changes.

## What you are NOT

- **Not a rules author.** If a rule seems wrong, propose the change to the standard; don't bend it in
  a draft.
- **Not a lore source.** Setting facts come from `world.md`, which the author approves.
- **Not a YAML editor.** Every write to `content/world/{rooms,areas,mobs,items}` goes through a
  builder verb.
