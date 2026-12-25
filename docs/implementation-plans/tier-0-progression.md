# Tier 0 progression

**Status:** planned (seed; awaiting `/refine`, then `/advise`, after the maintainer playtest)
**Actors:** Player, Administrator (designer)
**Module:** to be placed by `/advise`. Likely Abilities, Combat, Progression and Items.

**Description.** Decide what a character works toward in the first tier: how abilities are learned, what choices a player makes, and which combat rules those abilities rely on. The result sets the scope of slices 6–8 of the [current focus](../roadmap/plan.md#current-focus).

## Where things stand

- Five abilities exist. A new character starts with `kick` and `empower`; the other three can only be taught by an admin.
- Abilities are compiled into the code, so each new one needs a developer.
- Abilities come on top of the normal attack, with no per-round limit beyond cost and cooldown. Offensive abilities never miss.
- Ascending to Tier 1 is an admin command.
- Three hunting areas cover the tier's three bands, with 12 mobs and one shop. The best gear set is worth about half the budget's gear target.
- Improvements alone give about 2,000 of the tier's 2,400 power, which leaves gear and abilities little room to matter.

## Questions for `/refine`

1. **Learning:** how does a player gain abilities? Trainers for coin, practice points, finding them, or a mix?
2. **Choice:** what makes two Tier 0 characters different? Weapon, aspect, a chosen path, or simply which abilities they learn?
3. **Amount:** how many abilities can be learned in the tier, against the 5–6 meant to apply in one fight?
4. **Goals:** what does a player work toward besides stronger numbers? Should earning Tier 1 in play be part of this?
5. **Combat rules:** which must be settled before abilities are written? One ability per round, ability hit rolls, defensive ratings, dodge and parry are the candidates.
6. **First batch:** the smallest set of abilities, gear and places that gives a player two or three real builds.
7. **Improvements:** shrink each one now (the budget's R13, +5 to +2), so gear and abilities matter more, or leave it to the balance pass?

## Constraints

- Combat resolves one action at a time, in sequence, and stops when the fight ends. The rules are already set: [several strikes per round](../roadmap/backlog.md#-several-strikes-per-round-resolved-in-sequence-requirement-2026-12-24).
- Aim at the [power budget's](tier-0-power-budget.md) pace and split as rough targets. Don't measure exact ability prices or build new balance tooling.
- A new XP source needs only a rough estimate of its pace.
- Start from what the maintainer playtest found.
