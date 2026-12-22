using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Commands;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// The judgements over a run's trace that the metrics and the findings share: whether a step expectation was met,
    /// whether a command was a refused poll, and whether a kill's band differs from the phase's. One definition each
    /// (INV-19), so a metric and a finding can never disagree about the same fact. Pure.
    /// </summary>
    internal static class PlaytestTraceRules
    {
        /// <summary>
        /// Whether <paramref name="expectation"/> was met by <paramref name="botFacts"/> (the bot's own facts). With one
        /// command per bot per step, <c>(bot, tick)</c> identifies the command it judges.
        /// </summary>
        public static bool IsMet(IEnumerable<PlaytestFact> botFacts, StepExpectationRecord expectation)
        {
            var facts = botFacts as IReadOnlyCollection<PlaytestFact> ?? botFacts.ToList();
            return expectation.Expect.Kind switch
            {
                StepExpectationKind.Succeeded => facts.Any(f => f.Kind == FactKind.Command && f.Tick == expectation.Tick && f.Outcome == CommandOutcome.Success),
                StepExpectationKind.Moved => facts.Any(f => f.Kind == FactKind.Moved && f.Tick == expectation.Tick),
                StepExpectationKind.MovedTo => expectation.RoomEntityId is { } room
                    && facts.Any(f => f.Kind == FactKind.Moved && f.Tick == expectation.Tick && f.ToRoom == room),
                StepExpectationKind.Poll => true,
                _ => false,
            };
        }

        /// <summary>
        /// A poll (see <see cref="StepExpectationKind.Poll"/>) the game answered <c>Rejected</c>: the bot is waiting.
        /// Any other outcome of a poll counts like any command's. <paramref name="botExpectations"/> are the bot's own.
        /// </summary>
        public static bool IsRefusedPoll(PlaytestFact command, IEnumerable<StepExpectationRecord> botExpectations) =>
            command.Outcome == CommandOutcome.Rejected
            && botExpectations.Any(e => e.Tick == command.Tick && e.Expect.Kind == StepExpectationKind.Poll);

        /// <summary>True for an acceptance criterion's verdict name (<c>A1</c>–<c>A8</c>), as opposed to a metric threshold's.</summary>
        public static bool IsCriterionName(string name) => name.Length == 2 && name[0] == 'A' && char.IsDigit(name[1]);

        /// <summary>A kill whose template (tier, band) differs from the (tier, band) of the phase it happened in.</summary>
        public static bool IsBandMismatch(PhaseSpan? phase, PlaytestFact kill) =>
            phase?.Band is { } phaseBand && kill.Band is { } killBand && (phase.Tier != kill.Tier || phaseBand != killBand);
    }
}
