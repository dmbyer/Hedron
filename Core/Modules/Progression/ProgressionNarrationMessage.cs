using Hedron.Core.Output;

namespace Hedron.Core.Modules.Progression
{
    /// <summary>What a progression narration line reports.</summary>
    public enum ProgressionNarrationKind { XpAwarded, Improved }

    /// <summary>
    /// A progression line to the advancing player: experience on a track, or a track improving.
    /// <see cref="Track"/> is the score name or ability id; <see cref="NewImprovementCount"/> is
    /// set only on <see cref="ProgressionNarrationKind.Improved"/>.
    /// </summary>
    public sealed record ProgressionNarrationMessage(
        ProgressionNarrationKind Kind,
        string Track,
        bool IsAbility,
        int? NewImprovementCount,
        string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
