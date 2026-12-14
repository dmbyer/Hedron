using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Hedron.Server;

/// <summary>
/// Composition root.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // Headless one-shot run-modes branch before the listener host is built (INV-10 no-chain
        // Initiator): they compose DI, run one operation, and exit — no telnet/heartbeat.
        if (GenerationRunMode.Matches(args))
        {
            var configuration = RunModeConfiguration.Build(
                AppContext.BaseDirectory, RunModeConfiguration.CurrentEnvironmentName());
            return await GenerationRunMode.RunAsync(args, configuration);
        }

        if (SimulateRunMode.Matches(args))
        {
            var configuration = RunModeConfiguration.Build(
                AppContext.BaseDirectory, RunModeConfiguration.CurrentEnvironmentName());
            return await SimulateRunMode.RunAsync(args, configuration);
        }

        if (PlaytestRunMode.Matches(args))
        {
            var configuration = RunModeConfiguration.Build(
                AppContext.BaseDirectory, RunModeConfiguration.CurrentEnvironmentName());
            return await PlaytestRunMode.RunAsync(args, configuration);
        }

        var host = Host.CreateDefaultBuilder(args)
            // Build-output JSON instead of content-root (= working-directory) JSON, so
            // `dotnet run --project Server` from the repo root still loads Server/appsettings*.json.
            .ConfigureAppConfiguration((context, cfg) => RunModeConfiguration.ConfigureHost(
                cfg, AppContext.BaseDirectory, context.HostingEnvironment.EnvironmentName, args))
            .ConfigureServices((context, services) =>
            {
                services.Register(context.Configuration);
                services.AddGameplayHostedServices();
            })
            .Build();

        // Subscribe handlers to the event bus before accepting connections.
        host.Services.SubscribeGameplayHandlers();

        await host.RunAsync();
        return 0;
    }
}

