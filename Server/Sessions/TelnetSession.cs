using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.Modules.Session;
using Hedron.Core.Modules.Account.Systems;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Microsoft.Extensions.Configuration;

namespace Hedron.Server.Sessions
{
    internal sealed class TelnetSession : ISession, IAsyncDisposable
    {
        private readonly TcpClient _client;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private readonly ICommandDispatcher _dispatcher;
        private readonly ISessionEntry _sessionEntry;
        private readonly IAccountSystem _accountSystem;
        private readonly IOutputWriterFactory _outputWriterFactory;
        private readonly IConfiguration _configuration;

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
            IOutputWriterFactory outputWriterFactory,
            IConfiguration configuration,
            bool defaultColor)
        {
            _client = client;
            var stream = client.GetStream();
            _reader = new StreamReader(stream, Encoding.UTF8);
            _writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
            _dispatcher = dispatcher;
            _sessionEntry = sessionEntry;
            _accountSystem = accountSystem;
            _outputWriterFactory = outputWriterFactory;
            _configuration = configuration;
            SupportsColor = defaultColor;
        }

        public async Task SendLineAsync(string text)
        {
            await _writeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await _writer.WriteLineAsync(text).ConfigureAwait(false);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            try
            {
                var loginFlow = new LoginFlow(
                    this, _reader, _accountSystem, _outputWriterFactory, _sessionEntry, _configuration);

                var loginResult = await loginFlow.RunAsync(cancellationToken).ConfigureAwait(false);
                if (loginResult is null) return;

                _characterName = loginResult.CharacterName;
                PlayerEntityId = loginResult.CharacterEntityId;

                await _sessionEntry.EnterWorldAsync(this, loginResult.AccountEntityId, loginResult.CharacterName)
                    .ConfigureAwait(false);

                while (!cancellationToken.IsCancellationRequested)
                {
                    var line = await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                    if (line is null) break;
                    await _dispatcher.DispatchAsync(this, line).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
            finally
            {
                await HandleDisconnectAsync().ConfigureAwait(false);
            }
        }

        private Task HandleDisconnectAsync()
            => _sessionEntry.LeaveWorldAsync(this, _characterName);

        public async ValueTask DisposeAsync()
        {
            await _writer.DisposeAsync().ConfigureAwait(false);
            _reader.Dispose();
            _client.Dispose();
            _writeLock.Dispose();
        }
    }
}
