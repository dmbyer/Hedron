using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Microsoft.Extensions.DependencyInjection;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// The playtest automation module: the scenario store, metrics, grader, report builder and writer,
    /// the bot policies, the world factory and the runner. Called from <c>CompositionRoot.Register</c>.
    /// It registers no event handler: the recorder is registered only inside each playtest world
    /// (<c>PlaytestWorldFactory</c>) and subscribed by <c>SubscribePlaytestObservers</c>.
    /// </summary>
    public static class PlaytestModule
    {
        public static IServiceCollection AddPlaytestModule(this IServiceCollection services)
        {
            services.AddSingleton<IBotPolicy, AcceptanceWalkerPolicy>();

            services.AddSingleton<IPlaytestScenarioStore, PlaytestScenarioStore>();
            services.AddSingleton<IPlaytestMetricsSystem, PlaytestMetricsSystem>();
            services.AddSingleton<IPlaytestStuckDetector, PlaytestStuckDetector>();
            services.AddSingleton<IPlaytestFindingsBuilder, PlaytestFindingsBuilder>();
            services.AddSingleton<IPlaytestSweepAggregator, PlaytestSweepAggregator>();
            services.AddSingleton<PlaytestSweepWriter>();
            services.AddSingleton<PlaytestSweepRunner>();
            services.AddSingleton<IPlaytestGrader, PlaytestGrader>();
            services.AddSingleton<PlaytestReportBuilder>();
            services.AddSingleton<IPlaytestReportWriter, PlaytestReportWriter>();
            services.AddSingleton<PlaytestWorldFactory>();
            services.AddSingleton<PlaytestRunner>();

            return services;
        }
    }
}
