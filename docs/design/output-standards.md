# Output Standards — what the player reads

> **Status: adopted target standard (decisions D1–D10 resolved 2026-12-12; D6 amended 2026-12-17).** A cross-cutting forward
> design model (see [`09-documentation.md`](../architecture/09-documentation.md)): it defines the
> *target* shape, order and voice of everything the engine says to a player, so a slice designs its
> output first and builds back to it. The code does not fully match it yet — see
> [Known deviations](#known-deviations-as-built-vs-this-standard), retired on touch. It graduates into
> [`../features/output/`](../features/output/output.md) once the deviations are gone and the
> [message catalog](#message-catalog--configurable-phrasing) has landed. The rendering machinery
> (typed messages, formatter, buffer, flush) is [`output-framework.md`](../features/output/output-framework.md):
> this doc owns *what* is said, that one owns *how* it is delivered.

## Scope

**In:** every player-visible line the **engine** composes: command responses, refusals, narration,
readouts, lists, notifications, the room view, the prompt. Telnet is today's rendering; the rules are
about a message's **facts, order and wording**, so they hold for the planned agent formatter and a
future structured client ([`client-tier.md`](client-tier.md)) too.

**Out:**
- **World voice.** Room descriptions, item and mob names and descriptions, help-topic bodies: anything
  authored in content belongs to the operator who owns the world. The engine never rewrites authored
  text; it only frames it (where it goes, what precedes it). See
  [content ownership](../features/world/world-content.md#content-ownership--one-game-world). How
  world prose is written is the sibling standard [`world-prose-standards.md`](world-prose-standards.md).
- The web authoring UI.
- Logs and console output.

Admin-only commands follow the same rules with one relaxation: they may show internal identifiers
(entity ids, blueprint ids, ratios) because their reader is debugging the world.

## Principles

1. **Succinct, not terse.** One fact per line, as a complete sentence. Cut words that carry nothing,
   keep the ones that give the game its character. "You pick up a rusty sword." — not "Picked up:
   rusty sword." and not "You reach down and carefully lift a rusty sword from the ground."
2. **Character lives in the verb and the moment.** Routine confirmations, refusals and readouts read
   plain. Flavor is spent where it lands: combat verbs, death and recovery, progression moments, and
   first entry into a place. *(D9)*
3. **Player terms only.** Never show engine internals: no "location", "entity", "component",
   "blueprint", ids, or raw enum names. An engine fault the player cannot act on reads as a generic
   line and logs a warning (see the [lexicon](#lexicon)).
4. **Same meaning, same words.** A fact that recurs across commands (target not found, already in that
   state, cannot afford) has one phrasing, in the [lexicon](#lexicon), and one source in code
   ([message catalog](#message-catalog--configurable-phrasing)). A new phrasing for an existing
   meaning is a finding.
5. **Say what happened, then what to do.** A refusal says why in player terms; add a hint only when the
   player can act on it and the fix isn't obvious ("Type 'list' to see what's for sale.").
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
| Punctuation | A period ends every sentence. `!` only for high-salience moments: a kill, being incapacitated, being attacked while idle, a level or tier gain. Never on refusals or routine actions *(D1)* | "You have slain a rat!" · "You flee." |
| Contractions | Yes: "can't", "don't", "aren't", "you're" *(D2)* | "You aren't carrying that." |
| Numbers | Digits, never words. Money always through `CurrencyFormatter`. Numbers appear in readouts; in narration only where the number *is* the news (money received, rank reached). Combat damage is a verb, not a number ([combat](#combat-narration)) *(D4)* | "You receive 12 copper." |
| Width | Engine-composed lines stay within 80 columns; readouts align columns by padding *before* coloring | — |
| Speech | `Name says, 'text'` *(D8)* | "Ann says, 'hello'" |

## Message archetypes

Every player-visible message is one of these. A slice either uses an existing archetype or proposes a
new one as a change to this doc. "Facts in order" is the content contract: a typed message carries
those facts as fields; telnet renders them in that order.

### A1 — Refusal

The command was understood but cannot happen. **Facts in order:** what blocked it → optional hint.
**Audience:** actor only, never the room. **Color:** none — a refusal is part of the fiction *(D3)*.

```
> wear torch
You can't wear that.
> buy lantern
The shopkeeper doesn't have that. Type 'list' to see what's for sale.
```

Rules: no room side effects; no internals (principle 3); lexicon phrasing for any recurring meaning,
sourced from the [message catalog](#message-catalog--configurable-phrasing).
Typed as `CommandRefusalMessage` (`Verb`, `RefusalKind`) on the commands PT-1 converted ([output](../features/output/output.md#surfaces)).

### A2 — Argument prompt

A verb arrived with no target. **Facts:** the verb + what's missing. Always `<Verb> what?` for things
and `<Verb> whom?` for characters. Actor only, uncolored. One line, no hint — `help <verb>` is the
player's next step and they know it.

```
> get
Get what?
```

### A3 — Parse error

The game did not understand the input at all: unknown verb, ambiguous verb, bad syntax, not
authorized. **Facts:** what wasn't understood → how to find out. Actor only. `Error` severity (red).
**The only red archetype** — red means "the game didn't understand you" *(D3)*.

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
[you]   You maul the rat.
[you]   You have slain a rat!
[you]   You receive 3 copper.
[you]   You feel your Body grow stronger.
```

Narration that arrives on a tick (combat, effects) batches to the tick flush; narration that must
interrupt (someone arrives, you are attacked while idle) is `Notification` category.

### A6 — Readout

A view of the player's own state: score, inventory, equipment, progress, consider. **Facts in
order:** header → rows (most-checked first) → empty state when there are no rows. Actor only, never
the room. **Header:** a character sheet uses `[ Name ]` (room-name color); a possession readout is a
sentence ("You are carrying:", "You are wearing:") *(D7)*.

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
prey." A possession list follows the [stack rule](#stacks-and-ordinals) (`(x2) a rusty sword`).
`look <target>` is a two-line readout, the name then its description; a target with no description
reads "You see nothing special about {name}." (the constant `LookCommand.NothingSpecial`).

### A7 — List

A browsable catalog: help index, help topics, shop listing, known abilities. **Facts in order:**
header `=== Title ===` (system color) *(D7)* → grouped rows (group header, then `name  description`
aligned) → footer hint if the list has a follow-up verb. Actor only.

```
> list
=== For sale ===
  (x3) a torch           5 copper
  a rusty sword         20 copper
Type 'buy <item>' to purchase.
```

Rows follow the [stack rule](#stacks-and-ordinals); a shop row stacks only copies at the same price
on the same shelf.

### A8 — Room view

**Facts in order:** blank line → room name → description (authored, verbatim) → exits →
characters (players, then mobs) → items *(D6, amended 2026-12-17)*. Who's here leads, right after
the way out: characters are what a player reacts to first, and players outrank mobs. Shown on
`look`, on arrival, and on connect.

**One row per line.** Every character and every item is its own sentence line (Principle 1), never a
comma list. Copies of the same thing share one line with a leading count, `(x2) A rat is here.`
(the [stack rule](#stacks-and-ordinals)). A row's first letter is capitalized, since authored names
are lowercase and article-led.

```

Hub Square
<authored description>
Exits: north, south
Ann is here.
(x2) A rat is here.
A rusty sword lies here.
```

### A9 — Communication

Player-to-player text. **Facts:** speaker → verb → text, verbatim. `Chat` category (flushes
immediately). The speaker sees their own line in second person *(D8)*.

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

### Stacks and ordinals

Applies to every list a player can target into: the room view (A8), possession readouts (A6) and
shop lists (A7).

- **Stack rule.** Several instances of the *same thing* — same blueprint and displayed name; a shop
  list also requires the same price and shelf — show once with a leading `(xN)`, N ≥ 2. A single
  instance renders as normal. Things that only share a name never stack, and players never stack.
- **Position.** A stacked line sits where its first instance would, and the list keeps its order:
  room contents in a stable world order, held things in the order they are carried or stocked,
  worn things in slot order.
- **Ordinals count instances, not lines.** `2.rat` is the second rat the player sees, so a `(x3)`
  line takes three positions. The agent view carries the same rows as `{ name, count }`.

How commands resolve `N.keyword` against these lists:
[command-framework.md — Targeting](../features/commands/command-framework.md#targeting).

## Perspective

Any action or narration another player could witness is defined for up to three viewpoints. On the
typed narration messages they are `NarrationPerspective` `Self`, `Target` and `Others`. The enum's
fourth member, `Room`, is a single line to the whole room, subject included (e.g. "Ann has died."):

| Viewpoint | Who | Grammar | Example | `NarrationPerspective` |
|---|---|---|---|---|
| **Self** | the actor | "You …" | "You maul the rat." | `Self` |
| **Target** | the player acted on, if a player | "<Actor> … you" | "Ann mauls you." | `Target` |
| **Room** | everyone else present | "<Actor> … <target>" | "Ann mauls the rat." | `Others` |

Precedent for all three: `CombatHandler`'s round lines.

Rules:
- The room line excludes both actor and target — they already have their own line.
- **Visible acts are physical** *(D10)*: get, drop, wear, remove, buy, sell, attack, flee, death,
  arrive, leave. **Private acts have Self only**: score, inventory, equipment, progress, consider,
  help, list, and every A1–A3 response. A new verb states which it is; a plan that hides a physical
  act from the room says why.
- Room lines carry only what a bystander could see: no prices, no damage numbers, no internal
  reasons.
- Names resolve per viewer. Today every viewer sees the name; when visibility arrives (darkness,
  invisibility) the unseen actor becomes "Someone" — the viewpoint shape is what makes that change
  local.

## Composition — order within one response

What the player receives between two prompts reads as one story:

1. **Echo of the direct result** — the A4/A1/A6 the command produced.
2. **Consequences, in causal order** — hit → kill → reward → progression.
3. **Changes to the surroundings** — a room view after movement; others arriving or leaving.
4. **The prompt.**

A room view (A8) is always preceded by a blank line; nothing else inserts blank lines except between
readout groups.

### Combat narration

**Damage is a verb.** Each hit is narrated with a verb from the **damage-verb scale**: ordered bands
of damage dealt as a share of the target's maximum HP, each band a self/others verb pair
("maul"/"mauls") *(D4)*. Bands are a configurable catalog entry, not code
([message catalog](#message-catalog--configurable-phrasing)). An illustrative default — tuned when
the scale is built:

| Share of target max HP | Verb |
|---|---|
| 0 (no damage) | miss / misses |
| up to 4% | scratch / scratches |
| up to 8% | graze / grazes |
| up to 15% | hit / hits |
| up to 25% | wound / wounds |
| up to 40% | maul / mauls |
| up to 60% | devastate / devastates |
| over 60% | obliterate / obliterates |

A player who wants numbers turns on a **damage-numbers preference**; their own Self and Target lines
then end with the amount in parentheses ("You maul the rat. (14)"). Room lines never show numbers.

**Round order** *(D5)*. Lines appear in the order the actions happened, whoever acted. Every reader
sees the same order: lines are never grouped by side or sorted for one reader. An action's outcome
follows it at once, before the next action. An outcome that ends the fight ends the sequence, so a
fighter killed before striking gets no line, not even a miss.

A player present but not in the fight sees only the beats that change the room, in that same order:
the fight starting, a kill, a flee, an incapacitation — not each swing.

```
[you]   The rat scratches you.        # the rat struck first
[you]   Bo grazes the rat.
[you]   You maul the rat.
[you]   You have slain a rat!         # nothing more from the rat
[room]  Ann attacks a rat!            # bystander: fight starts
[room]  Ann has slain a rat!          # bystander: kill
```

The same rule covers a fighter who strikes several times in a round, with strikes from both sides
interleaved ([planned](../roadmap/backlog.md#-several-strikes-per-round-resolved-in-sequence-requirement-2026-12-24)):

```
[you]   You graze the rat.
[you]   You hit the rat.
[you]   The rat scratches you.
[you]   You maul the rat.
[you]   The rat misses you.
```

## Color

Four roles exist today ([palette](../features/output/output-framework.md#ansi-palette-four-semantic-roles)).
The standard assigns them by archetype, not by mood:

| Role | Archetypes |
|---|---|
| `error` (red) | A3 parse errors only |
| `system` (cyan) | A10 system notices; A7 list headers; prompt state label |
| `room-name` (yellow) | A8 room name; A6 character-sheet header; verbs and titles in A7 lists and help headers |
| `direction` (green) | Exits |
| none | A1 refusals, A2 argument prompts, A4 actions, A5 narration, A9 communication, readout rows |

New roles (damage taken, damage dealt, speech) are a palette change, proposed with the slice that
needs them — not added ad hoc.

## Lexicon

One phrasing per recurring meaning. Add a row when a slice introduces a meaning that will recur.
Every row is a [message catalog](#message-catalog--configurable-phrasing) entry; the phrasing shown is
the engine default.

| Meaning | Phrasing |
|---|---|
| Target not in the room | You don't see that here. |
| Target not in inventory | You aren't carrying that. |
| Not wearing it | You aren't wearing that. |
| Item can't be worn | You can't wear that. |
| Already in the requested state | You're already {state}. (resting, standing, fighting) |
| Wrong state for the act | You can't do that while {state}. |
| Incapacitated | You're incapacitated and can't do that. |
| Can't afford | You can't afford that. |
| No shopkeeper here | There's no shopkeeper here. |
| Shop lacks the item | The shopkeeper doesn't have that. |
| Missing argument | {Verb} what? · {Verb} whom? |
| No exit that way | You can't go that way. |
| Unknown command | Unknown command '{input}'. Type 'help' for a list. |
| Ambiguous command | Did you mean: {candidates}? |
| Not authorized | You can't use that command. |
| Engine fault the player can't act on (no location, broken reference) | You can't do that right now. *(and log a warning)* |
| Unexpected exception | Something went wrong. The error has been logged. |

## Message catalog — configurable phrasing

**Highly repeatable phrasing lives in one catalog, not at call sites.** The lexicon (refusals,
argument prompts, parse errors) and the damage-verb scale are the first members. Anything a designer
is likely to retune across the whole game, or that many call sites would otherwise each spell out,
belongs here. Two reasons: tailoring is one edit instead of a hunt through the code, and the catalog
is the only place a phrasing can live, so separate implementations cannot drift.

**Requirements** (the slice that builds it decides placement and types):

1. **Keyed, not inlined.** A call site names a meaning — a key such as `refusal.not-carrying`, or the
   PT-1 `RefusalKind` it already carries — never a literal string for a catalog meaning.
2. **Engine defaults ship; the world overrides.** Defaults are generic and ship with the engine, like
   [`content/help/`](../features/help/help-topics.md); an operator overrides any key from their world
   under `Paths:DataDirectory`, and an unknown or missing key falls back to the engine default.
   Same precedent and the same override semantics as help topics.
3. **Tokens, validated at load.** Entries use named tokens (`{target}`, `{state}`, `{verb}`,
   `{input}`). Load validation rejects an unknown key, an unknown token, or a damage scale with gaps,
   overlaps or unordered bands.
4. **Per viewpoint where needed.** An entry that is witnessed carries a form per viewpoint (verb pairs
   for the damage scale; Self/Target/Room templates for a witnessed narration).
5. **Authorable and inspectable** (INV-18): an operator can see the effective value of a key and where
   it came from (engine or world).

**What stays out:** one-off confirmations and narration whose wording belongs to a single feature
("You sell {item} for {price}.") live with that feature's typed message. Promote a phrasing into the
catalog when it recurs or when designers will want to retune it.

**Until it lands:** keep each lexicon meaning in one place in code (one constant or one
`RefusalKind` → text map) rather than repeating the literal. The catalog is tracked in
[`../roadmap/backlog.md`](../roadmap/backlog.md#-player-facing-message-catalog-configurable-phrasing);
it is built by the first slice that needs a configurable phrasing — the damage-verb scale (D4) is the
expected trigger.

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
- The trailing `# An` comment names the archetype; add `· new` for a proposed lexicon row, catalog
  key or archetype.
- Cover: the happy path, every refusal, every viewpoint, the empty state, and the most complex
  consequence chain.
- Show color only when the role is the point: `<error>…</error>`.

**As-built beside proposed.** Where the slice changes output that already exists, put today's
captured output first and the proposed output under it. Label the two `As-built (<how captured>)`
and `Proposed`. A conflict between the two, such as a list order or a label the standard gets wrong
today, then surfaces while the requirement is being decided, not at planning.

**Beyond telnet.** The same section covers other surfaces the slice changes, each a fenced block
named for its surface:

- `cli` for `simulate`, `playtest` and other run-mode output;
- `report` for report and findings files;
- `yaml` for the saved content shape;
- `editor` for a text mockup of the control and its defaults;
- `help` or `prose` for authored bodies.

Archetype tags apply to player lines only.

**Binding vs illustrative.** Close each sample with one `Binding:` line naming what must hold:
facts, order, audiences, fields, counts, shape. Everything else is illustrative. Tests assert the
binding parts, and wording stays with the reviewer. A sample with no `Binding:` line is
illustrative only.

**How it's verified.** The transcript is a design target, not a test fixture — exact prose stays
skip-tier ([`07-testing.md`](../architecture/07-testing.md#what-to-test-vs-skip)). What *is* tested
comes straight off it: each viewpoint is an **audience** assertion, each archetype a **message-type**
assertion, and each consequence chain an **order** assertion. The wording is checked by the reviewer
against the transcript and this doc. Later, a non-deterministic grader (playtest persona agents,
skill evals) can use the principles and archetype rules here as its rubric.

## Known deviations (as-built vs. this standard)

Not a migration plan. Fix these when a slice touches the code (the on-touch ratchet), and add
anything new you find.

- **Almost everything is cyan.** About 120 sites use `OutputSeverity.System`, covering actions,
  narration and refusals, so cyan carries no meaning. Target: refusals and actions uncolored, red only
  for parse errors (D3).
- **Internals leak.** "You have no location." (9 sites), "Your current location is not a room.",
  "You have no location — cannot spawn here."
- **`!` on routine lines.** "You attack a rat!" (as the actor), "You are already fighting!",
  "You flee from combat!"
- **Mixed contractions.** "You aren't carrying that." beside "You cannot go that way." and
  "The shopkeeper does not have that."
- **Combat shows raw damage** ("You hit a rat for 7 damage.") instead of the damage-verb scale; no
  damage-numbers preference exists yet.
- **Combat bystanders see every swing** rather than only the room-changing beats (D5). Telling a bystander from a fight member needs fight membership, which arrives with [group combat](../features/combat/combat-system.md); until then every non-combatant reads the third-person swing.
- **Shop list layout** is `Items for sale:` / `name — price` rather than the A7 `=== For sale ===`
  aligned columns.
- **Readout headers vary**: `Progression` and `Power:` are bare words rather than the A6/A7 styles.
- **Speech** renders `Ann says: hello`; target is `Ann says, 'hello'`.
- **Refusal phrasing is inlined** at each call site rather than drawn from one source.
- **`output-framework.md` catalog is stale:** inventory, equipment, score, progress, power and
  ability messages exist in `Core/Output/` but aren't listed.

PT-1 pins today's narration text byte-for-byte when it converts sites to typed messages; wording
changes this standard drives land after it, as normal on-touch edits.

## Decisions

Resolved by the designer on 2026-12-12; each is now a rule above. Kept here as the rationale record.

| # | Question | Decision | Why |
|---|---|---|---|
| D1 | When is `!` used? | Only for high-salience moments | Keeps `!` meaningful; refusals shouldn't shout |
| D2 | Contractions? | Yes | Shorter and warmer across a lot of reading |
| D3 | Refusal color | Uncolored; red only for parse errors | Red then means "the game didn't understand you"; refusals stay in the fiction |
| D4 | Damage in combat narration | Damage-verb scale by share of max HP; numbers behind a player preference | Character in the verb (ROM as a guide, our own verbs); numbers for players who want them |
| D5 | Combat round order | The order the actions happened, the same for every reader; bystanders see only room-changing beats *(amended 2026-12-24; was own attacks → attacks on you → others)* | The log is a true account of the fight. Sorting by reader could show a mob striking after it was killed. Spectators aren't flooded |
| D6 | Room view order | Exits → characters (players, then mobs) → items, one row per line *(amended 2026-12-17; was exits → items → characters)* | Who's here is what a player reacts to first, so characters lead and stay together, players before mobs; one fact per line (Principle 1) keeps every row scannable and gives a stack its own `(xN)` line |
| D7 | Headers | Sheets `[ Name ]`; lists `=== Title ===`; possessions as a sentence | Header style signals the kind of view |
| D8 | Speech | `Ann says, 'hello'` | Reads as prose; MUD-familiar |
| D9 | Flavor budget | Plain for routine; flavor for combat, death, progression, first arrival | Succinct for the bulk of text, character where it matters |
| D10 | What bystanders see | Physical acts visible; private acts Self only | Matches what someone standing there could notice |
| — | Configurable phrasing | Lexicon and damage verbs live in one keyed catalog with engine defaults and world overrides | Tailoring is one edit, and phrasing can't drift between implementations |

## Related

- [`../features/output/output.md`](../features/output/output.md) — the output feature (how messages reach the player).
- [`../features/output/output-framework.md`](../features/output/output-framework.md) — typed messages, formatter, palette.
- [`../features/help/help-topics.md`](../features/help/help-topics.md) — the engine-default / world-override precedent the message catalog follows.
- [`../features/output/output.md`](../features/output/output.md#surfaces) — the typed narration messages (`NarrationMessage`, `NarrationPerspective`, `CommandRefusalMessage`) and the structuring ratchet; PT-1 history in [`../roadmap/completed/playtest-world-substrate.md`](../roadmap/completed/playtest-world-substrate.md).
- [`client-tier.md`](client-tier.md) — why output is defined as facts, not terminal strings.
- [`../architecture/07-testing.md`](../architecture/07-testing.md) — output is tested by type, audience and order, not prose.
