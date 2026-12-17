using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.World.Systems;
using Hedron.Core.Output;
using Hedron.Core.Systems;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.World.Commands
{
    /// <summary>
    /// Player verb <c>look [target]</c> (alias <c>l</c>). Without a target, the room view. With
    /// one, <see cref="ILookSystem"/> counts a single ordinal sequence across players → mobs →
    /// room items → inventory → equipment and the command prints the entity's name and
    /// description, or a one-line fallback when it has none.
    /// </summary>
    public class LookCommand : ICommand
    {
        /// <summary>The readout for a looked-at entity with no authored description (e.g. a player).</summary>
        public const string NothingSpecial = "You see nothing special about {0}.";

        private readonly EntityService _entityService;
        private readonly IBroadcastSystem _broadcast;
        private readonly ILookSystem _look;

        public string Name => "look";
        public IReadOnlyList<string> Aliases { get; } = new[] { "l" };
        public CommandCategory Category => CommandCategory.Player;
        public CommandMatchingMode MatchingMode => CommandMatchingMode.Partial;
        public string ShortDescription => "Look at the current room or at something in it.";
        public string LongDescription => "Displays a description of your current location, including visible exits, players, creatures and items. Supply a name to examine one of them, or something you carry or wear; 2.rat looks at the second match.";
        public string Usage => "look [target]";
        public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; } =
            Array.Empty<IAuthorizationRequirement>();
        public CommandArgumentSchema ArgumentSchema { get; } = new(new[]
        {
            new CommandArgument("target", typeof(TargetSpec), CommandArgumentKind.RestOfLine,
                Required: false, "Name or keyword of something to examine (2.rat for the second)."),
        });

        public LookCommand(EntityService entityService, IBroadcastSystem broadcast, ILookSystem look)
        {
            _entityService = entityService;
            _broadcast = broadcast;
            _look = look;
        }

        public async Task ExecuteAsync(CommandContext context)
        {
            if (!_entityService.TryGet<LocationComponent>(context.InvokerEntityId, out var location))
            {
                await context.Output.WriteAsync(
                    new PlainMessage("You are floating in the void.", OutputSeverity.System, OutputCategory.System))
                    .ConfigureAwait(false);
                return;
            }

            if (!context.Args.TryGet<TargetSpec>("target", out var target))
            {
                await _broadcast.SendRoomDescriptionAsync(context.InvokerEntityId, location.RoomEntityId)
                    .ConfigureAwait(false);
                return;
            }

            if (_look.TryFindTarget(context.InvokerEntityId, location.RoomEntityId, target, out var entityId))
            {
                var readout = _look.Describe(entityId);
                var text = string.IsNullOrWhiteSpace(readout.Description)
                    ? string.Format(NothingSpecial, readout.Name)
                    : $"{readout.Name}\n{readout.Description}";
                await context.Output.WriteAsync(
                    new PlainMessage(text, OutputSeverity.System, OutputCategory.System))
                    .ConfigureAwait(false);
                return;
            }

            await context.Output.WriteAsync(
                new PlainMessage("You don't see that here.", OutputSeverity.System, OutputCategory.System))
                .ConfigureAwait(false);
        }
    }
}
