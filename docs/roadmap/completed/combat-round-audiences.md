# Combat round-narration audiences — playtest-program step 5c (completed)

> Implemented on branch `claude/pt3-scripted-bots-roadmap-8fe967`, 2026-12-18. It was a small gap slice planned inline, with no `/refine` and no implementation-plan file; its scope was PT-1 WP3's backlog entry. Living docs: [handlers.md — CombatHandler](../../reference/handlers.md) · [output-standards — Perspective](../../design/output-standards.md#perspective) · [Flow 17](../../architecture/flows/flow-17-kill-mob-combat-initiation.md) · [output.md](../../features/output/output.md#surfaces).

## Outcome

Each combat swing, hit or miss, is narrated from three viewpoints:

| Viewpoint | Who reads it | Example |
|---|---|---|
| `Self` | the attacker | "You miss the rat." |
| `Target` | a player defender | "the rat misses you." |
| `Others` | everyone else, in the third person | "the rat misses Bota." |

Before the fix, the miss line went to the whole room in the second person, and a mob's "hits you" line went to everyone but the mob. The attacker's and the target's telnet text is byte-identical to before. Only bystanders' text and the audiences changed, and a mob defender no longer receives the observer line.

## Decisions

1. **A new `NarrationPerspective.Target`** for the recipient's line. Using `Self` for both "You" lines would have forced bots to compare names to tell "I hit" from "I was hit". `Target` matches the output standard's `[target]` viewpoint. The enum serializes as `"target"` on the agent path.
2. **Scoped fix, not D5.** The output standard's D5 (a bystander sees only room-changing beats, not each swing) needs fight membership, which arrives with group combat (`CombatStateComponent` is one-to-one today). Until then, every non-combatant reads the third-person swing. Recorded as a current divergence in the output standard.
3. **Room lines keep damage numbers.** "Bota hits the rat for 7 damage." still reaches bystanders, as it did before. Dropping numbers from room lines belongs to the damage-verb scale, which is also a recorded divergence.
4. **The walker is unchanged.** It keys combat on `actorName`/`targetName` by convention; G5 guards only `text`. `perspective` is now reliable, and later policies may use it.
5. **Ordering:** for each swing, Self is sent first, then Target, then Others.

## Tests

- `CombatHandlerTests` (T27) re-pinned: player miss, mob miss, player hit and mob hit, each with exact audiences. A new guard checks that no bystander ever reads a second-person round line.
- `AgentOutputFormatterTests`: a Target combat line serializes `perspective: "target"`.
- **Bot check: keep green.** No committed scenario changed. `GameWorldHubSmokeGolden` passes, and the suite is green (2656 tests total).

## Tooling

The `add-handler` skill gained the three-viewpoint rule for witnessed acts with a recipient (INV-20).
