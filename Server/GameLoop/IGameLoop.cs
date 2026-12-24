using System;
using System.Threading;
using System.Threading.Tasks;

// Not Hedron.Server.GameLoop: that namespace would hide the GameLoop type.
namespace Hedron.Server;

/// <summary>
/// The one place live-world work runs: items start in the order posted and never overlap, even
/// across an <c>await</c> inside one.
/// </summary>
public interface IGameLoop
{
    /// <summary>
    /// Posts <paramref name="work"/> and completes when it has run.
    /// </summary>
    /// <param name="label">Names the item in logs.</param>
    /// <param name="work">The work to run on the loop.</param>
    /// <param name="ct">Cancels the item only while it has not started.</param>
    /// <exception cref="InvalidOperationException">Posted from inside a running item.</exception>
    /// <exception cref="GameLoopClosedException">The loop closed before the item could finish.</exception>
    Task RunAsync(string label, Func<Task> work, CancellationToken ct = default);

    /// <inheritdoc cref="RunAsync(string, Func{Task}, CancellationToken)"/>
    Task<T> RunAsync<T>(string label, Func<Task<T>> work, CancellationToken ct = default);
}
