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
    }

    /// <summary>
    /// What a policy starts from: the bot's spec and the probed nouns for every blueprint id the
    /// scenario names (keyed by blueprint id). It carries nouns only, never live world state.
    /// </summary>
    public sealed record BotPolicyContext(BotSpec Spec, IReadOnlyDictionary<string, DefinitionProbe> Resolved);

    /// <summary>A run's current phase: its index in the plan, its kind and its (tier, band) label. Index -1 means no phase.</summary>
    public sealed record PolicyPhase(int Index, WalkerPhaseKind? Kind, int? Tier, int? Band)
    {
        public static PolicyPhase None => new(-1, null, null, null);
    }
}
