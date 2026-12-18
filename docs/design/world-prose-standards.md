# World Prose Standards — how the world is written

> **Status: adopted standard (2026-12-16).** A cross-cutting design standard (see
> [`09-documentation.md`](../architecture/09-documentation.md)): it defines how the world's authored
> prose is written (room, area, mob and item names, descriptions and keywords), so every author,
> human or agent, writes to one bar. Today it is enforced by the
> [`write-world-prose`](../../.claude/skills/write-world-prose/SKILL.md) skill's self-check and by
> review. It graduates into [`../features/world/`](../features/world/world-content.md) once a CI prose
> guard enforces its mechanical subset (see the [backlog](../roadmap/backlog.md)).

## Scope

**In:** every prose field the world authors:
- room names and descriptions;
- area names and descriptions;
- mob and item names, descriptions and keywords.

**Out:**
- **Engine text.** Command responses, narration, readouts and the room-view frame belong to
  [`output-standards.md`](output-standards.md), which excludes world voice in turn. Its article and
  case rules still apply to the names written here: authors write names, the engine frames them.
- **Help-topic bodies.** They follow the help and output rules ([help topics](../features/help/help-topics.md)).
- **One world's choices** (its setting, era, lexicon, tone and per-area briefs) live with that world in
  `content/world/style/` ([content ownership](../features/world/world-content.md#content-ownership--one-game-world)).
  This doc holds the craft rules that hold for any setting.

## Hard rules (H1–H8)

No world style guide, area brief, per-run instruction or personal style can override these. The only
sanctioned exception is the [onboarding exemption](#onboarding-exemption). Cite them by id (`H3`) in
drafts and reviews.

### H1 — Voicing

Prose never states what the player thinks, feels, decides, notices or does: no "you feel uneasy",
"you decide", "you shiver" or "you notice". Mood comes from a concrete cause: light, sound, smell,
texture, decay. Avoid the second person. Where it is used, it states only a fixed physical fact
("low enough to stoop under").

### H2 — Static only

Room descriptions never mention mobs, items, players, time of day, weather, or any state that
spawns, moves or changes. The room view lists those separately, beneath the description
([A8](output-standards.md#a8--room-view)), so prose that names them goes stale the moment one dies,
leaves or is picked up.

### H3 — Orientation and exits

No arrival-direction or facing assumptions ("ahead of you", "behind you"): a player can enter from
any exit. Exits may appear as landmarks ("a path climbs north"), but the prose:
- never contradicts the room's real exits;
- never names an exit that doesn't exist;
- never presents a listed exit as blocked.

### H4 — Accessibility

- Plain prose sentences only. No ASCII art, box or rule characters, symbol runs, all-caps emphasis,
  or meaning carried by layout or color.
- **The most salient fact comes first**, so a reader, or a screen-reader user, can skip after
  sentence one.
- Plain ASCII punctuation (see [Character set](#character-set)).
- Room names follow [Names and keywords](#names-and-keywords).

### H5 — Brevity

| Text | Target | Ceiling |
|---|---|---|
| Room description | ~35–45 words (2–3 sentences) | ~65 words, only for rooms the area brief marks `important` |
| Onboarding room description | — | ~80 words ([exemption](#onboarding-exemption)) |
| Area description | ~35–45 words | ~65 words |
| Mob or item description | one sentence | — |
| Mob or item name | a short article-led noun phrase ("a grey wolf") | — |

### H6 — Mechanics honesty

- **Boundary rooms** carry a plain danger cue that the next area is more dangerous. A boundary room
  is any room with an exit into a different area; it is worked out from the exits, never listed.
- Prose never implies an interactable, exit, item or creature the world doesn't have.

### H7 — Show over tell

Each room description draws on **at least two senses**, and uses no phrase on the
[banned list](#banned-phrases).

### H8 — Consistency

Proper nouns, preferred terms and forbidden words follow the world style guide's lexicon
(`content/world/style/world.md`). Anachronisms the guide forbids are refused.

## Onboarding exemption

An area brief may mark rooms as `onboarding` (its front matter). An onboarding room's description is:
1. a short themed scene sentence that obeys H1–H8;
2. then the verb hints, which may address the player and name commands ("'list' shows what is for
   sale").

The whole description runs to about **80 words**. A rewrite preserves every existing verb hint and
its meaning. A room that is both onboarding and a boundary carries the scene sentence, the danger
cue and the hints within the same limit.

## Precedence

When instructions conflict, the higher layer wins. The lower-layer instruction is dropped, and the
draft says so.

1. **Hard rules** H1–H8 (with the onboarding exemption as the only exception).
2. **World lexicon and lore** (`content/world/style/world.md`).
3. **Area brief** (`content/world/style/areas/<areaId>.md`).
4. **Per-run override** (the author's prompt for one run; not persisted unless the author asks for
   the brief to change).
5. **Personal style**: diction, rhythm and imagery only. It lives outside version control and is
   never a source of world facts.
6. **The skill's defaults.**

## Names and keywords

- **Room names:** 2–4 words, title case, unique within their area ("Field Center").
- **Mob and item names:** lowercase, article-led noun phrases ("a grey wolf", "an old bone"). The
  engine capitalizes at the start of a sentence; authors never do (output-standards
  [Voice and grammar](output-standards.md#voice-and-grammar)).
- **Keywords:**
  - each is a single lowercase word (the builder verbs split keywords on spaces);
  - the **first keyword is the head noun of the name**, so a player can guess it from the name. In a
    measure or container phrase ("a pair of hide boots", "a scrap of hide", "a bundle of feathers")
    the head is the thing measured (`boots`, `hide`, `feathers`), never `pair`, `scrap` or `bundle`;
  - keywords **need not be unique**. Entities that share a keyword are told apart by ordinal
    targeting (`2.wolf`), and copies of one blueprint stack in every list
    ([stacks and ordinals](output-standards.md#stacks-and-ordinals)).
- **Area names:** title case, like room names.

## Character set

Plain ASCII punctuation, because telnet clients vary in charset and screen readers voice typographic
symbols inconsistently:
- straight quotes (`'` and `"`), never curly ones;
- no em dash or ellipsis character: use a comma, a period or three dots;
- no `<` or `>`, except as placeholders in onboarding verb hints (`buy <item>`);
- a description is a single line, with no line breaks.

## Banned phrases

These either tell the player what they perceive or feel (H1), or say nothing concrete (H7). The list
is matched case-insensitively and in any inflection.

- "you see", "you notice", "you feel", "you sense", "you hear", "you smell", "you realize",
  "you decide", "you wonder", "you shiver", "you can't help"
- "you are standing", "you stand in", "you find yourself", "ahead of you", "behind you",
  "before you"
- "eerie silence", "an eerie feeling", "deafening silence", "palpable", "sends shivers"
- "it is very dark", "it is dark", "very", "really", "somehow"
- "indescribable", "beyond words", "words cannot describe"
- "a sense of", "an air of", "a feeling of"
- "you have entered", "welcome to" (outside an onboarding hint)

A preserved onboarding verb hint is exempt from this list (it may address the player, as in
"'consider' one before you attack it"). The scene sentence around it is not.

## Rationale

- **Voicing (H1).** The player decides how they feel. Prose that asserts a feeling breaks immersion
  the moment it's wrong, and it reads as the author talking. Concrete detail carries the mood without
  taking the choice away. Builder guides from CircleMUD to Lusternia agree; psychic impressions are
  used sparingly, if at all.
- **Static only (H2).** The engine already lists what is here. Prose that repeats it doubles the
  reading and lies as soon as the world changes.
- **Orientation (H3).** Exits are bidirectional and players arrive from anywhere, so "ahead" is
  wrong from some direction. Interactive-fiction practice (Inform) writes rooms impersonally for the
  same reason.
- **Accessibility (H4).** Screen readers voice symbol art as noise and read layout as a flat stream.
  Leading with the key fact lets a blind player skip on, as they do in the established
  accessible-MUD communities.
- **Brevity (H5).** A MUD is read in a scrolling window between fights. Description length is paid
  for on every visit, so "less is more"; important rooms earn a little more.
- **Mechanics honesty (H6).** Prose is part of the interface. A promised exit or a missing danger
  cue costs the player a death or a wasted walk.
- **Show over tell (H7).** Two senses give a place texture. Stock phrases are where prose goes
  vague, so the list bans them outright.

## Sources consulted

Community builder guides; there is no formal standard.
- Show, don't tell, and at least two senses: [AIME writing guide](https://aime.sourceforge.net/writingguide.html).
- No mood labels or "you stand in…": [CircleMUD builder's manual](https://www.circlemud.org/cdp/building/building-1.html).
- Psychic impressions used sparingly: [Lusternia forums](https://forums.lusternia.com/discussion/comment/166845).
- 4–6 lines, "less is more": [AwakeMUD style guide](https://www.github.com/luciensadi/AwakeMUD/wiki/Style-Guide).
- Impersonal voice, no facing assumptions: [Inform manual §51](https://inform-fiction.org/manual/html/s51.html), [Inform 7 Handbook](https://inform-7-handbook.readthedocs.io/en/latest/chapter_2_rooms_&_scenery/creating_your_first_room/).
- No ASCII art, predictable structure, brief modes: [Mudlet screen-reader manual](https://wiki.mudlet.org/w/Screen_Readers), [django-moo accessibility](https://django-moo.readthedocs.io/en/latest/how-to/accessibility.html), [Materia Magica (VICE)](https://www.vice.com/en/article/materia-magica-blind-players-text-only-rpg).

## Future: dynamic description fragments

Placeholder. When time-of-day, weather or aspect tints arrive ([feature horizon](feature-horizon.md)),
their fragment rules go here, in this doc. H2 keeps the static description free of that state until
then.

## Related

- [`output-standards.md`](output-standards.md): the engine-text sibling standard (article and case rules, A8 room view).
- [`../features/world/world-content.md`](../features/world/world-content.md#content-ownership--one-game-world): content ownership and the `content/world/style/` surface.
- [`write-world-prose` skill](../../.claude/skills/write-world-prose/SKILL.md): the procedure that applies this standard.
