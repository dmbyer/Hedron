using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Death.Handlers;
using Hedron.Tests.Harness;
using Xunit;
using static Hedron.Core.Modules.Death.DeathNarrationKind;
using static Hedron.Core.Output.NarrationPerspective;

namespace Hedron.Tests.Death
{
    /// <summary>PT-1 T27 — the seven <see cref="DeathNarrationHandler"/> sites emit <see cref="DeathNarrationMessage"/> with unchanged text and audience.</summary>
    public sealed class DeathNarrationHandlerTests
    {
        private const uint Witness = 998, Bystander = 999;
        private readonly EntityService _ecs = new();
        private readonly RecordingBroadcastSystem _broadcast = new();
        private readonly DeathNarrationHandler _handler;
        private readonly uint _room, _player;

        public DeathNarrationHandlerTests()
        {
            _handler = new DeathNarrationHandler(_ecs, _broadcast);
            _room = new EntityBuilder(_ecs).With(new RoomComponent { Name = "Start Room" }).Build();
            _player = new EntityBuilder(_ecs).AsPlayer().With(new PlayerComponent { DisplayName = "Bota" }).InRoom(_room).Build();
        }

        private void Sent(int i, DeathNarrationMessage expected, (bool, bool, bool) reach) =>
            NarrationAssert.Sent(_broadcast.RoomAudiences, i, expected, _player, Witness, Bystander, reach);

        [Fact]
        public async Task Collapse_narrates_to_the_player_and_to_the_room()
        {
            await _handler.HandleAsync(new PlayerIncapacitatedEvent(_player, _room));

            Sent(0, new(Incapacitated, Self, "Bota", null, null, null, "You collapse, bleeding out. You cannot act — find healing fast."), (true, false, false));
            Sent(1, new(Incapacitated, Others, "Bota", null, null, null, "Bota collapses, mortally wounded!"), (false, true, true));
        }

        [Fact]
        public async Task Bleeding_tells_the_player_the_numbers_and_the_room_only_the_fact()
        {
            await _handler.HandleAsync(new PlayerBleedingEvent(_player, -3, -10));

            Sent(0, new(Bleeding, Self, "Bota", -3, -10, null, "You are bleeding out (-3/-10). Without healing you will die."), (true, false, false));
            Sent(1, new(Bleeding, Others, "Bota", null, null, null, "Bota is bleeding out and near death."), (false, true, true));
        }

        [Fact]
        public async Task Death_reaches_the_whole_room()
        {
            await _handler.HandleAsync(new PlayerDiedEvent(_player, _room, 0));

            Sent(0, new(Died, Room, "Bota", null, null, null, "Bota has died."), (true, true, true));
            Assert.Single(_broadcast.RoomAudiences);
        }

        [Fact]
        public async Task Respawn_narrates_to_the_player_and_to_the_room()
        {
            await _handler.HandleAsync(new PlayerRespawnedEvent(_player, _room));

            Sent(0, new(Respawned, Self, "Bota", null, null, "Start Room", "You awaken, weak but alive, at Start Room."), (true, false, false));
            Sent(1, new(Respawned, Others, "Bota", null, null, "Start Room", "Bota awakens at Start Room."), (false, true, true));
        }
    }
}
