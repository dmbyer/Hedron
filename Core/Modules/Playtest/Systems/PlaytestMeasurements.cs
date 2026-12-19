using System.Collections.Generic;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Progression;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// A walker phase as the bot actually ran it: the step ticks from the first decision made in the
    /// phase to the last (inclusive). A harness fact (the scenario author's declared intent), recorded by
    /// the runner from <c>IBotPolicyRun.CurrentPhase</c>. Per-band fights, losses, deaths and dwell time are
    /// attributed by it. <see cref="Visit"/> is which entry into the node this span covers (a <c>repeat</c> of one
    /// child yields one span per visit) and <see cref="Outcome"/> how it ended. A span of kind
    /// <see cref="WalkerPhaseKind.Repeat"/> is a <em>container</em>: it encloses leaf spans and carries the loop's own
    /// outcome. Metrics read leaf spans only; findings read both.
    /// </summary>
    public sealed record PhaseSpan(
        BotId Bot,
        int Index,
        WalkerPhaseKind Kind,
        int? Tier,
        int? Band,
        long StartTick,
        long EndTick,
        int Visit = 0,
        PhaseOutcome Outcome = PhaseOutcome.Unfinished)
    {
        public bool IsContainer => Kind == WalkerPhaseKind.Repeat;

        public bool Contains(long tick) => tick >= StartTick && tick <= EndTick;

        public long Ticks => EndTick - StartTick + 1;
    }

    /// <summary>
    /// A declared step expectation, recorded by the runner when a policy issues a command with one.
    /// <see cref="RoomEntityId"/> is the probed room for <see cref="StepExpectationKind.MovedTo"/>.
    /// With one command per bot per step, <c>(Bot, Tick)</c> identifies the command it judges.
    /// </summary>
    public sealed record StepExpectationRecord(BotId Bot, long Tick, int PhaseIndex, StepExpectation Expect, uint? RoomEntityId);

    /// <summary>A measured metric. <c>null</c> <see cref="Value"/> means no data (a zero denominator) or unavailable (<see cref="UnavailableReason"/> set).</summary>
    public sealed record MetricValue(PlaytestMetricId Id, double? Value, string? UnavailableReason = null);

    /// <summary>The band-scoped metrics for one (Tier, Band), plus the descriptive <c>considerLabels</c>.</summary>
    public sealed record BandMetricValues(int Tier, int Band, IReadOnlyList<MetricValue> Values, IReadOnlyList<RelativePowerLabel> ConsiderLabels);

    public enum AchievementStatus
    {
        Achieved,
        NotAchieved,
        Unavailable,
    }

    /// <summary>Whether an acceptance criterion's facts happened, with the reason it did not.</summary>
    public sealed record Achievement(AchievementStatus Status, string Reason)
    {
        public static Achievement Yes(string reason) => new(AchievementStatus.Achieved, reason);
        public static Achievement No(string reason) => new(AchievementStatus.NotAchieved, reason);
        public static Achievement Unavailable(string reason) => new(AchievementStatus.Unavailable, reason);
    }

    /// <summary>Everything measured about one bot (Post. 7, 8).</summary>
    public sealed record BotMeasurements(
        BotId Bot,
        string Name,
        IReadOnlyList<MetricValue> Global,
        IReadOnlyList<BandMetricValues> Bands,
        IReadOnlyDictionary<AcceptanceCriterion, Achievement> Achievements,
        IReadOnlyList<string> Warnings);

    /// <summary>One graded result (Post. 9). <see cref="Passed"/> is <c>null</c> for an out-of-scope or unavailable criterion.</summary>
    public sealed record PlaytestVerdict(string Bot, string Name, bool? Passed, string Reason);
}
