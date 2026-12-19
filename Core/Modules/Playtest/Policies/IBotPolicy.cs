using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>
    /// A playtest bot driver. Stateless: <see cref="Start"/> creates the per-bot
    /// <see cref="IBotPolicyRun"/> that holds the bot's progress. DI-collected as
    /// <c>IEnumerable&lt;IBotPolicy&gt;</c> and selected by <see cref="PolicyId"/> (the
    /// <c>ISimCombatantPolicy</c> precedent).
    /// </summary>
    public interface IBotPolicy
    {
        /// <summary>The id a scenario names in a bot's <c>policy:</c>.</summary>
        string PolicyId { get; }

        IBotPolicyRun Start(BotPolicyContext context);
    }

    /// <summary>
    /// One bot's run of a policy. <see cref="Next"/> sees only the observations the bot's last step
    /// produced (R4). It never sees world state.
    /// </summary>
    public interface IBotPolicyRun
    {
        BotDecision Next(IReadOnlyList<Observation> observations);

        /// <summary>The phase the run is in after its last decision, which the runner records as phase spans.</summary>
        PolicyPhase CurrentPhase { get; }

        /// <summary>
        /// A harness control, not an observation (decision A1): ends the phase the last decision was made in
        /// with <paramref name="outcome"/>. A leaf phase inside a <c>repeat</c> ends alone and the repeat carries on;
        /// the next phase starts on the next <see cref="Next"/>. A no-op once the run is finished.
        /// </summary>
        void EndCurrentPhase(PhaseOutcome outcome);

        /// <summary>Returns, and clears, the phase visits that have ended since the last call, in end order.</summary>
        IReadOnlyList<PhaseEnd> TakeEndedPhases();
    }

    /// <summary>
    /// What a policy starts from: the bot's spec and the names for every blueprint id the scenario names
    /// (keyed by blueprint id). It carries names only, never an entity id or live world state (decision S2).
    /// </summary>
    public sealed record BotPolicyContext(BotSpec Spec, IReadOnlyDictionary<string, PolicyDefinition> Resolved);

    /// <summary>
    /// A run's current phase: its pre-order index in the plan, its kind and its (tier, band) label, and which
    /// entry into the node this is (<see cref="Visit"/>, 0-based). A phase inside a <c>repeat</c> names that
    /// container in <see cref="ContainerIndex"/>/<see cref="ContainerVisit"/>; the repeat's own goal-check step
    /// is the repeat phase itself. Index -1 means no phase.
    /// </summary>
    public sealed record PolicyPhase(
        int Index,
        WalkerPhaseKind? Kind,
        int? Tier,
        int? Band,
        int Visit = 0,
        int ContainerIndex = -1,
        int ContainerVisit = 0)
    {
        public static PolicyPhase None => new(-1, null, null, null);
    }
}
