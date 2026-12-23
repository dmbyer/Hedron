using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core.Modules.Time;
using Hedron.Server;
using Hedron.Tests.Harness;
using Hedron.Tests.Playtest;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Composition
{
    /// <summary>
    /// The <c>Heartbeat</c> section binds to <see cref="HeartbeatOptions"/>, and a non-positive
    /// interval is refused with the key's name by every reader.
    /// </summary>
    public sealed class HeartbeatOptionsTests
    {
        private static IConfiguration Configuration(string? intervalMs)
        {
            var settings = new Dictionary<string, string?>(TestComposition.BaseSettings);
            settings.Remove("Heartbeat:IntervalMs");
            if (intervalMs != null)
                settings["Heartbeat:IntervalMs"] = intervalMs;
            return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        }

        private static ServiceProvider Compose(IConfiguration configuration)
        {
            var services = new ServiceCollection();
            services.AddSingleton(configuration);
            services.AddLogging();
            services.Register(configuration);
            return services.BuildServiceProvider();
        }

        [Theory]
        [InlineData("750", 750)]
        [InlineData(null, HeartbeatOptions.DefaultIntervalMs)]
        public void The_interval_binds_and_defaults_when_absent(string? configured, int expected)
        {
            var configuration = Configuration(configured);
            using var provider = Compose(configuration);

            Assert.Equal(expected, provider.GetRequiredService<IOptions<HeartbeatOptions>>().Value.IntervalMs);
            Assert.Equal(TimeSpan.FromMilliseconds(expected), HeartbeatOptions.FromConfiguration(configuration).Interval);
        }

        [Fact]
        public void No_configuration_gives_the_default()
        {
            Assert.Equal(HeartbeatOptions.DefaultIntervalMs, HeartbeatOptions.FromConfiguration(null).IntervalMs);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-1")]
        public void A_non_positive_interval_throws_naming_the_key_on_first_read(string configured)
        {
            var configuration = Configuration(configured);
            using var provider = Compose(configuration);
            var options = provider.GetRequiredService<IOptions<HeartbeatOptions>>();

            var fromOptions = Assert.Throws<OptionsValidationException>(() => options.Value);
            var fromConfiguration = Assert.Throws<InvalidOperationException>(
                () => HeartbeatOptions.FromConfiguration(configuration));

            Assert.Contains("Heartbeat:IntervalMs", fromOptions.Message);
            Assert.Contains("Heartbeat:IntervalMs", fromConfiguration.Message);
        }

        [Fact]
        public async Task A_playtest_world_refuses_a_zero_interval()
        {
            var options = PlaytestHarness.Options(TestComposition.GameWorldDirectory())
                with { BaseConfiguration = Configuration("0") };

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => PlaytestHarness.CreateAsync(options));

            Assert.Contains("Heartbeat:IntervalMs", exception.Message);
        }
    }
}
