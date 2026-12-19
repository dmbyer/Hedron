using System.Collections.Generic;
using System.Linq;

namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>One node of a walker plan tree: a phase, its pre-order index, its children and how often it has been entered.</summary>
    internal sealed class PlanNode
    {
        public PlanNode(WalkerPhase phase, IReadOnlyList<PlanNode> children)
        {
            Phase = phase;
            Children = children;
        }

        public WalkerPhase Phase { get; }

        public int Index => Phase.Index;

        public IReadOnlyList<PlanNode> Children { get; }

        /// <summary>How many times this node has been entered; the last entry's visit is <c>Entries - 1</c>.</summary>
        public int Entries { get; set; }
    }

    /// <summary>The live state of one entered <c>repeat</c>: which child is next and what its goal counts from.</summary>
    internal sealed class RepeatFrame
    {
        public RepeatFrame(PlanNode node, int visit)
        {
            Node = node;
            Visit = visit;
        }

        public PlanNode Node { get; }

        /// <summary>Which entry into the repeat node this is (0-based).</summary>
        public int Visit { get; }

        /// <summary>The next child to run; equal to the child count when the iteration is done and the goal is due.</summary>
        public int Position { get; set; }

        /// <summary>Decisions made inside the repeat (children and goal-check reads): its budget counts these.</summary>
        public int Decisions { get; set; }

        /// <summary><see cref="Decisions"/> when the current iteration began; equal at its end means no decision was made.</summary>
        public int IterationStart { get; set; }

        /// <summary>The walker has recorded the goal baselines (kills, improvements) for this entry.</summary>
        public bool BaselinesSet { get; set; }

        public int KillBaseline { get; set; }

        public int ImprovementBaseline { get; set; }

        /// <summary>A <c>score</c> read was already typed to learn the wallet.</summary>
        public bool ScoreAsked { get; set; }
    }

    /// <summary>What the cursor wants run next.</summary>
    internal enum CursorStep
    {
        /// <summary>Run a leaf phase.</summary>
        Leaf,

        /// <summary>A <c>repeat</c>'s children are exhausted: judge its goal.</summary>
        GoalCheck,

        /// <summary>The plan is finished.</summary>
        Done,
    }

    /// <summary>
    /// A pre-order cursor over a walker plan tree (the flat phase index of PT-2 becomes this). It decides only
    /// <em>which</em> node runs next; what a node does, and whether a goal is met, stays with the walker. A
    /// <c>repeat</c> is entered once per visit and re-offers its children until the walker leaves it. Nested
    /// repeats are refused at load, but the stack of frames would allow them. Pure; no observations, no world.
    /// </summary>
    internal sealed class WalkerPlanCursor
    {
        private readonly IReadOnlyList<PlanNode> _roots;
        private readonly Stack<RepeatFrame> _frames = new();
        private int _rootPosition;

        /// <param name="phases">The plan's phases; indexes are (re)assigned in pre-order.</param>
        public WalkerPlanCursor(IReadOnlyList<WalkerPhase> phases) =>
            _roots = Build(WalkerPlan.AssignIndexes(phases));

        /// <summary>The innermost entered repeat, or <c>null</c> at the top level.</summary>
        public RepeatFrame? Frame => _frames.Count > 0 ? _frames.Peek() : null;

        /// <summary>
        /// The next step. A leaf (or an entered repeat's first child) is returned once and counted as entered;
        /// after a repeat's last child it returns <see cref="CursorStep.GoalCheck"/> every call until the walker
        /// calls <see cref="NextIteration"/> or <see cref="LeaveRepeat"/>.
        /// </summary>
        public CursorStep Next(out PlanNode? node, out int visit)
        {
            while (true)
            {
                var frame = Frame;
                var siblings = frame?.Node.Children ?? _roots;
                var position = frame?.Position ?? _rootPosition;

                if (position >= siblings.Count)
                {
                    if (frame is null)
                    {
                        node = null;
                        visit = 0;
                        return CursorStep.Done;
                    }
                    node = frame.Node;
                    visit = frame.Visit;
                    return CursorStep.GoalCheck;
                }

                var next = siblings[position];
                if (frame is null)
                    _rootPosition++;
                else
                    frame.Position++;

                visit = next.Entries++;
                if (next.Phase.Kind == WalkerPhaseKind.Repeat)
                {
                    _frames.Push(new RepeatFrame(next, visit));
                    continue; // offer the repeat's first child
                }

                node = next;
                return CursorStep.Leaf;
            }
        }

        /// <summary>Starts the repeat's next iteration: its children are offered again from the first.</summary>
        public void NextIteration()
        {
            var frame = Frame!;
            frame.Position = 0;
            frame.IterationStart = frame.Decisions;
        }

        /// <summary>Leaves the innermost repeat; the cursor continues after it.</summary>
        public void LeaveRepeat() => _frames.Pop();

        private static IReadOnlyList<PlanNode> Build(IReadOnlyList<WalkerPhase> phases) =>
            phases.Select(p => new PlanNode(p, Build(p.Children))).ToList();
    }
}
