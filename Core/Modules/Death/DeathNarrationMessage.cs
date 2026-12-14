using Hedron.Core.Output;

namespace Hedron.Core.Modules.Death
{
    /// <summary>What happened in a death narration line.</summary>
    public enum DeathNarrationKind { Incapacitated, Bleeding, Died, Respawned }

    /// <summary>
    /// A death-lifecycle narration line: collapse, bleeding out, death, respawn.
    /// <see cref="CurrentHp"/>/<see cref="HpFloor"/> are set on the bleeding line written to the
    /// subject; <see cref="RoomName"/> on the respawn lines.
    /// </summary>
    public sealed record DeathNarrationMessage(
        DeathNarrationKind Kind,
        NarrationPerspective Perspective,
        string SubjectName,
        int? CurrentHp,
        int? HpFloor,
        string? RoomName,
        string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
