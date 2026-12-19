namespace Hedron.Core.Modules.Playtest
{
    /// <summary>What kind of authored definition a blueprint id names.</summary>
    public enum DefinitionKind
    {
        None,
        Mob,
        Item,
        Room,
    }

    /// <summary>
    /// The result of <see cref="PlaytestWorld.Probe"/>: whether a blueprint id names an authored
    /// definition, and the nouns a policy needs to type it (its display name and first keyword). A mob's
    /// <see cref="Tier"/>/<see cref="Band"/> come from its template. A room's <see cref="RoomEntityId"/> is
    /// its spawned entity id, which the runner uses to correlate <c>movedTo</c> expectations. It is a
    /// runner-only record: it never reaches a policy. The runner projects it to a names-only
    /// <see cref="Policies.PolicyDefinition"/> for <c>BotPolicyContext.Resolved</c> (R4, decision S2).
    /// </summary>
    public sealed record DefinitionProbe(
        bool Exists,
        DefinitionKind Kind,
        string? Name,
        string? Keyword,
        int? Tier,
        int? Band,
        uint? RoomEntityId)
    {
        public static DefinitionProbe Missing => new(false, DefinitionKind.None, null, null, null, null, null);
    }
}
