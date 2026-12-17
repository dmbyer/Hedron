using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Modules.Combat;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Items;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Shopping;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Xunit;

namespace Hedron.Tests.Output
{
    /// <summary>
    /// PT-1 T26 — telnet renders every <see cref="NarrationMessage"/> type byte-identical to the
    /// <see cref="PlainMessage"/> it replaced, with and without color.
    /// </summary>
    public sealed class TelnetNarrationParityTests
    {
        public static TheoryData<NarrationMessage> Samples() => new()
        {
            new CombatNarrationMessage(CombatNarrationKind.Hit, NarrationPerspective.Self, "Bota", "a rat", 7, "You hit a rat for 7 damage."),
            new DeathNarrationMessage(DeathNarrationKind.Bleeding, NarrationPerspective.Self, "Bota", -3, -10, null, "You are bleeding out (-3/-10). Without healing you will die."),
            new ProgressionNarrationMessage(ProgressionNarrationKind.Improved, "Body", false, 3, "Your Body improves! (3)"),
            new CurrencyAwardedMessage(105, CurrencyId.Coin, "You receive 1 gold, 0 silver, 5 copper."),
            new ShopTransactionMessage(ShopTransactionKind.Bought, NarrationPerspective.Self, "Bota", "stick", 10, CurrencyId.Coin, "You buy stick for 10 copper."),
            new ShopListingMessage(new[] { new ShopListingLine("stick", 10, CurrencyId.Coin, false) }, "Items for sale:\n  stick — 10 copper"),
            new ShopListingMessage(Array.Empty<ShopListingLine>(), "The shop has nothing for sale."),
            new ShopListingMessage(new[] { new ShopListingLine("a torch", 5, CurrencyId.Coin, false, 3) }, "Items for sale:\n  (x3) a torch — 5 copper"),
            new ItemNarrationMessage(ItemNarrationKind.Worn, NarrationPerspective.Others, "Bota", "stick", "Bota wears stick."),
            new ConsiderNarrationMessage("Wolf", RelativePowerLabel.Dangerous, "Wolf looks dangerous."),
            new ConsiderNarrationMessage("Wisp", null, "You can't tell how dangerous Wisp is."),
            new CommandRefusalMessage("buy", RefusalKind.NoLocation, "You have no location.", OutputSeverity.Error),
            new CommandRefusalMessage("kill", RefusalKind.TargetNotFound, "You don't see that here.", OutputSeverity.System),
            new CommandRefusalMessage("buy", RefusalKind.Declined, "You cannot afford that.", OutputSeverity.Confirmation, OutputCategory.Info),
        };

        [Theory]
        [MemberData(nameof(Samples))]
        public void Telnet_renders_a_narration_exactly_as_the_plain_message_it_replaced(NarrationMessage message)
        {
            var formatter = new TelnetOutputFormatter(new CurrencyRegistry());
            var plain = new PlainMessage(message.Text, message.Severity, message.Category);

            foreach (var color in new[] { true, false })
            {
                var session = new ColorSession(color);
                Assert.Equal(formatter.Format(plain, session), formatter.Format(message, session));
            }
        }

        [Fact]
        public void Every_narration_type_in_core_has_a_parity_sample()
        {
            var sampled = new HashSet<Type>();
            foreach (var row in Samples())
                sampled.Add(row[0].GetType());

            foreach (var type in typeof(NarrationMessage).Assembly.GetTypes())
            {
                if (type.IsSubclassOf(typeof(NarrationMessage)) && !type.IsAbstract)
                    Assert.True(sampled.Contains(type), $"{type.FullName} has no telnet parity sample.");
            }
        }

        private sealed class ColorSession : ISession
        {
            public ColorSession(bool color) => SupportsColor = color;
            public Guid SessionId { get; } = Guid.Empty;
            public uint PlayerEntityId => 1;
            public string TransportKey => "telnet";
            public bool SupportsColor { get; }
            public Task SendLineAsync(string text) => Task.CompletedTask;
        }
    }
}
