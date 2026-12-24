using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Modules.Session;
using Hedron.Core.Modules.Account.Systems;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Hedron.Core.Systems;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Hedron.Server.Sessions
{
    /// <summary>
    /// One telnet connection. World work is posted to the game loop; output is queued and written
    /// by the session's own task, so a client that stops reading stalls only itself.
    /// </summary>
    internal sealed class TelnetSession : ISession, IAsyncDisposable
    {
        internal const int OutgoingCapacity = 1024;
        internal static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(2);

        private readonly Action _close;
        private readonly TimeProvider _time;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;
        private readonly ICommandDispatcher _dispatcher;
        private readonly ISessionEntry _sessionEntry;
        private readonly IAccountSystem _accountSystem;
        private readonly IPasswordHasher _passwordHasher;
        private readonly IOutputWriterFactory _outputWriterFactory;
        private readonly IConfiguration _configuration;
        private readonly IGameLoop _loop;
        private readonly ISessionBufferRegistry _bufferRegistry;
        private readonly ILogger _logger;

        private readonly Channel<string> _outgoing;
        private readonly Task _writing;

        // Guards the closed check, the abort signal and disposal of its source, so a late send
        // cannot signal a disposed source.
        private readonly object _gate = new();
        private readonly CancellationTokenSource _abort = new();
        private readonly CancellationToken _aborting;
        private Task _signalling = Task.CompletedTask;
        private bool _closed;
        private volatile bool _aborted;
        private bool _disposed;

        private Task? _closeTask;
        private string _characterName = string.Empty;

        public Guid SessionId { get; } = Guid.NewGuid();
        public uint PlayerEntityId { get; private set; }
        public string TransportKey => "telnet";

        /// <summary>
        /// Whether ANSI color codes are sent to this client. Defaults from
        /// <c>Output:DefaultColor</c>. Setter seam exists for a future <c>/color off</c> command.
        /// </summary>
        public bool SupportsColor { get; private set; }

        public TelnetSession(
            TcpClient client,
            ICommandDispatcher dispatcher,
            ISessionEntry sessionEntry,
            IAccountSystem accountSystem,
            IPasswordHasher passwordHasher,
            IOutputWriterFactory outputWriterFactory,
            IConfiguration configuration,
            IGameLoop loop,
            ISessionBufferRegistry bufferRegistry,
            ILogger logger,
            bool defaultColor,
            TimeProvider time)
            : this(client.GetStream(), client.Close, OutgoingCapacity, time,
                dispatcher, sessionEntry, accountSystem, passwordHasher, outputWriterFactory, configuration,
                loop, bufferRegistry, logger, defaultColor)
        {
        }

        /// <param name="close">Closes the transport; a pending write on <paramref name="stream"/> may or may not end.</param>
        internal TelnetSession(
            Stream stream,
            Action close,
            int queueCapacity,
            TimeProvider time,
            ICommandDispatcher dispatcher,
            ISessionEntry sessionEntry,
            IAccountSystem accountSystem,
            IPasswordHasher passwordHasher,
            IOutputWriterFactory outputWriterFactory,
            IConfiguration configuration,
            IGameLoop loop,
            ISessionBufferRegistry bufferRegistry,
            ILogger logger,
            bool defaultColor)
        {
            _close = close;
            _time = time;
            _reader = new StreamReader(stream, Encoding.UTF8);
            _writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
            _dispatcher = dispatcher;
            _sessionEntry = sessionEntry;
            _accountSystem = accountSystem;
            _passwordHasher = passwordHasher;
            _outputWriterFactory = outputWriterFactory;
            _configuration = configuration;
            _loop = loop;
            _bufferRegistry = bufferRegistry;
            _logger = logger;
            SupportsColor = defaultColor;

            _aborting = _abort.Token;
            // The default full mode makes TryWrite report a full queue instead of dropping a line.
            _outgoing = Channel.CreateBounded<string>(
                new BoundedChannelOptions(queueCapacity) { SingleReader = true });
            _writing = WriteQueuedAsync();
        }

        /// <summary>Queues the line. Never waits or throws, because callers run on the game loop.</summary>
        public Task SendLineAsync(string text)
        {
            lock (_gate)
            {
                if (_closed || _outgoing.Writer.TryWrite(text))
                    return Task.CompletedTask;

                Abort();
            }

            _logger.LogWarning(
                "TelnetSession {SessionId}: outgoing queue full; disconnecting a client that is not reading.",
                SessionId);
            return Task.CompletedTask;
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            using var ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _aborting);
            var ct = ending.Token;
            try
            {
                var loginFlow = new LoginFlow(
                    this, _reader, _accountSystem, _outputWriterFactory, _sessionEntry, _loop, _passwordHasher,
                    _configuration);

                var loginResult = await loginFlow.RunAsync(ct).ConfigureAwait(false);
                if (loginResult is null) return;

                _characterName = loginResult.CharacterName;
                PlayerEntityId = loginResult.CharacterEntityId;

                await _loop.RunAsync("enter", () =>
                        _sessionEntry.EnterWorldAsync(this, loginResult.AccountEntityId, loginResult.CharacterName))
                    .ConfigureAwait(false);

                // Checked before each read: buffered lines are returned without observing the token.
                while (!ct.IsCancellationRequested)
                {
                    var line = await _reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line is null) break;
                    await _loop.RunAsync($"command {Verb(line)}", () => _dispatcher.DispatchAsync(this, line))
                        .ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
            finally
            {
                try
                {
                    await LeaveAsync().ConfigureAwait(false);
                }
                finally
                {
                    await CloseAsync().ConfigureAwait(false);
                    _bufferRegistry.Release(SessionId);
                }
            }
        }

        // No cancellation token: a connection that is ending still has to leave the world.
        private Task LeaveAsync()
            => PlayerEntityId == 0
                ? Task.CompletedTask
                : _loop.RunAsync("leave", () => _sessionEntry.LeaveWorldAsync(this, _characterName));

        // Only the verb: the rest of a line can hold anything a player typed.
        private static string Verb(string line)
        {
            var trimmed = line.Trim();
            var space = trimmed.IndexOf(' ');
            return space < 0 ? trimmed : trimmed[..space];
        }

        private async Task WriteQueuedAsync()
        {
            try
            {
                await foreach (var line in _outgoing.Reader.ReadAllAsync(_aborting).ConfigureAwait(false))
                    await _writer.WriteLineAsync(line).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _logger.LogInformation(ex, "TelnetSession {SessionId}: write failed; disconnecting.", SessionId);
                lock (_gate)
                    Abort();
            }
        }

        /// <summary>Call under <see cref="_gate"/>.</summary>
        private void Abort()
        {
            if (_disposed || _aborted) return;

            _aborted = true;
            _closed = true;
            _outgoing.Writer.TryComplete();
            // CancelAsync, so that no session code resumes inline on the thread that sent.
            _signalling = _abort.CancelAsync();
        }

        private Task CloseAsync() => _closeTask ??= CloseTransportAsync();

        private async Task CloseTransportAsync()
        {
            lock (_gate)
            {
                _closed = true;
                _outgoing.Writer.TryComplete();
            }

            var drained = false;
            if (!_aborted)
            {
                try
                {
                    await _writing.WaitAsync(DrainLimit, _time).ConfigureAwait(false);
                    drained = true;
                }
                catch (TimeoutException)
                {
                    _logger.LogWarning(
                        "TelnetSession {SessionId}: queued output not sent within {Limit}; closing.",
                        SessionId, DrainLimit);
                }
            }

            // Unless the queue drained, the writer is left undisposed: disposing it flushes, which
            // can block on a client that is not reading. Closing the transport comes first.
            if (drained && !_aborted)
            {
                try
                {
                    await _writer.DisposeAsync().ConfigureAwait(false);
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            }

            _close();
            _reader.Dispose();
        }

        public async ValueTask DisposeAsync()
        {
            await CloseAsync().ConfigureAwait(false);

            Task signalling;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                signalling = _signalling;
            }

            await signalling.ConfigureAwait(false);
            _abort.Dispose();
        }
    }
}
