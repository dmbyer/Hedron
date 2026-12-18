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

        /// <summary>
        /// One swing, narrated from three viewpoints: the attacker (Self, "You …"), the defender
        /// (Target, "… you"), and everyone else (Others, third person). Self and Target are sent
        /// only to a player, because a mob has no session to read them.
        /// </summary>
        public async Task HandleAsync(CombatRoundEvent @event)
        {
            var result = @event.Result;
            var attacker = @event.AttackerEntityId;
            var defender = @event.DefenderEntityId;
            var attackerName = GetMobOrPlayerName(attacker);
            var defenderName = GetMobOrPlayerName(defender);

            var (kind, damage, self, target, others) = result.AttackerHit
                ? (CombatNarrationKind.Hit, (int?)result.DamageDealt,
                    $"You hit {defenderName} for {result.DamageDealt} damage.",
                    $"{attackerName} hits you for {result.DamageDealt} damage.",
                    $"{attackerName} hits {defenderName} for {result.DamageDealt} damage.")
                : (CombatNarrationKind.Missed, (int?)null,
                    $"You miss {defenderName}.",
                    $"{attackerName} misses you.",
                    $"{attackerName} misses {defenderName}.");

            if (_entityService.HasComponent<PlayerComponent>(attacker))
            {
                await _broadcast.SendToRoomAsync(
                    @event.RoomEntityId,
                    new CombatNarrationMessage(kind, NarrationPerspective.Self, attackerName, defenderName, damage, self),
                    entityId => entityId == attacker)
                    .ConfigureAwait(false);
            }

            if (_entityService.HasComponent<PlayerComponent>(defender))
            {
                await _broadcast.SendToRoomAsync(
                    @event.RoomEntityId,
                    new CombatNarrationMessage(kind, NarrationPerspective.Target, attackerName, defenderName, damage, target),
                    entityId => entityId == defender)
                    .ConfigureAwait(false);
            }

            await _broadcast.SendToRoomAsync(
                @event.RoomEntityId,
                new CombatNarrationMessage(kind, NarrationPerspective.Others, attackerName, defenderName, damage, others),
                entityId => entityId != attacker && entityId != defender)
                .ConfigureAwait(false);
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
