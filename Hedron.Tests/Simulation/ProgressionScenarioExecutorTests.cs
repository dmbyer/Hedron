using System.Linq;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>
    /// Tier 1 — <see cref="ProgressionScenarioExecutor"/> single-run kill-event loop
    /// (Postconditions 4, 8; Design notes "analytical kill-events over the real IProgressionSystem").
    /// </summary>
    public sealed class ProgressionScenarioExecutorTests
    {
        private static SandboxWorld NewWorld(IRandom random)
        {
            var factory = new SandboxWorldFactory(
                new AbilityRegistry(), new EffectRegistry(),
                new PowerBudgetSystem(PowerBudgetTunables.Default), Options.Create(new DeathOptions()));
            return factory.Create(random);
        }

        private static uint NewCombatant(SandboxWorld world, int body, int mind = 200, int spirit = 200, int attunement = 200, int hp = 20000)
        {
            var entity = world.EntityService.CreateEntity();
            world.EntityService.AddComponent(entity.Id, new MobDataComponent { Name = "probe" });
            world.EntityService.AddComponent(entity.Id, new AttributesComponent { Body = body, Mind = mind, Spirit = spirit, Attunement = attunement, Level = 1 });
            world.EntityService.AddComponent(entity.Id, new PoolsComponent { MaxHp = hp, CurrentHp = hp });
            return entity.Id;
        }

        [Fact]
        public void ExecuteRun_KillsToFirstImprovement_MatchesHandComputedThresholdMath()
        {
            // Equal power on both sides -> anti-grind scale = 1.0 -> Body award = the raw roll,
            // 10 every kill. ThresholdBase 100 / 10 per kill = 10 kills to the first crossing.
            var random = new FakeRandom(Enumerable.Repeat(10, 40).ToArray());
            var world = NewWorld(random);
            var subject = NewCombatant(world, body: 400);
            var victim = NewCombatant(world, body: 400);
            var settings = new ProgressionSettings(ScoreId.Body, TargetImprovements: 1, MaxKillsPerRun: 20);

            var record = new ProgressionScenarioExecutor().ExecuteRun(world, subject, victim, settings, runIndex: 0);

            Assert.True(record.ReachedTarget);
            Assert.Equal(10, record.Kills);
            Assert.Equal(new[] { 10 }, record.MilestoneKills);
        }

        [Fact]
        public void ExecuteRun_MultipleMilestones_RecordsKillCountPerCrossing()
        {
            // Threshold(0) = 100, Threshold(1) = 250. +10/kill: crosses at kill 10 (xp=100) and
            // kill 25 (xp=250).
            var random = new FakeRandom(Enumerable.Repeat(10, 60).ToArray());
            var world = NewWorld(random);
            var subject = NewCombatant(world, body: 400);
            var victim = NewCombatant(world, body: 400);
            var settings = new ProgressionSettings(ScoreId.Body, TargetImprovements: 2, MaxKillsPerRun: 30);

            var record = new ProgressionScenarioExecutor().ExecuteRun(world, subject, victim, settings, runIndex: 0);

            Assert.True(record.ReachedTarget);
            Assert.Equal(25, record.Kills);
            Assert.Equal(new[] { 10, 25 }, record.MilestoneKills);
        }

        [Fact]
        public void ExecuteRun_CapReachedBeforeTarget_YieldsNotReachedRecordWithNoMilestones()
        {
            // +8/kill (minimum roll), 5 kills = 40 xp -- nowhere near the 100 threshold; the run
            // must stop at the cap rather than loop forever.
            var random = new FakeRandom(Enumerable.Repeat(8, 20).ToArray());
            var world = NewWorld(random);
            var subject = NewCombatant(world, body: 400);
            var victim = NewCombatant(world, body: 400);
            var settings = new ProgressionSettings(ScoreId.Body, TargetImprovements: 1, MaxKillsPerRun: 5);

            var record = new ProgressionScenarioExecutor().ExecuteRun(world, subject, victim, settings, runIndex: 0);

            Assert.False(record.ReachedTarget);
            Assert.Equal(5, record.Kills);
            Assert.Empty(record.MilestoneKills);
        }

        [Fact]
        public void ExecuteRun_VictimBelowAntiGrindFloor_YieldsZeroAwardsAndCapReached()
        {
            // Victim power << killer power (ratio well under AntiGrindFloorRatio 0.25) -> every
            // award rounds to zero -> the run exhausts the cap with no improvement whatsoever.
            // scale <= 0 short-circuits the random draw, so an empty FakeRandom is safe here.
            // The victim's pool is shrunk too: on effective power HpMax is weighted, so a
            // 20000-HP victim would read ~0.5 of the subject, not trivial (relative-power WP-2).
            var random = new FakeRandom();
            var world = NewWorld(random);
            var subject = NewCombatant(world, body: 2000, mind: 2000, spirit: 2000, attunement: 2000);
            var victim = NewCombatant(world, body: 1, mind: 1, spirit: 1, attunement: 1, hp: 1);
            var settings = new ProgressionSettings(ScoreId.Body, TargetImprovements: 1, MaxKillsPerRun: 10);

            var record = new ProgressionScenarioExecutor().ExecuteRun(world, subject, victim, settings, runIndex: 0);

            Assert.False(record.ReachedTarget);
            Assert.Equal(10, record.Kills);
            Assert.Empty(record.MilestoneKills);
            Assert.Equal(0, record.FinalXp[ScoreId.Body]);
            Assert.Equal(0, record.FinalXp[ScoreId.HpMax]);
        }

        [Fact]
        public void ExecuteRun_RegathersTheRatioPerKill_SoALaterKillReflectsTheSubjectsGrownPower()
        {
            // Main flow 10: the executor gathers world.RelativePower.Relate(subject, victim) once
            // PER KILL. Kills 1-9 are peers (ratio 1.0) at base 12 -> 108 XP crosses the first
            // threshold on both tracks at kill 9. From kill 10 the subject's effective power has
            // grown (+Body, +HpMax improvements), so the same base draw of 12 scales below 12.
            // A small character keeps the one improvement visible in the ratio.
            var random = new FakeRandom(Enumerable.Repeat(12, 20).ToArray());
            var world = NewWorld(random);
            var subject = NewCombatant(world, body: 40, mind: 0, spirit: 0, attunement: 0, hp: 40);
            var victim = NewCombatant(world, body: 40, mind: 0, spirit: 0, attunement: 0, hp: 40);
            var settings = new ProgressionSettings(ScoreId.Body, TargetImprovements: 5, MaxKillsPerRun: 10);

            var record = new ProgressionScenarioExecutor().ExecuteRun(world, subject, victim, settings, runIndex: 0);

            Assert.Equal(1, record.FinalImprovements[ScoreId.Body]);
            var grownRatio = world.RelativePower.Relate(subject, victim).Ratio;
            Assert.True(grownRatio < 1.0, $"the subject's improvement must lower the ratio (got {grownRatio})");

            var killTenAward = record.FinalXp[ScoreId.Body] - 9 * 12;
            Assert.Equal((int)System.Math.Round(12 * grownRatio, System.MidpointRounding.AwayFromZero), killTenAward);
            Assert.True(killTenAward < 12, $"kill 10 awarded {killTenAward}, kill 1 awarded 12");
        }

        [Fact]
        public void ExecuteRun_FinalXpAndImprovements_EqualWorldProgressionReads()
        {
            // XP mutation happens only via world.Progression -- the record's final snapshot must
            // agree with a direct read through the same seam (no bypass write anywhere in the loop).
            var random = new FakeRandom(Enumerable.Repeat(10, 40).ToArray());
            var world = NewWorld(random);
            var subject = NewCombatant(world, body: 400);
            var victim = NewCombatant(world, body: 400);
            var settings = new ProgressionSettings(ScoreId.Body, TargetImprovements: 1, MaxKillsPerRun: 20);

            var record = new ProgressionScenarioExecutor().ExecuteRun(world, subject, victim, settings, runIndex: 0);

            foreach (var track in ProgressionConstants.CombatTracks)
            {
                Assert.Equal(world.Progression.GetXp(subject, track), record.FinalXp[track]);
                Assert.Equal(world.Progression.GetImprovementCount(subject, track), record.FinalImprovements[track]);
            }
        }

        [Fact]
        public void ExecuteRun_RunIndex_IsCarriedIntoRecord()
        {
            var random = new FakeRandom(Enumerable.Repeat(10, 40).ToArray());
            var world = NewWorld(random);
            var subject = NewCombatant(world, body: 400);
            var victim = NewCombatant(world, body: 400);
            var settings = new ProgressionSettings(ScoreId.Body, TargetImprovements: 1, MaxKillsPerRun: 20);

            var record = new ProgressionScenarioExecutor().ExecuteRun(world, subject, victim, settings, runIndex: 7);

            Assert.Equal(7, record.RunIndex);
        }
    }
}
