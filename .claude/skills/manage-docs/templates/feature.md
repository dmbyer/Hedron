<!--
TEMPLATE: Feature doc — docs/features/<feature>/<feature>.md
Holistic and player-facing, and the home of its systems' design.
Low code, low duplication: link interface files; never restate an INV (cite by id).
Delete these comments when you copy the template.
-->
# <Feature>

> One line: the player-facing capability this feature delivers. **Status:** live | partial | planned.

## What it is

The outcome and experience, from the player's side. What can a player *do*; what does the world *do* in response. No internals.

## How it works

Which systems this feature composes and how they fit together (this command calls that system; that handler reacts to this event).

## Systems

Each system's design goes here. Split out `<system>.md` only when this doc gets too long, and link it from the table.

| System | Role |
|---|---|
| `<System>` | one line |

## Surfaces

Commands, events, and components this feature exposes.

- Commands: …
- Events: …
- Components: …

## Flows

This feature's own runtime path. Link any of the six [canonical flows](../../architecture/flows/README.md) it plugs into.

## Related

Foundational arch docs (`00`–`08`), the design model it realizes, adjacent features, and `roadmap/completed/` history if rationale matters.
