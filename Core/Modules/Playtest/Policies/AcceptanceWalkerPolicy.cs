using System;
using System.Collections.Generic;
using System.Linq;

namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>
    /// The acceptance walker (R7): executes a scenario's declared plan, phase by phase, reacting only to
    /// typed observation facts (<c>type</c>, <c>kind</c>, <c>actorName</c>/<c>targetName</c>/<c>subjectName</c>,
    /// refusal <c>kind</c>), never to prose. Combat is keyed on actor/target names (a convention; G5 guards only <c>text</c>).
    /// The content knowledge (routes, targets, items) lives in the plan, so the walker holds none.
    /// Stateless; each bot's progress lives in its <see cref="IBotPolicyRun"/>.
    /// </summary>
    public sealed class AcceptanceWalkerPolicy : IBotPolicy
    {
        public const string Id = "acceptanceWalker";

        /// <summary>The decisions one recovery from a death may take (rest and the walk back, restarts included).</summary>
        public const int RecoveryMaxSteps = 200;

        public string PolicyId => Id;

        public IBotPolicyRun Start(BotPolicyContext context) => new Run(context);

        private sealed class Run : IBotPolicyRun
        {
            private readonly string _me;
            private readonly IReadOnlyDictionary<string, PolicyDefinition> _resolved;
            private readonly WalkerPlanCursor _cursor;
            private readonly BotObservedState _observed;
            private readonly List<PhaseEnd> _ended = new();
            private PlanNode? _leaf;
            private int _leafVisit;
            private PhaseState _state = new();
            private bool _discardViews;

            // Recovery (R5): all unused unless the bot's recoverFromDeath is on.
            private readonly bool _recovers;
            private readonly BotTrail _trail = new();
            private readonly WalkerPhase _recoverPhase;
            private Recovery? _recovery;
            private int _recoveries;
            private int _respawnsSeen;

            public Run(BotPolicyContext context)
            {
                _recovers = context.Spec.RecoverFromDeath;
                var phases = context.Spec.Plan?.Phases ?? Array.Empty<WalkerPhase>();
                _recoverPhase = new WalkerPhase(
                    WalkerPhaseKind.Recover, Array.Empty<WalkerStep>(), null, null, null, 0, null, false, 0, RecoveryMaxSteps)
                {
                    // One past the plan's highest pre-order index.
                    Index = WalkerPlan.Flatten(phases).Count(),
                };
                _me = context.Spec.Name;
                _resolved = context.Resolved;
                _cursor = new WalkerPlanCursor(context.Spec.Plan?.Phases ?? Array.Empty<WalkerPhase>());
                _observed = new BotObservedState(_me);
            }

            public PolicyPhase CurrentPhase { get; private set; } = PolicyPhase.None;

            public IReadOnlyList<PhaseEnd> TakeEndedPhases()
            {
                if (_ended.Count == 0)
                    return Array.Empty<PhaseEnd>();
                var taken = _ended.ToArray();
                _ended.Clear();
                return taken;
            }

            public void EndCurrentPhase(PhaseOutcome outcome)
            {
                if (CurrentPhase.Index < 0 || CurrentPhase.Kind == WalkerPhaseKind.Recover)
                    return;

                if (CurrentPhase.Kind == WalkerPhaseKind.Repeat)
                {
                    // The decision was the repeat's own goal-check read: the container ends.
                    if (_cursor.Frame is { } frame && frame.Node.Index == CurrentPhase.Index)
                        EndRepeat(frame, outcome);
                }
                else if (_leaf is not null && _leaf.Index == CurrentPhase.Index)
                {
                    FinishLeaf(outcome);
                }

                _discardViews = true; // in-flight observations belong to the phase that just ended
            }

            public BotDecision Next(IReadOnlyList<Observation> observations)
            {
                var views = observations.Select(ObservationView.Parse).ToList();
                _observed.Fold(views);
                if (_discardViews)
                {
                    views.Clear();
                    _discardViews = false;
                }

                if (_recovers)
                {
                    if (_observed.Respawns > _respawnsSeen)
                    {
                        _respawnsSeen = _observed.Respawns;
                        OnRespawn(views);
                    }

                    // A downed bot types nothing: no dispatch, goal check or new phase, and no budget spent.
                    if (_observed.Down)
                        return BotDecision.WaitStep;

                    if (_recovery is { } recovery)
                    {
                        if (RecoveryStep(recovery, views) is { } back)
                            return back;
                        views.Clear();
                    }
                }

                while (true)
                {
                    if (_leaf is null)
                    {
                        var step = _cursor.Next(out var node, out var visit);
                        if (_cursor.Frame is { BaselinesSet: false } fresh)
                        {
                            fresh.KillBaseline = _observed.Kills;
                            fresh.ImprovementBaseline = _observed.Improvements;
                            fresh.BaselinesSet = true;
                        }

                        if (step == CursorStep.Done)
                        {
                            CurrentPhase = PolicyPhase.None;
                            return BotDecision.Finished;
                        }

                        if (step == CursorStep.GoalCheck)
                        {
                            var decision = CheckGoal(_cursor.Frame!);
                            if (decision is not null)
                                return decision;
                            views.Clear();
                            continue;
                        }

                        _leaf = node;
                        _leafVisit = visit;
                        _state = new PhaseState
                        {
                            KillBaseline = _observed.Kills,
                            ImprovementBaseline = _observed.Improvements,
                        };
                    }

                    var phase = _leaf!.Phase;
                    _state.Decisions++;
                    var result = phase.Kind switch
                    {
                        WalkerPhaseKind.Onboard or WalkerPhaseKind.Walk => Script(phase),
                        WalkerPhaseKind.Hunt => Fight(phase, views, untilRespawn: false),
                        WalkerPhaseKind.SeekDeath => Fight(phase, views, untilRespawn: true),
                        WalkerPhaseKind.Collect => Collect(phase, views),
                        WalkerPhaseKind.Sell => Sell(phase, views),
                        WalkerPhaseKind.Buy => Buy(phase, views),
                        WalkerPhaseKind.Wait => WaitPhase(phase),
                        WalkerPhaseKind.Rest => Rest(phase, _state, views),
                        _ => null,
                    };

                    // A phase that exhausts its budget ends not achieved; the walker moves on.
                    if (result is not null && _state.Decisions > phase.MaxTicks)
                    {
                        result = null;
                        _state.Outcome = PhaseOutcome.BudgetExhausted;
                    }

                    if (result is not null)
                    {
                        // A decision inside a repeat spends the repeat's budget; when it is spent the repeat ends.
                        if (_cursor.Frame is { } frame)
                        {
                            if (frame.Decisions >= frame.Node.Phase.MaxTicks)
                            {
                                FinishLeaf(PhaseOutcome.Unfinished);
                                EndRepeat(frame, PhaseOutcome.BudgetExhausted);
                                views.Clear();
                                continue;
                            }
                            frame.Decisions++;
                        }

                        CurrentPhase = LeafPhase(phase);
                        if (_recovers && result is BotDecision.Command { Expect.Kind: StepExpectationKind.MovedTo } move)
                            _trail.Record(new WalkerStep(move.Line, move.Expect));
                        return result;
                    }

                    // The phase ended: start the next one on this same step, with the observations consumed.
                    FinishLeaf(_state.Outcome);
                    views.Clear();
                }
            }

            /// <summary>
            /// A respawn: a <c>seekDeath</c>'s own is the plan's, and only forgets the route; any other starts (or
            /// restarts) recovery. <see cref="CurrentPhase"/> is still the phase the bot fell in.
            /// </summary>
            private void OnRespawn(List<ObservationView> views)
            {
                if (_recovery is { } running)
                {
                    views.Clear();
                    running.Restart();
                    return;
                }

                if (CurrentPhase.Kind == WalkerPhaseKind.SeekDeath)
                {
                    _trail.Clear();
                    // The runner may have ended the seekDeath while the bot was down: the next phase must not see it.
                    if (_leaf is null)
                        views.Clear();
                    return;
                }

                if (_leaf is not null)
                    _ended.Add(new PhaseEnd(_leaf.Index, _leafVisit, PhaseOutcome.Interrupted));
                views.Clear();
                _recovery = new Recovery(_recoveries++);
            }

            /// <summary>
            /// Rest to full, stand, then replay the trail. Returns the next command, or <c>null</c> when the recovery
            /// is over (done, or out of budget) and dispatch carries on in the same step.
            /// </summary>
            private BotDecision? RecoveryStep(Recovery recovery, List<ObservationView> views)
            {
                BotDecision? decision = null;
                if (!recovery.Rested)
                {
                    decision = Rest(_recoverPhase, recovery.Rest, views);
                    recovery.Rested = decision is null;
                }

                var replaying = decision is null && recovery.Replayed < _trail.Steps.Count;
                if (replaying)
                {
                    var step = _trail.Steps[recovery.Replayed];
                    decision = new BotDecision.Command(step.Do, step.Expect);
                }

                if (decision is not null && recovery.Spent < RecoveryMaxSteps)
                {
                    recovery.Spent++;
                    if (replaying)
                        recovery.Replayed++;
                    // Counts against the enclosing repeat, which is only checked at the next ordinary decision.
                    var frame = _cursor.Frame;
                    if (frame is not null)
                        frame.Decisions++;
                    CurrentPhase = new PolicyPhase(
                        _recoverPhase.Index, WalkerPhaseKind.Recover, null, null, recovery.Visit,
                        frame?.Node.Index ?? -1, frame?.Visit ?? 0);
                    return decision;
                }

                _recovery = null;
                var achieved = decision is null;
                _ended.Add(new PhaseEnd(
                    _recoverPhase.Index, recovery.Visit, achieved ? PhaseOutcome.Achieved : PhaseOutcome.BudgetExhausted));
                if (achieved)
                {
                    _state.ResetForResume();
                }
                else
                {
                    if (_leaf is not null)
                        FinishLeaf(PhaseOutcome.Respawned);
                    _trail.TruncateTo(recovery.Replayed); // the trail still ends where the bot stands
                }
                return null;
            }

            private PolicyPhase LeafPhase(WalkerPhase phase) =>
                _cursor.Frame is { } frame
                    ? new PolicyPhase(phase.Index, phase.Kind, phase.Tier, phase.Band, _leafVisit, frame.Node.Index, frame.Visit)
                    : new PolicyPhase(phase.Index, phase.Kind, phase.Tier, phase.Band, _leafVisit);

            private void FinishLeaf(PhaseOutcome outcome)
            {
                _ended.Add(new PhaseEnd(_leaf!.Index, _leafVisit, outcome));
                _leaf = null;
                _state = new PhaseState();
            }

            private void EndRepeat(RepeatFrame frame, PhaseOutcome outcome)
            {
                _ended.Add(new PhaseEnd(frame.Node.Index, frame.Visit, outcome));
                _cursor.LeaveRepeat();
            }

            /// <summary>
            /// A repeat's goal check, after each child. Returns a decision (a <c>score</c> read to learn the wallet,
            /// or a wait when an iteration did nothing), or <c>null</c> when the check was settled: the repeat ended
            /// or the next iteration began.
            /// </summary>
            private BotDecision? CheckGoal(RepeatFrame frame)
            {
                var phase = frame.Node.Phase;
                var goal = phase.Goal!;
                var status = Evaluate(goal, frame.KillBaseline, frame.ImprovementBaseline, frame.ScoreAsked);
                switch (status)
                {
                    case GoalStatus.Met:
                        EndRepeat(frame, PhaseOutcome.Achieved);
                        return null;
                    case GoalStatus.Unobservable:
                        EndRepeat(frame, PhaseOutcome.GoalUnobservable);
                        return null;
                    case GoalStatus.NeedScore:
                        return ContainerDecision(frame, new BotDecision.Command("score"), scoreRead: true);
                    default:
                        if (frame.Decisions == frame.IterationStart)
                        {
                            // An iteration that issued nothing would spin forever; spend a step so the budget bites.
                            _cursor.NextIteration();
                            return ContainerDecision(frame, BotDecision.WaitStep, scoreRead: false);
                        }
                        _cursor.NextIteration();
                        return null;
                }
            }

            private BotDecision? ContainerDecision(RepeatFrame frame, BotDecision decision, bool scoreRead)
            {
                if (frame.Decisions >= frame.Node.Phase.MaxTicks)
                {
                    EndRepeat(frame, PhaseOutcome.BudgetExhausted);
                    return null;
                }
                frame.Decisions++;
                if (scoreRead)
                    frame.ScoreAsked = true;
                var phase = frame.Node.Phase;
                CurrentPhase = new PolicyPhase(phase.Index, phase.Kind, phase.Tier, phase.Band, frame.Visit);
                return decision;
            }

            private enum GoalStatus { Met, NotMet, NeedScore, Unobservable }

            private GoalStatus Evaluate(PhaseGoal goal, int killBaseline, int improvementBaseline, bool scoreAsked)
            {
                switch (goal.Kind)
                {
                    case PhaseGoalKind.Kills:
                        return _observed.Kills - killBaseline >= goal.Amount ? GoalStatus.Met : GoalStatus.NotMet;
                    case PhaseGoalKind.UntilImprovement:
                        return _observed.Improvements > improvementBaseline ? GoalStatus.Met : GoalStatus.NotMet;
                    case PhaseGoalKind.UntilCoin:
                        return Coin(scoreAsked) is { } coin
                            ? (coin >= goal.Amount ? GoalStatus.Met : GoalStatus.NotMet)
                            : GoalStatus.NeedScore;
                    case PhaseGoalKind.UntilAffordable:
                        if (ItemName(goal.Item) is not { } name || _observed.ListedPrice(name) is not { } price)
                            return GoalStatus.Unobservable;
                        return Coin(scoreAsked) is { } held
                            ? (held >= price ? GoalStatus.Met : GoalStatus.NotMet)
                            : GoalStatus.NeedScore;
                    default:
                        return GoalStatus.NotMet;
                }
            }

            /// <summary>The wallet, or <c>null</c> when a <c>score</c> read is still owed; once asked, an unknown wallet counts as empty.</summary>
            private long? Coin(bool scoreAsked) => _observed.CoinBalance ?? (scoreAsked ? 0 : null);

            private string? ItemName(string? blueprintId) =>
                blueprintId is not null && _resolved.TryGetValue(blueprintId, out var definition) && !string.IsNullOrWhiteSpace(definition.Name)
                    ? definition.Name
                    : null;

            // onboard / walk: each step's line in order, with its expectation.
            private BotDecision? Script(WalkerPhase phase)
            {
                if (_state.Step >= phase.Steps.Count)
                    return null;
                var step = phase.Steps[_state.Step++];
                return new BotDecision.Command(step.Do, step.Expect);
            }

            // hunt / seekDeath: probe with consider until an ordinal names the target (P14), then kill
            // that ordinal; wait while engaged or down.
            private BotDecision? Fight(WalkerPhase phase, List<ObservationView> views, bool untilRespawn)
            {
                foreach (var o in views)
                {
                    if (o.Is("combatNarration"))
                    {
                        var mine = o.Names("actorName", _me) || o.Names("targetName", _me);
                        if (!mine)
                            continue;
                        switch (o.Kind)
                        {
                            case "engaged":
                                _state.Engaged = true;
                                break;
                            case "slain":
                                _state.Engaged = false;
                                if (o.Names("actorName", _me) && IsTarget(o, phase.Target))
                                {
                                    _state.Kills++;
                                    _state.RestartProbe(); // the ordinals shift when a mob dies
                                }
                                break;
                            case "fled":
                                _state.Engaged = false;
                                break;
                            case "incapacitated":
                                // Only a player is incapacitated (a mob dies), so a line naming the bot means the bot is down.
                                _state.Engaged = false;
                                _state.Down = true;
                                break;
                        }
                    }
                    else if (o.Is("deathNarration") && o.Names("subjectName", _me))
                    {
                        if (o.Kind is "incapacitated" or "bleeding" or "died")
                        {
                            _state.Down = true;
                            _state.Engaged = false;
                        }
                        else if (o.Kind == "respawned")
                        {
                            // seekDeath: achieved; hunt: the walker does not route back.
                            _state.Outcome = untilRespawn ? PhaseOutcome.Achieved : PhaseOutcome.Respawned;
                            return null;
                        }
                    }
                    else if (o.Is("considerNarration") && _state.Probing)
                    {
                        // The probed ordinal answered. The target's name locks it; another mob's moves on.
                        _state.Probing = false;
                        if (IsTarget(o, phase.Target))
                            _state.TargetOrdinal = _state.ProbeOrdinal;
                        else
                            _state.ProbeOrdinal++;
                    }
                    else if (o.Is("commandRefusal"))
                    {
                        if (o.Kind == "targetNotFound")
                        {
                            // Nothing at this ordinal (or the target left): wait, then probe again from 1.
                            _state.WaitOne = true;
                            _state.RestartProbe();
                        }
                        else if (o.Kind == "targetProtected" && _state.Probing)
                        {
                            // A protected mob shares the keyword: skip past it.
                            _state.Probing = false;
                            _state.ProbeOrdinal++;
                        }
                        else if (o.Kind == "alreadyInCombat")
                            _state.Engaged = true;
                    }
                }

                if (!untilRespawn && phase.EffectiveGoal is { } goal)
                {
                    if (goal.Kind == PhaseGoalKind.Kills)
                    {
                        if (_state.Kills >= goal.Amount)
                            return null;
                    }
                    else
                    {
                        // A goal-ended hunt judges the same goals as a repeat, from the bot's own observations.
                        switch (Evaluate(goal, _state.KillBaseline, _state.ImprovementBaseline, _state.ScoreAsked))
                        {
                            case GoalStatus.Met:
                                return null;
                            case GoalStatus.Unobservable:
                                _state.Outcome = PhaseOutcome.GoalUnobservable;
                                return null;
                            case GoalStatus.NeedScore:
                                _state.ScoreAsked = true;
                                return new BotDecision.Command("score");
                        }
                    }
                }

                var keyword = Keyword(phase.Target);
                // Down clears only when the phase ends on respawn: a bot that stabilises without dying
                // waits out the phase budget (acceptable for PT-2; no recovery narration exists yet).
                if (_state.Engaged || _state.Down)
                    return BotDecision.WaitStep;
                if (_state.WaitOne)
                {
                    _state.WaitOne = false;
                    return BotDecision.WaitStep;
                }
                if (_state.TargetOrdinal is not { } ordinal)
                {
                    _state.Probing = true;
                    return new BotDecision.Command($"consider {Ordinal(_state.ProbeOrdinal, keyword)}", StepExpectation.Poll);
                }
                return new BotDecision.Command($"kill {Ordinal(ordinal, keyword)}");
            }

            // collect: get the item until it is picked up; retries after a refusal.
            private BotDecision? Collect(WalkerPhase phase, List<ObservationView> views)
            {
                if (views.Any(o => o.Is("itemNarration", "pickedUp") && o.Names("actorName", _me)))
                    return null;
                return new BotDecision.Command($"get {Keyword(phase.Item)}", StepExpectation.Poll);
            }

            // sell: once; ends on the sale or a refusal.
            private BotDecision? Sell(WalkerPhase phase, List<ObservationView> views)
            {
                if (views.Any(o => o.Is("shopTransaction", "sold") && o.Names("actorName", _me)))
                    return null;
                if (views.Any(o => o.Is("commandRefusal")))
                {
                    _state.Outcome = PhaseOutcome.Refused;
                    return null;
                }
                if (_state.Step++ == 0)
                    return new BotDecision.Command($"sell {Keyword(phase.Item)}");
                return BotDecision.WaitStep;
            }

            // buy: list → buy → (wear) wear; a refusal ends the phase.
            private BotDecision? Buy(WalkerPhase phase, List<ObservationView> views)
            {
                if (views.Any(o => o.Is("commandRefusal")))
                {
                    _state.Outcome = PhaseOutcome.Refused;
                    return null;
                }
                if (views.Any(o => o.Is("shopTransaction", "bought") && o.Names("actorName", _me)))
                    _state.Bought = true;
                if (views.Any(o => o.Is("itemNarration", "worn") && o.Names("actorName", _me)))
                    return null;

                var keyword = Keyword(phase.Item);
                switch (_state.Step)
                {
                    case 0:
                        _state.Step = 1;
                        return new BotDecision.Command("list");
                    case 1:
                        _state.Step = 2;
                        return new BotDecision.Command($"buy {keyword}");
                    case 2 when !_state.Bought:
                        return BotDecision.WaitStep;
                    case 2 when !phase.Wear:
                        return null;
                    case 2:
                        _state.Step = 3;
                        return new BotDecision.Command($"wear {keyword}");
                    default:
                        return BotDecision.WaitStep;
                }
            }

            // rest: type `rest`, read the prompt by blank line until HP reaches the threshold, then `stand`.
            // A fight that breaks the rest is waited out and the rest resumed; a downed bot ends the phase.
            private BotDecision? Rest(WalkerPhase phase, PhaseState state, List<ObservationView> views)
            {
                foreach (var o in views)
                {
                    if (o.Is("combatNarration") && (o.Names("actorName", _me) || o.Names("targetName", _me)))
                    {
                        switch (o.Kind)
                        {
                            case "engaged":
                                state.Resting = false; // combat entry breaks rest
                                break;
                            case "incapacitated":
                                state.Down = true;
                                break;
                        }
                    }
                    else if (o.Is("deathNarration") && o.Names("subjectName", _me) && o.Kind is "incapacitated" or "bleeding" or "died")
                    {
                        state.Down = true;
                    }
                    else if (o.Is("commandRefusal", "stateBlocked") && o.Names("verb", "rest") && !_observed.Engaged)
                    {
                        state.Resting = true; // refused while not fighting: already resting
                    }
                }

                if (state.Down || _observed.Down)
                {
                    state.Outcome = PhaseOutcome.Downed;
                    return null;
                }

                if (state.Stood)
                    return null; // `stand` was typed last decision: achieved

                if (_observed.Engaged)
                    return BotDecision.WaitStep; // wait the fight out

                if (_observed.HpAtLeast(phase.UntilHpPercent) == true)
                {
                    if (!state.Resting)
                        return null; // already there: achieved without resting
                    state.Stood = true;
                    return new BotDecision.Command("stand");
                }

                if (_observed.HpCurrent is null && !state.ProbedPrompt)
                {
                    state.ProbedPrompt = true;
                    return new BotDecision.Command(string.Empty); // no HP seen yet: press Enter to flush a prompt
                }

                if (!state.Resting)
                {
                    state.Resting = true;
                    return new BotDecision.Command("rest");
                }

                return new BotDecision.Command(string.Empty); // the player's "press Enter" prompt read
            }

            // wait: nothing for `ticks` steps.
            private BotDecision? WaitPhase(WalkerPhase phase) =>
                _state.Decisions <= phase.Ticks ? BotDecision.WaitStep : null;

            /// <summary><c>kw</c> for the first match, otherwise <c>N.kw</c> (the player's ordinal syntax).</summary>
            private static string Ordinal(int n, string keyword) => n == 1 ? keyword : $"{n}.{keyword}";

            /// <summary>
            /// A slain line (or a consider answer) is about the phase's mob when its <c>targetName</c>
            /// is the probed template's name; with no probed name, any mob counts.
            /// </summary>
            private bool IsTarget(ObservationView o, string? blueprintId) =>
                blueprintId is null
                || !_resolved.TryGetValue(blueprintId, out var definition)
                || string.IsNullOrWhiteSpace(definition.Name)
                || o.Names("targetName", definition.Name);

            /// <summary>The probed template's first keyword; the blueprint id's last segment if it has none.</summary>
            private string Keyword(string? blueprintId)
            {
                if (blueprintId is null)
                    return string.Empty;
                if (_resolved.TryGetValue(blueprintId, out var definition) && !string.IsNullOrWhiteSpace(definition.Keyword))
                    return definition.Keyword;
                var dot = blueprintId.LastIndexOf('.');
                return dot >= 0 ? blueprintId[(dot + 1)..] : blueprintId;
            }

            /// <summary>One recovery: its visit number and spent budget survive a restart.</summary>
            private sealed class Recovery
            {
                public Recovery(int visit) => Visit = visit;

                public int Visit { get; }
                public int Spent;
                public PhaseState Rest = new();
                public bool Rested;

                /// <summary>Trail steps issued so far.</summary>
                public int Replayed;

                public void Restart()
                {
                    Rest = new PhaseState();
                    Rested = false;
                    Replayed = 0;
                }
            }

            private sealed class PhaseState
            {
                public int Decisions;
                public int Step;
                public int Kills;
                public bool Engaged;
                public bool Down;
                public bool WaitOne;
                public bool Bought;

                /// <summary>How the phase ended when it returns <c>null</c> without being cut by its budget.</summary>
                public PhaseOutcome Outcome = PhaseOutcome.Achieved;

                /// <summary>The observed kill/improvement counts when the phase began (goal baselines).</summary>
                public int KillBaseline;
                public int ImprovementBaseline;

                /// <summary>A <c>score</c> read was typed for a hunt goal.</summary>
                public bool ScoreAsked;

                /// <summary>Rest: <c>rest</c> was typed and combat has not broken it since.</summary>
                public bool Resting;

                /// <summary>Rest: <c>stand</c> was typed; the phase ends on the next decision.</summary>
                public bool Stood;

                /// <summary>Rest: a blank line was sent to learn the bot's HP.</summary>
                public bool ProbedPrompt;

                /// <summary>The ordinal the next consider probe asks about (hunt / seekDeath, P14).</summary>
                public int ProbeOrdinal = 1;

                /// <summary>The ordinal a consider answer confirmed as the target; null while probing.</summary>
                public int? TargetOrdinal;

                /// <summary>A probe was sent and its answer has not been read yet.</summary>
                public bool Probing;

                /// <summary>Drops what belonged to the fight a death cut short; kills, baselines, script position and budget stay.</summary>
                public void ResetForResume()
                {
                    Engaged = false;
                    Down = false;
                    WaitOne = false;
                    Resting = false;
                    Stood = false;
                    RestartProbe();
                }

                public void RestartProbe()
                {
                    ProbeOrdinal = 1;
                    TargetOrdinal = null;
                    Probing = false;
                }
            }
        }
    }
}
