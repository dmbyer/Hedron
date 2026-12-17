using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Output;
using Hedron.Core.Systems.Selection;
using Microsoft.Extensions.Logging;

namespace Hedron.Core.Modules.Combat.Commands
{
    /// <summary>
    /// Player verb <c>kill &lt;mob&gt;</c> (alias <c>k</c>). Initiates melee combat.
    /// </summary>
    public sealed class KillCommand : ICommand
    {
        private readonly ICombatSystem _combatSystem;
        private readonly IRoomContentsSystem _roomContents;
        private readonly IEntityStateService _entityStateService;
        private readonly EntityService _entityService;
        private readonly IEventBus _eventBus;
        private readonly ILogger<KillCommand> _logger;

        public string Name => "kill";
        public IReadOnlyList<string> Aliases { get; } = new[] { "k" };
        public CommandCategory Category => CommandCategory.Player;
        public CommandMatchingMode MatchingMode => CommandMatchingMode.Partial;
        public string ShortDescription => "Attack a target.";
        public string LongDescription => "Initiates melee combat with a mob in your current room.";
        public string Usage => "kill <target>";
        public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; } =
            Array.Empty<IAuthorizationRequirement>();
        public CommandArgumentSchema ArgumentSchema { get; } = new CommandArgumentSchema(new[]
        {
            new CommandArgument("target", typeof(TargetSpec), CommandArgumentKind.RestOfLine,
                Required: true, "Name or keyword of the mob to attack (2.rat for the second).", null),
        });

        public KillCommand(
            ICombatSystem combatSystem,
            IRoomContentsSystem roomContents,
            IEntityStateService entityStateService,
            EntityService entityService,
            IEventBus eventBus,
            ILogger<KillCommand> logger)
        {
            _combatSystem = combatSystem;
            _roomContents = roomContents;
            _entityStateService = entityStateService;
            _entityService = entityService;
            _eventBus = eventBus;
            _logger = logger;
        }

        public async Task ExecuteAsync(CommandContext context)
        {
            if (!context.Args.TryGet<TargetSpec>("target", out var target))
            {
                await context.RefuseAsync(new CommandRefusalMessage(Name, RefusalKind.MissingArgument, "Kill what?", OutputSeverity.System))
                    .ConfigureAwait(false);
                return;
            }

            if (_entityStateService.IsInState(context.InvokerEntityId, EntityStateFlags.InCombat))
            {
                await context.RefuseAsync(new CommandRefusalMessage(Name, RefusalKind.AlreadyInCombat, "You are already fighting!", OutputSeverity.System))
                    .ConfigureAwait(false);
                return;
            }

            if (!_entityService.TryGet<LocationComponent>(context.InvokerEntityId, out var location))
                return;

            if (!_roomContents.TryFindMob(context.InvokerEntityId, location.RoomEntityId, target, out var mobEntityId))
            {
                await context.RefuseAsync(new CommandRefusalMessage(Name, RefusalKind.TargetNotFound, "You don't see that here.", OutputSeverity.System))
                    .ConfigureAwait(false);
                return;
            }

            // Gate A — protection check: refuse BEFORE any state transition or StartCombat. An
            // ineligible pick is refused, never skipped to the next match (ordinal targeting).
            if (!_combatSystem.CanBeAttacked(mobEntityId))
            {
                if (!_entityService.TryGet<ECS.Components.MobDataComponent>(mobEntityId, out var mobData))
                    mobData = new ECS.Components.MobDataComponent { Name = "That" };
                await context.RefuseAsync(new CommandRefusalMessage(Name, RefusalKind.TargetProtected,
                    $"{mobData.Name} is protected and cannot be attacked.",
                    OutputSeverity.System)).ConfigureAwait(false);
                return;
            }

            if (!_entityStateService.TryEnterState(context.InvokerEntityId, EntityStateFlags.InCombat, out var failReason))
            {
                await context.RefuseAsync(new CommandRefusalMessage(Name, RefusalKind.StateBlocked, failReason!, OutputSeverity.System))
                    .ConfigureAwait(false);
                return;
            }

            if (!_entityStateService.TryEnterState(mobEntityId, EntityStateFlags.InCombat, out _))
            {
                _logger.LogWarning(
                    "KillCommand: mob {MobEntityId} rejected InCombat state; proceeding anyway.",
                    mobEntityId);
            }

            _combatSystem.StartCombat(context.InvokerEntityId, mobEntityId);

            await _eventBus.PublishAsync(new CombatStartedEvent(
                context.InvokerEntityId, mobEntityId, location.RoomEntityId))
                .ConfigureAwait(false);
        }
    }
}
