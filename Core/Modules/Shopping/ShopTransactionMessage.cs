using Hedron.Core.Modules.Economy;
using Hedron.Core.Output;

namespace Hedron.Core.Modules.Shopping
{
    /// <summary>Which way a shop transaction went.</summary>
    public enum ShopTransactionKind { Bought, Sold }

    /// <summary>
    /// A completed purchase or sale. The buyer/seller's own line (<see cref="NarrationPerspective.Self"/>)
    /// carries <see cref="Price"/> and <see cref="Currency"/>; the bystanders' line does not show a
    /// price, so both are <c>null</c> there (a bot perceives only what a telnet player reads).
    /// </summary>
    public sealed record ShopTransactionMessage(
        ShopTransactionKind Kind,
        NarrationPerspective Perspective,
        string ActorName,
        string ItemName,
        long? Price,
        CurrencyId? Currency,
        string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
