using System.Collections.Generic;
using System.Linq;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Account.Components;
using Hedron.Core.Modules.Aspects;
using Hedron.Core.Modules.Aspects.Systems;
using Hedron.Core.Modules.Attributes.Systems;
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
        private readonly IRandom _random;

        public CombatSystem(
            EntityService entityService,
            IStatSystem statSystem,
            IAttributeSystem attributeSystem,
            IAspectSystem aspectSystem,
            IRandom random)
        {
            _entityService = entityService;
            _statSystem = statSystem;
            _attributeSystem = attributeSystem;
            _aspectSystem = aspectSystem;
            _random = random;
        }

        public bool CanBeAttacked(uint targetEntityId)
        {
            // Untargetable flag → cannot be attacked; missing component or None → attackable.
            if (_entityService.TryGet<ECS.Components.ProtectionComponent>(targetEntityId, out var protection))
                return !protection.Flags.HasFlag(ECS.Components.ProtectionFlags.Untargetable);
            return true;
        }

        public void StartCombat(uint attackerEntityId, uint defenderEntityId)
        {
            _entityService.AddComponent(attackerEntityId, new CombatStateComponent { OpponentEntityId = defenderEntityId });
            _entityService.AddComponent(defenderEntityId, new CombatStateComponent { OpponentEntityId = attackerEntityId });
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

        public CombatRoundResult ExecuteRound(uint attackerEntityId, uint defenderEntityId)
        {
            var roll = _random.Next(1, CombatConstants.HitDieSides + 1) + _statSystem.Get(attackerEntityId, ScoreId.Body) / 2;
            var defenseThreshold = CombatConstants.HitThresholdBase + _statSystem.Get(defenderEntityId, ScoreId.Defense);
            var hit = roll >= defenseThreshold;

            if (!hit)
            {
                return new CombatRoundResult(
                    attackerEntityId,
                    defenderEntityId,
                    DamageDealt: 0,
                    AttackerHit: false,
                    Outcome: CombatRoundOutcome.Miss,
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
                AspectComposition: composition.IsEmpty ? null : composition);
        }
    }
}
