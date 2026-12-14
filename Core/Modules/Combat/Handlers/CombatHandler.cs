using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Output;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Combat.Handlers
{
    /// <summary>
    /// Pure output fan-out for all combat events. Does not call systems or mutate state.
    /// Priority 20 (<see cref="HandlerPriority.Domain"/>) — runs before <see cref="CombatMobDeathHandler"/>
    /// (priority 80) so death narrative is broadcast before entity destruction.
    /// </summary>
    public sealed class CombatHandler :
        IEventHandler<CombatStartedEvent>,
        IEventHandler<CombatRoundEvent>,
        IEventHandler<CombatEndedEvent>
    {
        private readonly EntityService _entityService;
        private readonly IBroadcastSystem _broadcast;

        public int Priority => HandlerPriority.Domain;

        public CombatHandler(EntityService entityService, IBroadcastSystem broadcast)
        {
            _entityService = entityService;
            _broadcast = broadcast;
        }

        public async Task HandleAsync(CombatStartedEvent @event)
        {
            var attackerName = GetPlayerName(@event.AttackerEntityId);
            var defenderName = GetMobName(@event.DefenderEntityId);

            await _broadcast.SendToRoomAsync(
                @event.RoomEntityId,
                new CombatNarrationMessage(CombatNarrationKind.Engaged, NarrationPerspective.Self, attackerName, defenderName, null, $"You attack {defenderName}!"),
                entityId => entityId == @event.AttackerEntityId)
                .ConfigureAwait(false);

            await _broadcast.SendToRoomAsync(
                @event.RoomEntityId,
                new CombatNarrationMessage(CombatNarrationKind.Engaged, NarrationPerspective.Others, attackerName, defenderName, null, $"{attackerName} attacks {defenderName}!"),
                entityId => entityId != @event.AttackerEntityId)
                .ConfigureAwait(false);
        }

        public async Task HandleAsync(CombatRoundEvent @event)
        {
            var result = @event.Result;
            var isAttackerPlayer = _entityService.HasComponent<PlayerComponent>(@event.AttackerEntityId);

            if (!result.AttackerHit)
            {
                var missText = isAttackerPlayer
                    ? $"You miss {GetMobOrPlayerName(@event.DefenderEntityId)}."
                    : $"{GetMobOrPlayerName(@event.AttackerEntityId)} misses you.";

                await _broadcast.SendToRoomAsync(
                    @event.RoomEntityId,
                    new CombatNarrationMessage(CombatNarrationKind.Missed, NarrationPerspective.Room, GetMobOrPlayerName(@event.AttackerEntityId), GetMobOrPlayerName(@event.DefenderEntityId), null, missText))
                    .ConfigureAwait(false);
            }
            else
            {
                var attackerName = GetMobOrPlayerName(@event.AttackerEntityId);
                var defenderName = GetMobOrPlayerName(@event.DefenderEntityId);

                // Personal hit message to attacker if player.
                if (isAttackerPlayer)
                {
                    await _broadcast.SendToRoomAsync(
                        @event.RoomEntityId,
                        new CombatNarrationMessage(CombatNarrationKind.Hit, NarrationPerspective.Self, attackerName, defenderName, result.DamageDealt, $"You hit {defenderName} for {result.DamageDealt} damage."),
                        entityId => entityId == @event.AttackerEntityId)
                        .ConfigureAwait(false);
                }

                // Observer message (and defender's perspective if they're a player).
                var observerText = isAttackerPlayer
                    ? $"{attackerName} hits {defenderName} for {result.DamageDealt} damage."
                    : $"{attackerName} hits you for {result.DamageDealt} damage.";

                await _broadcast.SendToRoomAsync(
                    @event.RoomEntityId,
                    new CombatNarrationMessage(CombatNarrationKind.Hit, NarrationPerspective.Others, attackerName, defenderName, result.DamageDealt, observerText),
                    entityId => entityId != @event.AttackerEntityId)
                    .ConfigureAwait(false);
            }

        }

        public async Task HandleAsync(CombatEndedEvent @event)
        {
            switch (@event.Outcome)
            {
                case CombatEndOutcome.MobDied:
                    var slainName = @event.DefenderName ?? "the creature";
                    await _broadcast.SendToRoomAsync(
                        @event.RoomEntityId,
                        new CombatNarrationMessage(CombatNarrationKind.Slain, NarrationPerspective.Self, GetPlayerName(@event.AttackerEntityId), slainName, null, $"You have slain {slainName}!"),
                        entityId => entityId == @event.AttackerEntityId)
                        .ConfigureAwait(false);
                    await _broadcast.SendToRoomAsync(
                        @event.RoomEntityId,
                        new CombatNarrationMessage(CombatNarrationKind.Slain, NarrationPerspective.Others, GetPlayerName(@event.AttackerEntityId), slainName, null, $"{GetPlayerName(@event.AttackerEntityId)} has slain {slainName}!"),
                        entityId => entityId != @event.AttackerEntityId)
                        .ConfigureAwait(false);
                    break;

                case CombatEndOutcome.PlayerFled:
                    var playerName = GetPlayerName(@event.AttackerEntityId);
                    await _broadcast.SendToRoomAsync(
                        @event.RoomEntityId,
                        new CombatNarrationMessage(CombatNarrationKind.Fled, NarrationPerspective.Self, playerName, null, null, "You flee from combat!"),
                        entityId => entityId == @event.AttackerEntityId)
                        .ConfigureAwait(false);
                    await _broadcast.SendToRoomAsync(
                        @event.RoomEntityId,
                        new CombatNarrationMessage(CombatNarrationKind.Fled, NarrationPerspective.Others, playerName, null, null, $"{playerName} flees from combat!"),
                        entityId => entityId != @event.AttackerEntityId)
                        .ConfigureAwait(false);
                    break;

                case CombatEndOutcome.PlayerIncapacitated:
                    await _broadcast.SendToRoomAsync(
                        @event.RoomEntityId,
                        new CombatNarrationMessage(CombatNarrationKind.Incapacitated, NarrationPerspective.Self, GetMobOrPlayerName(@event.AttackerEntityId), GetPlayerName(@event.DefenderEntityId), null, "You have been beaten unconscious!"),
                        entityId => entityId == @event.DefenderEntityId)
                        .ConfigureAwait(false);
                    await _broadcast.SendToRoomAsync(
                        @event.RoomEntityId,
                        new CombatNarrationMessage(CombatNarrationKind.Incapacitated, NarrationPerspective.Others, GetMobOrPlayerName(@event.AttackerEntityId), GetPlayerName(@event.DefenderEntityId), null, $"{GetPlayerName(@event.DefenderEntityId)} has been beaten unconscious!"),
                        entityId => entityId != @event.DefenderEntityId)
                        .ConfigureAwait(false);
                    break;
            }
        }

        private string GetPlayerName(uint entityId) =>
            _entityService.TryGet<PlayerComponent>(entityId, out var p) ? p.DisplayName : "Someone";

        private string GetMobName(uint entityId) =>
            _entityService.TryGet<MobDataComponent>(entityId, out var m) ? m.Name : "something";

        private string GetMobOrPlayerName(uint entityId)
        {
            if (_entityService.TryGet<PlayerComponent>(entityId, out var p))
                return p.DisplayName;
            if (_entityService.TryGet<MobDataComponent>(entityId, out var m))
                return m.Name;
            return "something";
        }
    }
}
