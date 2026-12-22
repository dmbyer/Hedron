# Draft format

Drafts are uncommitted working material, saved to `data/prose-drafts/` (gitignored).

## Draft set (`<areaId>-<yyyyMMdd-HHmm>.md`)

### Header

```
# Draft: area.east_fields — re-theme — 2026-12-16 14:05
Layers: standard · world.md · area brief area.east_fields · override "autumn, more decay" · personal style: personal-writing-style:personal-writing-style
Dropped: personal style "address the reader directly" (H1) · override "neon" (lexicon: forbidden)
Boundary rooms (derived): room.east_fields.far_edge (→ area.greywood), room.east_fields.entrance (→ area.hub)
```

`personal style: none` when no personal-style skill was found. Never quote its contents.

### Entry (one per entity and field set)

```
room.east_fields.center — Field Center  [important: yes · onboarding: no · boundary: no]
  name      current: Field Center
            proposed: Trail Crossing
  current (16w): The middle of the open field. Small animals move through the long grass in every direction.
  proposed (31w): Long grass closes over a crossing of game trails, the stalks bent flat where something heavy passes. The air smells of crushed clover and, faintly, of musk.
  checks: H1 ok · H2 ok (animals removed) · H3 ok · H4 ok · H5 31/45 · H6 n/a · H7 sight+smell · H8 ok
  → approve / edit / reject
```

Mob and item entries add keywords, along with drift and collision notes:

```
mob.east_fields.rat — a field rat
  name      current: a field rat       proposed: a field vole      drift: head noun "vole" ≠ id "rat"
  keywords  current: rat field         proposed: vole field
  current (12w): A large brown rat scurries through the grass, sniffing for scraps.
  proposed (11w): A plump grey vole noses through the stems for fallen seed.
  checks: H1 ok · H2 n/a · H4 ok · H5 1 sentence · H8 ok · keywords ok
  collisions: none in co-spawn set {room.east_fields.northwest}
  → approve / edit / reject
```

Rules for the `checks` line:
- Give one result per applicable H-id, plus `keywords` for mobs and items.
- A failure reads `H3 FAIL (names a west exit; none exists)`.
- `n/a` is allowed only where the rule doesn't apply, such as H2 for mobs.

## `apply.json`

The approved and edited items only: one row per field to set. The driver reads this file.

```json
[
  { "kind": "room", "id": "room.east_fields.center", "field": "name",        "value": "Trail Crossing" },
  { "kind": "room", "id": "room.east_fields.center", "field": "description", "value": "Long grass closes over ..." },
  { "kind": "area", "id": "area.east_fields",        "field": "description", "value": "..." },
  { "kind": "mob",  "id": "mob.east_fields.rat",     "field": "keywords",    "value": "vole field" },
  { "kind": "item", "id": "item.east_fields.old_bone", "field": "name",      "value": "an old bone" }
]
```

| Field | Values |
|---|---|
| `kind` | `room` · `area` · `mob` · `item` |
| `id` | the blueprint id (never changed) |
| `field` | `name` · `description` · `keywords` (mob and item only) |
| `value` | a single line of plain text, unquoted. For `keywords`, space-separated words; the list is replaced whole |

The driver writes `<plan>.result.json` next to it, with one result per row plus a `look` check per
room ([apply/README.md](apply/README.md#result-report)).
