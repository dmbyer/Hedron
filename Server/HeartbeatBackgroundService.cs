using System;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Events;
using Hedron.Core.Modules.Time;
using Hedron.Core.Modules.Time.Events;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hedron.Server
{
    /// <summary>
    /// Initiator that drives the shared game clock by publishing <see cref="HeartbeatTickEvent"/>
    /// at a configurable interval via a <see cref="PeriodicTimer"/>.
    /// </summary>
    /// <remarks>
    /// Interval comes from <see cref="HeartbeatOptions"/> (<c>Heartbeat:IntervalMs</c>).
    /// Registered last in the hosted-service queue so the first tick cannot land before the world
    /// is fully seeded and the telnet listener is open.
    /// </remarks>
    public sealed class HeartbeatBackgroundService : BackgroundService
    {
        private readonly IEventBus _eventBus;
        private readonly ILogger<HeartbeatBackgroundService> _logger;
        private readonly TimeSpan _interval;

        public HeartbeatBackgroundService(
            IEventBus eventBus,
            IOptions<HeartbeatOptions> options,
            ILogger<HeartbeatBackgroundService> logger)
        {
            _eventBus = eventBus;
            _logger = logger;
            _interval = options.Value.Interval;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "HeartbeatBackgroundService: started; interval = {Interval}.",
                _interval);

            var lastTimestamp = DateTimeOffset.UtcNow;
            long tickId = 0;
            using var timer = new PeriodicTimer(_interval);

            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    var now = DateTimeOffset.UtcNow;
                    var elapsed = now - lastTimestamp;
                    lastTimestamp = now;
                    tickId++;

                    try
                    {
                        await _eventBus.PublishAsync(new HeartbeatTickEvent(tickId, now, elapsed));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(
                            ex,
                            "HeartbeatBackgroundService: unhandled exception dispatching tick {TickId}.",
                            tickId);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown — host cancelled stoppingToken.
            }

            _logger.LogInformation("HeartbeatBackgroundService: stopped.");
        }
    }
}
