using Hedron.Core.Output;

namespace Hedron.Core.Modules.Economy
{
    /// <summary>The "You receive …" line written to a player awarded currency (loot).</summary>
    public sealed record CurrencyAwardedMessage(long Amount, CurrencyId Currency, string Text)
        : NarrationMessage(Text, OutputSeverity.System, OutputCategory.System);
}
