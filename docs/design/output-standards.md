# Output Standards — what the player reads

> **Status: draft — awaiting designer decisions.** A cross-cutting forward design model (see
> [`09-documentation.md`](../architecture/09-documentation.md)): it defines the *target* shape, order
> and voice of everything the engine says to a player, so a slice can design its output first and
> build back to it. Rules marked **◇ Dn** are proposals pending the designer's call
> ([Open decisions](#open-decisions)); everything else is the proposed standard. Once the decisions
> are resolved this graduates into [`../features/output/`](../features/output/output.md) as the
> output feature's standard. The rendering machinery (typed messages, formatter, buffer, flush) is
> [`output-framework.md`](../features/output/output-framework.md) — this doc owns *what* is said, that one
> owns *how* it is delivered.

## Scope

**In:** every player-visible line the **engine** composes — command responses, refusals, narration,
readouts, lists, notifications, the room view, the prompt. Telnet is today's rendering; the rules are
about a message's **facts, order and wording**, so they hold for the planned agent formatter and a
future structured client ([`client-tier.md`](client-tier.md)) too.

**Out:**
- **World voice.** Room descriptions, item and mob names and descriptions, help-topic bodies — anything
  authored in content — belong to the operator who owns the world. The engine never rewrites
  authored text; it only frames it (where it goes, what precedes it). See
  [content ownership](../features/world/world-content.md#content-ownership--the-engine-ships-no-game-world).
- The web authoring UI.
- Logs and console output.

Admin-only commands follow the same rules with one relaxation: they may show internal identifiers
(entity ids, blueprint ids, ratios) because their reader is debugging the world.

## Principles

1. **Succinct, not terse.** One fact per line, as a complete sentence. Cut words that carry nothing,
   keep the ones that give the game its character. "You pick up a rusty sword." — not "Picked up:
   rusty sword." and not "You reach down and carefully lift a rusty sword from the ground."
2. **Character lives in the verb and the moment.** Routine actions read plain; character is spent
   where it lands — combat verbs, death, a level-up, a first arrival. ◇ D9
3. **Player terms only.** Never show engine internals: no "location", "entity", "component",
   "blueprint", ids, or raw enum names. An engine fault the player cannot act on reads as a generic
   in-world line and logs a warning (see the [lexicon](#lexicon)).
4. **Same meaning, same words.** A fact that recurs across commands — target not found, already in
   that state, cannot afford — has one phrasing, in the [lexicon](#lexicon). New phrasings for an
   existing meaning are a finding.
5. **Say what happened, then what to do.** A refusal says why in player terms; add a hint only when the
   player can act on it and the fix isn't obvious ("Type 'help buy' for usage.").
6. **Meaning before color.** Every line reads correctly with color off; color reinforces a role, it
   never carries meaning alone.
7. **Everyone sees their own sentence.** An action others can see is written once per viewpoint
   ([perspective](#perspective)), never one sentence for everyone.

## Voice and grammar

| Rule | Standard | Example |
|---|---|---|
| Person | Second person to the actor; third person to everyone else | "You drop a torch." / "Ann drops a torch." |
| Tense | Simple present for actions and narration. Perfect only for a completed, lasting state | "You hit the rat." · "Ann has left the world." |
| Case | Sentence case. Entity names keep their authored form, with the first letter capitalized at the start of a sentence | "A rat attacks you!" |
| Articles | The engine never adds or strips an article. Authored names carry their own ("a rusty sword"); the engine writes them as given | "You wear a leather cap." |
| Punctuation | A period ends every sentence. ◇ D1 reserves `!` for high-salience moments | "You have slain a rat!" |
| Contractions | ◇ D2 | "You aren't carrying that." |
| Numbers | Digits, never words. Money always through `CurrencyFormatter`. Numbers appear in readouts; in narration only where the number *is* the news (money received, rank reached). Combat damage ◇ D4 | "You receive 12 copper." |
| Width | Engine-composed lines stay within 80 columns; readouts align columns by padding *before* coloring | — |
| Quotes | Speech uses `Name says, 'text'` — ◇ D8 | — |

## Message archetypes

Every player-visible message is one of these. A slice either uses an existing archetype or proposes a
new one as a change to this doc. "Facts in order" is the content contract: a typed message carries
those facts as fields; telnet renders them in that order.

### A1 — Refusal

The command was understood but cannot happen. **Facts in order:** what blocked it → optional hint.
**Audience:** actor only, never the room. **Severity/color:** ◇ D3.

```
> wear torch
You can't wear that.
> buy lantern
The shopkeeper doesn't have that. Type 'list' to see what's for sale.
```

Rules: no room side effects; no internals (principle 3); use the lexicon phrasing when one exists.
Planned type: `CommandRefusalMessage` ([PT-1](../implementation-plans/playtest-world-substrate.md)).

### A2 — Argument prompt

A verb arrived with no target. **Facts:** the verb + what's missing. Always `<Verb> what?` for things
and `<Verb> whom?` for characters. Actor only. One line, no hint — `help <verb>` is the player's next
step and they know it.

```
> get
Get what?
```

### A3 — Parse error

The game did not understand the input at all: unknown verb, ambiguous verb, bad syntax, not
authorized. **Facts:** what wasn't understood → how to find out. Actor only. `Error` severity (red).
This is the only archetype that is red by default.

```
> dacne
Unknown command 'dacne'. Type 'help' for a list.
```

### A4 — Action

The actor did something. **Facts in order:** verb → object → instrument/price/quantity. Written once
per viewpoint ([perspective](#perspective)). Consequences (A5) follow it, never precede it.

```
> sell sword
[you]   You sell a rusty sword for 4 copper.
[room]  Ann sells a rusty sword.
```

Room lines omit what bystanders couldn't know (the price is between Ann and the shopkeeper).

### A5 — Narration

Something happened to or around the player that they didn't directly command: combat rounds,
effect ticks, death, arrivals, progression feedback, rewards. **Facts in order:** cause → effect →
consequence, one line each, in causal order. Written per viewpoint.

```
[you]   You hit the rat.
[you]   You have slain a rat!
[you]   You receive 3 copper.
[you]   You feel your Body grow stronger.
```

Narration that arrives on a tick (combat, effects) batches to the tick flush; narration that must
interrupt (someone arrives, you are attacked while idle) is `Notification` category.

### A6 — Readout

A view of the player's own state: score, inventory, equipment, progress, consider. **Facts in
order:** header → rows (most-checked first) → empty state when there are no rows. Actor only, never
the room. Header style ◇ D7.

```
> inventory
You are carrying:
  a rusty sword
  a torch
> inventory
You are carrying nothing.
```

Rules: an empty readout is one sentence, not a header with nothing under it. Labels are player words
(`Respawn`, not `RespawnRoomBlueprintId`). `consider` is a one-line readout: "A rat should be easy
prey."

### A7 — List

A browsable catalog: help index, help topics, shop listing, known abilities. **Facts in order:**
header → grouped rows (group header, then `name  description` aligned) → footer hint if the list has
a follow-up verb. Actor only.

```
> list
=== For sale ===
  a torch                5 copper
  a rusty sword         20 copper
Type 'buy <item>' to purchase.
```

### A8 — Room view

**Facts in order:** blank line → room name → description (authored, verbatim) → exits → ◇ D6
(items, characters). Shown on `look`, on arrival, and on connect.

```

Hub Square
<authored description>
Exits: north, south
A rusty sword lies here.
Ann is here.
A rat is here.
```

### A9 — Communication

Player-to-player text. **Facts:** speaker → verb → text, verbatim. `Chat` category (flushes
immediately). The speaker sees their own line in second person.

```
[you]   You say, 'hello'
[room]  Ann says, 'hello'
```

### A10 — System notice

Session and world lifecycle: welcome, save, shutdown, entered/left the world. **Facts:** the event,
in one line. `System` severity (cyan) — this is the cyan archetype.

```
Welcome, Ann!
Ann has entered the world.
```

### A11 — Prompt

Appended once after every flush; never written by a command. **Facts in order:** state label (if
any) → pools. Owned by [`prompt.md`](../features/output/prompt.md).

## Perspective

Any action or narration another player could witness is defined for up to three viewpoints — the
planned `Perspective {Self, Others, Room}` on PT-1's narration messages:

| Viewpoint | Who | Grammar | Example |
|---|---|---|---|
| **Self** | the actor | "You …" | "You hit the rat." |
| **Target** | the player acted on, if a player | "<Actor> … you" | "Ann hits you." |
| **Room** | everyone else present | "<Actor> … <target>" | "Ann hits the rat." |

Rules:
- The room line excludes both actor and target — they already have their own line.
- A viewpoint is omitted only deliberately: private acts (A1–A3, A6, A7) have Self only;
  a plan that leaves Room out of a visible act says why.
- Room lines carry only what a bystander could see (no prices, no damage numbers, no internal
  reasons).
- Names resolve per viewer. Today every viewer sees the name; when visibility arrives
  (darkness, invisibility) the unseen actor becomes "Someone" — the viewpoint shape is what makes
  that change local.
- ◇ D10 decides which acts are visible at all.

## Composition — order within one response

What the player receives between two prompts reads as one story:

1. **Echo of the direct result** — the A4/A1/A6 the command produced.
2. **Consequences, in causal order** — hit → kill → reward → progression.
3. **Changes to the surroundings** — a room view after movement; others arriving or leaving.
4. **The prompt.**

Within a combat round ◇ D5. A room view (A8) is always preceded by a blank line; nothing else
inserts blank lines except between readout groups.

## Color

Four roles exist today ([palette](../features/output/output-framework.md#ansi-palette-four-semantic-roles)).
The standard assigns them by archetype, not by mood:

| Role | Archetypes |
|---|---|
| `error` (red) | A3 parse errors; A1 refusals ◇ D3 |
| `system` (cyan) | A10 system notices; readout/list headers; prompt state label |
| `room-name` (yellow) | A8 room name; verbs and titles in A7 lists and help headers |
| `direction` (green) | Exits |
| none | A4 actions, A5 narration, A9 communication, A2 prompts, readout rows |

New roles (damage taken, damage dealt, speech) are a palette change, proposed with the slice that
needs them — not added ad hoc.

## Lexicon

One phrasing per recurring meaning. Add a row when a slice introduces a meaning that will recur.

| Meaning | Phrasing |
|---|---|
| Target not in the room | You don't see that here. |
| Target not in inventory | You aren't carrying that. |
| Not wearing it | You aren't wearing that. |
| Item can't be worn | You can't wear that. |
| Already in the requested state | You're already <state>. (resting, standing, fighting) |
| Wrong state for the act | You can't do that while <state>. |
| Incapacitated | You're incapacitated and can't do that. |
| Can't afford | You can't afford that. |
| No shopkeeper here | There's no shopkeeper here. |
| Shop lacks the item | The shopkeeper doesn't have that. |
| Missing argument | <Verb> what? · <Verb> whom? |
| No exit that way | You can't go that way. |
| Not authorized | You can't use that command. |
| Engine fault the player can't act on (no location, broken reference) | You can't do that right now. *(and log a warning)* |
| Unexpected exception | Something went wrong. The error has been logged. |

The lexicon is written with contractions on (D2 recommendation); if D2 goes the other way the whole
table flips together.

## Writing expected output in a plan

A slice that adds or changes player-visible output writes its target transcript in the plan's
**Player-facing output** section ([template](../implementation-plans/README.md#template-in-flight))
before any code. Notation:

```
> command typed
[you]     line the actor sees                    # A4 action
[target]  line the target sees                   # A4 action
[room]    line bystanders see                    # A4 action
[all]     line every online player sees          # A10 notice
```

- `>` marks player input; lines without a viewpoint tag are `[you]`.
- The trailing `# An` comment names the archetype; add `· new` for a proposed lexicon row or
  archetype.
- Cover: the happy path, every refusal, every viewpoint, the empty state, and the most complex
  consequence chain.
- Show color only when the role is the point: `<error>…</error>`.

**How it's verified.** The transcript is a design target, not a test fixture — exact prose stays
skip-tier ([`07-testing.md`](../architecture/07-testing.md#what-to-test-vs-skip)). What *is* tested
comes straight off it: each viewpoint is an **audience** assertion, each archetype a **message-type**
assertion, and each consequence chain an **order** assertion. The wording is checked by the reviewer
against the transcript and this doc. Later, a non-deterministic grader (playtest persona agents,
skill evals) can use the principles and archetype rules here as its rubric.

## Known deviations (as-built vs. this draft)

Not a migration plan. Fix these when a slice touches the code (the on-touch ratchet), and add
anything new you find.

- **Almost everything is cyan.** About 120 sites use `OutputSeverity.System`, covering actions, narration
  and refusals, so cyan carries no meaning. The `add-command` skill already says `Error` for
  failures and `Confirmation` for success; the code drifted from it.
- **Internals leak.** "You have no location." (9 sites), "Your current location is not a room.",
  "You have no location — cannot spawn here."
- **`!` on routine lines.** "You attack a rat!", "You are already fighting!", "You flee from combat!"
- **Mixed contractions.** "You aren't carrying that." beside "You cannot go that way." and
  "The shopkeeper does not have that."
- **Combat shows raw damage** to the actor ("You hit a rat for 7 damage.") — pending D4.
- **Room view order** is exits → players → items → mobs — pending D6.
- **Readout headers vary**: `[ Name ]`, `You are carrying:`, `Progression`, `=== Group ===` — pending D7.
- **Speech** renders `Ann says: hello` — pending D8.
- **`output-framework.md` catalog is stale:** inventory, equipment, score, progress, power and
  ability messages exist in `Core/Output/` but aren't listed.

PT-1 pins today's narration text byte-for-byte when it converts sites to typed messages; wording
changes this doc drives land after, as normal on-touch edits.

## Open decisions

Each has a recommendation. The designer confirms, revises or rejects; resolved decisions move into
the rules above and this section shrinks.

| # | Question | Recommendation | Alternatives |
|---|---|---|---|
| D1 | When is `!` used? | Only for high-salience moments: a kill, being incapacitated, being attacked while idle, level/tier up. Never on refusals or routine actions. | Never (fully neutral); or freely (classic MUD feel) |
| D2 | Contractions? | Yes — "can't", "don't", "aren't", "You're". Shorter and warmer for a lot of reading. | Formal throughout ("cannot") |
| D3 | Refusal color | Uncolored. Red is reserved for A3 parse errors, so red means "the game didn't understand you" and refusals read as part of the fiction. | Red for all refusals (the `add-command` skill's current advice) |
| D4 | Damage in combat narration | A damage-verb scale by share of the target's max HP ("You scratch / hit / maul / devastate the rat.") — our own verbs, ROM-style. Exact numbers behind a player preference (`damage numbers on`). | Numbers always (today); verbs only, no preference |
| D5 | Combat round order | Per round: your attacks → attacks on you → others' attacks on others, one line each; bystander combat lines compressed to the kill/flee/incapacitate beats when you aren't in the fight. | Pure event order; or full play-by-play for everyone |
| D6 | Room view order after exits | Items, then characters (players, then mobs). What's on the floor is scenery; who's here is what you act on, so it's last and closest to the prompt. | Characters then items (ROM leans this way); today's exits → players → items → mobs |
| D7 | Readout/list headers | Three styles by purpose: character sheets `[ Name ]` (room-name color); lists `=== Title ===` (system color); possession readouts as a sentence ("You are carrying:"). | One style everywhere |
| D8 | Speech format | `Ann says, 'hello'` (ROM-familiar, reads as prose) | `Ann says: hello` (today); `Ann says, "hello"` |
| D9 | Flavor budget | Plain for routine confirmations, refusals and readouts. Flavor for combat verbs, death and recovery, progression moments, and first entry into a place. | More flavor on routine actions; or uniformly plain |
| D10 | Which acts bystanders see | Physical acts are visible (get, drop, wear, remove, buy, sell, attack, flee, death, arrive, leave). Mental/private acts aren't (score, inventory, consider, help, list). | Also show `consider` ("Ann sizes up the rat."); or hide shop transactions |

## Related

- [`../features/output/output.md`](../features/output/output.md) — the output feature (how messages reach the player).
- [`../features/output/output-framework.md`](../features/output/output-framework.md) — typed messages, formatter, palette.
- [`../implementation-plans/playtest-world-substrate.md`](../implementation-plans/playtest-world-substrate.md) — PT-1's typed narration messages, `Perspective`, `CommandRefusalMessage`.
- [`client-tier.md`](client-tier.md) — why output is defined as facts, not terminal strings.
- [`../architecture/07-testing.md`](../architecture/07-testing.md) — output is tested by type, audience and order, not prose.
