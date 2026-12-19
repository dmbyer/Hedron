using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.Commands;
using Hedron.Core.Commands.Events;
using Hedron.Core.ECS;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Economy.Events;
using Hedron.Core.Modules.Items.Events;
using Hedron.Core.Modules.Mobs.Events;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.Movement.Events;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Handlers;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Progression.Events;
using Hedron.Core.Modules.Shopping.Events;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>H1 — the recorder turns bot events into tick-stamped facts and ignores everyone else (Post. 5).</summary>
    public sealed class PlaytestRecorderTests
    {
        private const uint BotEntity = 10;
        private const uint OtherEntity = 20;
        private const uint MobEntity = 30;

        private sealed class Rig
        {
            public PlaytestTickSource Ticks { get; } = new();
            public PlaytestBotRegistry Bots { get; } = new();
            public PlaytestRecordBuffer Buffer { get; } = new();
            public PlaytestRecorder Recorder { get; }

            public Rig()
            {
                var templates = new TemplateRegistry(new EntityService());
                templates.Register("mob.rat", new MobTemplate("mob.rat") { Name = "a rat", Keywords = new() { "rat" }, Tier = 0, Band = 1 });
                Bots.Register(BotEntity, new BotId(1));
                Recorder = new PlaytestRecorder(Ticks, Bots, templates, Buffer);
            }

            public IReadOnlyList<PlaytestFact> Facts => Buffer.Snapshot().Facts;
        }

        private static IEnumerable<Func<PlaytestRecorder, uint, Task>> AllSixteen()
        {
            yield return (r, s) => r.HandleAsync(new CommandExecutedEvent(s, "look", "", CommandOutcome.Success));
            yield return (r, s) => r.HandleAsync(new PlayerMovedEvent(s, 1, 2, Direction.North));
            yield return (r, s) => r.HandleAsync(new MobDiedEvent(MobEntity, "mob.rat", s));
            yield return (r, s) => r.HandleAsync(new ExperienceAwardedEvent(s, ProgressionTrack.Of(ScoreId.Body), 5, XpSource.CombatKill));
            yield return (r, s) => r.HandleAsync(new TrackImprovedEvent(s, ProgressionTrack.Of(ScoreId.Body), 1));
            yield return (r, s) => r.HandleAsync(new CurrencyAwardedEvent(s, CurrencyId.Coin, 3));
            yield return (r, s) => r.HandleAsync(new ItemPickedUpEvent(s, 40, 2));
            yield return (r, s) => r.HandleAsync(new ItemEquippedEvent(s, 40, new[] { WornSlot.MainHand }));
            yield return (r, s) => r.HandleAsync(new ItemBoughtEvent(s, 50, 40, 2, 12, CurrencyId.Coin));
            yield return (r, s) => r.HandleAsync(new ItemSoldEvent(s, 50, 40, 2, 4, CurrencyId.Coin));
            yield return (r, s) => r.HandleAsync(new CombatStartedEvent(s, MobEntity, 2));
            yield return (r, s) => r.HandleAsync(new CombatEndedEvent(s, MobEntity, CombatEndOutcome.MobDied, 2));
            yield return (r, s) => r.HandleAsync(new PlayerIncapacitatedEvent(s, 2));
            yield return (r, s) => r.HandleAsync(new PlayerDiedEvent(s, 2, MobEntity));
            yield return (r, s) => r.HandleAsync(new PlayerRespawnedEvent(s, 1));
            yield return (r, s) => r.HandleAsync(new MobConsideredEvent(s, "mob.rat", RelativePowerLabel.Easy));
        }

        [Fact]
        public async Task Each_of_the_sixteen_events_for_a_bot_records_one_fact_with_the_tick_and_increasing_seq()
        {
            var rig = new Rig();
            rig.Ticks.CurrentStepTick = 7;

            foreach (var publish in AllSixteen())
                await publish(rig.Recorder, BotEntity);

            Assert.Equal(16, rig.Facts.Count);
            Assert.Equal(16, PlaytestRecorder.ObservedEventTypes.Count);
            Assert.All(rig.Facts, f => Assert.Equal((7L, new BotId(1)), (f.Tick, f.Bot)));
            Assert.Equal(Enumerable.Range(0, 16), rig.Facts.Select(f => f.Seq));
            // Stuck is a harness fact the runner appends; the recorder never writes it.
            Assert.Equal(Enum.GetValues<FactKind>().Where(k => k != FactKind.Stuck), rig.Facts.Select(f => f.Kind));

            var command = rig.Facts[0];
            Assert.Equal(("look", CommandOutcome.Success), (command.Verb, command.Outcome));
            Assert.Equal((1u, 2u), (rig.Facts[1].FromRoom!.Value, rig.Facts[1].ToRoom!.Value));
            Assert.Equal(("Body", 5L, "CombatKill"), (rig.Facts[3].Track, rig.Facts[3].Amount!.Value, rig.Facts[3].Detail));
            Assert.Equal((40u, 12L), (rig.Facts[8].ItemEntityId!.Value, rig.Facts[8].Amount!.Value));
            Assert.Equal("attacker", rig.Facts[10].Detail);
            Assert.Equal("MobDied", rig.Facts[11].Detail);
            Assert.Equal(1u, rig.Facts[14].ToRoom);
        }

        [Fact]
        public async Task Events_for_a_non_bot_or_the_setup_actor_record_nothing()
        {
            var rig = new Rig();

            foreach (var publish in AllSixteen())
            {
                await publish(rig.Recorder, OtherEntity);
                await publish(rig.Recorder, 0);
            }

            Assert.Empty(rig.Facts);
        }

        [Fact]
        public async Task A_bot_as_combat_defender_is_recorded()
        {
            var rig = new Rig();

            await rig.Recorder.HandleAsync(new CombatStartedEvent(MobEntity, BotEntity, 2));
            await rig.Recorder.HandleAsync(new CombatEndedEvent(MobEntity, BotEntity, CombatEndOutcome.PlayerIncapacitated, 2));

            Assert.Equal(new[] { (FactKind.Engaged, "defender"), (FactKind.FightEnded, "PlayerIncapacitated") },
                rig.Facts.Select(f => (f.Kind, f.Detail!)));
        }

        [Fact]
        public async Task Kills_and_considers_carry_the_template_band_and_the_label()
        {
            var rig = new Rig();

            await rig.Recorder.HandleAsync(new MobDiedEvent(MobEntity, "mob.rat", BotEntity));
            await rig.Recorder.HandleAsync(new MobConsideredEvent(BotEntity, "mob.rat", RelativePowerLabel.Dangerous));

            Assert.Equal(("mob.rat", 0, 1), (rig.Facts[0].BlueprintId!, rig.Facts[0].Tier!.Value, rig.Facts[0].Band!.Value));
            Assert.Equal(("mob.rat", 0, 1, "Dangerous"), (rig.Facts[1].BlueprintId!, rig.Facts[1].Tier!.Value, rig.Facts[1].Band!.Value, rig.Facts[1].Detail!));
        }

        [Fact]
        public async Task An_unknown_blueprint_records_a_null_band_without_throwing()
        {
            var rig = new Rig();

            await rig.Recorder.HandleAsync(new MobDiedEvent(MobEntity, "mob.unknown", BotEntity));

            var fact = Assert.Single(rig.Facts);
            Assert.Equal(("mob.unknown", (int?)null, (int?)null), (fact.BlueprintId!, fact.Tier, fact.Band));
        }

        [Fact]
        public async Task A_mob_death_without_a_bot_killer_records_nothing()
        {
            var rig = new Rig();

            await rig.Recorder.HandleAsync(new MobDiedEvent(MobEntity, "mob.rat"));

            Assert.Empty(rig.Facts);
        }
    }
}
