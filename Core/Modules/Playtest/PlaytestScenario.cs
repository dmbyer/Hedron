using System;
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

        /// <summary>Type <c>rest</c>, read the prompt by blank line until HP reaches a threshold, then <c>stand</c>.</summary>
        Rest,

        /// <summary>Run <see cref="WalkerPhase.Children"/> in order, again and again, until <see cref="WalkerPhase.Goal"/> is met or the budget runs out.</summary>
        Repeat,

        /// <summary>
        /// Walker-generated after an unplanned death: rest to full, stand, and replay the bot's own route back.
        /// A plan cannot declare it.
        /// </summary>
        Recover,
    }

    /// <summary>What a phase goal watches (R5). Judged only from the bot's own observations.</summary>
    public enum PhaseGoalKind
    {
        /// <summary>The bot's kills reach <see cref="PhaseGoal.Amount"/>.</summary>
        Kills,

        /// <summary>A progression narration of kind <c>improved</c> reaches the bot.</summary>
        UntilImprovement,

        /// <summary>The bot's coin (base units) reaches <see cref="PhaseGoal.Amount"/>.</summary>
        UntilCoin,

        /// <summary>The bot's coin reaches the listed price of <see cref="PhaseGoal.Item"/>.</summary>
        UntilAffordable,
    }

    /// <summary>One phase goal: <see cref="Amount"/> for kills/coin, <see cref="Item"/> (a blueprint id) for affordable.</summary>
    public sealed record PhaseGoal(PhaseGoalKind Kind, long Amount = 0, string? Item = null);

    /// <summary>What a scripted step's command is expected to have done.</summary>
    public enum StepExpectationKind
    {
        /// <summary>The command's outcome is <c>Success</c> (the default when <c>expect</c> is omitted).</summary>
        Succeeded,

        /// <summary>The bot moved this tick (any <c>PlayerMovedEvent</c>).</summary>
        Moved,

        /// <summary>The bot's move this tick landed in the room with blueprint id <see cref="StepExpectation.RoomId"/>.</summary>
        MovedTo,

        /// <summary>
        /// A walker-generated probe or retry (the <c>consider</c> probe, <c>collect</c>'s <c>get</c>). Always met; a
        /// refused one (<c>Rejected</c>) is waiting, not a failed command. A plan cannot declare it.
        /// </summary>
        Poll,
    }

    /// <summary>A step's declared expectation. <see cref="RoomId"/> is set only for <see cref="StepExpectationKind.MovedTo"/>.</summary>
    public sealed record StepExpectation(StepExpectationKind Kind, string? RoomId = null)
    {
        public static StepExpectation Succeeded => new(StepExpectationKind.Succeeded);

        public static StepExpectation Poll => new(StepExpectationKind.Poll);

        public override string ToString() => Kind == StepExpectationKind.MovedTo ? $"movedTo {RoomId}" : Kind switch
        {
            StepExpectationKind.Moved => "moved",
            StepExpectationKind.Poll => "poll",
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
    /// per-band metrics. <see cref="MaxTicks"/> is the phase budget (default 200 for hunt/seekDeath, 150 for rest, 20 otherwise).
    /// <para>
    /// <see cref="Index"/> is the phase's stable pre-order index in its bot's plan (children numbered after
    /// their <c>repeat</c>), assigned by <see cref="WalkerPlan.AssignIndexes"/>. A <c>rest</c> phase reads
    /// <see cref="UntilHpPercent"/>; a <c>repeat</c> carries <see cref="Children"/> and one <see cref="Goal"/>;
    /// a <c>hunt</c> ends on <see cref="Kills"/> unless it carries a <see cref="Goal"/> instead.
    /// </para>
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

        /// <summary>A rest phase's default budget: 100 steps refill an empty 2000 HP pool, plus ~50 for one interrupting fight.</summary>
        public const int DefaultRestMaxTicks = 150;

        /// <summary>The pre-order index in the bot's plan; <c>-1</c> until <see cref="WalkerPlan.AssignIndexes"/> runs.</summary>
        public int Index { get; init; } = -1;

        /// <summary>The child phases of a <c>repeat</c>; empty for every other kind.</summary>
        public IReadOnlyList<WalkerPhase> Children { get; init; } = Array.Empty<WalkerPhase>();

        /// <summary>The goal of a <c>repeat</c> or goal-ended <c>hunt</c>; <c>null</c> for a plain <c>kills</c> hunt.</summary>
        public PhaseGoal? Goal { get; init; }

        /// <summary>A rest phase's HP threshold as a percent of max (1–100).</summary>
        public int UntilHpPercent { get; init; } = 100;

        /// <summary>The goal that ends this phase: <see cref="Goal"/>, or a hunt's <see cref="Kills"/>; <c>null</c> when none applies.</summary>
        public PhaseGoal? EffectiveGoal => Goal ?? (Kind == WalkerPhaseKind.Hunt ? new PhaseGoal(PhaseGoalKind.Kills, Kills) : null);

        public static int DefaultMaxTicksFor(WalkerPhaseKind kind) => kind switch
        {
            WalkerPhaseKind.Hunt or WalkerPhaseKind.SeekDeath => DefaultCombatMaxTicks,
            WalkerPhaseKind.Rest => DefaultRestMaxTicks,
            _ => DefaultMaxTicks,
        };
    }

    /// <summary>An acceptance-walker plan: its phases, in order.</summary>
    public sealed record WalkerPlan(IReadOnlyList<WalkerPhase> Phases)
    {
        /// <summary>
        /// Returns <paramref name="phases"/> with every node (children included) carrying its pre-order
        /// index: the first phase is 0, a <c>repeat</c> is numbered before its children, and a child is
        /// numbered before the repeat's next sibling. Idempotent.
        /// </summary>
        public static IReadOnlyList<WalkerPhase> AssignIndexes(IReadOnlyList<WalkerPhase> phases)
        {
            var next = 0;
            return Assign(phases, ref next);
        }

        private static List<WalkerPhase> Assign(IReadOnlyList<WalkerPhase> phases, ref int next)
        {
            var result = new List<WalkerPhase>(phases.Count);
            foreach (var phase in phases)
            {
                var index = next++;
                var children = phase.Children.Count == 0 ? phase.Children : Assign(phase.Children, ref next);
                result.Add(phase with { Index = index, Children = children });
            }
            return result;
        }

        /// <summary>Every phase of <paramref name="phases"/> in pre-order (a repeat, then its children).</summary>
        public static IEnumerable<WalkerPhase> Flatten(IEnumerable<WalkerPhase> phases)
        {
            foreach (var phase in phases)
            {
                yield return phase;
                foreach (var child in Flatten(phase.Children))
                    yield return child;
            }
        }
    }

    /// <summary>
    /// One bot of a scenario: its character name, the policy that drives it, and that policy's plan.
    /// <see cref="BaseName"/> is the name before any <c>--bots</c> expansion (defaults to <see cref="Name"/>).
    /// </summary>
    public sealed record BotSpec(string Name, string PolicyId, WalkerPlan? Plan)
    {
        private readonly string? _baseName;

        public string BaseName
        {
            get => _baseName ?? Name;
            init => _baseName = value;
        }

        /// <summary>
        /// The bot walks back and resumes its phase after a death that was not a <c>seekDeath</c>'s own. Every
        /// movement step of its plan must then name the room it moves to. YAML <c>recoverFromDeath</c>.
        /// </summary>
        public bool RecoverFromDeath { get; init; }
    }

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
        IReadOnlyList<BotSpec> Bots)
    {
        /// <summary>The stuck window in steps when a scenario names none (R8): 180 s of game time at the 2 s heartbeat.</summary>
        public const int DefaultStuckWindow = 90;

        /// <summary>How many steps a bot may go without progress before it is stuck (R8). Set by <c>stuckWindow:</c>.</summary>
        public int StuckWindow { get; init; } = DefaultStuckWindow;
    }
}
