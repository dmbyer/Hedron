using System.Collections.Generic;
using Hedron.Core.Modules.Aspects;

namespace Hedron.Core.Modules.Combat.Systems
{
    /// <summary>
    /// Domain system for combat resolution. Pure: no events, no persistence (INV-5, INV-8).
    /// Computes attack resolution via <c>IStatSystem</c>; applies aspect resolution via
    /// <c>IAspectSystem</c>; mutates HP via <c>IAttributeSystem.SetCurrentHp</c>.
    /// Returns structured <see cref="CombatRoundResult"/> to callers.
    /// Result types live in the parent <c>Combat</c> namespace so events and handlers
    /// can reference them without importing <c>Systems</c>.
    /// </summary>
    public interface ICombatSystem
    {
        /// <summary>
        /// Returns <c>true</c> iff <paramref name="targetEntityId"/> can be attacked —
        /// i.e., it does NOT carry <see cref="Hedron.Core.ECS.Components.ProtectionComponent"/>
        /// with the <see cref="Hedron.Core.ECS.Components.ProtectionFlags.Untargetable"/> flag set.
        /// Returns <c>true</c> when no <c>ProtectionComponent</c> is present (unprotected entities are attackable).
        /// PURE: no events, no state mutation (INV-5, INV-8). Shared query used by ≥2 initiators (INV-19).
        /// </summary>
        bool CanBeAttacked(uint targetEntityId);

        /// <summary>
        /// Puts both fighters in <c>InCombat</c> and pairs them, or returns <c>false</c> with a reason
        /// worded for the attacker and changes nothing. A mob already fighting is re-paired to the
        /// newest attacker.
        /// </summary>
        bool TryStartCombat(uint attackerEntityId, uint defenderEntityId, out string? failReason);

        /// <summary>
        /// The round's exchanges from the current pairings, with each strike order decided: a mutual
        /// pair is one exchange whose opener is tossed, and a fighter whose opponent names someone
        /// else strikes alone.
        /// </summary>
        IReadOnlyList<CombatExchange> PlanExchanges();

        /// <summary>
        /// Applies an exchange's strikes one at a time and returns one result per strike, in order.
        /// No counterattack follows a strike that ends the fight.
        /// </summary>
        IReadOnlyList<CombatRoundResult> ResolveExchange(CombatExchange exchange);

        /// <summary>Removes both pairings, for a fight that ends with a death.</summary>
        void EndCombat(uint attackerEntityId, uint defenderEntityId);

        /// <summary>
        /// Removes one fighter from a fight that goes on without them. An opponent that named the
        /// leaver is re-pointed at another fighter naming it, or unpaired when none remain.
        /// </summary>
        void Disengage(uint fighterEntityId);

        /// <summary>
        /// Removes every pairing that names <paramref name="opponentEntityId"/> as the opponent and
        /// returns the fighters that held one. Each fighter names one opponent, but several can name
        /// the same mob, so <see cref="EndCombat"/> alone cannot release them all.
        /// </summary>
        IReadOnlyList<uint> DisengageAll(uint opponentEntityId);

        /// <summary>
        /// Resolves one melee strike. Composition source: the attacker's entity
        /// affinity (<c>IAspectSystem.Affinity</c>), empty if untyped.
        /// </summary>
        CombatRoundResult ResolveMeleeStrike(uint attackerEntityId, uint defenderEntityId);

        /// <summary>
        /// Resolves an ability-powered strike that always hits (no hit/miss roll).
        /// Damage is defense-mitigated from <paramref name="basePower"/> and aspect-resolved
        /// via <paramref name="composition"/> before being applied to the defender.
        /// Returns a <see cref="CombatRoundResult"/> with
        /// <see cref="CombatRoundResult.AttackerHit"/> always <c>true</c>.
        /// PURE: no events, no side effects (INV-5, INV-8). Callers publish events.
        /// </summary>
        CombatRoundResult ResolveAbilityStrike(
            uint attackerEntityId,
            uint defenderEntityId,
            int basePower,
            AspectComposition? composition = null);
    }
}
