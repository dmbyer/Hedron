# World-bible interview

The interview produces `content/world/style/world.md`: the world's own choices, which every write
run layers under the hard rules. Run it the first time, and again whenever the author wants to
revise the guide.

## How to run it

- **Canon first, then proposals.** Open the interview with one free-text question: what does the
  author already have (names, setting, history, places)? Build every later round on that answer.
  Options built on a guessed premise get skipped.
- **Proposal-first after that.** Propose concrete options with a recommendation, grounded in what
  the world already has: its areas, bands, mobs and items, and any existing `world.md`. Follow the
  [question protocol](../requirements-detailing/SKILL.md#how-to-probe--defaults-first-forks-only):
  recommendable choices go in one defaults table to approve in a single reply, and
  `AskUserQuestion` is kept for real forks.
- **Batch.** Three or four related questions per round. Stop when every section below has an
  answer.
- **Do not invent lore the author hasn't approved.** You may propose it, and it becomes canon only
  when the author accepts it.
- **Personal style is not a lore source** ([SKILL.md](SKILL.md#inputs-and-layering)).
- Write the file **only after the author approves the full draft**. On a re-run, show a diff of the
  sections that change.

## Rounds

1. **Setting.** Genre, era and tech level; the world in one paragraph; what the player is and why
   they're here.
2. **Tone.** The tone palette (for example "weathered, wry, never grimdark"), the reading level,
   and the taboos: subjects or registers the world never uses.
3. **Lexicon.** Proper nouns (places, peoples, currencies, factions), preferred terms ("copper",
   not "credits"), forbidden words and anachronisms.
4. **Senses and motifs.** Recurring images, materials and sounds, and which senses the world leans
   on.
5. **Naming conventions.** Room names (descriptive or proper-noun), mob and item names (plain nouns,
   or with adjectives of quality and material), and how areas are named.
6. **Danger gradient.** How strongly a boundary cue speaks as the bands rise: understated at Band
   1–2, plainer later.
7. **Aspect flavor.** How the world's aspects tint prose, if they do yet.

## `world.md` layout

```markdown
# <World name> — world style guide

## Setting
## Tone
- Palette:
- Reading level:
- Taboos:
## Lexicon
| Term | Use | Notes |
- Forbidden words:
## Senses and motifs
## Naming conventions
## Danger gradient
## Aspect flavor
```

## Area briefs

Brief mode writes `content/world/style/areas/<areaId>.md`. It opens with YAML front matter (for a
future CI guard to read), followed by free prose:

```markdown
---
area: area.east_fields
important: [room.east_fields.entrance, room.east_fields.center]
onboarding: [room.east_fields.entrance]
---
# <Area name> — area brief

## Biome and climate
## Motifs and sensory emphasis
## Landmarks
## Danger cue
## Neighbors
## Aspect flavor
## Creatures and finds
## Onboarding notes        (only if the area has onboarding rooms)
```

Write briefs as author-facing reference: say why the area is the way it is, state its constraints
exactly, and leave one deliberate open hook. A personal-style layer may shape a brief's voice
fully, since briefs aren't player prose; the hard rules bind what the brief asks the room prose to
do.

Boundary rooms are worked out from the exits, so they are never listed in the front matter.
