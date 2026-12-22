using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>U3 — playtest scenario YAML loads fail-fast and aggregated (Post. 2).</summary>
    public sealed class PlaytestScenarioStoreTests : IDisposable
    {
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-scenarios-" + Guid.NewGuid().ToString("N"));

        public PlaytestScenarioStoreTests() => Directory.CreateDirectory(_temp);

        public void Dispose()
        {
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private sealed class StubPolicy : IBotPolicy
        {
            public StubPolicy(string id) => PolicyId = id;
            public string PolicyId { get; }
            public IBotPolicyRun Start(BotPolicyContext context) => throw new NotSupportedException();
        }

        private PlaytestScenarioStore Store(string? scenarioDirectory = null) =>
            new(new[] { new StubPolicy("acceptanceWalker") },
                Options.Create(new PlaytestOptions { ScenarioDirectory = scenarioDirectory ?? _temp }));

        private string Write(string fileName, string yaml)
        {
            var path = Path.Combine(_temp, fileName);
            File.WriteAllText(path, yaml);
            return path;
        }

        private static string HubSmokePath =>
            Path.Combine(TestComposition.GameWorldDirectory(), "playtest", "hub-smoke.yaml");

        [Fact]
        public void Committed_hub_smoke_loads_to_the_expected_model()
        {
            var scenario = Store().Load(HubSmokePath);

            Assert.Equal(1, scenario.SchemaVersion);
            Assert.Equal("hub-smoke", scenario.Name);
            Assert.Equal(TestComposition.GameWorldDirectory(), scenario.World);
            Assert.Null(scenario.Standards);
            Assert.Equal(1, scenario.Seed);
            Assert.Equal(200, scenario.MaxTicks);
            Assert.Equal(new[] { AcceptanceCriterion.A1, AcceptanceCriterion.A2, AcceptanceCriterion.A5, AcceptanceCriterion.A8 }, scenario.Criteria);
            Assert.Empty(scenario.Setup);

            var bot = Assert.Single(scenario.Bots);
            Assert.Equal("Bota", bot.Name);
            Assert.Equal("acceptanceWalker", bot.PolicyId);
            var phases = bot.Plan!.Phases;
            Assert.Equal(
                new[] { WalkerPhaseKind.Onboard, WalkerPhaseKind.Walk, WalkerPhaseKind.Hunt, WalkerPhaseKind.Collect, WalkerPhaseKind.Walk, WalkerPhaseKind.Sell },
                phases.Select(p => p.Kind));

            var onboard = phases[0];
            Assert.Equal(11, onboard.Steps.Count);
            Assert.Equal(new WalkerStep("look", StepExpectation.Succeeded), onboard.Steps[0]);
            Assert.Equal(new WalkerStep("north", new StepExpectation(StepExpectationKind.MovedTo, "room.hub.north")), onboard.Steps[4]);
            Assert.Equal(WalkerPhase.DefaultMaxTicks, onboard.MaxTicks);

            var hunt = phases[2];
            Assert.Equal(("mob.east_fields.rat", 1, 0, 1, 120), (hunt.Target, hunt.Kills, hunt.Tier!.Value, hunt.Band!.Value, hunt.MaxTicks));
            Assert.Equal("item.east_fields.old_bone", phases[3].Item);
        }

        [Fact]
        public void World_and_standards_resolve_against_the_scenario_file_not_the_cwd()
        {
            var nested = Directory.CreateDirectory(Path.Combine(_temp, "worlds", "w", "playtest")).FullName;
            var path = Path.Combine(nested, "s.yaml");
            File.WriteAllText(path, MinimalScenario("world: ..\nstandards: ../balance/standards.yaml\n"));

            var scenario = Store().Load(path);

            Assert.Equal(Path.Combine(_temp, "worlds", "w"), scenario.World);
            Assert.Equal(Path.Combine(_temp, "worlds", "w", "balance", "standards.yaml"), scenario.Standards);
        }

        [Fact]
        public void A_scenario_without_world_leaves_it_null()
        {
            var scenario = Store().Load(Write("s.yaml", MinimalScenario()));

            Assert.Null(scenario.World);
            Assert.Null(scenario.Standards);
        }

        [Fact]
        public void Seed_override_wins_over_the_file_seed()
        {
            var scenario = Store().Load(Write("s.yaml", MinimalScenario()), seedOverride: 42);

            Assert.Equal(42, scenario.Seed);
        }

        [Fact]
        public void Every_structural_error_is_reported_at_once()
        {
            var path = Write("bad.yaml", """
                schemaVersion: 1
                name: bad
                seed: 1
                maxTicks: 0
                criteria: [A1, A9]
                bots:
                  - name: Bota
                    policy: nosuchPolicy
                    plan:
                      - phase: teleport
                      - phase: onboard
                        steps:
                          - { expect: moved }
                          - { do: north, expect: { flewTo: room.x } }
                      - phase: hunt
                      - phase: sell
                  - name: bota
                    policy: acceptanceWalker
                  - name: B0t
                    policy: acceptanceWalker
                """);

            var ex = Assert.Throws<InvalidOperationException>(() => Store().Load(path));

            foreach (var expected in new[]
            {
                "maxTicks: must be > 0",
                "unknown criterion 'A9'",
                "unknown policy id 'nosuchPolicy'",
                "unknown phase kind 'teleport'",
                "missing 'do'",
                "unknown expect form",
                "needs a 'target' mob id",
                "needs an 'item' id",
                "duplicate bot name 'bota'",
                "'B0t' must be 2–16 letters",
            })
            {
                Assert.Contains(expected, ex.Message);
            }
        }

        [Fact]
        public void Zero_bots_is_an_error()
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                Store().Load(Write("s.yaml", "schemaVersion: 1\nname: x\nseed: 1\nmaxTicks: 5\nbots: []\n")));

            Assert.Contains("at least one bot", ex.Message);
        }

        [Fact]
        public void A_missing_or_malformed_file_is_the_same_aggregated_error()
        {
            var missing = Assert.Throws<InvalidOperationException>(() => Store().Load(Path.Combine(_temp, "nope.yaml")));
            Assert.Contains("not found", missing.Message);

            var malformed = Assert.Throws<InvalidOperationException>(() => Store().Load(Write("m.yaml", "name: [unclosed\n")));
            Assert.Contains("m.yaml", malformed.Message);
        }

        [Fact]
        public void List_is_ordinal_over_a_directory_and_defaults_to_the_configured_one()
        {
            Write("b.yaml", MinimalScenario().Replace("name: minimal", "name: second"));
            Write("a.yaml", MinimalScenario().Replace("name: minimal", "name: first"));
            Write("c.yaml", "name: [unclosed\n");

            var listed = Store().List();
            Assert.Equal(new[] { "a.yaml", "b.yaml", "c.yaml" }, listed.Select(s => s.FileName));
            Assert.Equal(new[] { "first", "second" }, listed.Take(2).Select(s => s.Name));
            Assert.NotNull(listed[2].Error);

            var explicitDir = Store(scenarioDirectory: Path.Combine(_temp, "missing")).List(_temp);
            Assert.Equal(3, explicitDir.Count);
            Assert.Empty(Store().List(Path.Combine(_temp, "does-not-exist")));
        }

        [Fact]
        public void ReferencedBlueprintIds_names_every_room_mob_and_item()
        {
            var ids = Store().ReferencedBlueprintIds(Store().Load(HubSmokePath));

            Assert.Equal(
                new[]
                {
                    "item.east_fields.old_bone", "mob.east_fields.rat",
                    "room.east_fields.entrance", "room.east_fields.northwest",
                    "room.hub.gate", "room.hub.general_store", "room.hub.market_lane",
                    "room.hub.north", "room.hub.outfitting_lane", "room.hub.training_yard",
                },
                ids);
        }

        // ── WP1: rest, repeat, goals, stuckWindow (P6, P7) ──

        private const string TreeScenario = """
            schemaVersion: 1
            name: tree
            seed: 1
            maxTicks: 500
            stuckWindow: 40
            bots:
              - name: Bota
                policy: acceptanceWalker
                plan:
                  - phase: onboard
                    steps: [ { do: look } ]
                  - phase: repeat
                    untilImprovement: true
                    maxTicks: 300
                    phases:
                      - { phase: hunt, target: mob.east_fields.rat, kills: 1, tier: 0, band: 1 }
                      - { phase: rest, untilHp: 80 }
                  - phase: repeat
                    untilAffordable: item.east_fields.leather_vest
                    maxTicks: 300
                    phases:
                      - { phase: hunt, target: mob.east_fields.rat, untilCoin: 50 }
                  - phase: rest
                  - phase: buy
                    item: item.east_fields.leather_vest
            """;

        [Fact]
        public void A_phase_tree_parses_with_pre_order_indexes_goals_defaults_and_the_stuck_window()
        {
            var scenario = Store().Load(Write("tree.yaml", TreeScenario));

            Assert.Equal(40, scenario.StuckWindow);
            var phases = scenario.Bots.Single().Plan!.Phases;
            Assert.Equal(new[] { 0, 1, 4, 6, 7 }, phases.Select(p => p.Index));

            var grind = phases[1];
            Assert.Equal(WalkerPhaseKind.Repeat, grind.Kind);
            Assert.Equal(new PhaseGoal(PhaseGoalKind.UntilImprovement), grind.Goal);
            Assert.Equal(300, grind.MaxTicks);
            Assert.Equal(new[] { 2, 3 }, grind.Children.Select(c => c.Index));
            Assert.Equal(WalkerPhaseKind.Hunt, grind.Children[0].Kind);
            Assert.Null(grind.Children[0].Goal);                // a plain kills hunt keeps the PT-2 shape
            Assert.Equal(1, grind.Children[0].Kills);
            Assert.Equal((WalkerPhaseKind.Rest, 80, WalkerPhase.DefaultRestMaxTicks), (grind.Children[1].Kind, grind.Children[1].UntilHpPercent, grind.Children[1].MaxTicks));

            var earn = phases[2];
            Assert.Equal(new PhaseGoal(PhaseGoalKind.UntilAffordable, Item: "item.east_fields.leather_vest"), earn.Goal);
            Assert.Equal(new PhaseGoal(PhaseGoalKind.UntilCoin, 50), earn.Children.Single().Goal);
            Assert.Equal(100, phases[3].UntilHpPercent);
        }

        [Fact]
        public void The_stuck_window_defaults_when_the_file_names_none()
        {
            Assert.Equal(PlaytestScenario.DefaultStuckWindow, Store().Load(Write("s.yaml", MinimalScenario())).StuckWindow);
            Assert.Equal(90, PlaytestScenario.DefaultStuckWindow);
        }

        [Fact]
        public void ReferencedBlueprintIds_walks_repeat_children_and_goal_items()
        {
            var ids = Store().ReferencedBlueprintIds(Store().Load(Write("tree.yaml", TreeScenario)));

            Assert.Equal(new[] { "item.east_fields.leather_vest", "mob.east_fields.rat" }, ids);
        }

        [Fact]
        public void Every_phase_tree_refusal_is_reported_at_once()
        {
            var path = Write("bad-tree.yaml", """
                schemaVersion: 1
                name: bad
                seed: 1
                maxTicks: 100
                stuckWindow: 0
                bots:
                  - name: Bota
                    policy: acceptanceWalker
                    plan:
                      - phase: repeat                       # [0] no goal, no maxTicks, nested repeat, onboard inside
                        phases:
                          - { phase: repeat, untilImprovement: true, maxTicks: 5, phases: [ { phase: wait, ticks: 1 } ] }
                          - { phase: onboard, steps: [ { do: look } ] }
                      - { phase: repeat, untilCoin: 0, maxTicks: 5, phases: [ { phase: wait, ticks: 1 } ] }
                      - { phase: repeat, untilCoin: 5, untilImprovement: true, maxTicks: 5, phases: [ { phase: wait, ticks: 1 } ] }
                      - { phase: repeat, untilImprovement: true, maxTicks: 5 }
                      - { phase: hunt, target: mob.east_fields.rat, kills: 2, untilImprovement: true }
                      - { phase: rest, untilHp: 101 }
                      - { phase: rest, untilHp: 0 }
                      - { phase: wait, ticks: 1, untilCoin: 5 }
                """);

            var ex = Assert.Throws<InvalidOperationException>(() => Store().Load(path));

            foreach (var expected in new[]
            {
                "stuckWindow: must be > 0",
                "needs an explicit maxTicks",
                "needs exactly one goal",
                "a repeat cannot contain another repeat",
                "an onboard phase cannot be inside a repeat",
                "untilCoin must be > 0",
                "takes exactly one goal (got 2)",
                "needs at least one child phase",
                "takes either kills or a goal, not both",
                "untilHp must be 1–100 (got 101)",
                "untilHp must be 1–100 (got 0)",
                "a wait phase takes no goal",
            })
            {
                Assert.Contains(expected, ex.Message);
            }
        }

        [Fact]
        public void Only_a_repeat_has_child_phases_and_only_a_rest_has_untilHp()
        {
            var path = Write("odd.yaml", """
                schemaVersion: 1
                name: odd
                seed: 1
                maxTicks: 100
                bots:
                  - name: Bota
                    policy: acceptanceWalker
                    plan:
                      - { phase: wait, ticks: 1, phases: [ { phase: wait, ticks: 1 } ] }
                      - { phase: wait, ticks: 1, untilHp: 50 }
                """);

            var ex = Assert.Throws<InvalidOperationException>(() => Store().Load(path));

            Assert.Contains("only a repeat has child phases", ex.Message);
            Assert.Contains("untilHp applies only to a rest phase", ex.Message);
        }

        [Fact]
        public void A_poll_expectation_cannot_be_written_in_a_plan()
        {
            var path = Write("poll.yaml", """
                schemaVersion: 1
                name: poll
                seed: 1
                maxTicks: 100
                bots:
                  - name: Bota
                    policy: acceptanceWalker
                    plan:
                      - { phase: walk, steps: [ { do: look, expect: poll } ] }
                """);

            Assert.Contains("unknown expect form 'poll'", Assert.Throws<InvalidOperationException>(() => Store().Load(path)).Message);

            var walk = new WalkerPhase(WalkerPhaseKind.Walk, new[] { new WalkerStep("look", StepExpectation.Poll) }, null, null, null, 1, null, false, 0, 20);
            var built = WithBots("Bota") with { Bots = new[] { new BotSpec("Bota", "acceptanceWalker", new WalkerPlan(new[] { walk })) } };

            var ex = Assert.Throws<InvalidOperationException>(() => Store().Validate(built));
            Assert.Contains("bots[0].plan[0].steps[0].expect: 'poll' is generated by the walker", ex.Message);
        }

        // ── recoverFromDeath (P4, P6) ──

        private static string Recovering(string flag) => """
            schemaVersion: 1
            name: recovering
            seed: 1
            maxTicks: 10
            bots:
              - name: Bota
                policy: acceptanceWalker
                FLAG
                plan:
                  - phase: onboard
                    steps:
                      - { do: look }
                      - { do: north }
                      - { do: n }
                      - { do: east, expect: moved }
                  - phase: repeat
                    kills: 1
                    maxTicks: 10
                    phases:
                      - phase: walk
                        steps:
                          - { do: up, expect: { movedTo: room.fx.a } }
                          - { do: Down }
            """.Replace("FLAG", flag);

        [Fact]
        public void With_recoverFromDeath_every_movement_step_must_name_its_room_and_all_are_reported()
        {
            var path = Write("recovering.yaml", Recovering("recoverFromDeath: true"));

            var message = Assert.Throws<InvalidOperationException>(() => Store().Load(path)).Message;

            Assert.Contains("bots[0].plan[0].steps[1]: 'north' needs expect: { movedTo: <room id> } because this bot has recoverFromDeath.", message);
            Assert.Contains("bots[0].plan[0].steps[2]: 'n' needs", message);
            Assert.Contains("bots[0].plan[0].steps[3]: 'east' needs", message);
            Assert.Contains("bots[0].plan[1].phases[0].steps[1]: 'Down' needs", message);
            Assert.DoesNotContain("'look'", message);
            Assert.DoesNotContain("'up'", message);
        }

        [Theory]
        [InlineData("")]
        [InlineData("recoverFromDeath: false")]
        public void Without_recoverFromDeath_the_same_steps_load_and_the_switch_is_false(string flag)
        {
            var scenario = Store().Load(Write("plain.yaml", Recovering(flag)));

            Assert.False(scenario.Bots[0].RecoverFromDeath);
        }

        [Fact]
        public void The_switch_parses_and_survives_bot_expansion()
        {
            var store = Store();
            var scenario = store.Load(Write("on.yaml", MinimalScenario() + "    recoverFromDeath: true\n"));

            Assert.True(scenario.Bots[0].RecoverFromDeath);
            Assert.All(store.ExpandBots(scenario, 2).Bots, b => Assert.True(b.RecoverFromDeath));
        }

        [Fact]
        public void A_recover_phase_and_a_poll_expectation_cannot_be_written()
        {
            var path = Write("generated.yaml", MinimalScenario() +
                "    plan:\n      - phase: recover\n      - phase: walk\n        steps:\n          - { do: look, expect: poll }\n");

            var message = Assert.Throws<InvalidOperationException>(() => Store().Load(path)).Message;

            Assert.Contains("bots[0].plan[0]: a recover phase is generated by the walker", message);
            Assert.Contains("unknown expect form 'poll'", message);
        }

        [Fact]
        public void Validate_refuses_a_recover_phase_a_poll_and_an_unnamed_move_together()
        {
            var recover = new WalkerPhase(WalkerPhaseKind.Recover, Array.Empty<WalkerStep>(), null, null, null, 0, null, false, 0, 10);
            var walk = recover with
            {
                Kind = WalkerPhaseKind.Walk,
                Steps = new[] { new WalkerStep("look", StepExpectation.Poll), new WalkerStep("w", StepExpectation.Succeeded) },
            };
            var scenario = WithBots("Bota") with
            {
                Bots = new[] { new BotSpec("Bota", "acceptanceWalker", new WalkerPlan(new[] { walk, recover })) { RecoverFromDeath = true } },
            };

            var message = Assert.Throws<InvalidOperationException>(() => Store().Validate(scenario)).Message;

            Assert.Contains("a recover phase is generated", message);
            Assert.Contains("'poll' is generated", message);
            Assert.Contains("'w' needs expect", message);
        }

        // ── ExpandBots (P18) ──

        private static PlaytestScenario WithBots(params string[] names) =>
            new(1, "expand", null, null, 1, 10, Array.Empty<AcceptanceCriterion>(), Array.Empty<string>(),
                names.Select(n => new BotSpec(n, "acceptanceWalker", null)).ToList());

        [Fact]
        public void One_copy_leaves_the_scenario_unchanged()
        {
            var scenario = WithBots("Bota");

            Assert.Same(scenario, Store().ExpandBots(scenario, 1));
        }

        [Fact]
        public void Three_copies_are_named_with_letter_suffixes_and_keep_the_base_name()
        {
            var expanded = Store().ExpandBots(WithBots("Bota", "Botb"), 3);

            Assert.Equal(new[] { "BotaA", "BotaB", "BotaC", "BotbA", "BotbB", "BotbC" }, expanded.Bots.Select(b => b.Name));
            Assert.Equal(new[] { "Bota", "Bota", "Bota", "Botb", "Botb", "Botb" }, expanded.Bots.Select(b => b.BaseName));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(27)]
        public void A_copy_count_outside_one_to_twenty_six_is_an_error(int copies)
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Store().ExpandBots(WithBots("Bota"), copies));

            Assert.Contains("--bots must be 1–26", ex.Message);
        }

        [Fact]
        public void A_sixteen_letter_base_name_cannot_take_a_suffix()
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Store().ExpandBots(WithBots("Abcdefghijklmnop"), 2));

            Assert.Contains("AbcdefghijklmnopA", ex.Message);
        }

        [Fact]
        public void An_expanded_name_that_duplicates_another_bots_copy_is_an_error_comparing_case_insensitively()
        {
            // Load already refuses two bases that differ only by case; ExpandBots still guards its own output.
            var ex = Assert.Throws<InvalidOperationException>(() => Store().ExpandBots(WithBots("Bota", "BOTA"), 2));

            Assert.Contains("duplicates", ex.Message);
        }

        private static string MinimalScenario(string extra = "") =>
            "schemaVersion: 1\nname: minimal\nseed: 7\nmaxTicks: 10\n" + extra +
            "bots:\n  - name: Bota\n    policy: acceptanceWalker\n";
    }
}
