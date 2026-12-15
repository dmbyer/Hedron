using System;
using System.Collections.Generic;
using System.IO;
using Hedron.Server;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hedron.Tests.Harness
{
    /// <summary>
    /// Builds the live composition (<see cref="CompositionRoot.Register"/>, optionally plus
    /// <see cref="CompositionRoot.SubscribeGameplayHandlers"/>) over an in-memory configuration that
    /// never touches the checkout. Hosted services are not started. For composition guards only —
    /// gameplay tests use the playtest world or hand-built systems.
    /// </summary>
    public static class TestComposition
    {
        public static IReadOnlyDictionary<string, string?> BaseSettings { get; } = new Dictionary<string, string?>
        {
            ["Output:DefaultColor"] = "true",
            ["Persistence:FlushIntervalSeconds"] = "60",
            ["Persistence:DatabasePath"] = ":memory:",
            ["Paths:DataDirectory"] = Path.Combine(Path.GetTempPath(), "hedron-test-composition-unused"),
            ["Admin:PrivilegedNames:0"] = "admin",
            ["Heartbeat:IntervalMs"] = "2000",
            // The shipped hosts' starter list (appsettings.json owns it; the compiled default is empty).
            ["CharacterDefaults:StartingAbilities:0"] = "kick",
            ["CharacterDefaults:StartingAbilities:1"] = "empower",
            ["Logging:LogLevel:Default"] = "Warning",
        };

        public static IConfiguration BuildConfiguration() =>
            new ConfigurationBuilder().AddInMemoryCollection(BaseSettings).Build();

        /// <summary>Returns the service collection and the built provider of the live composition.</summary>
        public static (IServiceCollection Services, ServiceProvider Provider) Build(bool subscribe)
        {
            var config = BuildConfiguration();
            var services = new ServiceCollection();
            services.AddSingleton(config);
            services.AddLogging();
            services.Register(config);
            var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false });
            if (subscribe)
                provider.SubscribeGameplayHandlers();
            return (services, provider);
        }

        /// <summary>Walks up from the test binary to the directory holding <c>Hedron.sln</c>.</summary>
        public static string FindRepositoryRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Hedron.sln")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new InvalidOperationException("Could not locate Hedron.sln above the test binaries.");
        }

        /// <summary>The committed game world: <c>&lt;root&gt;/content/world</c>.</summary>
        public static string GameWorldDirectory() => Path.Combine(FindRepositoryRoot(), "content", "world");

        /// <summary>Recursively copies <paramref name="source"/> into <paramref name="destination"/>.</summary>
        public static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(destination, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }
    }
}
