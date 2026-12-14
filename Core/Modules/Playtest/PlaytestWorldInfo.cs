using System;
using Hedron.Core.Modules.BalanceInspection.Standards;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// The facts about a booted playtest world that the runner grades against: the starting room's
    /// entity id (A1, A6), the step interval (game time = ticks × interval), the seed, and the
    /// playtest expectations of the one standards file the world loaded (resolved decision 9). A
    /// runner-only measurement surface: never handed to a policy (R4).
    /// </summary>
    public sealed record PlaytestWorldInfo(
        uint StartingRoomEntityId,
        TimeSpan TickInterval,
        int Seed,
        PlaytestExpectations Expectations);

    /// <summary>The per-world harness seams the factory registers in the world's overrides and hands to the world.</summary>
    internal sealed record PlaytestWorldSeams(
        PlaytestTickSource TickSource,
        PlaytestBotRegistry Bots,
        PlaytestRecordBuffer Buffer);
}
