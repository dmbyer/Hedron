using Hedron.Core.Output;

namespace Hedron.Core.Modules.Progression
{
    /// <summary>
    /// <c>consider</c>'s answer: how dangerous <see cref="TargetName"/> looks to the invoker.
    /// <see cref="Label"/> is the relative-power read's band; <c>null</c> is the
    /// "can't tell" line (the target could not be read). <see cref="NarrationMessage.Text"/> is
    /// <c>ConsiderCommand.Phrase</c>'s output.
    /// </summary>
    public sealed record ConsiderNarrationMessage(string TargetName, RelativePowerLabel? Label, string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
