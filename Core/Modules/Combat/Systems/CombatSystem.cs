using System.Collections.Generic;
using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Account.Components;
using Hedron.Core.Modules.Aspects;
using Hedron.Core.Modules.Aspects.Systems;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.Stats.Systems;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Combat.Systems
{
    public sealed class CombatSystem : ICombatSystem
    {
        private readonly EntityService _entityService;
        private readonly IStatSystem _statSystem;
        private readonly IAttributeSystem _attributeSystem;
        private readonly IAspectSystem _aspectSystem;
        private readonly IEntityStateService _entityStateService;
        private readonly IRandom _random;

        public CombatSystem(
            EntityService entityService,
            IStatSystem statSystem,
            IAttributeSystem attributeSystem,
            IAspectSystem aspectSystem,
            IEntityStateService entityStateService,
            IRandom random)
        {
            _entityService = entityService;
            _statSystem = statSystem;
            _attributeSystem = attributeSystem;
            _aspectSystem = aspectSystem;
            _entityStateService = entityStateService;
            _random = random;
        }

        public bool CanBeAttacked(uint targetEntityId)
        {
            // Untargetable flag → cannot be attacked; missing component or None → attackable.
            if (_entityService.TryGet<ECS.Components.ProtectionComponent>(targetEntityId, out var protection))
                return !protection.Flags.HasFlag(ECS.Components.ProtectionFlags.Untargetable);
            return true;
        }

        public bool TryStartCombat(uint attackerEntityId, uint defenderEntityId, out string? failReason)
        {
            // Both checked before either enters, so a refusal leaves a resting attacker resting.
            if (!_entityStateService.CanEnterState(attackerEntityId, EntityStateFlags.InCombat, out failReason))
                return false;

            if (!_entityStateService.CanEnterState(defenderEntityId, EntityStateFlags.InCombat, out _))
            {
                // The target's own reason is worded for the target, not for the player reading it.
                failReason = "You can't do that right now.";
                return false;
            }

            _entityStateService.TryEnterState(attackerEntityId, EntityStateFlags.InCombat, out _);
            _entityStateService.TryEnterState(defenderEntityId, EntityStateFlags.InCombat, out _);
            _entityService.AddComponent(attackerEntityId, new CombatStateComponent { OpponentEntityId = defenderEntityId });
            _entityService.AddComponent(defenderEntityId, new CombatStateComponent { OpponentEntityId = attackerEntityId });
            return true;
        }

        public IReadOnlyList<CombatExchange> PlanExchanges()
        {
            // Planned from a snapshot, before any strike, so a pairing re-pointed mid-round cannot
            // give anyone a second swing.
            var combatants = _entityService.GetAllComponents<CombatStateComponent>().ToList();
            var opponents = combatants.ToDictionary(c => c.EntityId, c => c.Component.OpponentEntityId);
            var exchanges = new List<CombatExchange>(combatants.Count);

            foreach (var (entityId, state) in combatants)
            {
                var opponentId = state.OpponentEntityId;
                if (!opponents.TryGetValue(opponentId, out var named) || named != entityId)
                {
                    exchanges.Add(new CombatExchange(entityId, opponentId, Mutual: false));
                    continue;
                }

                // Lists a mutual pair once; the ids have no say in who opens.
                if (entityId < opponentId)
                    exchanges.Add(DecideStrikeOrder(entityId, opponentId));
            }

            return exchanges;
        }

        /// <summary>An even toss. A rule that favors a side belongs here.</summary>
        private CombatExchange DecideStrikeOrder(uint lowerId, uint higherId) =>
            _random.Next(2) == 0
                ? new CombatExchange(lowerId, higherId, Mutual: true)
                : new CombatExchange(higherId, lowerId, Mutual: true);

        public IReadOnlyList<CombatRoundResult> ResolveExchange(CombatExchange exchange)
        {
            var opening = ResolveMeleeStrike(exchange.FirstStrikerId, exchange.SecondStrikerId);
            if (!exchange.Mutual || opening.EndsFight)
                return new[] { opening };

            return new[] { opening, ResolveMeleeStrike(exchange.SecondStrikerId, exchange.FirstStrikerId) };
        }

        public void EndCombat(uint attackerEntityId, uint defenderEntityId)
        {
            _entityService.RemoveComponent<CombatStateComponent>(attackerEntityId);
            _entityService.RemoveComponent<CombatStateComponent>(defenderEntityId);
        }

        public void Disengage(uint fighterEntityId)
        {
            if (!_entityService.TryGet<CombatStateComponent>(fighterEntityId, out var leaving))
                return;

            var opponentId = leaving.OpponentEntityId;
            if (!_entityService.TryGet<CombatStateComponent>(opponentId, out var opponent)
                || opponent.OpponentEntityId != fighterEntityId)
            {
                _entityService.RemoveComponent<CombatStateComponent>(fighterEntityId);
                return;
            }

            // Chosen before any write, so a failed enumeration leaves the fight as it was.
            // A fighter beside the opponent comes first; the id keeps the choice deterministic.
            var next = _entityService.GetAllComponents<CombatStateComponent>()
                .Where(c => c.EntityId != fighterEntityId && c.Component.OpponentEntityId == opponentId)
                .Select(c => c.EntityId)
                .OrderByDescending(id => SharesRoom(id, opponentId))
                .ThenBy(id => id)
                .FirstOrDefault();

            _entityService.RemoveComponent<CombatStateComponent>(fighterEntityId);

            // Id 0 is never allocated: no fighter remains.
            if (next == 0)
                _entityService.RemoveComponent<CombatStateComponent>(opponentId);
            else
                opponent.OpponentEntityId = next;
        }

        private bool SharesRoom(uint firstEntityId, uint secondEntityId) =>
            _entityService.TryGet<LocationComponent>(firstEntityId, out var first)
            && _entityService.TryGet<LocationComponent>(secondEntityId, out var second)
            && first.RoomEntityId == second.RoomEntityId;

        public IReadOnlyList<uint> DisengageAll(uint opponentEntityId)
        {
            var fighters = _entityService.GetAllComponents<CombatStateComponent>()
                .Where(c => c.Component.OpponentEntityId == opponentEntityId)
                .Select(c => c.EntityId)
                .ToList();

            foreach (var fighterId in fighters)
                _entityService.RemoveComponent<CombatStateComponent>(fighterId);

            return fighters;
        }

        public CombatRoundResult ResolveMeleeStrike(uint attackerEntityId, uint defenderEntityId)
        {
            var roll = _random.Next(1, CombatConstants.HitDieSides + 1) + _statSystem.Get(attackerEntityId, ScoreId.Body) / 2;
            var defenseThreshold = CombatConstants.HitThresholdBase + _statSystem.Get(defenderEntityId, ScoreId.Defense);
            var hit = roll >= defenseThreshold;

            if (!hit)
            {
                var unchangedHp = _statSystem.GetCurrentHp(defenderEntityId);
                return new CombatRoundResult(
                    attackerEntityId,
                    defenderEntityId,
                    DamageDealt: 0,
                    AttackerHit: false,
                    Outcome: CombatRoundOutcome.Miss,
                    DefenderHpBefore: unchangedHp,
                    DefenderHpAfter: unchangedHp,
                    AspectComposition: null);
            }

            var attackPower = _statSystem.Get(attackerEntityId, ScoreId.AttackPower);
            var rawDamage = _random.Next(CombatConstants.DamageRollMin, attackPower + CombatConstants.DamageRollMin + 1);

            // Composition source for melee: the attacker's entity affinity (empty = untyped).
            var composition = _aspectSystem.Affinity(attackerEntityId);
            var damage = _aspectSystem.Resolve(rawDamage, composition, attackerEntityId, defenderEntityId);

            return ApplyDamageAndBuildResult(attackerEntityId, defenderEntityId, damage, composition);
        }

        public CombatRoundResult ResolveAbilityStrike(
            uint attackerEntityId,
            uint defenderEntityId,
            int basePower,
            AspectComposition? composition = null)
        {
            // Ability strikes always land — no hit/miss roll.
            var rawDamage = System.Math.Max(
                CombatConstants.AbilityStrikeMinDamage,
                _random.Next(CombatConstants.DamageRollMin, basePower + CombatConstants.DamageRollMin + 1)
                    - _statSystem.Get(defenderEntityId, ScoreId.Defense));

            var comp = composition ?? AspectComposition.Empty;
            var damage = _aspectSystem.Resolve(rawDamage, comp, attackerEntityId, defenderEntityId);

            return ApplyDamageAndBuildResult(attackerEntityId, defenderEntityId, damage, comp);
        }

        private CombatRoundResult ApplyDamageAndBuildResult(
            uint attackerEntityId,
            uint defenderEntityId,
            int damage,
            AspectComposition composition)
        {
            var currentHp = _statSystem.GetCurrentHp(defenderEntityId);
            _attributeSystem.SetCurrentHp(defenderEntityId, currentHp - damage);

            var hpAfter = _statSystem.GetCurrentHp(defenderEntityId);
            CombatRoundOutcome outcome;

            if (hpAfter <= 0 && _entityService.HasComponent<MobDataComponent>(defenderEntityId))
                outcome = CombatRoundOutcome.MobDied;
            else if (hpAfter <= 0 && _entityService.HasComponent<CharacterComponent>(defenderEntityId))
                outcome = CombatRoundOutcome.PlayerIncapacitated;
            else
                outcome = CombatRoundOutcome.Hit;

            return new CombatRoundResult(
                attackerEntityId,
                defenderEntityId,
                DamageDealt: damage,
                AttackerHit: true,
                Outcome: outcome,
                DefenderHpBefore: currentHp,
                DefenderHpAfter: hpAfter,
                AspectComposition: composition.IsEmpty ? null : composition);
        }
    }
}
