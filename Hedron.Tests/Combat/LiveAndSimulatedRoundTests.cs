using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Handlers;
using Hedron.Core.Modules.Death.Systems;
using Hedron.Core.Modules.Regeneration.Handlers;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Hedron.Tests.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hedron.Tests.Combat
{
    /// <summary>
    /// Tier 3 — a melee-only fight goes the same way through the live tick handlers and the
    /// simulator. Testing each side only against itself hides drift between them, so the two are
    /// compared directly.
    /// </summary>
    public sealed class LiveAndSimulatedRoundTests
    {
        private const int MaxTicks = 100;

        private sealed class RecordedRandom : IRandom
        {
            private readonly IRandom _inner;
            public List<(int Min, int Max, int Value)> Draws { get; } = new();

            public RecordedRandom(int seed) => _inner = new FakeRandom(seed);

            public int Next(int maxExclusive) => Next(0, maxExclusive);

            public int Next(int minInclusive, int maxExclusive)
            {
                var value = _inner.Next(minInclusive, maxExclusive);
                Draws.Add((minInclusive, maxExclusive, value));
                return value;
            }

            public double NextDouble() => _inner.NextDouble();
        }

        private sealed class MobsOnlyDeathSystem : IDeathSystem
        {
            public DeathTransition OnHpChanged(uint entityId, int previousHp, int newHp) => DeathTransition.None;
            public void Respawn(uint entityId) { }
            public bool SetRespawn(uint entityId, string roomBlueprintId, out string? failReason)
            {
                failReason = null;
                return true;
            }
        }

        private static uint NewFighter(SandboxWorld world, int body, int hp)
        {
            var id = world.EntityService.CreateEntity().Id;
            world.EntityService.AddComponent(id, new MobDataComponent { Name = "probe" });
            world.EntityService.AddComponent(id, new AttributesComponent { Body = body, Mind = 200, Spirit = 200, Attunement = 200, Level = 1 });
            world.EntityService.AddComponent(id, new PoolsComponent { MaxHp = hp, CurrentHp = hp });
            world.EntityService.AddComponent(id, new LocationComponent { RoomEntityId = world.ArenaRoomEntityId });
            return id;
        }

        private static async Task<RunRecord> FightLiveAsync(SandboxWorld world, uint a, uint b)
        {
            var bus = new RecordingEventBus(dispatch: true);
            bus.Subscribe<HeartbeatTickEvent>(new CombatTickHandler(
                world.EntityService, world.Combat, world.EntityState, new MobsOnlyDeathSystem(), bus,
                NullLogger<CombatTickHandler>.Instance));
            bus.Subscribe<HeartbeatTickEvent>(new RegenerationTickHandler(world.Regeneration));
            bus.Subscribe<CombatEndedEvent>(new CombatMobDeathHandler(
                world.EntityService, world.EntityState, world.Combat, bus));

            Assert.True(world.Combat.TryStartCombat(a, b, out _));

            var ticks = 0;
            CombatEndedEvent? ended = null;
            while (ended is null && ticks < MaxTicks)
            {
                await bus.PublishAsync(Ticks.At(ticks++));
                ended = bus.Published.OfType<CombatEndedEvent>().SingleOrDefault();
            }

            int DamageBy(uint id) => bus.Published.OfType<CombatRoundEvent>()
                .Where(e => e.Result.AttackerEntityId == id)
                .Sum(e => e.Result.DamageDealt);

            int? winnerSide = ended is null ? null : ended.AttackerEntityId == a ? 0 : 1;
            return new RunRecord(0, winnerSide, ticks, DamageBy(a), DamageBy(b));
        }

        [Theory]
        [InlineData(7)]
        [InlineData(42)]
        [InlineData(2026)]
        public async Task The_same_fighters_and_seed_fight_the_same_way(int seed)
        {
            var simulatedRandom = new RecordedRandom(seed);
            var simulatedWorld = SimulationTestFixtures.NewSandboxWorld(simulatedRandom);
            var simulated = SimulationTestFixtures.NewExecutor().ExecuteRun(
                simulatedWorld,
                NewFighter(simulatedWorld, body: 200, hp: 600),
                NewFighter(simulatedWorld, body: 240, hp: 550),
                new MeleeOnlyPolicy(), new MeleeOnlyPolicy(), MaxTicks, runIndex: 0);

            var liveRandom = new RecordedRandom(seed);
            var liveWorld = SimulationTestFixtures.NewSandboxWorld(liveRandom);
            var live = await FightLiveAsync(
                liveWorld,
                NewFighter(liveWorld, body: 200, hp: 600),
                NewFighter(liveWorld, body: 240, hp: 550));

            Assert.NotNull(simulated.WinnerSide);
            Assert.True(simulated.Ticks > 3, "too short a fight to span a regeneration tick");
            Assert.Equal(simulatedRandom.Draws, liveRandom.Draws);
            Assert.Equal(simulated, live);
        }
    }
}
