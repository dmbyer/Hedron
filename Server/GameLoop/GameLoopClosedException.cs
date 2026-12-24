using System;

namespace Hedron.Server;

/// <summary>
/// The game loop closed before an item could finish, so callers can tell shutdown from a failure.
/// </summary>
public sealed class GameLoopClosedException : InvalidOperationException
{
    public GameLoopClosedException()
        : base("The game loop is closed.")
    {
    }
}
