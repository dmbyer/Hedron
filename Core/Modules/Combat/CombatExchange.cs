namespace Hedron.Core.Modules.Combat
{
    /// <summary>
    /// One planned exchange of a round, fixed before any strike. <see cref="Mutual"/> is set when
    /// each fighter names the other, so the second strikes back; otherwise only the first strikes.
    /// </summary>
    public readonly record struct CombatExchange(uint FirstStrikerId, uint SecondStrikerId, bool Mutual);
}
