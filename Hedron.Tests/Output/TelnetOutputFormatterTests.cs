using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Xunit;

namespace Hedron.Tests.Output
{
    /// <summary>
    /// Rule-level checks of the telnet rendering of stacked listings (ordinal targeting P11/P12;
    /// output-standards A8 / D6 as amended 2026-12-17). Asserts the rules — the (xN) prefix, the
    /// room-view order, one sentence per row — never a full prose fixture.
    /// </summary>
    public sealed class TelnetOutputFormatterTests
    {
        private static readonly ISession Session = new BotSession(1, "Bota", () => 0);
        private readonly TelnetOutputFormatter _formatter = new(new CurrencyRegistry());

        private string[] RenderRoom(IReadOnlyList<ListingRow> items, IReadOnlyList<ListingRow> mobs, params string[] players)
        {
            var exits = new Dictionary<Direction, string> { [Direction.North] = "x" };
            var text = _formatter.Format(new RoomDescriptionMessage(7, "Hub", "A square.", exits, players, items, mobs), Session);
            return text.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }

        [Fact]
        public void A_stack_leads_with_its_count_and_a_single_row_has_no_prefix()
        {
            var lines = RenderRoom(
                new[] { new ListingRow("a rusty sword", 2), new ListingRow("a torch") },
                new[] { new ListingRow("a field rat", 3) });

            Assert.Contains(lines, l => l.StartsWith("(x3) A field rat", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("(x2) A rusty sword", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("A torch", StringComparison.Ordinal));
        }

        [Fact]
        public void Room_view_orders_exits_then_players_then_mobs_then_items()
        {
            var lines = RenderRoom(new[] { new ListingRow("a torch") }, new[] { new ListingRow("a rat") }, "Ann");

            int Index(string start) => Array.FindIndex(lines, l => l.StartsWith(start, StringComparison.Ordinal));
            var exits = Index("Exits:");
            var player = Index("Ann");
            var mob = Index("A rat");
            var item = Index("A torch");
            Assert.True(exits < player && player < mob && mob < item, string.Join(" | ", lines));
        }

        [Fact]
        public void Every_item_row_is_its_own_sentence_and_no_comma_list_appears()
        {
            var lines = RenderRoom(new[] { new ListingRow("a torch"), new ListingRow("a gem", 2) }, Array.Empty<ListingRow>());

            Assert.Equal(2, lines.Count(l => l.EndsWith(" lies here.", StringComparison.Ordinal)));
            Assert.DoesNotContain(lines, l => l.StartsWith("Items:", StringComparison.Ordinal));
        }

        [Fact]
        public void Inventory_rows_use_the_same_stack_prefix()
        {
            var text = _formatter.Format(new InventoryListMessage(
                new[] { new ListingRow("a rusty sword", 2), new ListingRow("a torch") }), Session);
            var lines = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).ToList();

            Assert.Contains("(x2) a rusty sword", lines);
            Assert.Contains("a torch", lines);
        }
    }
}
