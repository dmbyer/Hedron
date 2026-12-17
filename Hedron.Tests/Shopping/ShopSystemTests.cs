using System;
using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Economy.Components;
using Hedron.Core.Modules.Economy.Systems;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Shopping;
using Hedron.Core.Modules.Shopping.Components;
using Hedron.Core.Modules.Shopping.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Hedron.Core.Systems.Selection;
using Xunit;

namespace Hedron.Tests.Shopping
{
    /// <summary>
    /// Tier 1 system-unit tests for <see cref="ShopSystem"/> / <see cref="IShopSystem"/>.
    ///
    /// Coverage contract (shopping.md Test plan — system-unit):
    ///   • <c>TryResolveBuy</c> prices base stock at <c>Value × BuyRatio</c>;
    ///     affordable vs. unaffordable returns success/refusal without mutating.
    ///   • <c>TryResolveBuy</c> against an <c>Acquired</c> item prices at <c>Value × SellRatio</c>
    ///     (buy-back price = what the shop paid).
    ///   • <c>TryResolveSell</c> prices at <c>Value × SellRatio</c>; refuses <c>Value == 0</c>;
    ///     refuses when till cannot afford.
    ///   • <c>PlanRestock</c> returns authored − liveBaseCount per row; returns zero shortfall when
    ///     full; ignores <c>Acquired</c> items in the count (top-up semantics).
    ///   • <c>FindExpired</c> returns exactly <c>Acquired</c> items with
    ///     <c>ExpiresAt &lt;= nowUtc</c>; never returns a <c>Base</c> item.
    ///   • <c>TryResolveSell</c> returns the clock-derived <c>ExpiresAt = now + retention</c>.
    /// </summary>
    public sealed class ShopSystemTests
    {
        // ── Fixtures ─────────────────────────────────────────────────────────────

        private static readonly ShopOptions DefaultOptions = new()
        {
            BuyRatio = 2.0m,
            SellRatio = 0.5m,
            BuyBackRetention = TimeSpan.FromHours(1),
            DefaultTillSeed = 100_000,
        };

        private static (ShopSystem system, EntityService ecs, FakeClock clock, WalletSystem wallet) Build(
            ShopOptions? options = null)
        {
            var ecs = new EntityService();
            var clock = new FakeClock();
            var walletSystem = new WalletSystem(ecs);
            var itemSystem = TestSelection.Items(ecs);
            var system = new ShopSystem(
                ecs,
                walletSystem,
                itemSystem,
                clock,
                Options.Create(options ?? DefaultOptions), TestSelection.Rooms(ecs), new Hedron.Core.Systems.Selection.PerceptionSystem());
            return (system, ecs, clock, walletSystem);
        }

        /// <summary>Creates a shopkeeper entity with ShopComponent, WalletComponent, InventoryComponent.</summary>
        private static uint MakeShop(EntityService ecs, long tillBalance = 100_000)
        {
            var shop = ecs.CreateEntity();
            ecs.AddComponent(shop.Id, new ShopComponent { AcceptedCurrency = CurrencyId.Coin });
            ecs.AddComponent(shop.Id, new InventoryComponent());

            if (tillBalance > 0)
            {
                var wallet = new WalletComponent();
                wallet.Balances[CurrencyId.Coin] = tillBalance;
                ecs.AddComponent(shop.Id, wallet);
            }

            ecs.AddComponent(shop.Id, new LocationComponent { RoomEntityId = 1u });
            return shop.Id;
        }

        /// <summary>Creates a player entity with an InventoryComponent and a wallet.</summary>
        private static uint MakePlayer(EntityService ecs, long coinBalance = 0)
        {
            var player = ecs.CreateEntity();
            ecs.AddComponent(player.Id, new PlayerComponent { DisplayName = "Tester" });
            ecs.AddComponent(player.Id, new InventoryComponent());
            ecs.AddComponent(player.Id, new LocationComponent { RoomEntityId = 1u });

            if (coinBalance > 0)
            {
                var wallet = new WalletComponent();
                wallet.Balances[CurrencyId.Coin] = coinBalance;
                ecs.AddComponent(player.Id, wallet);
            }

            return player.Id;
        }

