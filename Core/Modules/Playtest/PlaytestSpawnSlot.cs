namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// One spawn rule's state in a room, as <see cref="PlaytestWorld.SpawnStatus"/> reports it: the blueprint it
    /// spawns, how many slots it has, how many are live, and whether a vacant slot has a respawn pending. A
    /// runner-only measurement record (R4): it lets the stuck detector tell a bot waiting on a refill from one
    /// that is stuck, and never reaches a policy.
    /// </summary>
    public sealed record PlaytestSpawnSlot(string BlueprintId, int Count, int Live, bool Refilling);
}
