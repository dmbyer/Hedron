using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Economy.Events;
using Hedron.Core.Modules.Economy.Handlers;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Economy
{
    /// <summary>PT-1 T27 — the loot award line is a <see cref="CurrencyAwardedMessage"/> to the recipient only.</summary>
    public sealed class CurrencyAwardNarrationHandlerTests
    {
        [Fact]
        public async Task Award_narrates_the_amount_to_the_recipient_only()
        {
            var ecs = new EntityService();
            var broadcast = new RecordingBroadcastSystem();
            var player = new EntityBuilder(ecs).AsPlayer().InRoom(1).Build();

            await new CurrencyAwardNarrationHandler(ecs, broadcast, new CurrencyRegistry())
                .HandleAsync(new CurrencyAwardedEvent(player, CurrencyId.Coin, 105));

            NarrationAssert.Sent(broadcast.RoomAudiences, 0,
                new CurrencyAwardedMessage(105, CurrencyId.Coin, "You receive 1 gold, 0 silver, 5 copper."),
                player, 998, 999, (true, false, false));
            Assert.Single(broadcast.RoomAudiences);
        }

        [Fact]
        public async Task No_location_no_narration()
        {
            var ecs = new EntityService();
            var broadcast = new RecordingBroadcastSystem();
            var player = new EntityBuilder(ecs).AsPlayer().Build();

            await new CurrencyAwardNarrationHandler(ecs, broadcast, new CurrencyRegistry())
                .HandleAsync(new CurrencyAwardedEvent(player, CurrencyId.Coin, 5));

            Assert.Empty(broadcast.RoomAudiences);
        }
    }
}
