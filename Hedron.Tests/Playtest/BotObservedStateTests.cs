using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>P5 / INV-32 — what a bot learns from typed observations alone, kept across phases.</summary>
    public sealed class BotObservedStateTests
    {
        private const string Me = "Bota";

        private static ObservationView View(object payload) =>
            ObservationView.Parse(new Observation(1, 0, JsonSerializer.Serialize(payload)));

        private static BotObservedState Fold(params object[] payloads)
        {
            var state = new BotObservedState(Me);
            state.Fold(payloads.Select(View));
            return state;
        }

        [Fact]
        public void The_prompts_HP_pool_sets_current_max_and_percent_while_other_pools_are_ignored()
        {
            var state = Fold(new
            {
                type = "prompt",
                stateLabel = "(Resting)",
                pools = new object[] { new { name = "Mana", current = 5, max = 50 }, new { name = "HP", current = 500, max = 2000 } },
            });

            Assert.Equal((500, 2000, 25), (state.HpCurrent, state.HpMax, state.HpPercent));
            Assert.True(state.HpAtLeast(25));
            Assert.False(state.HpAtLeast(26));
        }

        [Fact]
        public void HP_is_unknown_until_a_prompt_shows_it()
        {
            var state = Fold(new { type = "plain", text = "hello" });

            Assert.Null(state.HpCurrent);
            Assert.Null(state.HpAtLeast(100));
        }

        [Fact]
        public void Respawns_counts_the_bots_own_only()
        {
            var state = Fold(
                new { type = "deathNarration", kind = "respawned", subjectName = Me },
                new { type = "deathNarration", kind = "respawned", subjectName = "Botb" },
                new { type = "deathNarration", kind = "respawned", subjectName = Me });

            Assert.Equal(2, state.Respawns);
        }

        [Fact]
        public void A_respawn_wins_over_a_died_line_in_the_same_batch()
        {
            var state = Fold(
                new { type = "deathNarration", kind = "respawned", subjectName = Me },
                new { type = "deathNarration", kind = "died", subjectName = Me });

            Assert.False(state.Down);

            state.Fold(new[] { View(new { type = "deathNarration", kind = "died", subjectName = Me }) });
            Assert.True(state.Down);
        }

        [Fact]
        public void The_wallet_key_is_matched_case_insensitively_and_a_missing_wallet_is_zero()
        {
            Assert.Equal(42, Fold(new { type = "scoreDisplay", walletBalances = new Dictionary<string, long> { ["Coin"] = 42 } }).CoinBalance);
            Assert.Equal(0, Fold(new { type = "scoreDisplay", walletBalances = (Dictionary<string, long>?)null }).CoinBalance);
            Assert.Null(Fold(new { type = "plain", text = "x" }).CoinBalance); // never read: unknown
        }

        [Fact]
        public void Awards_and_only_the_bots_own_shop_lines_move_the_wallet_once_it_is_known()
        {
            var state = Fold(
                new { type = "scoreDisplay", walletBalances = new Dictionary<string, long> { ["coin"] = 10 } },
                new { type = "currencyAwarded", amount = 4L, currency = "coin" },
                new { type = "shopTransaction", kind = "sold", perspective = "self", actorName = Me, itemName = "a stick", price = 6L, currency = "coin" },
                new { type = "shopTransaction", kind = "bought", perspective = "self", actorName = Me, itemName = "a vest", price = 9L, currency = "coin" },
                // a bystander's line carries no price and a different actor
                new { type = "shopTransaction", kind = "sold", perspective = "others", actorName = "Other", itemName = "a stick", price = (long?)null, currency = (string?)null });

            Assert.Equal(10 + 4 + 6 - 9, state.CoinBalance);
        }

        [Fact]
        public void Deltas_before_the_wallet_is_known_are_not_kept()
        {
            var state = Fold(new { type = "currencyAwarded", amount = 4L, currency = "coin" });

            Assert.Null(state.CoinBalance);
        }

        [Fact]
        public void Listing_prices_are_kept_by_item_name_and_the_buy_shelf_wins_over_buy_back()
        {
            var state = Fold(new
            {
                type = "shopListing",
                lines = new object[]
                {
                    new { itemName = "a vest", price = 50L, currency = "coin", isBuyBack = false, count = 1 },
                    new { itemName = "a vest", price = 20L, currency = "coin", isBuyBack = true, count = 1 },
                    new { itemName = "a stick", price = 3L, currency = "coin", isBuyBack = true, count = 1 },
                },
            });

            Assert.Equal(50, state.ListedPrice("A VEST"));
            Assert.Equal(3, state.ListedPrice("a stick"));
            Assert.Null(state.ListedPrice("a sword"));
        }

        [Fact]
        public void Improvements_count_improved_lines_only_and_kills_count_the_bots_slain_lines()
        {
            var state = Fold(
                new { type = "progressionNarration", kind = "xpAwarded", track = "Body" },
                new { type = "progressionNarration", kind = "improved", track = "Body" },
                new { type = "combatNarration", kind = "slain", actorName = Me, targetName = "a rat" },
                new { type = "combatNarration", kind = "slain", actorName = "Other", targetName = "a rat" });

            Assert.Equal((1, 1), (state.Improvements, state.Kills));
        }

        [Fact]
        public void Engaged_and_down_follow_the_bots_own_combat_and_death_lines()
        {
            var state = Fold(new { type = "combatNarration", kind = "engaged", actorName = Me, targetName = "a rat" });
            Assert.True(state.Engaged);

            state.Fold(new[] { View(new { type = "combatNarration", kind = "incapacitated", actorName = "a rat", targetName = Me }) });
            Assert.False(state.Engaged);
            Assert.True(state.Down);

            state.Fold(new[] { View(new { type = "deathNarration", kind = "respawned", subjectName = Me }) });
            Assert.False(state.Down);

            // Someone else's fight changes nothing.
            state.Fold(new[] { View(new { type = "combatNarration", kind = "engaged", actorName = "Other", targetName = "a rat" }) });
            Assert.False(state.Engaged);
        }
    }
}
