using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// WP1 — the walker's endurance: the <c>rest</c> phase (P1–P3), <c>repeat</c> (P4), phase goals (P5), the
    /// harness "end phase" control (P11) and visits (P6), over synthetic observation JSON.
    /// </summary>
    public sealed class AcceptanceWalkerEnduranceTests
    {
        private const string Me = "Bota";

        private static WalkerPhase Phase(
            WalkerPhaseKind kind,
            IReadOnlyList<WalkerStep>? steps = null,
            string? target = null,
            int kills = 1,
            string? item = null,
            int ticks = 0,
            int maxTicks = 50,
            int untilHp = 100,
            PhaseGoal? goal = null,
            params WalkerPhase[] children) =>
            new(kind, steps ?? Array.Empty<WalkerStep>(), 0, 1, target, kills, item, false, ticks, maxTicks)
            {
                UntilHpPercent = untilHp,
                Goal = goal,
                Children = children,
            };

        private static WalkerPhase Rest(int untilHp = 100, int maxTicks = 150) =>
            Phase(WalkerPhaseKind.Rest, maxTicks: maxTicks, untilHp: untilHp);

        private static WalkerPhase Wait(int ticks = 1, int maxTicks = 50) => Phase(WalkerPhaseKind.Wait, ticks: ticks, maxTicks: maxTicks);

        private static WalkerPhase Walk(params string[] lines) =>
            Phase(WalkerPhaseKind.Walk, lines.Select(l => new WalkerStep(l, StepExpectation.Succeeded)).ToList());

        private static WalkerPhase Repeat(PhaseGoal goal, int maxTicks, params WalkerPhase[] children) =>
            Phase(WalkerPhaseKind.Repeat, maxTicks: maxTicks, goal: goal, children: children);

        private static IBotPolicyRun Start(params WalkerPhase[] phases) =>
            new AcceptanceWalkerPolicy().Start(new BotPolicyContext(
                new BotSpec(Me, AcceptanceWalkerPolicy.Id, new WalkerPlan(phases)),
                new Dictionary<string, PolicyDefinition>
                {
                    ["mob.fx.rat"] = new(DefinitionKind.Mob, "a rat", "rat", 0, 1),
                    ["item.fx.stick"] = new(DefinitionKind.Item, "a stick", "stick", null, null),
                }));

        private static Observation Obs(object payload) => new(1, 0, JsonSerializer.Serialize(payload));

        private static Observation Prompt(int hp, int max = 2000) =>
            Obs(new { type = "prompt", stateLabel = (string?)null, pools = new[] { new { name = "HP", current = hp, max } } });

        private static Observation Score(long? coin) =>
            Obs(new { type = "scoreDisplay", characterName = Me, walletBalances = coin is { } c ? new Dictionary<string, long> { ["coin"] = c } : null });

        private static Observation Combat(string kind, string actor = Me, string target = "a rat") =>
            Obs(new { type = "combatNarration", kind, perspective = "self", actorName = actor, targetName = target, text = "x" });

        private static Observation Death(string kind, string subject = Me) =>
            Obs(new { type = "deathNarration", kind, perspective = "self", subjectName = subject, text = "x" });

        private static Observation Refusal(string verb, string kind) =>
            Obs(new { type = "commandRefusal", verb, kind, text = "x", severity = "system" });

        private static Observation Progress(string kind) =>
            Obs(new { type = "progressionNarration", kind, track = "Body", isAbility = false, text = "x" });

        private static Observation Currency(long amount) =>
            Obs(new { type = "currencyAwarded", amount, currency = "coin", text = "x" });

        private static Observation Sold(long price) =>
            Obs(new { type = "shopTransaction", kind = "sold", perspective = "self", actorName = Me, itemName = "a stick", price, currency = "coin", text = "x" });

        private static Observation Listing(string item, long price) =>
            Obs(new { type = "shopListing", lines = new[] { new { itemName = item, price, currency = "coin", isBuyBack = false, count = 1 } }, text = "x" });

        private static string? Line(BotDecision decision) => (decision as BotDecision.Command)?.Line;

        private static BotDecision Next(IBotPolicyRun run, params Observation[] observations) => run.Next(observations);

        private static PhaseEnd[] Ended(IBotPolicyRun run) => run.TakeEndedPhases().ToArray();

        // ── P1: the rest phase ─────────────────────────────────────────────────

        [Fact]
        public void Rest_types_rest_reads_the_prompt_by_blank_line_then_stands_at_full_and_the_phase_is_achieved()
        {
            var run = Start(Rest(), Wait());

            Assert.Equal("rest", Line(Next(run, Prompt(1000))));
            Assert.Equal(string.Empty, Line(Next(run, Prompt(1200))));
            Assert.Equal(string.Empty, Line(Next(run, Prompt(1999))));
            Assert.Equal("stand", Line(Next(run, Prompt(2000))));
            Assert.Equal(0, run.CurrentPhase.Index);

            // The next decision ends the rest (no further command) and starts the wait on the same step.
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.Equal((1, WalkerPhaseKind.Wait), (run.CurrentPhase.Index, run.CurrentPhase.Kind));
            Assert.Equal(new[] { new PhaseEnd(0, 0, PhaseOutcome.Achieved) }, Ended(run));
        }

        [Fact]
        public void Rest_already_at_the_threshold_ends_achieved_without_resting()
        {
            var run = Start(Rest(), Wait());

            Assert.IsType<BotDecision.Wait>(Next(run, Prompt(2000)));
            Assert.Equal(1, run.CurrentPhase.Index);
            Assert.Equal(new[] { new PhaseEnd(0, 0, PhaseOutcome.Achieved) }, Ended(run));
        }

        [Fact]
        public void Rest_untilHp_stands_once_the_prompt_reaches_that_percent()
        {
            var run = Start(Rest(untilHp: 50), Wait());

            Assert.Equal("rest", Line(Next(run, Prompt(400))));
            Assert.Equal(string.Empty, Line(Next(run, Prompt(900))));
            Assert.Equal("stand", Line(Next(run, Prompt(1000)))); // 1000/2000 = 50%
        }

        [Fact]
        public void Rest_with_no_prompt_seen_presses_Enter_first_to_learn_the_HP()
        {
            var run = Start(Rest(), Wait());

            Assert.Equal(string.Empty, Line(Next(run)));
            Assert.Equal("rest", Line(Next(run, Prompt(500))));
        }

        // ── P2: interrupted, downed, refused ───────────────────────────────────

        [Fact]
        public void Rest_interrupted_by_a_fight_waits_it_out_then_rests_again()
        {
            var run = Start(Rest(), Wait());

            Assert.Equal("rest", Line(Next(run, Prompt(500))));
            Assert.IsType<BotDecision.Wait>(Next(run, Combat("engaged")));
            Assert.IsType<BotDecision.Wait>(Next(run, Combat("hit")));
            Assert.Equal("rest", Line(Next(run, Combat("slain"), Prompt(300))));
            Assert.Equal(0, run.CurrentPhase.Index);
        }

        [Fact]
        public void Rest_ends_downed_when_the_bot_is_incapacitated_or_dies()
        {
            var run = Start(Rest(), Wait());
            Next(run, Prompt(500));

            Assert.IsType<BotDecision.Wait>(Next(run, Combat("incapacitated", "a rat", Me)));
            Assert.Equal(new[] { new PhaseEnd(0, 0, PhaseOutcome.Downed) }, Ended(run));

            var dies = Start(Rest(), Wait());
            Next(dies, Prompt(500));
            Next(dies, Death("died"));
            Assert.Equal(PhaseOutcome.Downed, Ended(dies).Single().Outcome);
        }

        [Fact]
        public void Rest_refused_while_not_fighting_is_treated_as_already_resting()
        {
            var run = Start(Rest(), Wait());
            Assert.Equal("rest", Line(Next(run, Prompt(500))));

            // Not engaged, so the refusal means "already resting": keep reading the prompt, do not retype rest.
            Assert.Equal(string.Empty, Line(Next(run, Refusal("rest", "stateBlocked"))));
        }

        // ── P3: the rest budget ────────────────────────────────────────────────

        [Fact]
        public void Rest_that_exhausts_its_maxTicks_ends_budgetExhausted()
        {
            var run = Start(Rest(maxTicks: 3));

            Assert.Equal("rest", Line(Next(run, Prompt(500))));
            Assert.Equal(string.Empty, Line(Next(run, Prompt(600))));
            Assert.Equal(string.Empty, Line(Next(run, Prompt(700))));
            Assert.IsType<BotDecision.Done>(Next(run, Prompt(800)));
            Assert.Equal(new[] { new PhaseEnd(0, 0, PhaseOutcome.BudgetExhausted) }, Ended(run));
        }

        // ── P4 / P6: repeat, visits, container ends ────────────────────────────

        [Fact]
        public void Repeat_runs_its_children_in_order_loops_and_checks_its_goal_after_each_child_phase()
        {
            var goal = new PhaseGoal(PhaseGoalKind.Kills, 1);
            var run = Start(Repeat(goal, 50, Walk("a"), Walk("b")));

            Assert.Equal("a", Line(Next(run)));
            Assert.Equal((1, 0, 0), (run.CurrentPhase.Index, run.CurrentPhase.Visit, run.CurrentPhase.ContainerIndex));
            Assert.Equal("b", Line(Next(run)));
            Assert.Equal(2, run.CurrentPhase.Index);

            // The iteration is over and the goal is unmet: the children loop, each on its next visit.
            Assert.Equal("a", Line(Next(run)));
            Assert.Equal((1, 1), (run.CurrentPhase.Index, run.CurrentPhase.Visit));
            Assert.Equal((0, 0), (run.CurrentPhase.ContainerIndex, run.CurrentPhase.ContainerVisit));

            // A kill is seen mid-child; the goal is judged after that child ends (not before).
            Assert.Equal("b", Line(Next(run, Combat("slain"))));
            Assert.IsType<BotDecision.Done>(Next(run));

            var ended = Ended(run);
            Assert.Contains(new PhaseEnd(0, 0, PhaseOutcome.Achieved), ended);
            Assert.Equal(new[] { 1, 2, 1, 2 }, ended.Where(e => e.Index != 0).Select(e => e.Index));
            Assert.Equal(new[] { 0, 0, 1, 1 }, ended.Where(e => e.Index != 0).Select(e => e.Visit));
        }

        [Fact]
        public void Repeat_ends_budgetExhausted_when_its_own_maxTicks_runs_out_and_its_child_is_cut_short()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilImprovement), 2, Walk("a", "b", "c", "d", "e")));

            Assert.Equal("a", Line(Next(run)));
            Assert.Equal("b", Line(Next(run)));
            Assert.IsType<BotDecision.Done>(Next(run));

            var ended = Ended(run);
            Assert.Equal(PhaseOutcome.BudgetExhausted, ended.Single(e => e.Index == 0).Outcome);
            Assert.Equal(PhaseOutcome.Unfinished, ended.Single(e => e.Index == 1).Outcome);
        }

        [Fact]
        public void A_repeats_children_keep_their_own_budgets()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilImprovement), 50, Wait(ticks: 100, maxTicks: 2)));

            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Wait>(Next(run));
            // The child's 2-step budget is spent: it ends, the goal is unmet, and the child starts its second visit.
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.Equal((1, 1), (run.CurrentPhase.Index, run.CurrentPhase.Visit));
            Assert.Equal(new PhaseEnd(1, 0, PhaseOutcome.BudgetExhausted), Ended(run).Single());
        }

        [Fact]
        public void A_repeat_whose_children_issue_nothing_still_spends_its_budget_instead_of_spinning()
        {
            // A rest that is already at full ends without a decision; the repeat must not loop forever.
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilImprovement), 3, Rest()));

            Assert.IsType<BotDecision.Wait>(Next(run, Prompt(2000)));
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Done>(Next(run));
            Assert.Equal(PhaseOutcome.BudgetExhausted, Ended(run).Single(e => e.Index == 0).Outcome);
        }

        // ── P5: goals ──────────────────────────────────────────────────────────

        [Fact]
        public void UntilImprovement_counts_an_improved_line_and_never_xpAwarded()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilImprovement), 50, Wait(ticks: 1)));

            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Wait>(Next(run, Progress("xpAwarded"))); // goal unmet: the child loops
            Assert.Equal(1, run.CurrentPhase.Visit);
            // The improvement is read mid-child; the goal is judged when that child ends, which ends the repeat.
            Assert.IsType<BotDecision.Done>(Next(run, Progress("improved")));
            Assert.Equal(PhaseOutcome.Achieved, Ended(run).Single(e => e.Index == 0).Outcome);
        }

        [Fact]
        public void UntilCoin_types_score_when_the_balance_is_unknown_then_folds_awards_and_own_sales()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilCoin, 10), 50, Wait(ticks: 1)));

            Assert.IsType<BotDecision.Wait>(Next(run));
            // The child ends; the balance is unknown, so the bot reads `score` as the repeat itself.
            Assert.Equal("score", Line(Next(run)));
            Assert.Equal((0, WalkerPhaseKind.Repeat), (run.CurrentPhase.Index, run.CurrentPhase.Kind));

            // 5 from the wallet (the key is matched case-insensitively), then +3 awarded and +2 sold = 10.
            Assert.IsType<BotDecision.Wait>(Next(run, Score(5)));
            Assert.IsType<BotDecision.Done>(Next(run, Currency(3), Sold(2), new Observation(1, 0, JsonSerializer.Serialize(new { type = "shopTransaction", kind = "sold", perspective = "others", actorName = "Other", itemName = "a stick", price = (long?)null, currency = (string?)null, text = "x" }))));
            Assert.Equal(PhaseOutcome.Achieved, Ended(run).Single(e => e.Index == 0).Outcome);
        }

        [Fact]
        public void UntilCoin_with_no_wallet_in_score_counts_as_zero()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilCoin, 10), 50, Wait(ticks: 1)));
            Next(run);
            Assert.Equal("score", Line(Next(run)));

            Assert.IsType<BotDecision.Wait>(Next(run, Score(null))); // an empty wallet: unmet, so the child loops
            Assert.Equal(1, run.CurrentPhase.Visit);
        }

        [Fact]
        public void UntilAffordable_reads_the_listed_price_and_judges_the_coin_against_it()
        {
            var goal = new PhaseGoal(PhaseGoalKind.UntilAffordable, Item: "item.fx.stick");
            var run = Start(Repeat(goal, 50, Wait(ticks: 1)));

            Next(run, Listing("a stick", 8));
            Assert.Equal("score", Line(Next(run)));
            Assert.IsType<BotDecision.Wait>(Next(run, Score(7)));   // 7 < 8: unmet, the child loops
            Assert.IsType<BotDecision.Done>(Next(run, Currency(1))); // 8 >= 8 when the child ends: met
            Assert.Equal(PhaseOutcome.Achieved, Ended(run).Single(e => e.Index == 0).Outcome);
        }

        [Fact]
        public void UntilAffordable_whose_item_was_never_listed_ends_goalUnobservable_at_once()
        {
            var goal = new PhaseGoal(PhaseGoalKind.UntilAffordable, Item: "item.fx.stick");
            var run = Start(Repeat(goal, 50, Wait(ticks: 1)), Wait());

            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Wait>(Next(run)); // child ends; the goal is unobservable; the next phase starts
            Assert.Equal(2, run.CurrentPhase.Index); // the trailing wait phase has pre-order index 2
            Assert.Equal(PhaseOutcome.GoalUnobservable, Ended(run).Single(e => e.Index == 0).Outcome);
        }

        [Fact]
        public void A_hunt_can_end_on_a_goal_instead_of_kills()
        {
            var hunt = Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat", goal: new PhaseGoal(PhaseGoalKind.UntilImprovement));
            var run = Start(hunt, Wait());

            Assert.Equal("consider rat", Line(Next(run)));
            Assert.Equal("kill rat", Line(Next(run, Obs(new { type = "considerNarration", targetName = "A rat", label = "even", text = "x", severity = "system" }))));
            Assert.IsType<BotDecision.Wait>(Next(run, Progress("improved"))); // the goal is met; the wait starts
            Assert.Equal(WalkerPhaseKind.Wait, run.CurrentPhase.Kind);
            Assert.Equal(PhaseOutcome.Achieved, Ended(run).Single().Outcome);
        }

        // ── P11 / P6: the harness control ──────────────────────────────────────

        [Fact]
        public void EndCurrentPhase_stuck_ends_the_phase_and_the_next_one_starts_on_the_next_decision()
        {
            var run = Start(Walk("a", "b", "c"), Wait());
            Assert.Equal("a", Line(Next(run)));

            run.EndCurrentPhase(PhaseOutcome.Stuck);

            Assert.Equal(new PhaseEnd(0, 0, PhaseOutcome.Stuck), Ended(run).Single());
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.Equal(WalkerPhaseKind.Wait, run.CurrentPhase.Kind);
        }

        [Fact]
        public void Stuck_inside_a_repeat_child_ends_only_that_leaf_and_the_repeat_carries_on()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilImprovement), 50, Walk("a", "b"), Walk("c")));
            Assert.Equal("a", Line(Next(run)));

            run.EndCurrentPhase(PhaseOutcome.Stuck);

            Assert.Equal(new PhaseEnd(1, 0, PhaseOutcome.Stuck), Ended(run).Single());
            Assert.Equal("c", Line(Next(run))); // the repeat's next child; the repeat itself did not end
            Assert.Equal((2, 0), (run.CurrentPhase.Index, run.CurrentPhase.ContainerIndex));
        }

        [Fact]
        public void Stuck_on_the_repeats_own_goal_check_read_ends_the_container_stuck()
        {
            var run = Start(Repeat(new PhaseGoal(PhaseGoalKind.UntilCoin, 10), 50, Wait(ticks: 1)), Wait());
            Next(run);
            Assert.Equal("score", Line(Next(run)));
            Assert.Equal(WalkerPhaseKind.Repeat, run.CurrentPhase.Kind);

            run.EndCurrentPhase(PhaseOutcome.Stuck);

            Assert.Equal(new PhaseEnd(0, 0, PhaseOutcome.Stuck), Ended(run).Single(e => e.Index == 0));
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.Equal(2, run.CurrentPhase.Index); // the phase after the repeat and its child
        }

        [Fact]
        public void EndCurrentPhase_after_the_run_finished_is_a_no_op()
        {
            var run = Start(Wait());
            Next(run);
            Assert.IsType<BotDecision.Done>(Next(run));
            Ended(run);

            run.EndCurrentPhase(PhaseOutcome.Stuck);

            Assert.Empty(Ended(run));
        }
    }
}
