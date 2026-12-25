using System.Linq;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Abilities.Systems;
using Hedron.Core.Modules.Combat;
using Hedron.Core.Modules.Stats;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>One completed 1v1 run's outcome — the reduce step's input.</summary>
    public sealed record RunRecord(
        int RunIndex,
        /// <summary>0 = side A won, 1 = side B won, <see langword="null"/> = draw/timeout.</summary>
        int? WinnerSide,
        int Ticks,
        int SideADamageDealt,
        int SideBDamageDealt);

    /// <summary>
    /// Drives one 1v1 combat run to completion: a synthetic heartbeat that calls system methods
    /// directly — no bus, no handlers (INV-5). The fight starts once, and each round is: plan the
    /// exchange (which tosses the strike order); ability phase (each living combatant's policy may use
    /// one ability); effects and cooldowns advance by the round length; the exchange's strikes; regen;
    /// pool reconcile. An ability comes on top of the swing, as live. Pairing, order and stopping
    /// belong to <c>ICombatSystem</c>, so a simulated fight follows the live round. Holds only
    /// immutable configuration, so reuse across runs is safe.
    /// </summary>
    public sealed class CombatScenarioExecutor
    {
        private readonly System.TimeSpan _roundLength;
        private readonly IAbilityRegistry _abilityRegistry;

        /// <param name="roundLength">How far one round advances effects and cooldowns.</param>
        /// <param name="abilityRegistry">The registry the sandbox worlds are built over.</param>
        /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="roundLength"/> is not positive.</exception>
        public CombatScenarioExecutor(System.TimeSpan roundLength, IAbilityRegistry abilityRegistry)
        {
            if (roundLength <= System.TimeSpan.Zero)
                throw new System.ArgumentOutOfRangeException(nameof(roundLength), roundLength, "The round length must be positive.");

            _roundLength = roundLength;
            _abilityRegistry = abilityRegistry;
        }

        /// <exception cref="System.InvalidOperationException">The fight cannot start.</exception>
        public RunRecord ExecuteRun(
            SandboxWorld world,
            uint entityA,
            uint entityB,
            ISimCombatantPolicy policyA,
            ISimCombatantPolicy policyB,
            int maxTicksPerRun,
            int runIndex)
        {
            if (!world.Combat.TryStartCombat(entityA, entityB, out var failReason))
                throw new System.InvalidOperationException(
                    $"Combat between entities {entityA} and {entityB} could not start: {failReason}");

            var damageA = 0;
            var damageB = 0;
            int? winnerSide = null;
            var ticksElapsed = 0;

            for (var tick = 0; tick < maxTicksPerRun; tick++)
            {
                ticksElapsed = tick + 1;

                // 1. Plan the round: one mutual exchange, its strike order decided before anything acts.
                var exchange = world.Combat.PlanExchanges().Single();
                var order = exchange.FirstStrikerId == entityA
                    ? new[] { (Self: entityA, Opponent: entityB, Policy: policyA, IsSideA: true),
                               (Self: entityB, Opponent: entityA, Policy: policyB, IsSideA: false) }
                    : new[] { (Self: entityB, Opponent: entityA, Policy: policyB, IsSideA: false),
                               (Self: entityA, Opponent: entityB, Policy: policyA, IsSideA: true) };

                // 2. Ability phase — before timers advance and before either swing.
                foreach (var (selfId, opponentId, policy, isSideA) in order)
                {
                    if (EitherIsDown(world, selfId, opponentId))
                        break;

                    if (policy.ChooseAction(world, selfId, opponentId, tick) is not SimAction.UseAbility useAbility)
                        continue;

                    if (UseAbility(world, selfId, opponentId, useAbility.AbilityId) is { } strike)
                    {
                        if (isSideA) damageA += strike.DamageDealt; else damageB += strike.DamageDealt;
                        if (strike.Outcome == CombatRoundOutcome.MobDied)
                        {
                            winnerSide = isSideA ? 0 : 1;
                            break;
                        }
                    }
                }

                if (winnerSide.HasValue)
                    break;

                // 3. Advance effects — due periodics + expiry (no EffectExpiredEvent: no bus).
                var tickResult = world.Effects.AdvanceTick(_roundLength);
                foreach (var application in tickResult.DueApplications)
                    ApplyPeriodicMagnitude(world, application.EntityId, application.Effect.Params.TargetScore, application.Magnitude);

                var aDown = world.Stats.GetCurrentHp(entityA) <= 0;
                var bDown = world.Stats.GetCurrentHp(entityB) <= 0;
                if (aDown || bDown)
                {
                    winnerSide = aDown && bDown ? null : (aDown ? 1 : 0);
                    break;
                }

                // 4. Advance ability cooldowns.
                world.Abilities.AdvanceCooldowns(_roundLength);

                // 5. The exchange's strikes.
                foreach (var swing in world.Combat.ResolveExchange(exchange))
                {
                    var isSideA = swing.AttackerEntityId == entityA;
                    if (isSideA) damageA += swing.DamageDealt; else damageB += swing.DamageDealt;
                    if (swing.Outcome == CombatRoundOutcome.MobDied)
                        winnerSide = isSideA ? 0 : 1;
                }

                if (winnerSide.HasValue)
                    break;

                // 6. Baseline regeneration, as live: it skips fighters in combat.
                world.Regeneration.ApplyTickRegen(tick);

                // 7. Pool reconcile (mirrors the live PoolReconcileTickHandler): write any pool
                // current above its effective cap back down — e.g. after a +Max buff expired in step 3.
                // Draws no IRandom values, so run determinism is unchanged.
                world.Attributes.ReconcileAllPools();
            }

            return new RunRecord(runIndex, winnerSide, ticksElapsed, damageA, damageB);
        }

        private static bool EitherIsDown(SandboxWorld world, uint selfId, uint opponentId) =>
            world.Stats.GetCurrentHp(selfId) <= 0 || world.Stats.GetCurrentHp(opponentId) <= 0;

        /// <summary>
        /// Activates an ability, mirroring <c>AbilityInvocationPipeline</c> minus every bus publish.
        /// Returns the strike for an offensive ability; <see langword="null"/> for a buff or heal, and
        /// for a failed activation, which spends nothing.
        /// </summary>
        private CombatRoundResult? UseAbility(SandboxWorld world, uint selfId, uint opponentId, string abilityId)
        {
            var target = world.Abilities.GetFixedTarget(selfId, abilityId) ?? opponentId;
            var isOffensive = world.Abilities.IsOffensive(abilityId);
            var activation = world.Abilities.Activate(selfId, abilityId, target, resolveOffensiveExternally: isOffensive);

            if (activation.Outcome != AbilityActivationOutcome.Activated || !isOffensive || !activation.OffensivePower.HasValue)
                return null;

            var aspect = _abilityRegistry.TryGet(abilityId, out var definition) ? definition.Aspect : null;
            return world.Combat.ResolveAbilityStrike(selfId, target, activation.OffensivePower.Value, aspect);
        }

        private static void ApplyPeriodicMagnitude(SandboxWorld world, uint entityId, ScoreId targetScore, int magnitude)
        {
            if (PoolScores.TryGetPool(targetScore, out var pool))
                world.Attributes.SetCurrent(entityId, pool, world.Attributes.GetCurrent(entityId, pool) + magnitude);
        }
    }
}