        /// <summary>Creates a shop item in the shopkeeper's inventory with the given Value.</summary>
        private static uint MakeShopItem(EntityService ecs, uint shopEntityId, long value = 100,
            string name = "sword", string? blueprintId = null,
            StockProvenance provenance = StockProvenance.Base, DateTime? expiresAt = null)
        {
            var item = ecs.CreateEntity();
            ecs.AddComponent(item.Id, new ItemDataComponent { Name = name, Value = value });
            ecs.AddComponent(item.Id, new ShopStockComponent { Provenance = provenance, ExpiresAt = expiresAt });
            if (blueprintId != null)
                ecs.AddComponent(item.Id, new BlueprintComponent { BlueprintId = blueprintId });
            ecs.Get<InventoryComponent>(shopEntityId).ItemEntityIds.Add(item.Id);
            return item.Id;
        }

        // ── TryResolveBuy — base stock ────────────────────────────────────────────

        [Fact]
        public void TryResolveBuy_prices_base_stock_at_Value_times_BuyRatio()
        {
            var (sys, ecs, _, wallet) = Build();
            var shopId = MakeShop(ecs);
            var playerId = MakePlayer(ecs, coinBalance: 10_000);
            var itemId = MakeShopItem(ecs, shopId, value: 100);

            var result = sys.TryResolveBuy(playerId, shopId, itemId);

            Assert.True(result.Success);
            Assert.Equal(200L, result.Price); // 100 × 2.0
            Assert.Equal(CurrencyId.Coin, result.Currency);
        }

        [Fact]
        public void TryResolveBuy_returns_failure_when_player_cannot_afford()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            var playerId = MakePlayer(ecs, coinBalance: 50); // needs 200
            var itemId = MakeShopItem(ecs, shopId, value: 100);

            var result = sys.TryResolveBuy(playerId, shopId, itemId);

            Assert.False(result.Success);
            Assert.Equal(200L, result.Price);
            Assert.NotNull(result.FailureReason);
        }

        [Fact]
        public void TryResolveBuy_does_not_mutate_wallets()
        {
            var (sys, ecs, _, wallet) = Build();
            var shopId = MakeShop(ecs, tillBalance: 100_000);
            var playerId = MakePlayer(ecs, coinBalance: 10_000);
            var itemId = MakeShopItem(ecs, shopId, value: 100);

            sys.TryResolveBuy(playerId, shopId, itemId);

            Assert.Equal(10_000L, wallet.GetBalance(playerId, CurrencyId.Coin));
            Assert.Equal(100_000L, wallet.GetBalance(shopId, CurrencyId.Coin));
        }

        // ── TryResolveBuy — buy-back (Acquired) ───────────────────────────────────

        [Fact]
        public void TryResolveBuy_prices_Acquired_item_at_SellRatio_buyback_price()
        {
            // Buy-back price = SellRatio × Value (what the shop paid the player — resolved decision 5).
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            var playerId = MakePlayer(ecs, coinBalance: 10_000);

            var itemId = MakeShopItem(ecs, shopId, value: 100, provenance: StockProvenance.Acquired);

            var result = sys.TryResolveBuy(playerId, shopId, itemId);

            Assert.True(result.Success);
            Assert.Equal(50L, result.Price); // 100 × 0.5 = 50 (buy-back price)
        }

        [Fact]
        public void TryResolveBuy_Acquired_unaffordable_returns_failure()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            var playerId = MakePlayer(ecs, coinBalance: 10); // needs 50
            var itemId = MakeShopItem(ecs, shopId, value: 100, provenance: StockProvenance.Acquired);

            var result = sys.TryResolveBuy(playerId, shopId, itemId);

