using System.Collections.Generic;
using System.Linq;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Configuration;
using Hedron.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Hedron.Tests.Composition
{
    /// <summary>
    /// Guards the split hosted-service registration (content-tooling S0). After the
    /// <c>AddHostedService</c> calls were factored out of <see cref="CompositionRoot.Register"/>
    /// into <see cref="CompositionRoot.AddGameplayHostedServices"/>, the full gameplay host
    /// (the telnet <c>Server</c>) must compose exactly its seven hosted services — the split
    /// must not silently drop one. The web authoring host composes a
    /// trimmed set, exercised by launching that host (host plumbing, not unit-tested).
    /// </summary>
    /// <remarks>
    /// Asserts on implementation-type <i>names</i> rather than <c>typeof</c> because some hosted
    /// services (e.g. <c>TelnetServer</c>) are internal to the Server assembly.
    /// </remarks>
    public sealed class HostCompositionTests
    {
        [Fact]
        public void AddGameplayHostedServices_RegistersFullGameplayHostedServiceSet()
        {
            var services = new ServiceCollection();

            services.AddGameplayHostedServices();

            // In order: the loop starts before, and so stops after, everything that posts to it.
            Assert.Equal(
                new[]
                {
                    "PersistenceBootstrap", "WorldContentBootstrap", "RegistryValidationBootstrap",
                    "GameLoop", "PersistenceFlushTimer", "TelnetServer", "HeartbeatBackgroundService",
                },
                HostedServiceNames(services));
        }

        // A factory registration has no ImplementationType; its delegate's return type names it.
        private static List<string> HostedServiceNames(IServiceCollection services) => services
            .Where(d => d.ServiceType == typeof(IHostedService))
            .Select(d => d.ImplementationType?.Name ?? d.ImplementationFactory!.GetType().GenericTypeArguments[1].Name)
            .ToList();

        [Fact]
        public void Only_the_gameplay_host_composes_a_game_loop()
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(TestComposition.BaseSettings).Build();

            var web = new ServiceCollection();
            web.Register(config);
            web.AddContentBootstrapHostedServices();
            var playtest = new ServiceCollection();
            playtest.Register(config);
            playtest.AddWorldBootstrapHostedServices();

            Assert.DoesNotContain(web, d => d.ServiceType == typeof(IGameLoop));
            Assert.DoesNotContain(playtest, d => d.ServiceType == typeof(IGameLoop));
        }

        /// <summary>
        /// PT-1 T9: the world bootstraps have one definition and one order — persistence, then
        /// content, then registry validation — shared by the telnet host and every playtest world.
        /// </summary>
        [Fact]
        public void AddWorldBootstrapHostedServices_RegistersTheThreeBootstrapsInOrder()
        {
            var services = new ServiceCollection();

            services.AddWorldBootstrapHostedServices();

            var names = services
                .Where(d => d.ServiceType == typeof(IHostedService))
                .Select(d => d.ImplementationType?.Name)
                .ToList();

            Assert.Equal(new[] { "PersistenceBootstrap", "WorldContentBootstrap", "RegistryValidationBootstrap" }, names);
        }

        [Fact]
        public void AddGameplayHostedServices_StartsWithTheWorldBootstraps()
        {
            var services = new ServiceCollection();

            services.AddGameplayHostedServices();

            var names = services
                .Where(d => d.ServiceType == typeof(IHostedService))
                .Select(d => d.ImplementationType?.Name)
                .Take(3)
                .ToList();

            Assert.Equal(new[] { "PersistenceBootstrap", "WorldContentBootstrap", "RegistryValidationBootstrap" }, names);
        }

        /// <summary>PT-2 G8: the playtest run mode boots its own worlds; it composes no hosted service at all.</summary>
        [Fact]
        public void PlaytestRunMode_composes_no_hosted_service()
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(TestComposition.BaseSettings).Build();

            var services = PlaytestRunMode.ConfigureServices(new ServiceCollection(), config);

            Assert.DoesNotContain(services, d => d.ServiceType == typeof(IHostedService));
        }

        [Fact]
        public void AddContentBootstrapHostedServices_RegistersBootstrapsOnly()
        {
            var services = new ServiceCollection();

            services.AddContentBootstrapHostedServices();

            var implementationTypeNames = services
                .Where(d => d.ServiceType == typeof(IHostedService))
                .Select(d => d.ImplementationType?.Name)
                .ToHashSet();

            // The web authoring host composes only the two startup bootstraps that give the catalog,
            // preview, and registry validation data to work against.
            Assert.Contains("WorldContentBootstrap", implementationTypeNames);
            Assert.Contains("RegistryValidationBootstrap", implementationTypeNames);

            // It must run neither the telnet listener, the heartbeat, nor any persistence service:
            // authoring is off the tick and never touches SQLite.
            Assert.DoesNotContain("TelnetServer", implementationTypeNames);
            Assert.DoesNotContain("HeartbeatBackgroundService", implementationTypeNames);
            Assert.DoesNotContain("PersistenceFlushTimer", implementationTypeNames);
            Assert.DoesNotContain("PersistenceBootstrap", implementationTypeNames);
            Assert.Equal(2, implementationTypeNames.Count);
        }
    }
}
