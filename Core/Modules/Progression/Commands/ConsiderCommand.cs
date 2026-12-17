using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Progression.Events;
using Hedron.Core.Modules.Progression.Systems;
using Hedron.Core.Output;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.Progression.Commands
{
    /// <summary>
    /// Player verb <c>consider &lt;mob&gt;</c> (alias <c>con</c>). Prints one descriptive line saying
    /// how dangerous a mob in the room is relative to the invoker — never a number, tier or band.
    /// Read-only and free: no state change, no round, resource or cooldown; usable in combat.
    ///
    /// <para>
    /// Targets mirror <c>kill</c>: the room's mob view (<see cref="IRoomContentsSystem.TryFindMob"/>,
    /// so <c>consider 2.rat</c> and <c>kill 2.rat</c> name the same rat) and Combat's
    /// <see cref="ICombatSystem.CanBeAttacked"/> protection gate — an ineligible pick is refused,
    /// never skipped. Refusals are typed <see cref="CommandRefusalMessage"/>s so a bot can tell a
    /// protected pick from a miss (INV-32). The ratio → label rule is
    /// <see cref="IRelativePowerSystem"/>'s; this command owns only the label → phrase table
    /// (presentation). Publishes <see cref="MobConsideredEvent"/> only when a label is shown.
    /// </para>
    /// </summary>
    public sealed class ConsiderCommand : ICommand
    {
        private const string CreaturesOnly = "You can only size up creatures.";
        private const string NotHere = "You don't see that here.";

        private readonly IRelativePowerSystem _relativePower;
        private readonly ICombatSystem _combatSystem;
        private readonly IRoomContentsSystem _roomContents;
        private readonly IItemSystem _itemSystem;
        private readonly EntityService _entityService;
        private readonly IEventBus _eventBus;

        public string Name => "consider";
        public IReadOnlyList<string> Aliases { get; } = new[] { "con" };
        public CommandCategory Category => CommandCategory.Player;
        public CommandMatchingMode MatchingMode => CommandMatchingMode.Partial;
        public string ShortDescription => "Judge how dangerous a creature is to you.";
        public string LongDescription =>
            "Sizes up a creature in your room and tells you, in a single descriptive line, how " +
            "dangerous a fight with it would be for you right now: from no challenge at all, through " +
            "an even fight, up to one that would almost certainly kill you. The reading compares the " +
            "creature's strength with yours, counting your gear, your improvements and any effects " +
            "on you, so it changes as you grow. It never shows numbers. Considering is free: it takes " +
            "no time and can be used in the middle of a fight.";
        public string Usage => "consider <target>";
        public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; } =
            Array.Empty<IAuthorizationRequirement>();
        public CommandArgumentSchema ArgumentSchema { get; } = new(new[]
        {
            new CommandArgument("target", typeof(TargetSpec), CommandArgumentKind.RestOfLine,
                Required: false, "Name or keyword of the creature to size up (2.rat for the second)."),
        });

        public ConsiderCommand(
            IRelativePowerSystem relativePower,
            ICombatSystem combatSystem,
            IRoomContentsSystem roomContents,
            IItemSystem itemSystem,
            EntityService entityService,
            IEventBus eventBus)
        {
            _relativePower = relativePower;
            _combatSystem = combatSystem;
            _roomContents = roomContents;
            _itemSystem = itemSystem;
            _entityService = entityService;
            _eventBus = eventBus;
        }

        public async Task ExecuteAsync(CommandContext context)
        {
            var invoker = context.InvokerEntityId;

            if (!context.Args.TryGet<TargetSpec>("target", out var target))
            {
                await Refuse(context, RefusalKind.MissingArgument, "Consider whom?").ConfigureAwait(false);
                return;
            }

            if (target.Ordinal == 1 &&
                (string.Equals(target.Keyword, "self", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(target.Keyword, "me", StringComparison.OrdinalIgnoreCase)))
            {
                await Refuse(context, RefusalKind.TargetNotFound, CreaturesOnly).ConfigureAwait(false);
                return;
            }

            _entityService.TryGet<LocationComponent>(invoker, out var location);

            if (location == null || !_roomContents.TryFindMob(invoker, location.RoomEntityId, target, out var mobId))
            {
                // The creature sequence had no match either way; the same spec over room items →
                // inventory only chooses the wording.
                var isItem = (location != null && _itemSystem.TryFindItemInRoom(invoker, location.RoomEntityId, target, out _)) ||
                             _itemSystem.TryFindItemInInventory(invoker, invoker, target, out _);
                await Refuse(context, RefusalKind.TargetNotFound, isItem ? CreaturesOnly : NotHere).ConfigureAwait(false);
                return;
            }

            var name = DisplayName(mobId);

            if (!_combatSystem.CanBeAttacked(mobId))
            {
                await Refuse(context, RefusalKind.TargetProtected, $"{name} is not something you can fight.").ConfigureAwait(false);
                return;
            }

            var reading = _relativePower.Relate(invoker, mobId);
            if (reading.Label is not { } label)
            {
                await context.Output.WriteAsync(new ConsiderNarrationMessage(
                    name, null, $"You can't tell how dangerous {name} is.")).ConfigureAwait(false);
                return;
            }

            await context.Output.WriteAsync(new ConsiderNarrationMessage(name, label, Phrase(label, name)))
                .ConfigureAwait(false);

            var blueprintId = _entityService.TryGet<BlueprintComponent>(mobId, out var bp)
                ? bp.BlueprintId
                : string.Empty;
            await _eventBus.PublishAsync(new MobConsideredEvent(invoker, blueprintId, label)).ConfigureAwait(false);
        }

        /// <summary>Label → fixed phrase. Presentation only; the ratio → label rule is the read's.</summary>
        public static string Phrase(RelativePowerLabel label, string name) => label switch
        {
            RelativePowerLabel.Trivial => $"{name} would be no challenge at all.",
            RelativePowerLabel.Easy => $"{name} should be easy prey.",
            RelativePowerLabel.Even => $"{name} looks like an even fight.",
            RelativePowerLabel.Dangerous => $"{name} looks dangerous.",
            RelativePowerLabel.Deadly => $"{name} would almost certainly kill you.",
            _ => $"You can't tell how dangerous {name} is.",
        };

        /// <summary>The authored mob name with its first character upper-cased.</summary>
        private string DisplayName(uint mobId)
        {
            var name = _entityService.TryGet<MobDataComponent>(mobId, out var mob) ? mob.Name : string.Empty;
            if (string.IsNullOrEmpty(name)) return "That";
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        private Task Refuse(CommandContext context, RefusalKind kind, string text) =>
            context.RefuseAsync(new CommandRefusalMessage(Name, kind, text, OutputSeverity.System));
    }
}
