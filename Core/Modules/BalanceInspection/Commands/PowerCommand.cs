using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.BalanceInspection.Systems;
using Hedron.Core.Modules.Combat.Systems;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Progression.Systems;
using Hedron.Core.Output;
using Hedron.Core.Systems;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Modules.BalanceInspection.Commands
{
    /// <summary>
    /// Admin/designer command <c>power [target]</c>. Resolves a runtime-in-world target — self
    /// (default), an item in inventory/room, or a mob in the room — to a <see cref="PowerSnapshot"/>
    /// and prints the computed power scalar and its classified <see cref="PowerBand"/> (Tier×Band).
    /// Blueprint-id/template resolution is deferred to the Blazor editor readout (resolved Q2 — see
    /// docs/features/progression/power-budget-system.md).
    ///
    /// <para>
    /// Live targets (self, mob) are measured through <see cref="IRelativePowerSystem.GetEffectivePower"/>
    /// — the same read <c>consider</c> and anti-grind use — and a mob target adds a relation line
    /// (ratio and label vs. the invoker) from <see cref="IRelativePowerSystem.Relate(uint, uint)"/>.
    /// An item is a part, read through <see cref="IItemPowerReadoutSystem"/> as a <em>contribution</em>
    /// (its own power with no tier baseline, in band steps) on the item ladder — the same
    /// composition the ItemEditor shows.
    /// </para>
    /// </summary>
    public sealed class PowerCommand : ICommand
    {
        private readonly IPowerBudgetSystem _powerBudget;
        private readonly IRelativePowerSystem _relativePower;
        private readonly IItemSystem _itemSystem;
        private readonly IItemPowerReadoutSystem _itemReadout;
        private readonly IRoomContentsSystem _roomContents;
        private readonly EntityService _entityService;

        public string Name => "power";
        public IReadOnlyList<string> Aliases { get; } = Array.Empty<string>();
        public CommandCategory Category => CommandCategory.Admin;
        public CommandMatchingMode MatchingMode => CommandMatchingMode.Full;
        public string ShortDescription => "Inspect a target's computed power and Tier×Band.";
        public string LongDescription =>
            "Resolves a runtime-in-world target — self (default), an item in your inventory/room, " +
            "or a mob in your room — to a score snapshot, then prints its computed power scalar " +
            "and classified (Tier, Band) alongside the authored (Tier, Band), when the target carries one. " +
            "An item shows its contribution (its own power, with no tier baseline, and in band steps) " +
            "and its cell on the item contribution ladder. " +
            "Blueprint/template inspection lives in the Blazor editor.";
        public string Usage => "power [target]";
        public IReadOnlyList<IAuthorizationRequirement> RequiredPrivileges { get; } =
            new IAuthorizationRequirement[] { new AdminRequirement() };
        public CommandArgumentSchema ArgumentSchema { get; } = new(new[]
        {
            new CommandArgument("target", typeof(TargetSpec), CommandArgumentKind.RestOfLine,
                Required: false, "Name/keyword of the item or mob to inspect (omit for yourself; 2.rat for the second)."),
        });

        public PowerCommand(
            IPowerBudgetSystem powerBudget,
            IRelativePowerSystem relativePower,
            IItemSystem itemSystem,
            IItemPowerReadoutSystem itemReadout,
            IRoomContentsSystem roomContents,
            EntityService entityService)
        {
            _powerBudget = powerBudget;
            _relativePower = relativePower;
            _itemSystem = itemSystem;
            _itemReadout = itemReadout;
            _roomContents = roomContents;
            _entityService = entityService;
        }

        public async Task ExecuteAsync(CommandContext context)
        {
            if (!context.Args.TryGet<TargetSpec>("target", out var target) ||
                (target.Ordinal == 1 &&
                 (string.Equals(target.Keyword, "self", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(target.Keyword, "me", StringComparison.OrdinalIgnoreCase))))
            {
                await WriteReadout(context, "You", _relativePower.GetEffectivePower(context.InvokerEntityId),
                    PowerScale.Character, authoredTier: null, authoredBand: null).ConfigureAwait(false);
                return;
            }

            // One ordinal sequence in power's own search order: inventory → room items → room mobs.
            // INV-8 exception (docs/roadmap/completed/ordinal-targeting.md): the concatenation is
            // mechanical, has one consumer and belongs to an admin inspection verb. Promote it to a
            // finder if a second command needs this sequence.
            var invoker = context.InvokerEntityId;
            _entityService.TryGet<LocationComponent>(invoker, out var location);
            var sequence = EntityStacker.Expand(_itemSystem.GetInventoryRows(invoker, invoker));
            if (location != null)
                sequence = sequence
                    .Concat(EntityStacker.Expand(_roomContents.GetItems(invoker, location.RoomEntityId)))
                    .Concat(EntityStacker.Expand(_roomContents.GetMobs(invoker, location.RoomEntityId)));

            if (OrdinalSelector.TrySelect(sequence, target, id => EntityMatchText.Of(_entityService, id), out var picked))
            {
                if (_entityService.TryGet<ItemDataComponent>(picked, out var item))
                {
                    var readout = _itemReadout.Read(item);
                    await context.Output.WriteAsync(new PowerReadoutMessage(
                            item.Name, readout.Contribution.Power, readout.Contribution.Cell,
                            readout.AuthoredTier, readout.AuthoredBand,
                            BandSteps: readout.Contribution.BandSteps))
                        .ConfigureAwait(false);
                    return;
                }

                var mob = _entityService.Get<MobDataComponent>(picked);
                var relation = _relativePower.Relate(invoker, picked);
                // A mob is read on the mob scale (the hunting offset), like the audit and the editor.
                await WriteReadout(context, mob.Name, _relativePower.GetEffectivePower(picked),
                    PowerScale.Mob, mob.Tier, mob.Band, relation).ConfigureAwait(false);
                return;
            }

            await context.Output.WriteAsync(new PlainMessage(
                "You don't see that here.", OutputSeverity.System, OutputCategory.System)).ConfigureAwait(false);
        }

        private async Task WriteReadout(
            CommandContext context, string label, int power, PowerScale scale, int? authoredTier, int? authoredBand,
            RelativePowerReading? relation = null)
        {
            var computed = _powerBudget.Classify(power, scale);
            // Label → lower-case name is presentation; the ratio → label rule is the read's.
            // An unreadable relation carries its 0.0 ratio and a null label ("unreadable").
            await context.Output.WriteAsync(new PowerReadoutMessage(
                    label, power, computed, authoredTier, authoredBand,
                    RelationRatio: relation?.Ratio,
                    RelationLabel: relation?.Label?.ToString().ToLowerInvariant(),
                    RelationBandSteps: relation is { IsReadable: true } readable ? readable.BandStepDistance : null))
                .ConfigureAwait(false);
        }
    }
}
