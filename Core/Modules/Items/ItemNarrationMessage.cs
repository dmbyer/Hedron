using Hedron.Core.Output;

namespace Hedron.Core.Modules.Items
{
    /// <summary>What happened to an item in a narration line.</summary>
    public enum ItemNarrationKind { PickedUp, Dropped, Worn, Removed }

    /// <summary>An item pickup, drop, wear or removal, to the actor (<c>Self</c>) or the room (<c>Others</c>).</summary>
    public sealed record ItemNarrationMessage(
        ItemNarrationKind Kind,
        NarrationPerspective Perspective,
        string ActorName,
        string ItemName,
        string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
