using Hedron.Core.Output;

namespace Hedron.Core.Modules.Combat
{
    /// <summary>What happened in a combat narration line.</summary>
    public enum CombatNarrationKind { Engaged, Missed, Hit, Slain, Fled, Incapacitated }

    /// <summary>
    /// A combat narration line: engagement, a round's miss or hit, the kill, a flee, or the
    /// player being beaten unconscious. <see cref="NarrationMessage.Text"/> is the prose a telnet
    /// player reads; the properties are the same facts for bots. <see cref="TargetName"/> is
    /// <c>null</c> for a flee; <see cref="Damage"/> is set only on a hit.
    /// </summary>
    public sealed record CombatNarrationMessage(
        CombatNarrationKind Kind,
        NarrationPerspective Perspective,
        string ActorName,
        string? TargetName,
        int? Damage,
        string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
