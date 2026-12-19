namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>
    /// What a policy may know about a blueprint id the scenario names: its kind, display name, first keyword
    /// and (for a mob) its (Tier, Band) label. Names only, never an entity id (R4, decision S2). The runner
    /// projects it from its own <see cref="DefinitionProbe"/>.
    /// </summary>
    public sealed record PolicyDefinition(DefinitionKind Kind, string? Name, string? Keyword, int? Tier, int? Band);
}
