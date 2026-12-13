namespace Hedron.Core.Systems
{
    /// <summary>
    /// Which scale a <em>whole</em> (a character, a mob) is classified on — a plain data key, the
    /// whole-block counterpart of <see cref="ContributionKind"/> for parts (see
    /// <c>docs/design/power-model.md</c>). The oracle learns no domain concept from it: each scale
    /// is just an offset in band steps (<see cref="PowerBudgetTunables.ScaleOffsets"/>) applied by
    /// <see cref="PowerBudgetTunables.ScaleShift"/>, the single home for the shift (INV-19/27).
    /// </summary>
    /// <remarks>
    /// <see cref="Character"/> is the reference scale (offset 0). <see cref="Mob"/> is shifted down
    /// by the hunting offset, so a mob authored at cell <c>c</c> is the prey a cell-<c>c</c>
    /// character is expected to beat (the hunting ladder). Shaped for later: elite/boss scales would
    /// be further keys with their own default offsets — no oracle code change.
    /// </remarks>
    public enum PowerScale
    {
        Character,
        Mob,
    }
}
