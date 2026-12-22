using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>U11 — the acceptance walker over synthetic observation JSON, per the plan's phase table.</summary>
    public sealed class AcceptanceWalkerPolicyTests
    {
        private const string Me = "Bota";

        private static WalkerPhase Phase(
            WalkerPhaseKind kind,
            IReadOnlyList<WalkerStep>? steps = null,
            string? target = null,
            int kills = 1,
            string? item = null,
            bool wear = false,
            int ticks = 0,
            int maxTicks = 50) =>
            new(kind, steps ?? Array.Empty<WalkerStep>(), 0, 1, target, kills, item, wear, ticks, maxTicks);

        private static IBotPolicyRun Start(params WalkerPhase[] phases) =>
            new AcceptanceWalkerPolicy().Start(new BotPolicyContext(
                new BotSpec(Me, AcceptanceWalkerPolicy.Id, new WalkerPlan(phases)),
                new Dictionary<string, PolicyDefinition>
                {
                    ["mob.fx.rat"] = new(DefinitionKind.Mob, "a rat", "rat", 0, 1),
                    ["item.fx.stick"] = new(DefinitionKind.Item, "a stick", "stick", null, null),
                }));

        private static Observation Obs(object payload) => new(1, 0, JsonSerializer.Serialize(payload));

        private static Observation Combat(string kind, string actor, string target) =>
            Obs(new { type = "combatNarration", kind, perspective = "self", actorName = actor, targetName = target, text = "x" });

        private static Observation Death(string kind, string subject = Me) =>
            Obs(new { type = "deathNarration", kind, perspective = "self", subjectName = subject, text = "x" });

        private static Observation Item(string kind, string actor = Me) =>
            Obs(new { type = "itemNarration", kind, perspective = "self", actorName = actor, itemName = "a stick", text = "x" });

        private static Observation Shop(string kind, string actor = Me) =>
            Obs(new { type = "shopTransaction", kind, perspective = "self", actorName = actor, itemName = "a stick", price = 2, currency = "Coin", text = "x" });

        private static Observation Refusal(string kind) =>
            Obs(new { type = "commandRefusal", verb = "kill", kind, text = "x", severity = "info" });

        private static Observation Considered(string target = "A rat") =>
            Obs(new { type = "considerNarration", targetName = target, label = "even", text = "x", severity = "system" });

        private static string? Line(BotDecision decision) => (decision as BotDecision.Command)?.Line;

        private static BotDecision Next(IBotPolicyRun run, params Observation[] observations) => run.Next(observations);

        [Fact]
        public void Onboard_emits_its_steps_in_order_with_their_expectations_then_advances()
        {
            var moved = new StepExpectation(StepExpectationKind.MovedTo, "room.fx.yard");
            var run = Start(
                Phase(WalkerPhaseKind.Onboard, new[] { new WalkerStep("look", StepExpectation.Succeeded), new WalkerStep("east", moved) }),
                Phase(WalkerPhaseKind.Wait, ticks: 1));

            var first = Assert.IsType<BotDecision.Command>(Next(run));
            Assert.Equal(("look", StepExpectation.Succeeded), (first.Line, first.Expect));
            Assert.Equal(0, run.CurrentPhase.Index);

            var second = Assert.IsType<BotDecision.Command>(Next(run));
            Assert.Equal(("east", moved), (second.Line, second.Expect));

            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.Equal((1, WalkerPhaseKind.Wait), (run.CurrentPhase.Index, run.CurrentPhase.Kind));
        }

        [Fact]
        public void Hunt_considers_then_kills_waits_while_engaged_and_probes_again_after_a_kill()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat", kills: 2));

            Assert.Equal("consider rat", Line(Next(run)));
            Assert.Equal("kill rat", Line(Next(run, Considered())));
            Assert.IsType<BotDecision.Wait>(Next(run, Combat("engaged", Me, "a rat")));
            Assert.IsType<BotDecision.Wait>(Next(run, Combat("hit", Me, "a rat")));
            Assert.Equal("consider rat", Line(Next(run, Combat("slain", Me, "a rat"))));
        }

        // ── P14: the consider probe ────────────────────────────────────────────

        [Fact]
        public void Hunt_probes_past_a_protected_mob_and_another_mob_then_kills_the_confirmed_ordinal()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat"));

            Assert.Equal("consider rat", Line(Next(run)));
            Assert.Equal("consider 2.rat", Line(Next(run, Refusal("targetProtected"))));
            Assert.Equal("consider 3.rat", Line(Next(run, Considered("A field rat"))));
            Assert.Equal("kill 3.rat", Line(Next(run, Considered("A rat"))));
            Assert.Equal("kill 3.rat", Line(Next(run)));
        }

        [Fact]
        public void Hunt_restarts_the_probe_at_one_after_targetNotFound()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat"));
            Next(run);
            Assert.Equal("consider 2.rat", Line(Next(run, Considered("A field rat"))));

            Assert.IsType<BotDecision.Wait>(Next(run, Refusal("targetNotFound")));
            Assert.Equal("consider rat", Line(Next(run)));
        }

        [Fact]
        public void Hunt_restarts_the_probe_after_a_counted_kill()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat", kills: 2));
            Next(run);
            Next(run, Refusal("targetProtected"));
            Assert.Equal("kill 2.rat", Line(Next(run, Considered())));

            Assert.Equal("consider rat", Line(Next(run, Combat("slain", Me, "a rat"))));
        }

        [Fact]
        public void Hunt_ends_at_its_kill_count_and_a_kill_by_another_does_not_count()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat", kills: 1));
            Next(run);
            Next(run);

            Assert.IsType<BotDecision.Wait>(Next(run, Combat("engaged", Me, "a rat")));
            Assert.IsType<BotDecision.Wait>(Next(run, Combat("slain", "Botb", "a rat"), Combat("engaged", Me, "a rat")));
            Assert.IsType<BotDecision.Done>(Next(run, Combat("slain", Me, "a rat")));
            Assert.Equal(PolicyPhase.None, run.CurrentPhase);
        }

        [Fact]
        public void Hunt_counts_only_kills_of_its_target()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat", kills: 1));
            Next(run);
            Next(run, Considered());

            Assert.Equal("kill rat", Line(Next(run, Combat("slain", Me, "a wasp"))));
            Assert.IsType<BotDecision.Done>(Next(run, Combat("slain", Me, "A rat")));
        }

        [Fact]
        public void Hunt_waits_one_step_after_a_kill_finds_nothing_then_probes_again()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat"));
            Next(run);
            Assert.Equal("kill rat", Line(Next(run, Considered())));

            Assert.IsType<BotDecision.Wait>(Next(run, Refusal("targetNotFound")));
            Assert.Equal("consider rat", Line(Next(run)));
        }

        [Fact]
        public void Hunt_ends_at_its_budget()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat", maxTicks: 3), Phase(WalkerPhaseKind.Wait, ticks: 1));
            Next(run);
            Next(run);
            Next(run, Combat("engaged", Me, "a rat"));

            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.Equal(WalkerPhaseKind.Wait, run.CurrentPhase.Kind);
        }

        [Fact]
        public void Hunt_ends_on_respawn_and_waits_while_down()
        {
            var run = Start(Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat", kills: 5));
            Next(run);
            Next(run);

            Assert.IsType<BotDecision.Wait>(Next(run, Combat("incapacitated", "a rat", Me)));
            Assert.IsType<BotDecision.Wait>(Next(run, Death("bleeding")));
            Assert.IsType<BotDecision.Done>(Next(run, Death("respawned")));
        }

        [Fact]
        public void A_rest_that_starts_mid_fight_waits_the_fight_out()
        {
            var run = Start(Phase(WalkerPhaseKind.Wait, ticks: 1), Phase(WalkerPhaseKind.Rest));
            Next(run, Combat("engaged", "a rat", Me));

            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.Equal(string.Empty, Line(Next(run, Combat("slain", Me, "a rat"))));
        }

        [Fact]
        public void SeekDeath_keeps_fighting_until_it_respawns()
        {
            var run = Start(Phase(WalkerPhaseKind.SeekDeath, target: "mob.fx.rat"));
            Next(run);
            Next(run, Considered());

            Assert.Equal("consider rat", Line(Next(run, Combat("slain", Me, "a rat"))));
            Assert.IsType<BotDecision.Wait>(Next(run, Death("incapacitated")));
            Assert.IsType<BotDecision.Wait>(Next(run, Death("died")));
            Assert.IsType<BotDecision.Done>(Next(run, Death("respawned")));
        }

        [Fact]
        public void Collect_gets_until_picked_up_using_the_id_segment_without_a_probe()
        {
            var run = Start(Phase(WalkerPhaseKind.Collect, item: "item.fx.pebble"));

            Assert.Equal("get pebble", Line(Next(run)));
            Assert.Equal("get pebble", Line(Next(run, Refusal("targetNotFound"))));
            Assert.IsType<BotDecision.Done>(Next(run, Item("pickedUp")));
        }

        [Fact]
        public void Sell_sells_once_and_ends_on_the_sale_or_a_refusal()
        {
            var sold = Start(Phase(WalkerPhaseKind.Sell, item: "item.fx.stick"));
            Assert.Equal("sell stick", Line(Next(sold)));
            Assert.IsType<BotDecision.Done>(Next(sold, Shop("sold")));

            var refused = Start(Phase(WalkerPhaseKind.Sell, item: "item.fx.stick"));
            Next(refused);
            Assert.IsType<BotDecision.Done>(Next(refused, Refusal("declined")));
        }

        [Fact]
        public void Buy_lists_buys_then_wears()
        {
            var run = Start(Phase(WalkerPhaseKind.Buy, item: "item.fx.stick", wear: true));

            Assert.Equal("list", Line(Next(run)));
            Assert.Equal("buy stick", Line(Next(run)));
            Assert.Equal("wear stick", Line(Next(run, Shop("bought"))));
            Assert.IsType<BotDecision.Done>(Next(run, Item("worn")));
        }

        [Fact]
        public void Buy_ends_on_a_refusal()
        {
            var run = Start(Phase(WalkerPhaseKind.Buy, item: "item.fx.stick", wear: true));
            Next(run);
            Next(run);

            Assert.IsType<BotDecision.Done>(Next(run, Refusal("declined")));
        }

        // ── P11: polls are marked ──

        [Theory]
        [InlineData(WalkerPhaseKind.Hunt)]
        [InlineData(WalkerPhaseKind.SeekDeath)]
        public void The_consider_probe_is_a_poll_and_the_kill_is_not(WalkerPhaseKind kind)
        {
            var run = Start(Phase(kind, target: "mob.fx.rat"));

            Assert.Equal(StepExpectation.Poll, Assert.IsType<BotDecision.Command>(Next(run)).Expect);
            Assert.Null(Assert.IsType<BotDecision.Command>(Next(run, Considered())).Expect);
        }

        [Fact]
        public void Collects_get_is_a_poll_and_sell_and_buy_commands_are_not()
        {
            var collect = Start(Phase(WalkerPhaseKind.Collect, item: "item.fx.stick"));
            Assert.Equal(StepExpectation.Poll, Assert.IsType<BotDecision.Command>(Next(collect)).Expect);

            var sell = Start(Phase(WalkerPhaseKind.Sell, item: "item.fx.stick"));
            Assert.Null(Assert.IsType<BotDecision.Command>(Next(sell)).Expect);

            var buy = Start(Phase(WalkerPhaseKind.Buy, item: "item.fx.stick"));
            Next(buy);
            var bought = Assert.IsType<BotDecision.Command>(Next(buy));
            Assert.Equal(("buy stick", (StepExpectation?)null), (bought.Line, bought.Expect));
        }

        [Fact]
        public void Wait_waits_its_ticks_and_an_empty_plan_is_done()
        {
            var run = Start(Phase(WalkerPhaseKind.Wait, ticks: 2));
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Wait>(Next(run));
            Assert.IsType<BotDecision.Done>(Next(run));

            Assert.IsType<BotDecision.Done>(Next(Start()));
        }
    }
}
