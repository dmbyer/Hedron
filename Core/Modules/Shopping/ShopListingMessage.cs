using System.Collections.Generic;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Output;

namespace Hedron.Core.Modules.Shopping
{
    /// <summary>One row of a shop listing: what it is, what it costs, and whether it is on the buy-back shelf.</summary>
    public sealed record ShopListingLine(string ItemName, long Price, CurrencyId Currency, bool IsBuyBack, int Count = 1);

    /// <summary>
    /// A shopkeeper's listing as <c>list</c> shows it. Empty <see cref="Lines"/> is the
    /// "nothing for sale" answer; <see cref="NarrationMessage.Text"/> is the rendered listing.
    /// </summary>
    public sealed record ShopListingMessage(IReadOnlyList<ShopListingLine> Lines, string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
