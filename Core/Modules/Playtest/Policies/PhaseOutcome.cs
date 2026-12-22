namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>How a walker phase ended. Recorded on the phase's span, never inferred from tick counts.</summary>
    public enum PhaseOutcome
    {
        /// <summary>The phase did what it set out to: its steps ran, its goal was met, the item was bought.</summary>
        Achieved,

        /// <summary>The phase's own <c>maxTicks</c> ran out first.</summary>
        BudgetExhausted,

        /// <summary>The runner ended the phase: its bot made no progress for the stuck window (R10).</summary>
        Stuck,

        /// <summary>The game refused a <c>sell</c> or <c>buy</c> command.</summary>
        Refused,

        /// <summary>
        /// The bot died and respawned and did not resume: a <c>hunt</c> with recovery off, or an interrupted phase
        /// whose recovery ran out of budget.
        /// </summary>
        Respawned,

        /// <summary>A <c>rest</c> ended because the bot was incapacitated or died.</summary>
        Downed,

        /// <summary>An <c>untilAffordable</c> goal named an item whose price the bot never saw listed.</summary>
        GoalUnobservable,

        /// <summary>The phase was still running when the run, or its enclosing <c>repeat</c>, ended.</summary>
        Unfinished,

        /// <summary>
        /// The bot died and the walker began recovery with the phase still open: it resumes in a later span, so this
        /// is how one span ended, not the phase.
        /// </summary>
        Interrupted,
    }

    /// <summary>One phase visit that ended: the node's pre-order index, which entry into it (0-based) and how it ended.</summary>
    public sealed record PhaseEnd(int Index, int Visit, PhaseOutcome Outcome);
}
