using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Output;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Death.Handlers
{
    /// <summary>
    /// Broadcasts and writes narrative messages for all player death lifecycle events.
    /// Pure output: no state mutations, no system calls beyond <see cref="IBroadcastSystem"/>.
    /// Priority 80 (<see cref="HandlerPriority.Notification"/>).
    /// </summary>
    public sealed class DeathNarrationHandler :
        IEventHandler<PlayerIncapacitatedEvent>,
        IEventHandler<PlayerBleedingEvent>,
        IEventHandler<PlayerDiedEvent>,
        IEventHandler<PlayerRespawnedEvent>
    {
        private readonly EntityService _entityService;
        private readonly IBroadcastSystem _broadcast;

        public int Priority => HandlerPriority.Notification;

        public DeathNarrationHandler(EntityService entityService, IBroadcastSystem broadcast)
        {
            _entityService = entityService;
            _broadcast = broadcast;
        }

        public async Task HandleAsync(PlayerIncapacitatedEvent @event)
        {
            var name = GetPlayerName(@event.PlayerEntityId);

            // Write to the downed player personally.
            await _broadcast.SendToRoomAsync(
                @event.RoomEntityId,
                new DeathNarrationMessage(DeathNarrationKind.Incapacitated, NarrationPerspective.Self, name, null, null, null, "You collapse, bleeding out. You cannot act — find healing fast."),
                entityId => entityId == @event.PlayerEntityId)
                .ConfigureAwait(false);

            // Broadcast to everyone else in the room.
            await _broadcast.SendToRoomAsync(
                @event.RoomEntityId,
                new DeathNarrationMessage(DeathNarrationKind.Incapacitated, NarrationPerspective.Others, name, null, null, null, $"{name} collapses, mortally wounded!"),
                entityId => entityId != @event.PlayerEntityId)
                .ConfigureAwait(false);
        }

        public async Task HandleAsync(PlayerBleedingEvent @event)
        {
            // Resolve the room once; both sends below use it.
            var roomEntityId = _entityService.TryGet<LocationComponent>(@event.PlayerEntityId, out var loc)
                ? loc.RoomEntityId
                : 0u;

            if (roomEntityId == 0)
                return;

            // Personal message to the downed player.
            await _broadcast.SendToRoomAsync(
                roomEntityId,
                new DeathNarrationMessage(
                    DeathNarrationKind.Bleeding, NarrationPerspective.Self, GetPlayerName(@event.PlayerEntityId), @event.CurrentHp, @event.HpFloor, null,
                    $"You are bleeding out ({@event.CurrentHp}/{@event.HpFloor}). Without healing you will die."),
                entityId => entityId == @event.PlayerEntityId)
                .ConfigureAwait(false);

            // Room broadcast (everyone except the player) so witnesses know someone is dying.
            var name = GetPlayerName(@event.PlayerEntityId);
            await _broadcast.SendToRoomAsync(
                roomEntityId,
                new DeathNarrationMessage(DeathNarrationKind.Bleeding, NarrationPerspective.Others, name, null, null, null, $"{name} is bleeding out and near death."),
                entityId => entityId != @event.PlayerEntityId)
                .ConfigureAwait(false);
        }

        public async Task HandleAsync(PlayerDiedEvent @event)
        {
            var name = GetPlayerName(@event.PlayerEntityId);

            // Broadcast death to the room where the player fell.
            await _broadcast.SendToRoomAsync(
                @event.DeathRoomEntityId,
                new DeathNarrationMessage(DeathNarrationKind.Died, NarrationPerspective.Room, name, null, null, null, $"{name} has died."))
                .ConfigureAwait(false);
        }

        public async Task HandleAsync(PlayerRespawnedEvent @event)
        {
            var roomName = GetRoomName(@event.RespawnRoomEntityId);

            // Tell the respawning player personally.
            await _broadcast.SendToRoomAsync(
                @event.RespawnRoomEntityId,
                new DeathNarrationMessage(DeathNarrationKind.Respawned, NarrationPerspective.Self, GetPlayerName(@event.PlayerEntityId), null, null, roomName, $"You awaken, weak but alive, at {roomName}."),
                entityId => entityId == @event.PlayerEntityId)
                .ConfigureAwait(false);

            // Announce arrival to others in the respawn room.
            var name = GetPlayerName(@event.PlayerEntityId);
            await _broadcast.SendToRoomAsync(
                @event.RespawnRoomEntityId,
                new DeathNarrationMessage(DeathNarrationKind.Respawned, NarrationPerspective.Others, name, null, null, roomName, $"{name} awakens at {roomName}."),
                entityId => entityId != @event.PlayerEntityId)
                .ConfigureAwait(false);
        }

        private string GetPlayerName(uint entityId) =>
            _entityService.TryGet<PlayerComponent>(entityId, out var p) ? p.DisplayName : "Someone";

        private string GetRoomName(uint roomEntityId) =>
            _entityService.TryGet<RoomComponent>(roomEntityId, out var room) ? room.Name : "an unknown place";
    }
}
