using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>P4, P7–P9 — the walker's recovery from an unplanned death, over synthetic observation JSON.</summary>
    public sealed class AcceptanceWalkerRecoveryTests
    {
        private const string Me = "Bota";

        private static WalkerStep To(string line) => new(line, new StepExpectation(StepExpectationKind.MovedTo, "room.fx." + line));

        private static WalkerPhase Phase(WalkerPhaseKind kind, int maxTicks = 50) =>
            new(kind, Array.Empty<WalkerStep>(), null, null, null, 0, null, false, 0, maxTicks);

        private static WalkerPhase Walk(params string[] lines) =>
            Phase(WalkerPhaseKind.Walk) with { Steps = lines.Select(To).ToList() };

        private static WalkerPhase Hunt(int kills = 2, int maxTicks = 50) =>
            Phase(WalkerPhaseKind.Hunt, maxTicks) with { Target = "mob.fx.rat", Kills = kills };

        private static WalkerPhase Wait() => Phase(WalkerPhaseKind.Wait) with { Ticks = 1 };

        private static WalkerPhase Repeat(PhaseGoal goal, int maxTicks, params WalkerPhase[] children) =>
            Phase(WalkerPhaseKind.Repeat, maxTicks) with { Goal = goal, Children = children };

        private static IBotPolicyRun Start(params WalkerPhase[] phases) =>
            new AcceptanceWalkerPolicy().Start(new BotPolicyContext(
                new BotSpec(Me, AcceptanceWalkerPolicy.Id, new WalkerPlan(phases)) { RecoverFromDeath = true },
                new Dictionary<string, PolicyDefinition>
                {
                    ["mob.fx.rat"] = new(DefinitionKind.Mob, "a rat", "rat", 0, 1),
                }));

        private static Observation Obs(object payload) => new(1, 0, JsonSerializer.Serialize(payload));

        private static Observation Combat(string kind, string actor = Me, string target = "a rat") =>
            Obs(new { type = "combatNarration", kind, perspective = "self", actorName = actor, targetName = target, text = "x" });

        private static Observation Death(string kind) =>
            Obs(new { type = "deathNarration", kind, perspective = "self", subjectName = Me, text = "x" });

        private static Observation Prompt(int hp) =>
            Obs(new { type = "prompt", pools = new[] { new { name = "HP", current = hp, max = 100 } } });

        private static Observation Considered() =>
            Obs(new { type = "considerNarration", targetName = "a rat", label = "even", text = "x", severity = "system" });

        private static Observation Improved() =>
            Obs(new { type = "progressionNarration", kind = "improved", text = "x" });

        /// <summary>One decision: the command line, <c>(wait)</c> or <c>(done)</c>.</summary>
        private static string Next(IBotPolicyRun run, params Observation[] observations) => run.Next(observations) switch
        {
            BotDecision.Command command => command.Line,
            BotDecision.Done => "(done)",
            _ => "(wait)",
        };

        private static PhaseEnd[] Ended(IBotPolicyRun run) => run.TakeEndedPhases().ToArray();

        private static void Down(IBotPolicyRun run)
        {
            Assert.Equal("(wait)", Next(run, Combat("incapacitated", "a rat", Me), Prompt(0)));
            Assert.Equal("(wait)", Next(run, Death("bleeding")));
        }

        /// <summary>Respawn hurt, rest to full, stand. Leaves the replay (or the resumed phase) as the next decision.</summary>
        private static void RestUp(IBotPolicyRun run)
        {
            Assert.Equal("rest", Next(run, Death("respawned"), Prompt(10)));
            Assert.Equal("stand", Next(run, Prompt(100)));
            Assert.Equal(WalkerPhaseKind.Recover, run.CurrentPhase.Kind);
        }

        [Fact]
        public void A_hunt_death_rests_stands_replays_the_trail_in_order_then_probes_again_with_its_kills_kept()
        {
            var run = Start(Walk("north", "east"), Hunt(kills: 2));
            Assert.Equal("north", Next(run));
            Assert.Equal("east", Next(run));
            Assert.Equal("consider rat", Next(run));
            Assert.Equal("kill rat", Next(run, Considered()));
            Assert.Equal("consider rat", Next(run, Combat("slain")));
            Assert.Equal("kill rat", Next(run, Considered()));
            Ended(run);

            Down(run);
            RestUp(run);
            Assert.Equal(new[] { new PhaseEnd(1, 0, PhaseOutcome.Interrupted) }, Ended(run));
            Assert.Equal("north", Next(run));
            Assert.Equal("east", Next(run));
            Assert.Equal((2, WalkerPhaseKind.Recover, (int?)null), (run.CurrentPhase.Index, run.CurrentPhase.Kind, run.CurrentPhase.Band));

            Assert.Equal("consider rat", Next(run)); // the probe restarts: no kill of a remembered ordinal
            Assert.Equal((1, 0), (run.CurrentPhase.Index, run.CurrentPhase.Visit));
            Assert.Equal(new[] { new PhaseEnd(2, 0, PhaseOutcome.Achieved) }, Ended(run));

            Assert.Equal("kill rat", Next(run, Considered()));
            Assert.Equal("(done)", Next(run, Combat("slain"))); // the first kill still counts
        }

        [Fact]
        public void The_goal_baseline_from_before_the_death_is_kept()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt) with { Target = "mob.fx.rat", Goal = new PhaseGoal(PhaseGoalKind.UntilImprovement) });
            Next(run);

            Assert.Equal("(wait)", Next(run, Improved(), Death("incapacitated")));
            RestUp(run);

            Assert.Equal("(done)", Next(run));
        }

        [Fact]
        public void A_death_during_a_walk_replays_the_trail_then_takes_the_next_step()
        {
            var run = Start(Walk("north", "east", "south"));
            Next(run);
            Next(run);

            Down(run);
            RestUp(run);

            Assert.Equal(new[] { "north", "east", "south", "(done)" }, new[] { Next(run), Next(run), Next(run), Next(run) });
        }

        [Fact]
        public void A_death_during_a_rest_recovers_and_the_rest_then_finishes()
        {
            var run = Start(Walk("north"), Phase(WalkerPhaseKind.Rest), Wait());
            Next(run);
            Assert.Equal("rest", Next(run, Prompt(50)));

            Down(run);
            RestUp(run);
            Assert.Equal("north", Next(run));

            Assert.Equal("(wait)", Next(run)); // the resumed rest is at full HP: achieved, the wait begins
            Assert.Equal(WalkerPhaseKind.Wait, run.CurrentPhase.Kind);
            Assert.Contains(new PhaseEnd(1, 0, PhaseOutcome.Achieved), Ended(run));
        }

        [Fact]
        public void A_death_inside_a_repeat_resumes_the_same_iteration_under_the_same_container()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.Kills, 1), 50, Walk("north"), Hunt(kills: 1)));
            Next(run);
            Next(run);

            Down(run);
            RestUp(run);
            Assert.Equal((0, 0), (run.CurrentPhase.ContainerIndex, run.CurrentPhase.ContainerVisit));
            Assert.Equal("north", Next(run));
            Assert.Equal("consider rat", Next(run));
            Assert.Equal((2, 0, 0), (run.CurrentPhase.Index, run.CurrentPhase.Visit, run.CurrentPhase.ContainerIndex));
        }

        [Theory]
        [InlineData(WalkerPhaseKind.Hunt)]
        [InlineData(WalkerPhaseKind.Rest)]
        [InlineData(WalkerPhaseKind.Walk)]
        public void While_down_only_waits_the_phase_does_not_change_and_no_budget_is_spent(WalkerPhaseKind kind)
        {
            var phase = kind switch
            {
                WalkerPhaseKind.Hunt => Hunt(maxTicks: 2),
                WalkerPhaseKind.Walk => Walk("north", "east") with { MaxTicks = 2 },
                _ => Phase(WalkerPhaseKind.Rest, maxTicks: 2),
            };
            var run = Start(phase);
            Next(run, Prompt(50));
            var before = run.CurrentPhase;

            Down(run);
            for (var i = 0; i < 20; i++)
                Assert.Equal("(wait)", Next(run));
            Assert.Equal(before, run.CurrentPhase);
            Assert.Empty(Ended(run));

            RestUp(run);
            if (kind == WalkerPhaseKind.Walk)
                Assert.Equal("north", Next(run));
            var resumed = Next(run);

            // The second and last decision of the phase's budget is still there.
            Assert.DoesNotContain(Ended(run), e => e.Outcome == PhaseOutcome.BudgetExhausted);
            if (kind != WalkerPhaseKind.Rest)
                Assert.Equal(kind == WalkerPhaseKind.Walk ? "east" : "consider rat", resumed);
        }

        [Fact]
        public void Down_at_a_goal_check_waits_and_the_cursor_carries_on_after_recovery()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilCoin, 5), 50, Walk("north")));
            Next(run);
            Assert.Equal("score", Next(run));
            var check = run.CurrentPhase;

            Down(run);
            Assert.Equal(check, run.CurrentPhase);

            RestUp(run);
            Assert.DoesNotContain(Ended(run), e => e.Outcome == PhaseOutcome.Interrupted); // no leaf was open
            Assert.Equal("north", Next(run));
        }

        [Fact]
        public void A_down_and_a_respawn_in_one_batch_start_recovery_at_once()
        {
            var run = Start(Hunt());
            Next(run);

            Assert.Equal("rest", Next(run, Death("died"), Death("respawned"), Prompt(10)));
            Assert.Equal(WalkerPhaseKind.Recover, run.CurrentPhase.Kind);
        }

        [Fact]
        public void A_second_death_restarts_recovery_keeping_its_visit_and_reports_the_interruption_once()
        {
            var run = Start(Walk("north", "east"), Hunt());
            Next(run);
            Next(run);
            Next(run);
            Down(run);
            RestUp(run);
            Assert.Equal("north", Next(run));

            Down(run);
            Assert.Equal(WalkerPhaseKind.Recover, run.CurrentPhase.Kind);
            RestUp(run);
            // The replay did not alter the trail: it is walked again from the start.
            Assert.Equal(new[] { "north", "east", "consider rat" }, new[] { Next(run), Next(run), Next(run) });

            var ends = Ended(run).Where(e => e.Index > 0).ToList();
            Assert.Equal(new[] { new PhaseEnd(1, 0, PhaseOutcome.Interrupted), new PhaseEnd(2, 0, PhaseOutcome.Achieved) }, ends);
        }

        [Fact]
        public void Repeated_deaths_spend_one_recovery_budget()
        {
            var run = Start(Hunt());
            Next(run);
            Down(run);

            for (var i = 0; i < AcceptanceWalkerPolicy.RecoveryMaxSteps; i++)
            {
                Assert.Equal("rest", Next(run, Death("respawned"), Prompt(10)));
                Down(run);
            }

            Assert.Equal("(done)", Next(run, Death("respawned"), Prompt(10)));
            Assert.Contains(new PhaseEnd(1, 0, PhaseOutcome.BudgetExhausted), Ended(run));
        }

        [Fact]
        public void The_interrupted_phases_budget_is_not_spent_by_recovery()
        {
            var run = Start(Hunt(maxTicks: 2));
            Next(run);
            Down(run);
            Assert.Equal("rest", Next(run, Death("respawned"), Prompt(10)));
            for (var i = 0; i < 10; i++)
                Assert.Equal(string.Empty, Next(run, Prompt(20)));
            Assert.Equal("stand", Next(run, Prompt(100)));

            Assert.Equal("consider rat", Next(run));
            Assert.Equal("(done)", Next(run));
        }

        [Fact]
        public void The_repeats_budget_is_spent_by_recovery_but_enforced_only_after_it()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.Kills, 1), 3, Walk("north"), Hunt()));
            Next(run);
            Next(run);
            Down(run);
            RestUp(run); // decisions 3 and 4 of the repeat's 3
            Assert.Equal("north", Next(run)); // never left halfway home

            Assert.Equal("(done)", Next(run));
            Assert.Equal(
                new[]
                {
                    new PhaseEnd(2, 0, PhaseOutcome.Interrupted), new PhaseEnd(3, 0, PhaseOutcome.Achieved),
                    new PhaseEnd(2, 0, PhaseOutcome.Unfinished), new PhaseEnd(0, 0, PhaseOutcome.BudgetExhausted),
                },
                Ended(run).Where(e => e.Index != 1));
        }

        [Fact]
        public void An_exhausted_recovery_ends_the_phase_respawned_and_cuts_the_trail_to_the_replayed_steps()
        {
            var run = Start(Walk("north", "east", "south"), Hunt(), Walk("up"), Wait());
            for (var i = 0; i < 4; i++)
                Next(run);
            Ended(run);
            Down(run);

            // rest + reads + stand leave exactly one decision of the budget: the first replayed step.
            Assert.Equal("rest", Next(run, Death("respawned"), Prompt(10)));
            for (var i = 0; i < AcceptanceWalkerPolicy.RecoveryMaxSteps - 3; i++)
                Assert.Equal(string.Empty, Next(run, Prompt(20)));
            Assert.Equal("stand", Next(run, Prompt(100)));
            Assert.Equal("north", Next(run));

            Assert.Equal("up", Next(run)); // recovery gives up; the hunt is over and the plan moves on
            Assert.Equal(
                new[]
                {
                    new PhaseEnd(1, 0, PhaseOutcome.Interrupted), new PhaseEnd(4, 0, PhaseOutcome.BudgetExhausted),
                    new PhaseEnd(1, 0, PhaseOutcome.Respawned),
                },
                Ended(run));

            Down(run);
            RestUp(run);
            Assert.Equal(new[] { "north", "up" }, new[] { Next(run), Next(run) });
        }

        [Fact]
        public void A_stuck_control_while_down_still_leads_to_recovery_and_one_during_recovery_does_nothing()
        {
            var run = Start(Walk("north"), Hunt(), Wait());
            Next(run);
            Next(run);
            Down(run);
            Ended(run);

            run.EndCurrentPhase(PhaseOutcome.Stuck);
            Assert.Equal("(wait)", Next(run));
            RestUp(run);
            run.EndCurrentPhase(PhaseOutcome.Stuck);

            Assert.Equal("north", Next(run));
            Assert.Equal("(wait)", Next(run));
            Assert.Equal(WalkerPhaseKind.Wait, run.CurrentPhase.Kind);
            Assert.Equal(new[] { new PhaseEnd(1, 0, PhaseOutcome.Stuck), new PhaseEnd(3, 0, PhaseOutcome.Achieved) }, Ended(run));
        }

        [Fact]
        public void A_seekDeaths_own_respawn_is_not_recovered_and_clears_the_trail()
        {
            var seek = Phase(WalkerPhaseKind.SeekDeath) with { Target = "mob.fx.rat" };
            var run = Start(Walk("north"), seek, Hunt());
            Next(run);
            Next(run);
            Down(run);
            Ended(run);

            Assert.Equal("consider rat", Next(run, Death("respawned"), Prompt(10)));
            Assert.Equal(WalkerPhaseKind.Hunt, run.CurrentPhase.Kind);
            Assert.Equal(new[] { new PhaseEnd(1, 0, PhaseOutcome.Achieved) }, Ended(run));

            Down(run);
            RestUp(run);
            Assert.Equal("consider rat", Next(run)); // nothing to replay
        }
    }
}
