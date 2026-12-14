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
            Path.Combine(TestComposition.FindRepositoryRoot(), "content", "dev-world", "playtest", "hub-smoke.yaml");

        [Fact]
        public void Committed_hub_smoke_loads_to_the_expected_model()
        {
            var scenario = Store().Load(HubSmokePath);

            Assert.Equal(1, scenario.SchemaVersion);
            Assert.Equal("dev-world-hub-smoke", scenario.Name);
            Assert.Equal(Path.Combine(TestComposition.FindRepositoryRoot(), "content", "dev-world"), scenario.World);
            Assert.Null(scenario.Standards);
            Assert.Equal(1, scenario.Seed);
            Assert.Equal(200, scenario.MaxTicks);
            Assert.Equal(new[] { AcceptanceCriterion.A1, AcceptanceCriterion.A2, AcceptanceCriterion.A5 }, scenario.Criteria);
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
            Assert.Equal(("mob.b1.rat", 1, 0, 1, 120), (hunt.Target, hunt.Kills, hunt.Tier!.Value, hunt.Band!.Value, hunt.MaxTicks));
            Assert.Equal("item.b1.old_bone", phases[3].Item);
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
                    "item.b1.old_bone", "mob.b1.rat",
                    "room.b1.entrance", "room.b1.northwest",
                    "room.hub.gate", "room.hub.general_store", "room.hub.market_lane",
                    "room.hub.north", "room.hub.outfitting_lane", "room.hub.training_yard",
                },
                ids);
        }

        private static string MinimalScenario(string extra = "") =>
            "schemaVersion: 1\nname: minimal\nseed: 7\nmaxTicks: 10\n" + extra +
            "bots:\n  - name: Bota\n    policy: acceptanceWalker\n";
    }
}
