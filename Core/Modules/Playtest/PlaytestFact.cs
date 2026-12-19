using System.Collections.Generic;
using Hedron.Core.Commands;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>What a <see cref="PlaytestFact"/> records (one kind per observed event type).</summary>
    public enum FactKind
    {
        Command,
        Moved,
        Killed,
        XpAwarded,
        Improved,
        CoinAwarded,
        PickedUp,
        Equipped,
        Bought,
        Sold,
        Engaged,
        FightEnded,
        Incapacitated,
        Died,
        Respawned,
        Considered,

        /// <summary>
        /// A harness fact, not a domain event: the runner judged the bot stuck (R10). Appended by
        /// <see cref="PlaytestWorld.AppendHarnessFact"/> between steps; the recorder never writes it.
        /// </summary>
        Stuck,
    }

    /// <summary>
    /// One measured fact about a bot, recorded by <c>PlaytestRecorder</c> from a domain event and
    /// stamped with the step tick (never the event's wall clock or id). <see cref="Seq"/> is the
    /// world-wide append order. Only the fields the kind uses are set:
    /// <list type="bullet">
    /// <item><c>Command</c>: <see cref="Verb"/>, <see cref="Args"/>, <see cref="Outcome"/>.</item>
    /// <item><c>Moved</c>: <see cref="FromRoom"/>, <see cref="ToRoom"/>.</item>
    /// <item><c>Killed</c>, <c>Considered</c>: <see cref="BlueprintId"/>, <see cref="Tier"/>, <see cref="Band"/> (from the template; <c>null</c> when unknown); <c>Considered</c> carries the label in <see cref="Detail"/>.</item>
    /// <item><c>XpAwarded</c>: <see cref="Track"/>, <see cref="Amount"/>, the source in <see cref="Detail"/>. <c>Improved</c>: <see cref="Track"/>, the new count in <see cref="Amount"/>.</item>
    /// <item><c>CoinAwarded</c>: <see cref="Amount"/>, the currency in <see cref="Detail"/>.</item>
    /// <item><c>PickedUp</c>, <c>Equipped</c>: <see cref="ItemEntityId"/>. <c>Bought</c>, <c>Sold</c>: <see cref="ItemEntityId"/>, the price in <see cref="Amount"/>.</item>
    /// <item><c>Engaged</c>: the bot's side (<c>attacker</c>/<c>defender</c>) in <see cref="Detail"/>. <c>FightEnded</c>: the outcome in <see cref="Detail"/>.</item>
    /// <item><c>Died</c>: the death room in <see cref="FromRoom"/>. <c>Respawned</c>: the respawn room in <see cref="ToRoom"/>.</item>
    /// <item><c>Stuck</c>: the phase's pre-order <see cref="PhaseIndex"/> and kind (in <see cref="Detail"/>), the tick of the bot's last progress in <see cref="Amount"/>, and the room's blueprint id in <see cref="BlueprintId"/>.</item>
    /// </list>
    /// Entity ids stay inside the harness: they correlate facts within one run and never reach a report.
    /// </summary>
    public sealed record PlaytestFact(
        long Tick,
        int Seq,
        BotId Bot,
        FactKind Kind,
        string? Verb = null,
        string? Args = null,
        CommandOutcome? Outcome = null,
        uint? FromRoom = null,
        uint? ToRoom = null,
        uint? ItemEntityId = null,
        long? Amount = null,
        string? BlueprintId = null,
        int? Tier = null,
        int? Band = null,
        string? Track = null,
        string? Detail = null,
        int? PhaseIndex = null);

    /// <summary>A snapshot of a world's facts, in append order.</summary>
    public sealed record PlaytestRecord(IReadOnlyList<PlaytestFact> Facts);

    /// <summary>
    /// The per-world append-only fact list the recorder writes. It assigns <see cref="PlaytestFact.Seq"/>.
    /// Confined to the world's one logical writer (INV-31); the runner reads a snapshot between steps.
    /// </summary>
    public sealed class PlaytestRecordBuffer
    {
        private readonly List<PlaytestFact> _facts = new();

        public void Append(PlaytestFact fact) => _facts.Add(fact with { Seq = _facts.Count });

        public PlaytestRecord Snapshot() => new(_facts.ToArray());

        /// <summary>The facts appended at or after <paramref name="seq"/>, in append order (no full snapshot per step).</summary>
        public IReadOnlyList<PlaytestFact> Since(int seq) =>
            seq >= _facts.Count ? System.Array.Empty<PlaytestFact>() : _facts.GetRange(seq, _facts.Count - seq);
    }
}
