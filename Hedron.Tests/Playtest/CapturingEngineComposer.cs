using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Server.Playtest;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// Test-only inspection seam: wraps the real <see cref="PlaytestEngineComposer"/> and keeps the
    /// booted container and the overlay, so tests can assert world state that R4 keeps off the
    /// world API. Production code never sees the provider.
    /// </summary>
    public sealed class CapturingEngineComposer : IPlaytestEngineComposer
    {
        private readonly PlaytestEngineComposer _inner = new();

        public IServiceProvider? Services { get; private set; }

        public IReadOnlyDictionary<string, string?>? Overlay { get; private set; }

        public T Get<T>() where T : notnull =>
            (Services ?? throw new InvalidOperationException("No world has been composed yet.")).GetRequiredService<T>();

        public async Task<IPlaytestEngine> ComposeAndBootAsync(
            IConfiguration? baseConfiguration,
            IReadOnlyDictionary<string, string?> overlay,
            Action<IServiceCollection> overrides,
            CancellationToken ct)
        {
            Overlay = overlay;
            var engine = await _inner.ComposeAndBootAsync(baseConfiguration, overlay, overrides, ct);
            Services = engine.Services;
            return engine;
        }
    }
}
