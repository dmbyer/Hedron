using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Commands.Events;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Economy.Events;
using Hedron.Core.Modules.Items.Events;
using Hedron.Core.Modules.Mobs.Events;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.Movement.Events;
using Hedron.Core.Modules.Progression.Events;
using Hedron.Core.Modules.Shopping.Events;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Playtest.Handlers
{
    /// <summary>
    /// The playtest measurement observer (Post. 5). It turns the events in
    /// <see cref="ObservedEventTypes"/> into <see cref="PlaytestFact"/>s, but only for events whose subject
    /// (or killer) is a registered bot. Facts are stamped with the step tick, never the event's
    /// <c>OccurredAt</c>/<c>EventId</c>. The one world read is a template lookup for a mob's (Tier, Band),
    /// keyed by the event's blueprint id. It mutates nothing and writes no output.
    /// <para>
    /// Playtest worlds only: <c>PlaytestWorldFactory</c> registers it in the world's overrides and
    /// <c>CompositionRoot.SubscribePlaytestObservers</c> subscribes it. The live host never does.
    /// </para>
    /// </summary>
    public sealed class PlaytestRecorder :
        IEventHandler<CommandExecutedEvent>,
        IEventHandler<PlayerMovedEvent>,
        IEventHandler<MobDiedEvent>,
        IEventHandler<ExperienceAwardedEvent>,
        IEventHandler<TrackImprovedEvent>,
        IEventHandler<CurrencyAwardedEvent>,
        IEventHandler<ItemPickedUpEvent>,
        IEventHandler<ItemEquippedEvent>,
        IEventHandler<ItemBoughtEvent>,
        IEventHandler<ItemSoldEvent>,
        IEventHandler<CombatStartedEvent>,
        IEventHandler<CombatEndedEvent>,
        IEventHandler<PlayerIncapacitatedEvent>,
        IEventHandler<PlayerDiedEvent>,
        IEventHandler<PlayerRespawnedEvent>,
        IEventHandler<MobConsideredEvent>
    {
        /// <summary>Every event type the recorder subscribes to (the plan's Events table; G3 pins this set).</summary>
        public static IReadOnlyList<Type> ObservedEventTypes => new[]
        {
            typeof(CommandExecutedEvent),
            typeof(PlayerMovedEvent),
            typeof(MobDiedEvent),
            typeof(ExperienceAwardedEvent),
            typeof(TrackImprovedEvent),
            typeof(CurrencyAwardedEvent),
            typeof(ItemPickedUpEvent),
            typeof(ItemEquippedEvent),
            typeof(ItemBoughtEvent),
            typeof(ItemSoldEvent),
            typeof(CombatStartedEvent),
            typeof(CombatEndedEvent),
            typeof(PlayerIncapacitatedEvent),
            typeof(PlayerDiedEvent),
            typeof(PlayerRespawnedEvent),
            typeof(MobConsideredEvent),
        };

        private readonly IPlaytestTickSource _ticks;
        private readonly IPlaytestBotRegistry _bots;
        private readonly ITemplateRegistry _templates;
        private readonly PlaytestRecordBuffer _buffer;

        public PlaytestRecorder(
            IPlaytestTickSource ticks,
            IPlaytestBotRegistry bots,
            ITemplateRegistry templates,
            PlaytestRecordBuffer buffer)
        {
            _ticks = ticks;
            _bots = bots;
            _templates = templates;
            _buffer = buffer;
        }

        public int Priority => HandlerPriority.Ai;

        public Task HandleAsync(CommandExecutedEvent e) =>
            Record(e.InvokerEntityId, FactKind.Command, f => f with { Verb = e.Verb, Args = e.ArgsSummary, Outcome = e.Outcome });

        public Task HandleAsync(PlayerMovedEvent e) =>
            Record(e.PlayerEntityId, FactKind.Moved, f => f with { FromRoom = e.FromRoomEntityId, ToRoom = e.ToRoomEntityId });

        public Task HandleAsync(MobDiedEvent e)
        {
            var (tier, band) = MobBand(e.BlueprintId);
            return Record(e.KillerEntityId, FactKind.Killed, f => f with { BlueprintId = e.BlueprintId, Tier = tier, Band = band });
        }

        public Task HandleAsync(ExperienceAwardedEvent e) =>
            Record(e.EntityId, FactKind.XpAwarded, f => f with { Track = e.Track.ToKey(), Amount = e.Amount, Detail = e.Source.ToString() });

        public Task HandleAsync(TrackImprovedEvent e) =>
            Record(e.EntityId, FactKind.Improved, f => f with { Track = e.Track.ToKey(), Amount = e.NewImprovementCount });

        public Task HandleAsync(CurrencyAwardedEvent e) =>
            Record(e.RecipientEntityId, FactKind.CoinAwarded, f => f with { Amount = e.Amount, Detail = e.Currency.ToString() });

        public Task HandleAsync(ItemPickedUpEvent e) =>
            Record(e.PlayerEntityId, FactKind.PickedUp, f => f with { ItemEntityId = e.ItemEntityId });

        public Task HandleAsync(ItemEquippedEvent e) =>
            Record(e.PlayerEntityId, FactKind.Equipped, f => f with { ItemEntityId = e.ItemEntityId });

        public Task HandleAsync(ItemBoughtEvent e) =>
            Record(e.PlayerEntityId, FactKind.Bought, f => f with { ItemEntityId = e.ItemEntityId, Amount = e.PricePaid });

        public Task HandleAsync(ItemSoldEvent e) =>
            Record(e.PlayerEntityId, FactKind.Sold, f => f with { ItemEntityId = e.ItemEntityId, Amount = e.PriceReceived });

        public Task HandleAsync(CombatStartedEvent e)
        {
            Record(e.AttackerEntityId, FactKind.Engaged, f => f with { Detail = "attacker" });
            return Record(e.DefenderEntityId, FactKind.Engaged, f => f with { Detail = "defender" });
        }

        public Task HandleAsync(CombatEndedEvent e)
        {
            Record(e.AttackerEntityId, FactKind.FightEnded, f => f with { Detail = e.Outcome.ToString() });
            return Record(e.DefenderEntityId, FactKind.FightEnded, f => f with { Detail = e.Outcome.ToString() });
        }

        public Task HandleAsync(PlayerIncapacitatedEvent e) =>
            Record(e.PlayerEntityId, FactKind.Incapacitated, f => f);

        public Task HandleAsync(PlayerDiedEvent e) =>
            Record(e.PlayerEntityId, FactKind.Died, f => f with { FromRoom = e.DeathRoomEntityId });

        public Task HandleAsync(PlayerRespawnedEvent e) =>
            Record(e.PlayerEntityId, FactKind.Respawned, f => f with { ToRoom = e.RespawnRoomEntityId });

        public Task HandleAsync(MobConsideredEvent e)
        {
            var (tier, band) = MobBand(e.MobBlueprintId);
            return Record(e.PlayerEntityId, FactKind.Considered,
                f => f with { BlueprintId = e.MobBlueprintId, Tier = tier, Band = band, Detail = e.DangerLabel.ToString() });
        }

        private Task Record(uint subject, FactKind kind, Func<PlaytestFact, PlaytestFact> fill)
        {
            if (subject != 0 && _bots.TryGetBot(subject, out var bot))
                _buffer.Append(fill(new PlaytestFact(_ticks.CurrentStepTick, 0, bot, kind)));
            return Task.CompletedTask;
        }

        private (int? Tier, int? Band) MobBand(string blueprintId) =>
            _templates.TryGet(blueprintId, out var template) && template is MobTemplate mob
                ? (mob.Tier, mob.Band)
                : (null, null);
    }
}
