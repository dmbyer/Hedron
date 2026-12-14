using System;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>Identifies a bot within one playtest world: its session index (1…N, in creation order).</summary>
    public readonly record struct BotId(int Index)
    {
        public override string ToString() => $"bot#{Index}";
    }

    /// <summary>
    /// One rendered output message as a bot perceived it: the world tick it arrived in, a per-bot
    /// sequence number, and the agent formatter's one-line JSON.
    /// </summary>
    public sealed record Observation(long Tick, int Seq, string Json);

    /// <summary>
    /// Harness metadata about a bot. Never world state (R4): a bot learns about the world only
    /// through its observations.
    /// </summary>
    public sealed record BotStatus(BotId Bot, string Name, long Tick, TimeSpan GameTime, int Queued, bool InWorld);
}
