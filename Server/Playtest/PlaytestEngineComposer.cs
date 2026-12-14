using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Hedron.Server.Playtest;

/// <summary>
/// Composes and boots one playtest world container from the shared engine composition — the only
/// code that calls <see cref="CompositionRoot.Register"/>, <see cref="CompositionRoot.AddWorldBootstrapHostedServices"/>
/// and <see cref="CompositionRoot.SubscribeGameplayHandlers"/> for a world. Boot mirrors the
/// generic host: subscribe, construct every hosted service, then start each in registration order.
/// The telnet listener, wall-clock heartbeat and flush timer are never registered.
/// </summary>
public sealed class PlaytestEngineComposer : IPlaytestEngineComposer
{
    public async Task<IPlaytestEngine> ComposeAndBootAsync(
        IConfiguration? baseConfiguration,
        IReadOnlyDictionary<string, string?> overlay,
        Action<IServiceCollection> overrides,
        CancellationToken ct)
    {
        var builder = new ConfigurationBuilder();
        if (baseConfiguration != null)
            builder.AddConfiguration(baseConfiguration);
        builder.AddInMemoryCollection(overlay);
        IConfiguration configuration = builder.Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.Register(configuration);
        overrides(services);
        services.AddWorldBootstrapHostedServices();

        var provider = services.BuildServiceProvider();
        var started = new List<IHostedService>();
        try
        {
            provider.SubscribeGameplayHandlers();
            provider.SubscribePlaytestObservers();

            // Construct every hosted service before starting any, as the generic host does:
            // RegistryValidationBootstrap's constructor forces the balance-standards load.
            var hosted = provider.GetServices<IHostedService>().ToList();
            foreach (var service in hosted)
            {
                await service.StartAsync(ct).ConfigureAwait(false);
                started.Add(service);
            }

            return new Engine(provider, started);
        }
        catch
        {
            await new Engine(provider, started).DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private sealed class Engine : IPlaytestEngine
    {
        private readonly ServiceProvider _provider;
        private readonly IReadOnlyList<IHostedService> _started;
        private bool _disposed;

        public Engine(ServiceProvider provider, IReadOnlyList<IHostedService> started)
        {
            _provider = provider;
            _started = started;
        }

        public IServiceProvider Services => _provider;

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                for (var i = _started.Count - 1; i >= 0; i--)
                    await _started[i].StopAsync(CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                await _provider.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
