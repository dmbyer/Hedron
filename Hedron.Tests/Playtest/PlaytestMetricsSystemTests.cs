using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Commands;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Hedron.Core.Modules.Progression;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>U7 / U8 — metrics and achievements from synthetic fact lists (Post. 7, 8).</summary>
    public sealed class PlaytestMetricsSystemTests
    {
        private static readonly BotId Bot = new(1);
        private const uint Start = 100;

        /// <summary>Builds a fact list and phase spans for one bot; ticks are 2 s each.</summary>
        private sealed class Trace
        {
            private readonly List<PlaytestFact> _facts = new();
            private readonly List<PhaseSpan> _phases = new();
            private readonly List<StepExpectationRecord> _expectations = new();
            public long TicksRun { get; set; } = 1800; // one game hour at 2 s

            public Trace Fact(long tick, FactKind kind, Func<PlaytestFact, PlaytestFact>? fill = null)
            {
                var fact = new PlaytestFact(tick, _facts.Count, Bot, kind);
                _facts.Add(fill?.Invoke(fact) ?? fact);
                return this;
            }

            public Trace Command(long tick, string verb, CommandOutcome outcome = CommandOutcome.Success) =>
                Fact(tick, FactKind.Command, f => f with { Verb = verb, Args = "", Outcome = outcome });

            public Trace Move(long tick, uint from, uint to) => Fact(tick, FactKind.Moved, f => f with { FromRoom = from, ToRoom = to });

            public Trace Kill(long tick, int band, int tier = 0) =>
                Fact(tick, FactKind.Killed, f => f with { BlueprintId = $"mob.b{band}", Tier = tier, Band = band });

            public Trace Phase(int index, WalkerPhaseKind kind, long start, long end, int? band = null) =>
                Add(() => _phases.Add(new PhaseSpan(Bot, index, kind, band is null ? null : 0, band, start, end)));

            /// <summary>A <c>repeat</c> container span (no tier or band); metrics must read around it.</summary>
            public Trace Container(int index, long start, long end) =>
                Add(() => _phases.Add(new PhaseSpan(Bot, index, WalkerPhaseKind.Repeat, null, null, start, end)));

            public Trace Expect(long tick, int phase, StepExpectation expect, uint? room = null) =>
                Add(() => _expectations.Add(new StepExpectationRecord(Bot, tick, phase, expect, room)));

            private Trace Add(Action add)
            {
                add();
                return this;
            }

            public BotMeasurements Compute() =>
                new PlaytestMetricsSystem().Compute(new PlaytestRunTrace(
                    new PlaytestRecord(_facts),
                    new[] { (Bot, "Bota") },
                    _phases,
                    _expectations,
                    new PlaytestWorldInfo(Start, TimeSpan.FromSeconds(2), 1, PlaytestExpectations.Empty),
                    TicksRun)).Single();
        }

        private static double? Global(BotMeasurements m, PlaytestMetricId id) => m.Global.Single(v => v.Id == id).Value;

        private static double? Band(BotMeasurements m, int band, PlaytestMetricId id) =>
            m.Bands.Single(b => b.Tier == 0 && b.Band == band).Values.Single(v => v.Id == id).Value;

        // ── U7: metrics ──

        [Fact]
        public void Times_are_ticks_times_interval_and_rates_are_per_game_hour()
        {
            var m = new Trace()
                .Kill(10, 1)
                .Fact(10, FactKind.XpAwarded, f => f with { Amount = 30, Detail = "CombatKill" })
                .Kill(20, 1)
                .Fact(25, FactKind.Improved, f => f with { Amount = 1 })
                .Kill(30, 1)
                .Fact(40, FactKind.Died)
                .Compute();

            Assert.Equal(20, Global(m, PlaytestMetricId.GameTimeToFirstKill));
            Assert.Equal(50, Global(m, PlaytestMetricId.GameTimeToFirstImprovement));
            Assert.Equal(2, Global(m, PlaytestMetricId.KillsToFirstImprovement));
            Assert.Equal(3, Global(m, PlaytestMetricId.KillsPerImprovement));
            Assert.Equal(30, Global(m, PlaytestMetricId.XpPerHour));
            Assert.Equal(1, Global(m, PlaytestMetricId.DeathsPerHour));
        }

        [Fact]
        public void Recovery_is_the_mean_respawn_to_engagement_time()
        {
            var m = new Trace()
                .Fact(10, FactKind.Respawned, f => f with { ToRoom = Start })
                .Fact(15, FactKind.Engaged)
                .Fact(30, FactKind.Respawned, f => f with { ToRoom = Start })
                .Fact(45, FactKind.Engaged)
                .Compute();

            Assert.Equal((10 + 30) / 2.0, Global(m, PlaytestMetricId.RecoveryTime));
        }

        [Fact]
        public void Coin_earned_is_awards_plus_sales_and_coin_to_first_upgrade_counts_before_the_bought_then_equipped_item()
        {
            var m = new Trace()
                .Fact(1, FactKind.CoinAwarded, f => f with { Amount = 5 })
                .Fact(2, FactKind.Sold, f => f with { ItemEntityId = 7, Amount = 3 })
                .Fact(3, FactKind.Bought, f => f with { ItemEntityId = 8, Amount = 4 }) // never equipped
                .Fact(4, FactKind.CoinAwarded, f => f with { Amount = 10 })
                .Fact(5, FactKind.Bought, f => f with { ItemEntityId = 9, Amount = 6 })
                .Fact(6, FactKind.Equipped, f => f with { ItemEntityId = 9 })
                .Fact(7, FactKind.CoinAwarded, f => f with { Amount = 100 })
                .Compute();

            Assert.Equal(118, Global(m, PlaytestMetricId.CoinEarned));
            Assert.Equal(10, Global(m, PlaytestMetricId.CoinSpent));
            Assert.Equal(18, Global(m, PlaytestMetricId.CoinToFirstUpgrade));
        }

        [Fact]
        public void Rooms_reached_counts_the_entry_room_and_every_destination()
        {
            Assert.Equal(3, Global(new Trace().Move(1, Start, 2).Move(2, 2, 3).Move(3, 3, Start).Compute(), PlaytestMetricId.RoomsReached));
            Assert.Equal(1, Global(new Trace().Compute(), PlaytestMetricId.RoomsReached));
        }

        [Fact]
        public void Failed_command_rate_counts_non_success_outcomes_and_unmet_expectations_once_per_command()
        {
            var m = new Trace()
                .Command(1, "look")
                .Command(2, "kill", CommandOutcome.Rejected)
                .Command(3, "north").Expect(3, 0, new StepExpectation(StepExpectationKind.Moved))
                .Command(4, "east", CommandOutcome.ParseFailed).Expect(4, 0, StepExpectation.Succeeded)
                .Compute();

            Assert.Equal(3 / 4.0, Global(m, PlaytestMetricId.FailedCommandRate));
        }

        [Fact]
        public void A_rejected_poll_leaves_the_failed_count_and_the_total()
        {
            var m = new Trace()
                .Command(1, "look")
                .Command(2, "consider", CommandOutcome.Rejected).Expect(2, 0, StepExpectation.Poll)
                .Command(3, "get").Expect(3, 0, StepExpectation.Poll)
                .Command(4, "consider", CommandOutcome.Rejected) // unmarked: counts
                .Compute();

            Assert.Equal(1 / 3.0, Global(m, PlaytestMetricId.FailedCommandRate));
        }

        [Theory]
        [InlineData(CommandOutcome.ParseFailed)]
        [InlineData(CommandOutcome.Refused)]
        public void A_poll_that_failed_any_other_way_counts(CommandOutcome outcome)
        {
            var m = new Trace().Command(1, "look").Command(2, "get", outcome).Expect(2, 0, StepExpectation.Poll).Compute();

            Assert.Equal(1 / 2.0, Global(m, PlaytestMetricId.FailedCommandRate));
        }

        [Fact]
        public void Only_refused_polls_give_no_failed_command_rate()
        {
            var m = new Trace().Command(1, "consider", CommandOutcome.Rejected).Expect(1, 0, StepExpectation.Poll).Compute();

            Assert.Null(Global(m, PlaytestMetricId.FailedCommandRate));
        }

        [Fact]
        public void Zero_denominators_are_null_and_stuck_events_are_zero_not_null()
        {
            var m = new Trace { TicksRun = 0 }.Compute();

            Assert.Null(Global(m, PlaytestMetricId.KillsPerImprovement));
            Assert.Null(Global(m, PlaytestMetricId.XpPerHour));
            Assert.Null(Global(m, PlaytestMetricId.FailedCommandRate));
            Assert.Null(Global(m, PlaytestMetricId.GameTimeToFirstKill));
            var stuck = m.Global.Single(v => v.Id == PlaytestMetricId.StuckEvents);
            Assert.Equal(0, stuck.Value);
            Assert.Null(stuck.UnavailableReason);
        }

        [Fact]
        public void Per_band_values_come_from_phase_spans_and_kills_from_the_template_band()
        {
            var m = new Trace()
                .Phase(0, WalkerPhaseKind.Hunt, 1, 100, band: 1)
                .Phase(1, WalkerPhaseKind.SeekDeath, 101, 1000, band: 3)
                .Fact(10, FactKind.FightEnded, f => f with { Detail = "MobDied" })
                .Kill(10, 1)
                .Fact(20, FactKind.FightEnded, f => f with { Detail = "PlayerIncapacitated" })
                .Fact(200, FactKind.FightEnded, f => f with { Detail = "PlayerIncapacitated" })
                .Fact(210, FactKind.Died)
                .Compute();

            Assert.Equal(2, Band(m, 1, PlaytestMetricId.Fights));
            Assert.Equal(1, Band(m, 1, PlaytestMetricId.Kills));
            Assert.Equal(0.5, Band(m, 1, PlaytestMetricId.LossRate));
            Assert.Equal(1, Band(m, 3, PlaytestMetricId.Deaths));
            Assert.Equal(1 / (900 * 2 / 3600.0), Band(m, 3, PlaytestMetricId.DeathsPerHour)!.Value, 6);
            Assert.Empty(m.Warnings);
        }

        [Fact]
        public void A_kill_whose_band_differs_from_its_phase_band_warns()
        {
            var m = new Trace().Phase(0, WalkerPhaseKind.Hunt, 1, 100, band: 1).Kill(10, 2).Compute();

            Assert.Single(m.Warnings);
            Assert.Equal(1, Band(m, 2, PlaytestMetricId.Kills));
        }

        [Fact]
        public void Consider_labels_per_band_are_distinct_in_first_seen_order()
        {
            var m = new Trace()
                .Fact(1, FactKind.Considered, f => f with { Tier = 0, Band = 1, Detail = "Easy" })
                .Fact(2, FactKind.Considered, f => f with { Tier = 0, Band = 1, Detail = "Trivial" })
                .Fact(3, FactKind.Considered, f => f with { Tier = 0, Band = 1, Detail = "Easy" })
                .Compute();

            Assert.Equal(new[] { RelativePowerLabel.Easy, RelativePowerLabel.Trivial }, m.Bands.Single().ConsiderLabels);
        }

        // ── U8: achievements ──

        private static AchievementStatus Status(BotMeasurements m, AcceptanceCriterion c) => m.Achievements[c].Status;

        private static Trace Onboarded() => new Trace()
            .Phase(0, WalkerPhaseKind.Onboard, 1, 2)
            .Command(1, "look")
            .Command(2, "north").Move(2, Start, 2).Expect(2, 0, new StepExpectation(StepExpectationKind.MovedTo, "room.2"), 2);

        [Fact]
        public void Achievements_A1_onboarding()
        {
            Assert.Equal(AchievementStatus.Achieved, Status(Onboarded().Compute(), AcceptanceCriterion.A1));

            var wrongRoom = new Trace().Phase(0, WalkerPhaseKind.Onboard, 1, 1)
                .Command(1, "north").Move(1, Start, 3).Expect(1, 0, new StepExpectation(StepExpectationKind.MovedTo, "room.2"), 2);
            Assert.Equal(AchievementStatus.NotAchieved, Status(wrongRoom.Compute(), AcceptanceCriterion.A1));

            var rejected = Onboarded().Phase(1, WalkerPhaseKind.Onboard, 3, 3).Command(3, "kill", CommandOutcome.Rejected);
            Assert.Equal(AchievementStatus.NotAchieved, Status(rejected.Compute(), AcceptanceCriterion.A1));

            var notFromStart = new Trace().Phase(0, WalkerPhaseKind.Onboard, 1, 1).Command(1, "north").Move(1, 55, 2);
            Assert.Equal(AchievementStatus.NotAchieved, Status(notFromStart.Compute(), AcceptanceCriterion.A1));

            Assert.Equal(AchievementStatus.NotAchieved, Status(new Trace().Compute(), AcceptanceCriterion.A1));
        }

        [Fact]
        public void Achievements_A2_band1_kill_with_xp_and_coin_in_the_same_tick()
        {
            // As the live bus records them: the kill's XP and coin land before the kill fact itself.
            var good = new Trace().Phase(0, WalkerPhaseKind.Hunt, 1, 50, band: 1)
                .Fact(10, FactKind.XpAwarded, f => f with { Amount = 5, Detail = "CombatKill" })
                .Fact(10, FactKind.CoinAwarded, f => f with { Amount = 2 })
                .Kill(10, 1);
            Assert.Equal(AchievementStatus.Achieved, Status(good.Compute(), AcceptanceCriterion.A2));

            var noCoin = new Trace().Phase(0, WalkerPhaseKind.Hunt, 1, 50, band: 1)
                .Kill(10, 1).Fact(10, FactKind.XpAwarded, f => f with { Amount = 5, Detail = "CombatKill" });
            Assert.Equal(AchievementStatus.NotAchieved, Status(noCoin.Compute(), AcceptanceCriterion.A2));
        }

        [Fact]
        public void Achievements_A3_A4_A5()
        {
            Assert.Equal(AchievementStatus.Achieved, Status(new Trace().Fact(1, FactKind.Improved).Compute(), AcceptanceCriterion.A3));
            Assert.Equal(AchievementStatus.NotAchieved, Status(new Trace().Compute(), AcceptanceCriterion.A3));

            var upgrade = new Trace()
                .Fact(1, FactKind.CoinAwarded, f => f with { Amount = 50 })
                .Fact(2, FactKind.Bought, f => f with { ItemEntityId = 9, Amount = 50 });
            Assert.Equal(AchievementStatus.NotAchieved, Status(upgrade.Compute(), AcceptanceCriterion.A4));
            Assert.Equal(AchievementStatus.Achieved, Status(upgrade.Fact(3, FactKind.Equipped, f => f with { ItemEntityId = 9 }).Compute(), AcceptanceCriterion.A4));

            var loot = new Trace().Fact(1, FactKind.PickedUp, f => f with { ItemEntityId = 4 });
            Assert.Equal(AchievementStatus.NotAchieved, Status(loot.Compute(), AcceptanceCriterion.A5));
            Assert.Equal(AchievementStatus.Achieved, Status(loot.Fact(2, FactKind.Sold, f => f with { ItemEntityId = 4, Amount = 1 }).Compute(), AcceptanceCriterion.A5));
        }

        [Fact]
        public void Achievements_A6_death_respawn_at_start_then_engagement()
        {
            Trace Died() => new Trace().Phase(0, WalkerPhaseKind.SeekDeath, 1, 50, band: 3)
                .Fact(10, FactKind.Died)
                .Fact(12, FactKind.Respawned, f => f with { ToRoom = Start });

            Assert.Equal(AchievementStatus.NotAchieved, Status(Died().Compute(), AcceptanceCriterion.A6));
            Assert.Equal(AchievementStatus.Achieved, Status(Died().Fact(20, FactKind.Engaged).Compute(), AcceptanceCriterion.A6));
        }

        private static Trace Ladder(params (int Band, int Fights, int Losses, string Label)[] bands)
        {
            var trace = new Trace();
            var tick = 1L;
            for (var i = 0; i < bands.Length; i++)
            {
                var (band, fights, losses, label) = bands[i];
                var start = tick;
                trace.Fact(tick++, FactKind.Considered, f => f with { Tier = 0, Band = band, Detail = label });
                for (var k = 0; k < fights; k++)
                    trace.Fact(tick++, FactKind.FightEnded, f => f with { Detail = k < losses ? "PlayerIncapacitated" : "MobDied" });
                trace.Phase(i, WalkerPhaseKind.Hunt, start, tick++, band);
            }
            return trace;
        }

        [Fact]
        public void Achievements_A7_loss_rate_and_labels_rise_across_bands()
        {
            var rising = Ladder((1, 4, 0, "Easy"), (2, 4, 1, "Even"), (3, 4, 3, "Dangerous")).Compute();
            Assert.Equal(AchievementStatus.Achieved, Status(rising, AcceptanceCriterion.A7));

            var flatLabels = Ladder((1, 4, 0, "Even"), (2, 4, 1, "Even"), (3, 4, 3, "Even")).Compute();
            Assert.Equal(AchievementStatus.NotAchieved, Status(flatLabels, AcceptanceCriterion.A7));

            var noConsider = new Trace()
                .Phase(0, WalkerPhaseKind.Hunt, 1, 2, band: 1).Fact(1, FactKind.FightEnded, f => f with { Detail = "MobDied" })
                .Phase(1, WalkerPhaseKind.Hunt, 3, 4, band: 2).Fact(3, FactKind.FightEnded, f => f with { Detail = "MobDied" })
                .Phase(2, WalkerPhaseKind.Hunt, 5, 6, band: 3).Fact(5, FactKind.FightEnded, f => f with { Detail = "MobDied" })
                .Compute();
            Assert.Equal(AchievementStatus.NotAchieved, Status(noConsider, AcceptanceCriterion.A7));
        }

        [Fact]
        public void Achievements_A7_does_not_compare_band_2s_loss_rate()
        {
            var dip = Ladder((1, 4, 1, "Easy"), (2, 4, 0, "Even"), (3, 4, 3, "Dangerous")).Compute();

            Assert.Equal(AchievementStatus.Achieved, Status(dip, AcceptanceCriterion.A7));
        }

        [Fact]
        public void Achievements_A7_fails_on_equal_outer_loss_rates_a_label_drop_or_a_missing_fight()
        {
            var equalRates = Ladder((1, 4, 1, "Easy"), (2, 4, 2, "Even"), (3, 4, 1, "Dangerous")).Compute();
            var labelDrop = Ladder((1, 4, 0, "Even"), (2, 4, 1, "Easy"), (3, 4, 3, "Dangerous")).Compute();
            var noFight = Ladder((1, 4, 0, "Easy"), (2, 0, 0, "Even"), (3, 4, 3, "Dangerous")).Compute();

            foreach (var m in new[] { equalRates, labelDrop, noFight })
                Assert.Equal(AchievementStatus.NotAchieved, Status(m, AcceptanceCriterion.A7));
        }

        // ── P12: stuck events and A8 ──

        [Fact]
        public void StuckEvents_counts_Stuck_facts_and_A8_is_achieved_only_without_any()
        {
            var clean = new Trace().Compute();
            Assert.Equal(0, Global(clean, PlaytestMetricId.StuckEvents));
            Assert.Equal(AchievementStatus.Achieved, Status(clean, AcceptanceCriterion.A8));

            var stuck = new Trace()
                .Fact(40, FactKind.Stuck, f => f with { PhaseIndex = 3, Detail = "Hunt", Amount = 10 })
                .Fact(90, FactKind.Stuck, f => f with { PhaseIndex = 4, Detail = "Walk", Amount = 40 })
                .Compute();
            Assert.Equal(2, Global(stuck, PlaytestMetricId.StuckEvents));
            Assert.Equal(AchievementStatus.NotAchieved, Status(stuck, AcceptanceCriterion.A8));
            var reason = stuck.Achievements[AcceptanceCriterion.A8].Reason;
            Assert.Contains("tick 40", reason); // names the first event's tick and phase
            Assert.Contains("phase 3", reason);
        }

        [Fact]
        public void A_repeat_container_span_does_not_change_band_attribution_or_A2()
        {
            // A band-1 hunt (leaf, index 1) enclosed by a repeat container (index 0).
            var trace = new Trace()
                .Phase(1, WalkerPhaseKind.Hunt, 5, 15, band: 1)
                .Kill(10, 1)
                .Fact(10, FactKind.XpAwarded, f => f with { Amount = 30, Detail = "CombatKill" })
                .Fact(10, FactKind.CoinAwarded, f => f with { Amount = 4 })
                .Fact(12, FactKind.FightEnded, f => f with { Detail = "MobDied" });
            var without = trace.Compute();
            trace.Container(0, 1, 30);
            var with = trace.Compute();

            Assert.Equal(AchievementStatus.Achieved, Status(with, AcceptanceCriterion.A2));
            Assert.Equal(without.Bands.Select(b => (b.Tier, b.Band)), with.Bands.Select(b => (b.Tier, b.Band)));
            Assert.Equal(Band(without, 1, PlaytestMetricId.Fights), Band(with, 1, PlaytestMetricId.Fights));
            Assert.Equal(Band(without, 1, PlaytestMetricId.DeathsPerHour), Band(with, 1, PlaytestMetricId.DeathsPerHour));
        }
    }
}