            Assert.False(result.Success);
            Assert.Equal(50L, result.Price);
        }

        // ── TryResolveSell ────────────────────────────────────────────────────────

        [Fact]
        public void TryResolveSell_prices_item_at_Value_times_SellRatio()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs, tillBalance: 100_000);
            var playerId = MakePlayer(ecs);
            var item = ecs.CreateEntity().Id;
            ecs.AddComponent(item, new ItemDataComponent { Name = "dagger", Value = 80 });
            ecs.Get<InventoryComponent>(playerId).ItemEntityIds.Add(item);

            var result = sys.TryResolveSell(playerId, shopId, item);

            Assert.True(result.Success);
            Assert.Equal(40L, result.Price); // 80 × 0.5
        }

        [Fact]
        public void TryResolveSell_refuses_item_with_Value_zero()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            var playerId = MakePlayer(ecs);
            var item = ecs.CreateEntity().Id;
            ecs.AddComponent(item, new ItemDataComponent { Name = "junk", Value = 0 });
            ecs.Get<InventoryComponent>(playerId).ItemEntityIds.Add(item);

            var result = sys.TryResolveSell(playerId, shopId, item);

            Assert.False(result.Success);
            Assert.NotNull(result.FailureReason);
        }

        [Fact]
        public void TryResolveSell_refuses_when_till_cannot_afford()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs, tillBalance: 5); // needs to pay 50
            var playerId = MakePlayer(ecs);
            var item = ecs.CreateEntity().Id;
            ecs.AddComponent(item, new ItemDataComponent { Name = "ring", Value = 100 });
            ecs.Get<InventoryComponent>(playerId).ItemEntityIds.Add(item);

            var result = sys.TryResolveSell(playerId, shopId, item);

            Assert.False(result.Success);
            Assert.NotNull(result.FailureReason);
        }

        [Fact]
        public void TryResolveSell_returns_clock_derived_ExpiresAt()
        {
            var (sys, ecs, clock, _) = Build();
            var shopId = MakeShop(ecs, tillBalance: 100_000);
            var playerId = MakePlayer(ecs);
            var item = ecs.CreateEntity().Id;
            ecs.AddComponent(item, new ItemDataComponent { Name = "ring", Value = 100 });
            ecs.Get<InventoryComponent>(playerId).ItemEntityIds.Add(item);

            var before = clock.UtcNow;
            var result = sys.TryResolveSell(playerId, shopId, item);

            Assert.True(result.Success);
            Assert.NotNull(result.ExpiresAt);
            // ExpiresAt = now + BuyBackRetention (1 hour by default)
            Assert.Equal(before + DefaultOptions.BuyBackRetention, result.ExpiresAt!.Value);
        }

        [Fact]
        public void TryResolveSell_does_not_mutate_wallets()
        {
            var (sys, ecs, _, wallet) = Build();
            var shopId = MakeShop(ecs, tillBalance: 100_000);
            var playerId = MakePlayer(ecs, coinBalance: 0);
            var item = ecs.CreateEntity().Id;
            ecs.AddComponent(item, new ItemDataComponent { Name = "helm", Value = 200 });
            ecs.Get<InventoryComponent>(playerId).ItemEntityIds.Add(item);

            sys.TryResolveSell(playerId, shopId, item);

            Assert.Equal(100_000L, wallet.GetBalance(shopId, CurrencyId.Coin));
            Assert.Equal(0L, wallet.GetBalance(playerId, CurrencyId.Coin));
        }

        // ── PlanRestock ───────────────────────────────────────────────────────────

        [Fact]
        public void PlanRestock_returns_shortfall_for_undersupplied_row()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            ecs.Get<ShopComponent>(shopId).BaseStock.Add(new ShopStockRow
            {
                BlueprintId = "item.sword",
                Quantity = 3,
            });

            // Only 1 live Base entity.
            MakeShopItem(ecs, shopId, blueprintId: "item.sword");

            var shortfalls = sys.PlanRestock(shopId);

            Assert.Single(shortfalls);
            Assert.Equal("item.sword", shortfalls[0].BlueprintId);
            Assert.Equal(2, shortfalls[0].Shortfall);
        }

        [Fact]
        public void PlanRestock_returns_empty_when_fully_stocked()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            ecs.Get<ShopComponent>(shopId).BaseStock.Add(new ShopStockRow
            {
                BlueprintId = "item.sword",
                Quantity = 2,
            });

            MakeShopItem(ecs, shopId, blueprintId: "item.sword");
            MakeShopItem(ecs, shopId, blueprintId: "item.sword");

            var shortfalls = sys.PlanRestock(shopId);

            Assert.Empty(shortfalls);
        }

        [Fact]
        public void PlanRestock_ignores_Acquired_items_in_live_count()
        {
            // Acquired items should not count toward the base-stock level (top-up semantics, Q1).
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            ecs.Get<ShopComponent>(shopId).BaseStock.Add(new ShopStockRow
            {
                BlueprintId = "item.dagger",
                Quantity = 2,
            });

            // One Acquired item with the same blueprint (sold back by a player).
            MakeShopItem(ecs, shopId, blueprintId: "item.dagger", provenance: StockProvenance.Acquired);

            var shortfalls = sys.PlanRestock(shopId);

            // Shortfall = 2 (authored) - 0 (Base) = 2; Acquired item was ignored.
            Assert.Single(shortfalls);
            Assert.Equal(2, shortfalls[0].Shortfall);
        }

        [Fact]
        public void PlanRestock_handles_multiple_rows()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            ecs.Get<ShopComponent>(shopId).BaseStock.Add(new ShopStockRow { BlueprintId = "item.sword", Quantity = 2 });
            ecs.Get<ShopComponent>(shopId).BaseStock.Add(new ShopStockRow { BlueprintId = "item.potion", Quantity = 1 });

            // Sword: 1 live base entity → shortfall = 1. Potion: 1 live → shortfall = 0.
            MakeShopItem(ecs, shopId, blueprintId: "item.sword");
            MakeShopItem(ecs, shopId, blueprintId: "item.potion");

            var shortfalls = sys.PlanRestock(shopId);

            Assert.Single(shortfalls); // only the sword row has a shortfall
            Assert.Equal("item.sword", shortfalls[0].BlueprintId);
            Assert.Equal(1, shortfalls[0].Shortfall);
        }

        // ── FindExpired ───────────────────────────────────────────────────────────

        [Fact]
        public void FindExpired_returns_Acquired_items_whose_ExpiresAt_is_past()
        {
            var (sys, ecs, clock, _) = Build();
            var shopId = MakeShop(ecs);
            var past = clock.UtcNow - TimeSpan.FromMinutes(1);

            var expiredItem = MakeShopItem(ecs, shopId, provenance: StockProvenance.Acquired, expiresAt: past);

            var expired = sys.FindExpired(shopId, clock.UtcNow);

            Assert.Contains(expiredItem, expired);
        }

        [Fact]
        public void FindExpired_does_not_return_Acquired_item_not_yet_expired()
        {
            var (sys, ecs, clock, _) = Build();
            var shopId = MakeShop(ecs);
            var future = clock.UtcNow + TimeSpan.FromHours(1);

            var freshItem = MakeShopItem(ecs, shopId, provenance: StockProvenance.Acquired, expiresAt: future);

            var expired = sys.FindExpired(shopId, clock.UtcNow);

            Assert.DoesNotContain(freshItem, expired);
        }

        [Fact]
        public void FindExpired_never_returns_Base_items()
        {
            var (sys, ecs, clock, _) = Build();
            var shopId = MakeShop(ecs);
            // Base item has no ExpiresAt but we add one to be safe.
            var baseItem = MakeShopItem(ecs, shopId, provenance: StockProvenance.Base, expiresAt: clock.UtcNow - TimeSpan.FromSeconds(1));

            var expired = sys.FindExpired(shopId, clock.UtcNow);

            Assert.DoesNotContain(baseItem, expired);
        }

        [Fact]
        public void FindExpired_returns_exact_boundary_at_nowUtc()
        {
            // ExpiresAt == nowUtc should be considered expired (<= semantics).
            var (sys, ecs, clock, _) = Build();
            var shopId = MakeShop(ecs);
            var exactNow = clock.UtcNow;
            var boundaryItem = MakeShopItem(ecs, shopId, provenance: StockProvenance.Acquired, expiresAt: exactNow);

            var expired = sys.FindExpired(shopId, exactNow);

            Assert.Contains(boundaryItem, expired);
        }

        [Fact]
        public void FindExpired_returns_empty_for_shop_with_no_items()
        {
            var (sys, ecs, clock, _) = Build();
            var shopId = MakeShop(ecs);

            var expired = sys.FindExpired(shopId, clock.UtcNow);

            Assert.Empty(expired);
        }

        // ── GetListing ────────────────────────────────────────────────────────────

        [Fact]
        public void GetListing_returns_all_items_in_shop_inventory()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            MakeShopItem(ecs, shopId, value: 100, name: "sword");
            MakeShopItem(ecs, shopId, value: 50, name: "potion", provenance: StockProvenance.Acquired);

            var listing = sys.GetListing(observerEntityId: 1, shopId);

            Assert.Equal(2, listing.Rows.Count);
        }

        [Fact]
        public void GetListing_acquired_row_has_IsAcquired_true()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            MakeShopItem(ecs, shopId, value: 50, name: "helm", provenance: StockProvenance.Acquired);

            var listing = sys.GetListing(observerEntityId: 1, shopId);

            Assert.True(listing.Rows.Single().IsAcquired);
        }

        [Fact]
        public void GetListing_base_row_has_BuyPrice_at_BuyRatio()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            MakeShopItem(ecs, shopId, value: 100, name: "sword");

            var listing = sys.GetListing(observerEntityId: 1, shopId);

            Assert.Equal(200L, listing.Rows.Single().BuyPrice);
        }

        [Fact]
        public void GetListing_acquired_row_has_BuyPrice_at_SellRatio_buyback()
        {
            var (sys, ecs, _, _) = Build();
            var shopId = MakeShop(ecs);
            MakeShopItem(ecs, shopId, value: 100, name: "ring", provenance: StockProvenance.Acquired);

            var listing = sys.GetListing(observerEntityId: 1, shopId);

            Assert.Equal(50L, listing.Rows.Single().BuyPrice); // buy-back = SellRatio × Value
        }

        // ── Ordinal targeting: stacked listing, stock finder, shopkeeper (P4/P5/R12) ──

        private static ShopSystem BuildWith(EntityService ecs, IPerceptionSystem perception) =>
            new(ecs, new WalletSystem(ecs), TestSelection.Items(ecs, perception), new FakeClock(),
                Options.Create(DefaultOptions), TestSelection.Rooms(ecs, perception), perception);

        /// <summary>The worked example: 3 torches, a base rusty sword, a buy-back rusty sword.</summary>
        private static (uint Shop, uint Sword, uint BuyBack) StockSample(EntityService ecs)
        {
            var shop = MakeShop(ecs);
            for (var i = 0; i < 3; i++) MakeShopItem(ecs, shop, value: 5, name: "a torch", blueprintId: "torch");
            var sword = MakeShopItem(ecs, shop, value: 10, name: "a rusty sword", blueprintId: "rusty_sword");
            var buyBack = MakeShopItem(ecs, shop, value: 10, name: "a rusty sword", blueprintId: "rusty_sword",
                provenance: StockProvenance.Acquired);
            ecs.Get<ItemDataComponent>(sword).Keywords.Add("sword");
            ecs.Get<ItemDataComponent>(buyBack).Keywords.Add("sword");
            return (shop, sword, buyBack);
        }

        [Fact]
        public void Stacked_listing_merges_identical_rows_only()
        {
            var (sys, ecs, _, _) = Build();
            var (shop, sword, buyBack) = StockSample(ecs);

            var rows = sys.GetListing(observerEntityId: 1, shop).Rows;

            Assert.Equal(new[] { 3, 1, 1 }, rows.Select(r => r.Count));
            Assert.Equal(sword, rows[1].ItemEntityId);
            Assert.Equal(buyBack, rows[2].ItemEntityId); // different price and shelf → own row
        }

        [Fact]
        public void TryFindStockItem_counts_expanded_listing_order()
        {
            var (sys, ecs, _, _) = Build();
            var (shop, sword, buyBack) = StockSample(ecs);

            Assert.True(sys.TryFindStockItem(1, shop, TargetSpec.Parse("sword"), out var first));
            Assert.True(sys.TryFindStockItem(1, shop, TargetSpec.Parse("2.sword"), out var second));
            Assert.False(sys.TryFindStockItem(1, shop, TargetSpec.Parse("3.sword"), out _));
            Assert.Equal((sword, buyBack), (first, second));
        }

        [Fact]
        public void An_unperceived_stock_item_is_missing_and_takes_no_ordinal()
        {
            var ecs = new EntityService();
            var perception = new HidingPerception();
            var sys = BuildWith(ecs, perception);
            var (shop, sword, buyBack) = StockSample(ecs);
            perception.Hide(sword);

            Assert.DoesNotContain(sys.GetListing(1, shop).Rows, r => r.ItemEntityId == sword);
            Assert.True(sys.TryFindStockItem(1, shop, TargetSpec.Parse("sword"), out var first));
            Assert.Equal(buyBack, first);
            Assert.False(sys.TryFindStockItem(1, shop, TargetSpec.Parse("2.sword"), out _));
        }

        [Fact]
        public void TryFindShopkeeper_picks_the_first_shop_mob_in_room_view_order()
        {
            var (sys, ecs, _, _) = Build();
            var bystander = ecs.CreateEntity().Id;
            ecs.AddComponent(bystander, new MobDataComponent { Name = "a guard" });
            ecs.AddComponent(bystander, new LocationComponent { RoomEntityId = 1u });
            var first = MakeShop(ecs);
            ecs.AddComponent(first, new MobDataComponent { Name = "a smith" });
            var second = MakeShop(ecs);
            ecs.AddComponent(second, new MobDataComponent { Name = "a grocer" });

            Assert.True(sys.TryFindShopkeeper(99u, 1u, out var picked));
            Assert.Equal(first, picked);
            Assert.False(sys.TryFindShopkeeper(99u, 2u, out _));
        }
    }
}
