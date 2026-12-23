using System;
using Microsoft.Extensions.Configuration;

namespace Hedron.Core.Modules.Time
{
    /// <summary>
    /// The shared game clock's interval (<c>Heartbeat</c> configuration section). Every host that
    /// advances timed state reads this type, so one rule decides what a valid interval is.
    /// </summary>
    public sealed class HeartbeatOptions
    {
        public const string SectionName = "Heartbeat";

        public const int DefaultIntervalMs = 2000;

        /// <summary>The one failure message for a non-positive interval.</summary>
        public const string InvalidIntervalMessage = "Heartbeat:IntervalMs must be positive.";

        public int IntervalMs { get; set; } = DefaultIntervalMs;

        public TimeSpan Interval => TimeSpan.FromMilliseconds(IntervalMs);

        /// <summary>The validity rule, shared by the options validation and <see cref="FromConfiguration"/>.</summary>
        public static bool IsValid(HeartbeatOptions options) => options.IntervalMs > 0;

        /// <summary>
        /// Binds and validates the section for callers that read configuration before a container
        /// exists. A <c>null</c> configuration or absent key gives <see cref="DefaultIntervalMs"/>.
        /// </summary>
        /// <exception cref="InvalidOperationException">The interval is not positive.</exception>
        public static HeartbeatOptions FromConfiguration(IConfiguration? configuration)
        {
            var options = new HeartbeatOptions();
            configuration?.GetSection(SectionName).Bind(options);
            if (!IsValid(options))
                throw new InvalidOperationException(InvalidIntervalMessage);
            return options;
        }
    }
}
