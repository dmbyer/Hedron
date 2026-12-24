using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Death.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Stats.Systems;
using Hedron.Core.Modules.Time.Events;
using Microsoft.Extensions.Logging;

namespace Hedron.Core.Modules.Combat.Handlers
{
    /// <summary>
    /// Bridge between the time system and the combat domain. On each heartbeat tick,
    /// processes all active combat pairs via <see cref="ICombatSystem.ExecuteRound"/> and
    /// publishes per-round and terminal outcome events.
    /// Priority 20 (<see cref="HandlerPriority.Domain"/>).
    /// </summary>
    public sealed class CombatTickHandler : IEventHandler<HeartbeatTickEvent>
    {
        private readonly EntityService _entityService;
        private readonly ICombatSystem _combatSystem;
        private readonly IEntityStateService _entityStateService;
        private readonly IDeathSystem _deathSystem;
        private readonly IStatSystem _statSystem;
        private readonly IEventBus _eventBus;
        private readonly ILogger<CombatTickHandler> _logger;

        public int Priority => HandlerPriority.Domain;

        public CombatTickHandler(
            EntityService entityService,
            ICombatSystem combatSystem,
            IEntityStateService entityStateService,
            IDeathSystem deathSystem,
            IStatSystem statSystem,
            IEventBus eventBus,
            ILogger<CombatTickHandler> logger)
        {
            _entityService = entityService;
            _combatSystem = combatSystem;
            _entityStateService = entityStateService;
            _deathSystem = deathSystem;
            _statSystem = statSystem;
            _eventBus = eventBus;
            _logger = logger;
        }

        public async Task HandleAsync(HeartbeatTickEvent @event)
        {
            // Snapshot all entities with CombatStateComponent before iterating — avoid mutation during enumeration.
            var combatants = _entityService.GetAllComponents<CombatStateComponent>().ToList();

            foreach (var (entityId, state) in combatants)
            {
                // Deduplicate: only process when entityId < opponentEntityId so each pair is handled once.
                // The lower id only orders the two strikes; either strike can end the fight.
                if (entityId >= state.OpponentEntityId)
                    continue;

                // A kill earlier in this tick can have ended this pairing since the snapshot.
                if (!_entityService.HasComponent<CombatStateComponent>(entityId))
                    continue;

                var firstStrikerId = entityId;
                var secondStrikerId = state.OpponentEntityId;

                if (!_entityService.TryGet<LocationComponent>(firstStrikerId, out var loc))
                    continue;

                var roomEntityId = loc.RoomEntityId;

                if (await StrikeAsync(firstStrikerId, secondStrikerId, roomEntityId).ConfigureAwait(false))
                    continue;

                // Counterattack: the entity that was struck this round now strikes back.
                await StrikeAsync(secondStrikerId, firstStrikerId, roomEntityId).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Runs one strike, publishes its <see cref="CombatRoundEvent"/>, and routes a terminal outcome.
        /// The same routing applies to the opening strike and the counterattack, so a mob dies — and a
        /// player is incapacitated — whichever of the pair's two strikes lands the blow.
        /// </summary>
        /// <returns><c>true</c> when the strike ended the fight.</returns>
        private async Task<bool> StrikeAsync(uint strikerEntityId, uint struckEntityId, uint roomEntityId)
        {
            // Capture HP before the round so IDeathSystem.OnHpChanged has accurate previousHp.
            var struckHpBefore = _statSystem.GetCurrentHp(struckEntityId);
            var result = _combatSystem.ExecuteRound(strikerEntityId, struckEntityId);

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
                    return true;
                }

                case CombatRoundOutcome.PlayerIncapacitated:
                {
                    _combatSystem.EndCombat(strikerEntityId, struckEntityId);
                    _entityStateService.ExitState(strikerEntityId, EntityStateFlags.InCombat);
                    _entityStateService.ExitState(struckEntityId, EntityStateFlags.InCombat);

                    await _eventBus.PublishAsync(new CombatEndedEvent(
                        strikerEntityId, struckEntityId,
                        CombatEndOutcome.PlayerIncapacitated, roomEntityId))
                        .ConfigureAwait(false);

                    var struckHpAfter = _statSystem.GetCurrentHp(struckEntityId);
                    var transition = _deathSystem.OnHpChanged(struckEntityId, struckHpBefore, struckHpAfter);
                    if (transition == DeathTransition.BecameIncapacitated)
                    {
                        await _eventBus.PublishAsync(
                            new PlayerIncapacitatedEvent(struckEntityId, roomEntityId))
                            .ConfigureAwait(false);
                    }
                    return true;
                }

                default:
                    return false;
            }
        }
    }
}
