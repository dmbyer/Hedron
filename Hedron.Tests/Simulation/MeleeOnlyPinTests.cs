using System.Collections.Generic;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems.Statistics;
using Hedron.Tests.Harness;
using Xunit;
using Draw = Hedron.Tests.Harness.CountingRandom.Draw;

namespace Hedron.Tests.Simulation
{
    /// <summary>
    /// Tier 3 — pins what a fight in which no policy picks an ability does: the draws it makes and
    /// the report it produces (sim-ability-fidelity P8). The literals were captured from the executor
    /// as it stood before that slice. A failure means a melee-only result moved; do not re-capture.
    /// </summary>
    public sealed class MeleeOnlyPinTests
    {
        private const int Hits = 400;
        private const int Misses = 1;

        private static uint NewMobCombatant(SandboxWorld world, int body)
        {
            var entity = world.EntityService.CreateEntity();
            world.EntityService.AddComponent(entity.Id, new MobDataComponent { Name = "probe" });
            world.EntityService.AddComponent(entity.Id, new AttributesComponent { Body = body, Mind = 200, Spirit = 200, Attunement = 200, Level = 1 });
            world.EntityService.AddComponent(entity.Id, new PoolsComponent { MaxHp = 100_000, CurrentHp = 100_000 });
            return entity.Id;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Melee_only_round_makes_the_same_draws(bool cooldownFirstWithEmptyKit)
        {
            var random = new CountingRandom(new[]
            {
                0, Hits, 25, Misses,        // round 1: A first
                1, Hits, 30, Hits, 22,      // round 2: B first
                0, Misses, Misses,          // round 3
                1, Misses, Hits, 40,        // round 4
                0, Hits, 20, Hits, 60,      // round 5
                1, Hits, 33, Misses,        // round 6
            });
            var world = SimulationTestFixtures.NewSandboxWorld(random);
            var a = NewMobCombatant(world, body: 40);   // AttackPower 20 — damage bound 41
            var b = NewMobCombatant(world, body: 80);   // AttackPower 40 — damage bound 61
            var policy = cooldownFirstWithEmptyKit
                ? SimulationTestFixtures.NewCooldownFirstPolicy()
                : new MeleeOnlyPolicy();

            var record = SimulationTestFixtures.NewExecutor()
                .ExecuteRun(world, a, b, policy, policy, maxTicksPerRun: 6, runIndex: 0);

            var initiative = new Draw("Next", 0, 2);
            var hitRoll = new Draw("Next", 1, 401);
            var damageOfA = new Draw("Next", 20, 41);
            var damageOfB = new Draw("Next", 20, 61);

            Assert.Equal(new List<Draw>
            {
                initiative, hitRoll, damageOfA, hitRoll,
                initiative, hitRoll, damageOfB, hitRoll, damageOfA,
                initiative, hitRoll, hitRoll,
                initiative, hitRoll, hitRoll, damageOfA,
                initiative, hitRoll, damageOfA, hitRoll, damageOfB,
                initiative, hitRoll, damageOfB, hitRoll,
            }, random.Draws);
            Assert.Equal(new RunRecord(0, null, 6, 25 + 22 + 40 + 20, 30 + 60 + 33), record);
        }

        private static InlineStatBlock Fighter(int body, int attackPower, int hp) => new(
            new Dictionary<ScoreId, int>
            {
                [ScoreId.Body] = body,
                [ScoreId.AttackPower] = attackPower,
                [ScoreId.HpMax] = hp,
            },
            new List<string>());

        private static ScenarioDefinition Scenario(string name, CombatantSpec a, CombatantSpec b) => new(
            ScenarioKind.Combat, name, Seed: 1234, Iterations: 400, MaxTicksPerRun: 14,
            new[] { new ScenarioSide(new[] { a }), new ScenarioSide(new[] { b }) });

        [Fact]
        public void Melee_only_report_is_pinned()
        {
            var catalog = new SimulationTestFixtures.InMemoryContentCatalog().Add(new MobTemplate("mob.pin.bruiser")
            {
                Name = "a bruiser",
                Body = 240,
                MaxHp = 550,
            });
            var runner = SimulationTestFixtures.NewRunner(new FakeClock(), catalog: catalog);

            var inline = runner.Run(Scenario(
                "pin-inline",
                new CombatantSpec(CombatantSourceKind.Inline, "melee-only", Inline: Fighter(200, 110, 600)),
                new CombatantSpec(CombatantSourceKind.Inline, "melee-only", Inline: Fighter(200, 100, 600))));
            var mob = runner.Run(Scenario(
                "pin-mob",
                new CombatantSpec(CombatantSourceKind.Inline, "cooldown-first", Inline: Fighter(200, 130, 600)),
                new CombatantSpec(CombatantSourceKind.MobTemplate, "cooldown-first", MobBlueprintId: "mob.pin.bruiser")));

            AssertPinned(
                inline, sideAWins: 162, sideBWins: 130, draws: 108,
                ticks: new DistributionStats(12.155, 12.5, 10, 14, 6, 14),
                damageA: new DistributionStats(605.635, 643.5, 428.70000000000005, 733.1, 214, 787),
                damageB: new DistributionStats(566.16, 601, 360.9, 723.1, 72, 789));
            AssertPinned(
                mob, sideAWins: 201, sideBWins: 178, draws: 21,
                ticks: new DistributionStats(10.235, 10, 7, 13, 5, 14),
                damageA: new DistributionStats(549.5925, 597.5, 346.9, 683, 94, 751),
                damageB: new DistributionStats(584.52, 639.5, 358.8, 734.1, 0, 807));
        }

        private static void AssertPinned(
            SimulationReport report, int sideAWins, int sideBWins, int draws,
            DistributionStats ticks, DistributionStats damageA, DistributionStats damageB)
        {
            Assert.Equal(
                (sideAWins, sideBWins, draws, ticks, damageA, damageB),
                (report.SideAWins, report.SideBWins, report.Draws,
                    report.TicksToKill, report.SideADamageDealt, report.SideBDamageDealt));
        }
    }
}
