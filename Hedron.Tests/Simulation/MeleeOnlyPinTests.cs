using System.Collections.Generic;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Tests.Harness;
using Xunit;
using Draw = Hedron.Tests.Harness.CountingRandom.Draw;

namespace Hedron.Tests.Simulation
{
    /// <summary>
    /// Tier 3 — pins the draws of a fight in which no policy picks an ability (sim-ability-fidelity
    /// P8). A failure means a melee-only result moved; do not re-capture.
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
    }
}
