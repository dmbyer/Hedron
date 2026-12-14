using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Shopping;
using Hedron.Core.Modules.Shopping.Events;
using Hedron.Core.Modules.Shopping.Handlers;
using Hedron.Tests.Harness;
using Xunit;
using static Hedron.Core.Modules.Shopping.ShopTransactionKind;
using static Hedron.Core.Output.NarrationPerspective;

namespace Hedron.Tests.Shopping
{
    /// <summary>
    /// PT-1 T27 — the four <see cref="ShopInteractionHandler"/> sites emit
    /// <see cref="ShopTransactionMessage"/>; the price is a fact only on the line that shows it.
    /// </summary>
    public sealed class ShopInteractionHandlerTests
    {
        private const uint Room = 1, Shop = 50, Bystander = 999;
        private const string Price = "1 gold, 0 silver, 5 copper";
        private readonly EntityService _ecs = new();
        private readonly RecordingBroadcastSystem _broadcast = new();
        private readonly ShopInteractionHandler _handler;
        private readonly uint _player, _item;

        public ShopInteractionHandlerTests()
        {
            _handler = new ShopInteractionHandler(_ecs, _broadcast, new CurrencyRegistry());
            _player = new EntityBuilder(_ecs).AsPlayer().With(new PlayerComponent { DisplayName = "Bota" }).InRoom(Room).Build();
            _item = new EntityBuilder(_ecs).With(new ItemDataComponent { Name = "training stick" }).Build();
        }

        private void Sent(int i, ShopTransactionMessage expected, (bool, bool, bool) reach) =>
            NarrationAssert.Sent(_broadcast.RoomAudiences, i, expected, _player, Shop, Bystander, reach);

        [Fact]
        public async Task A_purchase_narrates_the_price_to_the_buyer_and_the_fact_to_the_room()
        {
            await _handler.HandleAsync(new ItemBoughtEvent(_player, Shop, _item, Room, 105, CurrencyId.Coin));

            Sent(0, new(Bought, Self, "Bota", "training stick", 105, CurrencyId.Coin, $"You buy training stick for {Price}."), (true, false, false));
            Sent(1, new(Bought, Others, "Bota", "training stick", null, null, "Bota buys training stick."), (false, true, true));
        }

        [Fact]
        public async Task A_sale_narrates_the_price_to_the_seller_and_the_fact_to_the_room()
        {
            await _handler.HandleAsync(new ItemSoldEvent(_player, Shop, _item, Room, 105, CurrencyId.Coin));

            Sent(0, new(Sold, Self, "Bota", "training stick", 105, CurrencyId.Coin, $"You sell training stick for {Price}."), (true, false, false));
            Sent(1, new(Sold, Others, "Bota", "training stick", null, null, "Bota sells training stick."), (false, true, true));
        }
    }
}
