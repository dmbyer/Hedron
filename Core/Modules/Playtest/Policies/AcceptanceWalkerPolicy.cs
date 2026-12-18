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

        public string PolicyId => Id;

        public IBotPolicyRun Start(BotPolicyContext context) => new Run(context);

        private sealed class Run : IBotPolicyRun
        {
            private readonly string _me;
            private readonly IReadOnlyList<WalkerPhase> _phases;
            private readonly IReadOnlyDictionary<string, DefinitionProbe> _resolved;
            private int _index;
            private PhaseState _state = new();

            public Run(BotPolicyContext context)
            {
                _me = context.Spec.Name;
                _phases = context.Spec.Plan?.Phases ?? Array.Empty<WalkerPhase>();
                _resolved = context.Resolved;
            }

            public PolicyPhase CurrentPhase { get; private set; } = PolicyPhase.None;

            public BotDecision Next(IReadOnlyList<Observation> observations)
            {
                var views = observations.Select(ObservationView.Parse).ToList();
                while (_index < _phases.Count)
                {
                    var phase = _phases[_index];
                    _state.Decisions++;
                    var decision = phase.Kind switch
                    {
                        WalkerPhaseKind.Onboard or WalkerPhaseKind.Walk => Script(phase),
                        WalkerPhaseKind.Hunt => Fight(phase, views, untilRespawn: false),
                        WalkerPhaseKind.SeekDeath => Fight(phase, views, untilRespawn: true),
                        WalkerPhaseKind.Collect => Collect(phase, views),
                        WalkerPhaseKind.Sell => Sell(phase, views),
                        WalkerPhaseKind.Buy => Buy(phase, views),
                        WalkerPhaseKind.Wait => WaitPhase(phase),
                        _ => null,
                    };

                    // A phase that exhausts its budget ends not achieved; the walker moves on.
                    if (decision is not null && _state.Decisions > phase.MaxTicks)
                        decision = null;

                    if (decision is not null)
                    {
                        CurrentPhase = new PolicyPhase(_index, phase.Kind, phase.Tier, phase.Band);
                        return decision;
                    }

                    // The phase ended: start the next one on this same step, with the observations consumed.
                    _index++;
                    _state = new PhaseState();
                    views.Clear();
                }

                CurrentPhase = PolicyPhase.None;
                return BotDecision.Finished;
            }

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
                            return null; // seekDeath: achieved; hunt: the walker does not route back.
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

                if (!untilRespawn && _state.Kills >= phase.Kills)
                    return null;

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
                    return new BotDecision.Command($"consider {Ordinal(_state.ProbeOrdinal, keyword)}");
                }
                return new BotDecision.Command($"kill {Ordinal(ordinal, keyword)}");
            }

            // collect: get the item until it is picked up; retries after a refusal.
            private BotDecision? Collect(WalkerPhase phase, List<ObservationView> views)
            {
                if (views.Any(o => o.Is("itemNarration", "pickedUp") && o.Names("actorName", _me)))
                    return null;
                return new BotDecision.Command($"get {Keyword(phase.Item)}");
            }

            // sell: once; ends on the sale or a refusal.
            private BotDecision? Sell(WalkerPhase phase, List<ObservationView> views)
            {
                if (views.Any(o => o.Is("shopTransaction", "sold") && o.Names("actorName", _me) || o.Is("commandRefusal")))
                    return null;
                if (_state.Step++ == 0)
                    return new BotDecision.Command($"sell {Keyword(phase.Item)}");
                return BotDecision.WaitStep;
            }

            // buy: list → buy → (wear) wear; a refusal ends the phase.
            private BotDecision? Buy(WalkerPhase phase, List<ObservationView> views)
            {
                if (views.Any(o => o.Is("commandRefusal")))
                    return null;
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
                || !_resolved.TryGetValue(blueprintId, out var probe)
                || string.IsNullOrWhiteSpace(probe.Name)
                || o.Names("targetName", probe.Name);

            /// <summary>The probed template's first keyword; the blueprint id's last segment if it has none.</summary>
            private string Keyword(string? blueprintId)
            {
                if (blueprintId is null)
                    return string.Empty;
                if (_resolved.TryGetValue(blueprintId, out var probe) && !string.IsNullOrWhiteSpace(probe.Keyword))
                    return probe.Keyword;
                var dot = blueprintId.LastIndexOf('.');
                return dot >= 0 ? blueprintId[(dot + 1)..] : blueprintId;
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

                /// <summary>The ordinal the next consider probe asks about (hunt / seekDeath, P14).</summary>
                public int ProbeOrdinal = 1;

                /// <summary>The ordinal a consider answer confirmed as the target; null while probing.</summary>
                public int? TargetOrdinal;

                /// <summary>A probe was sent and its answer has not been read yet.</summary>
                public bool Probing;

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
