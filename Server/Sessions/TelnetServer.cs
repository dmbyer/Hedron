using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Modules.Session;
using Hedron.Core.Modules.Account.Systems;
using Hedron.Core.Output;
using Hedron.Core.Systems;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hedron.Server.Sessions
{
    internal sealed class TelnetServer : BackgroundService
    {
        private static readonly TimeSpan SessionStopLimit = TimeSpan.FromSeconds(5);

        private readonly ICommandDispatcher _dispatcher;
        private readonly ISessionEntry _sessionEntry;
        private readonly IAccountSystem _accountSystem;
        private readonly IPasswordHasher _passwordHasher;
        private readonly IOutputWriterFactory _outputWriterFactory;
        private readonly IConfiguration _configuration;
        private readonly IGameLoop _loop;
        private readonly ISessionBufferRegistry _bufferRegistry;
        private readonly TimeProvider _time;
        private readonly ILogger<TelnetServer> _logger;
        private readonly bool _defaultColor;
        private readonly TelnetOptions _options;

        private readonly TaskCompletionSource<IPEndPoint> _boundEndpoint =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly object _sessionsGate = new();
        private readonly HashSet<Task> _sessions = new();

        public TelnetServer(
            ICommandDispatcher dispatcher,
            ISessionEntry sessionEntry,
            IAccountSystem accountSystem,
            IPasswordHasher passwordHasher,
            IOutputWriterFactory outputWriterFactory,
            IConfiguration configuration,
            IGameLoop loop,
            ISessionBufferRegistry bufferRegistry,
            TimeProvider time,
            ILogger<TelnetServer> logger,
            IOptions<OutputConfiguration> outputConfig,
            IOptions<TelnetOptions> telnetOptions)
        {
            _dispatcher = dispatcher;
            _sessionEntry = sessionEntry;
            _accountSystem = accountSystem;
            _passwordHasher = passwordHasher;
            _outputWriterFactory = outputWriterFactory;
            _configuration = configuration;
            _loop = loop;
            _bufferRegistry = bufferRegistry;
            _time = time;
            _logger = logger;
            _defaultColor = outputConfig.Value.DefaultColor;
            _options = telnetOptions.Value;
        }

        /// <summary>Completes with the listening endpoint, so a test can bind port 0.</summary>
        internal Task<IPEndPoint> BoundEndpoint => _boundEndpoint.Task;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var listener = new TcpListener(IPAddress.Parse(_options.BindAddress), _options.Port);
            listener.Start();
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            _boundEndpoint.TrySetResult(endpoint);
            _logger.LogInformation("Telnet listener started on {Endpoint}", endpoint);

            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(stoppingToken).ConfigureAwait(false);
                    Track(HandleClientAsync(client, stoppingToken));
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                listener.Stop();
                _logger.LogInformation("Telnet listener stopped");
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            // Ends the accept loop first, so no session is added while they are awaited.
            await base.StopAsync(cancellationToken).ConfigureAwait(false);

            Task[] open;
            lock (_sessionsGate)
                open = _sessions.ToArray();

            try
            {
                await Task.WhenAll(open)
                    .WaitAsync(SessionStopLimit, _time, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _logger.LogError("TelnetServer: sessions did not end within {Limit}.", SessionStopLimit);
            }
            catch (OperationCanceledException)
            {
                _logger.LogError("TelnetServer: shutdown was cut off before every session ended.");
            }
        }

        private void Track(Task session)
        {
            lock (_sessionsGate)
                _sessions.Add(session);

            session.ContinueWith(
                ended =>
                {
                    lock (_sessionsGate)
                        _sessions.Remove(ended);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken stoppingToken)
        {
            try
            {
                using (client)
                {
                    await using var session = new TelnetSession(
                        client, _dispatcher, _sessionEntry,
                        _accountSystem, _passwordHasher, _outputWriterFactory, _configuration,
                        _loop, _bufferRegistry, _logger, _defaultColor, _time);
                    await session.RunAsync(stoppingToken).ConfigureAwait(false);
                }
            }
            catch (GameLoopClosedException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Telnet session faulted.");
            }
        }
    }
}
