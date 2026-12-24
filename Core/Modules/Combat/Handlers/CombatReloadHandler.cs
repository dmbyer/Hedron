using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.World.Events;

namespace Hedron.Core.Modules.Combat.Handlers
{
    /// <summary>
    /// Ends every fight whose opponent no longer exists once the world is (re)built: <c>reload</c>
    /// destroys world mobs without ending combat. Entity ids are never reused, so a destroyed
    /// opponent cannot be mistaken for a new one.
    /// </summary>
    public sealed class CombatReloadHandler : IEventHandler<WorldContentReadyEvent>
    {
        private readonly EntityService _entityService;
        private readonly ICombatSystem _combatSystem;
        private readonly IEntityStateService _entityStateService;

        public int Priority => HandlerPriority.Domain;

        public CombatReloadHandler(
            EntityService entityService,
            ICombatSystem combatSystem,
            IEntityStateService entityStateService)
        {
            _entityService = entityService;
            _combatSystem = combatSystem;
            _entityStateService = entityStateService;
        }

        public Task HandleAsync(WorldContentReadyEvent @event)
        {
            var destroyed = _entityService.GetAllComponents<CombatStateComponent>()
                .Select(c => c.Component.OpponentEntityId)
                .Distinct()
                .Where(id => !_entityService.HasComponent<LocationComponent>(id))
                .ToList();

            foreach (var opponentId in destroyed)
            {
                foreach (var fighterId in _combatSystem.DisengageAll(opponentId))
                    _entityStateService.ExitState(fighterId, EntityStateFlags.InCombat);
            }

            return Task.CompletedTask;
        }
    }
}
