using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// The inversion point between the playtest harness (Core) and the composition root (Server).
    /// The implementation builds one world container from the shared engine composition —
    /// <c>Register</c>, the caller's overrides, the world bootstraps — subscribes every gameplay
    /// handler, and boots it exactly as the generic host would (construct every hosted service,
    /// then start each in registration order). Only abstraction types cross this seam, so Core
    /// takes no hosting or container package reference.
    /// </summary>
    public interface IPlaytestEngineComposer
    {
        Task<IPlaytestEngine> ComposeAndBootAsync(
            IConfiguration? baseConfiguration,
            IReadOnlyDictionary<string, string?> overlay,
            Action<IServiceCollection> overrides,
            CancellationToken ct);
    }

    /// <summary>A booted world container. Disposing stops the bootstraps in reverse order and disposes the provider.</summary>
    public interface IPlaytestEngine : IAsyncDisposable
    {
        IServiceProvider Services { get; }
    }
}
