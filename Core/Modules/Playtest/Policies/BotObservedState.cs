using System;
using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>
    /// What a bot has learned from its own observations, kept across phases: its HP (the typed prompt's
    /// <c>HP</c> pool), its coin (from <c>score</c>'s wallet, then <c>currencyAwarded</c> and its own
    /// <c>shopTransaction</c> lines), the prices a shop listing showed, how many kills and improvements it has
    /// seen, and whether it is fighting or down. It folds typed fields only, never prose or the prompt's
    /// display <c>stateLabel</c> (G5), and holds no world access (R4). Reusable by any later scripted policy.
    /// </summary>
    public sealed class BotObservedState
    {
        private const string Coin = "coin";

        private readonly string _me;
        private readonly Dictionary<string, long> _listingPrices = new(StringComparer.OrdinalIgnoreCase);

        public BotObservedState(string me) => _me = me;

        /// <summary>The bot's HP from the last prompt that showed an <c>HP</c> pool; <c>null</c> until one did.</summary>
        public int? HpCurrent { get; private set; }

        public int? HpMax { get; private set; }

        /// <summary>The bot's coin in base units; <c>null</c> until a <c>score</c> read set it (deltas before then are not kept).</summary>
        public long? CoinBalance { get; private set; }

        /// <summary>Progression narrations of kind <c>improved</c> seen so far (never <c>xpAwarded</c>).</summary>
        public int Improvements { get; private set; }

        /// <summary>Kills the bot has made: <c>slain</c> lines with the bot as actor, whatever the target.</summary>
        public int Kills { get; private set; }

        /// <summary>The bot is in a fight: set by an <c>engaged</c> line naming it, cleared when the fight ends or the bot is down.</summary>
        public bool Engaged { get; private set; }

        /// <summary>The bot was incapacitated or died, and has not respawned.</summary>
        public bool Down { get; private set; }

        /// <summary>How many times the bot has respawned.</summary>
        public int Respawns { get; private set; }

        /// <summary>The price (base units) a shop listing showed for <paramref name="itemName"/> (case-insensitive), or <c>null</c>.</summary>
        public long? ListedPrice(string itemName) =>
            _listingPrices.TryGetValue(itemName, out var price) ? price : null;

        /// <summary>Whether HP is at least <paramref name="percent"/> of max; <c>null</c> when no HP pool was seen.</summary>
        public bool? HpAtLeast(int percent) =>
            HpCurrent is { } current && HpMax is { } max && max > 0
                ? current * 100L >= max * (long)percent
                : null;

        /// <summary>The HP percent of max, rounded down, or <c>null</c> when no HP pool was seen.</summary>
        public int? HpPercent => HpCurrent is { } current && HpMax is { } max && max > 0
            ? (int)(current * 100L / max)
            : null;

        /// <summary>
        /// Folds one step's observations, in arrival order. A respawn naming the bot wins over a <c>died</c> line in
        /// the same batch: the bot is up.
        /// </summary>
        public void Fold(IEnumerable<ObservationView> views)
        {
            var respawns = Respawns;
            foreach (var view in views)
                Fold(view);
            if (Respawns > respawns)
                Down = false;
        }

        private void Fold(ObservationView view)
        {
            switch (view.Type)
            {
                case "prompt":
                    foreach (var pool in view.GetObjects("pools"))
                    {
                        if (string.Equals(pool.GetString("name"), "HP", StringComparison.OrdinalIgnoreCase)
                            && pool.GetInt64("current") is { } current
                            && pool.GetInt64("max") is { } max)
                        {
                            HpCurrent = (int)current;
                            HpMax = (int)max;
                        }
                    }
                    break;

                case "scoreDisplay":
                    CoinBalance = 0;
                    if (view.GetNumberMap("walletBalances") is { } wallet)
                    {
                        foreach (var (walletCurrency, amount) in wallet)
                        {
                            if (string.Equals(walletCurrency, Coin, StringComparison.OrdinalIgnoreCase))
                                CoinBalance = amount;
                        }
                    }
                    break;

                case "currencyAwarded":
                    if (CoinBalance is { } held
                        && string.Equals(view.GetString("currency"), Coin, StringComparison.OrdinalIgnoreCase)
                        && view.GetInt64("amount") is { } award)
                        CoinBalance = held + award;
                    break;

                case "shopTransaction":
                    // Only the bot's own line carries a price; a bystander's line has none.
                    if (view.Names("actorName", _me)
                        && view.GetInt64("price") is { } price
                        && CoinBalance is { } balance
                        && (view.GetString("currency") is not { } currency || string.Equals(currency, Coin, StringComparison.OrdinalIgnoreCase)))
                    {
                        if (view.Kind == "sold")
                            CoinBalance = balance + price;
                        else if (view.Kind == "bought")
                            CoinBalance = balance - price;
                    }
                    break;

                case "shopListing":
                    foreach (var line in view.GetObjects("lines"))
                    {
                        if (line.GetString("itemName") is { } item && line.GetInt64("price") is { } linePrice)
                        {
                            // The buy shelf's price wins over a buy-back price for the same name.
                            var buyBack = line.GetBool("isBuyBack");
                            if (!buyBack || !_listingPrices.ContainsKey(item))
                                _listingPrices[item] = linePrice;
                        }
                    }
                    break;

                case "progressionNarration":
                    if (view.Kind == "improved")
                        Improvements++;
                    break;

                case "combatNarration":
                    FoldCombat(view);
                    break;

                case "deathNarration":
                    if (view.Names("subjectName", _me))
                    {
                        if (view.Kind is "incapacitated" or "bleeding" or "died")
                        {
                            Down = true;
                            Engaged = false;
                        }
                        else if (view.Kind == "respawned")
                        {
                            Respawns++;
                            Down = false;
                            Engaged = false;
                        }
                    }
                    break;
            }
        }

        private void FoldCombat(ObservationView view)
        {
            var actor = view.Names("actorName", _me);
            if (!actor && !view.Names("targetName", _me))
                return;

            switch (view.Kind)
            {
                case "engaged":
                    Engaged = true;
                    break;
                case "slain":
                    Engaged = false;
                    if (actor)
                        Kills++;
                    break;
                case "fled":
                    Engaged = false;
                    break;
                case "incapacitated":
                    Engaged = false;
                    Down = true;
                    break;
            }
        }
    }
}
