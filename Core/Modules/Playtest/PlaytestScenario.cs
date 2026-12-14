using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>The Phase 5 acceptance criteria a playtest scenario can grade (R25–R29).</summary>
    public enum AcceptanceCriterion
    {
        A1, A2, A3, A4, A5, A6, A7, A8,
    }

    /// <summary>The kinds of phase an acceptance-walker plan is made of (the walker phase table).</summary>
    public enum WalkerPhaseKind
    {
        Onboard,
        Walk,
        Hunt,
        Collect,
        Sell,
        Buy,
        SeekDeath,
        Wait,
    }

    /// <summary>What a scripted step's command is expected to have done.</summary>
    public enum StepExpectationKind
    {
        /// <summary>The command's outcome is <c>Success</c> (the default when <c>expect</c> is omitted).</summary>
        Succeeded,

        /// <summary>The bot moved this tick (any <c>PlayerMovedEvent</c>).</summary>
        Moved,

        /// <summary>The bot's move this tick landed in the room with blueprint id <see cref="StepExpectation.RoomId"/>.</summary>
        MovedTo,
    }

    /// <summary>A step's declared expectation. <see cref="RoomId"/> is set only for <see cref="StepExpectationKind.MovedTo"/>.</summary>
    public sealed record StepExpectation(StepExpectationKind Kind, string? RoomId = null)
    {
        public static StepExpectation Succeeded => new(StepExpectationKind.Succeeded);

        public override string ToString() => Kind == StepExpectationKind.MovedTo ? $"movedTo {RoomId}" : Kind switch
        {
            StepExpectationKind.Moved => "moved",
            _ => "succeeded",
        };
    }

    /// <summary>One scripted command line of an <c>onboard</c>/<c>walk</c> phase.</summary>
    public sealed record WalkerStep(string Do, StepExpectation Expect);

    /// <summary>
    /// One phase of a walker plan. Only the fields the kind uses are set: <see cref="Steps"/> for
    /// onboard/walk; <see cref="Target"/> (a mob blueprint id) and <see cref="Kills"/> for hunt and
    /// seekDeath; <see cref="Item"/> (an item blueprint id) for collect/sell/buy; <see cref="Wear"/> for
    /// buy; <see cref="Ticks"/> for wait. <see cref="Tier"/>/<see cref="Band"/> label the phase for
    /// per-band metrics. <see cref="MaxTicks"/> is the phase budget (default 200 for hunt/seekDeath, 20 otherwise).
    /// </summary>
    public sealed record WalkerPhase(
        WalkerPhaseKind Kind,
        IReadOnlyList<WalkerStep> Steps,
        int? Tier,
        int? Band,
        string? Target,
        int Kills,
        string? Item,
        bool Wear,
        int Ticks,
        int MaxTicks)
    {
        public const int DefaultCombatMaxTicks = 200;
        public const int DefaultMaxTicks = 20;

        public static int DefaultMaxTicksFor(WalkerPhaseKind kind) =>
            kind is WalkerPhaseKind.Hunt or WalkerPhaseKind.SeekDeath ? DefaultCombatMaxTicks : DefaultMaxTicks;
    }

    /// <summary>An acceptance-walker plan: its phases, in order.</summary>
    public sealed record WalkerPlan(IReadOnlyList<WalkerPhase> Phases);

    /// <summary>One bot of a scenario: its character name, the policy that drives it, and that policy's plan.</summary>
    public sealed record BotSpec(string Name, string PolicyId, WalkerPlan? Plan);

    /// <summary>
    /// A loaded playtest scenario (Post. 2). <see cref="World"/> and <see cref="Standards"/> are absolute
    /// (resolved against the scenario file's directory) or <c>null</c> when the file names none.
    /// </summary>
    public sealed record PlaytestScenario(
        int SchemaVersion,
        string Name,
        string? World,
        string? Standards,
        int Seed,
        int MaxTicks,
        IReadOnlyList<AcceptanceCriterion> Criteria,
        IReadOnlyList<string> Setup,
        IReadOnlyList<BotSpec> Bots);
}
