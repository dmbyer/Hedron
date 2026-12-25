using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Death.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Time.Events;
using Microsoft.Extensions.Logging;

namespace Hedron.Core.Modules.Combat.Handlers
{
    /// <summary>
    /// Bridge between the time system and the combat domain. On each heartbeat tick,
    /// resolves the exchanges <see cref="ICombatSystem.PlanExchanges"/>
    /// planned and publishes per-strike and terminal outcome events.
    /// Priority 20 (<see cref="HandlerPriority.Domain"/>).
    /// </summary>
    public sealed class CombatTickHandler : IEventHandler<HeartbeatTickEvent>
    {
        private readonly EntityService _entityService;
        private readonly ICombatSystem _combatSystem;
        private readonly IEntityStateService _entityStateService;
        private readonly IDeathSystem _deathSystem;
        private readonly IEventBus _eventBus;
        private readonly ILogger<CombatTickHandler> _logger;

        public int Priority => HandlerPriority.Domain;

        public CombatTickHandler(
            EntityService entityService,
            ICombatSystem combatSystem,
            IEntityStateService entityStateService,
            IDeathSystem deathSystem,
            IEventBus eventBus,
            ILogger<CombatTickHandler> logger)
        {
            _entityService = entityService;
            _combatSystem = combatSystem;
            _entityStateService = entityStateService;
            _deathSystem = deathSystem;
            _eventBus = eventBus;
            _logger = logger;
        }

        public async Task HandleAsync(HeartbeatTickEvent @event)
        {
            foreach (var exchange in _combatSystem.PlanExchanges())
            {
                // A strike earlier in this tick can have ended this pairing.
                if (!_entityService.HasComponent<CombatStateComponent>(exchange.FirstStrikerId))
                    continue;

                if (!_entityService.TryGet<LocationComponent>(exchange.FirstStrikerId, out var loc))
                    continue;

                // Lines reach one room only, and nothing unpairs fighters who walk apart, so the
                // toss must not choose it: a player who is struck second still gets the room.
                var roomEntityId = _entityService.HasComponent<PlayerComponent>(exchange.SecondStrikerId)
                    && _entityService.TryGet<LocationComponent>(exchange.SecondStrikerId, out var playerLoc)
                        ? playerLoc.RoomEntityId
                        : loc.RoomEntityId;

                foreach (var result in _combatSystem.ResolveExchange(exchange))
                    await ReportStrikeAsync(result, roomEntityId).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Publishes one strike's <see cref="CombatRoundEvent"/> and routes a terminal outcome.
        /// The same routing applies to the opening strike and the counterattack, so a mob dies — and a
        /// player is incapacitated — whichever of the pair's two strikes lands the blow.
        /// </summary>
        private async Task ReportStrikeAsync(CombatRoundResult result, uint roomEntityId)
        {
            var strikerEntityId = result.AttackerEntityId;
            var struckEntityId = result.DefenderEntityId;

            await _eventBus.PublishAsync(new CombatRoundEvent(
                strikerEntityId, struckEntityId, roomEntityId, result,
                AspectComposition: result.AspectComposition))
                .ConfigureAwait(false);

            switch (result.Outcome)
            {
                case CombatRoundOutcome.MobDied:
                {
                    var mobName = _entityService.TryGet<MobDataComponent>(struckEntityId, out var mobData)
                        ? mobData.Name
                        : "the creature";

                    _combatSystem.EndCombat(strikerEntityId, struckEntityId);

                    await _eventBus.PublishAsync(new CombatEndedEvent(
                        strikerEntityId, struckEntityId,
                        CombatEndOutcome.MobDied, roomEntityId,
                        DefenderName: mobName))
                        .ConfigureAwait(false);
                    break;
                }

                case CombatRoundOutcome.PlayerIncapacitated:
                {
                    _combatSystem.Disengage(struckEntityId);
                    _entityStateService.ExitState(struckEntityId, EntityStateFlags.InCombat);
                    if (!_entityService.HasComponent<CombatStateComponent>(strikerEntityId))
                        _entityStateService.ExitState(strikerEntityId, EntityStateFlags.InCombat);

                    await _eventBus.PublishAsync(new CombatEndedEvent(
                        strikerEntityId, struckEntityId,
                        CombatEndOutcome.PlayerIncapacitated, roomEntityId))
                        .ConfigureAwait(false);

                    var transition = _deathSystem.OnHpChanged(struckEntityId, result.DefenderHpBefore, result.DefenderHpAfter);
                    if (transition == DeathTransition.BecameIncapacitated)
                    {
                        await _eventBus.PublishAsync(
                            new PlayerIncapacitatedEvent(struckEntityId, roomEntityId))
                            .ConfigureAwait(false);
                    }
                    break;
                }
            }
        }
    }
}
