using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Commands.Events;
using Hedron.Core.Events;
using Hedron.Core.Modules.Account.Events;
using Hedron.Core.Modules.Session.Events;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Systems;
using Hedron.Server;
using Hedron.Server.Sessions;
using Hedron.Tests.Harness;
using Hedron.Tests.Playtest;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hedron.Tests.GameServer
{
    /// <summary>
    /// The whole telnet host as <c>Program</c> composes it, listening on a loopback port over the
    /// fixture world. Several hosts may share one <see cref="PlaytestFixtureContent"/>, and with it
    /// one database.
    /// </summary>
    internal sealed class GameHost : IAsyncDisposable
    {
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private readonly List<TelnetClient> _clients = new();
        private readonly IHost _host;
        private IPEndPoint _endpoint = null!;
        private bool _stopped;

        private GameHost(IHost host, ErrorLog errors)
        {
            _host = host;
            Errors = errors;
        }

        public LoopProbe Probe => Get<LoopProbe>();

        /// <summary>Everything logged at Error or above.</summary>
        public ErrorLog Errors { get; }

        public T Get<T>() where T : notnull => _host.Services.GetRequiredService<T>();

        /// <param name="settings">Overrides on top of the fixture settings.</param>
        /// <param name="services">Test doubles; they are registered after the live composition, so they win.</param>
        public static async Task<GameHost> StartAsync(
            PlaytestFixtureContent content,
            IReadOnlyDictionary<string, string?>? settings = null,
            Action<IServiceCollection>? services = null)
        {
            var values = new Dictionary<string, string?>(TestComposition.BaseSettings)
            {
                ["Output:DefaultColor"] = "false",
                ["Persistence:DatabasePath"] = Path.Combine(content.Directory, "hedron.db"),
                ["Persistence:FlushIntervalSeconds"] = "3600",
                ["World:ContentDirectory"] = content.Directory,
                ["World:StartingRoomBlueprintId"] = PlaytestFixtureContent.StartRoomId,
                ["Heartbeat:IntervalMs"] = "20",
                ["Server:Port"] = "0",
                ["Server:BindAddress"] = "127.0.0.1",
            };
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
                values[key] = value;

            var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            var errors = new ErrorLog();
            var host = new HostBuilder()
                .ConfigureLogging(logging => logging.AddProvider(errors))
                .ConfigureServices(collection =>
                {
                    collection.AddSingleton<IConfiguration>(config);
                    collection.Register(config);
                    collection.AddSingleton<LoopProbe>();
                    services?.Invoke(collection);
                    collection.AddGameplayHostedServices();
                })
                .Build();
            host.Services.SubscribeGameplayHandlers();

            var game = new GameHost(host, errors);
            game.Probe.Subscribe(host.Services.GetRequiredService<IEventBus>());
            await host.StartAsync().WaitAsync(Timeout);
            game._endpoint = await host.Services.GetServices<IHostedService>()
                .OfType<TelnetServer>().Single()
                .BoundEndpoint.WaitAsync(Timeout);
            return game;
        }

        public async Task<TelnetClient> ConnectAsync()
        {
            var client = await TelnetClient.ConnectAsync(_endpoint).WaitAsync(Timeout);
            _clients.Add(client);
            return client;
        }

        public Task BeginStop() => _host.StopAsync();

        public async Task StopAsync()
        {
            if (_stopped)
                return;
            _stopped = true;
            await _host.StopAsync().WaitAsync(Timeout);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var client in _clients)
                client.Dispose();
            try
            {
                await StopAsync();
            }
            catch (Exception)
            {
                // Tests about stopping call StopAsync themselves. Here it would replace the
                // failure that is already unwinding the test.
            }
            _host.Dispose();
            SqliteConnection.ClearAllPools();
        }
    }

    /// <summary>A telnet client over a real socket that reads continuously, so it never stalls the server.</summary>
    internal sealed class TelnetClient : IDisposable
    {
        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly object _gate = new();
        private readonly StringBuilder _received = new();
        private readonly List<(string Text, int From, TaskCompletionSource<int> Signal)> _waiters = new();

        private TelnetClient(TcpClient tcp)
        {
            _tcp = tcp;
            _stream = tcp.GetStream();
            _ = ReadAsync();
        }

        public static async Task<TelnetClient> ConnectAsync(IPEndPoint endpoint)
        {
            var tcp = new TcpClient();
            await tcp.ConnectAsync(endpoint);
            return new TelnetClient(tcp);
        }

        public string Received
        {
            get { lock (_gate) return _received.ToString(); }
        }

        public void Send(params string[] lines)
        {
            var bytes = Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => line + "\r\n")));
            _stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>Completes with the position just past the first <paramref name="text"/> at or after <paramref name="from"/>.</summary>
        public Task<int> WaitForAsync(string text, int from = 0)
        {
            var signal = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate)
            {
                _waiters.Add((text, from, signal));
                Signal();
            }

            return signal.Task.WaitAsync(GameHost.Timeout);
        }

        public void Dispose() => _tcp.Dispose();

        private void Signal()
        {
            var received = _received.ToString();
            foreach (var waiter in _waiters.ToList())
            {
                if (waiter.From > received.Length)
                    continue;
                var at = received.IndexOf(waiter.Text, waiter.From, StringComparison.Ordinal);
                if (at < 0)
                    continue;
                _waiters.Remove(waiter);
                waiter.Signal.TrySetResult(at + waiter.Text.Length);
            }
        }

        private async Task ReadAsync()
        {
            var buffer = new byte[4096];
            var chars = new char[4096];
            var decoder = Encoding.UTF8.GetDecoder();
            try
            {
                int read;
                while ((read = await _stream.ReadAsync(buffer)) > 0)
                {
                    var count = decoder.GetChars(buffer, 0, read, chars, 0);
                    lock (_gate)
                    {
                        _received.Append(chars, 0, count);
                        Signal();
                    }
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
        }
    }

    /// <summary>
    /// Watches for two pieces of world work running at once, and records what ran. Each observation
    /// enters, yields so that a concurrent one has a chance to enter too, then leaves.
    /// </summary>
    internal sealed class LoopProbe :
        IEventHandler<CommandExecutedEvent>,
        IEventHandler<HeartbeatTickEvent>,
        IEventHandler<PlayerConnectedEvent>,
        IEventHandler<PlayerDisconnectedEvent>,
        IEventHandler<CharacterCreatedEvent>
    {
        private readonly object _gate = new();
        private readonly List<(Func<bool> Done, TaskCompletionSource Signal)> _waiters = new();
        private readonly Dictionary<uint, List<string>> _commands = new();
        private readonly Dictionary<string, uint> _connected = new();
        private int _inside;
        private Exception? _overlap;

        public int Priority => int.MaxValue;

        public int MostAtOnce { get; private set; }
        public int Ticks { get; private set; }
        public ConcurrentQueue<uint> Disconnected { get; } = new();

        public void Subscribe(IEventBus bus)
        {
            bus.Subscribe<CommandExecutedEvent>(this);
            bus.Subscribe<HeartbeatTickEvent>(this);
            bus.Subscribe<PlayerConnectedEvent>(this);
            bus.Subscribe<PlayerDisconnectedEvent>(this);
            bus.Subscribe<CharacterCreatedEvent>(this);
        }

        /// <summary>Holds the shared counter across <paramref name="work"/>.</summary>
        public async Task ObserveAsync(Func<Task> work)
        {
            lock (_gate)
            {
                MostAtOnce = Math.Max(MostAtOnce, ++_inside);
                if (_inside > 1)
                    FailWaiters();
            }

            try
            {
                for (var i = 0; i < 5; i++)
                    await Task.Yield();
                await work();
            }
            finally
            {
                lock (_gate)
                    _inside--;
            }
        }

        public Task<uint> ConnectedAsync(string name) =>
            WhenAsync(() => _connected.ContainsKey(name), () => _connected[name]);

        public Task CommandsAsync(uint playerId, int count) =>
            WhenAsync(() => _commands.TryGetValue(playerId, out var seen) && seen.Count >= count, () => 0u);

        public Task TicksAsync(int count) => WhenAsync(() => Ticks >= count, () => 0u);

        public IReadOnlyList<string> CommandsOf(uint playerId)
        {
            lock (_gate)
                return _commands[playerId].ToList();
        }

        public Task HandleAsync(CommandExecutedEvent e) => RecordAsync(() =>
        {
            if (!_commands.TryGetValue(e.InvokerEntityId, out var seen))
                _commands[e.InvokerEntityId] = seen = new List<string>();
            seen.Add(e.Verb);
        });

        public Task HandleAsync(HeartbeatTickEvent e) => RecordAsync(() => Ticks++);

        public Task HandleAsync(PlayerConnectedEvent e) => RecordAsync(() => _connected[e.Name] = e.PlayerEntityId);

        public Task HandleAsync(PlayerDisconnectedEvent e) => RecordAsync(() => Disconnected.Enqueue(e.PlayerEntityId));

        public Task HandleAsync(CharacterCreatedEvent e) => RecordAsync(() => { });

        private Task RecordAsync(Action record) => ObserveAsync(() =>
        {
            lock (_gate)
            {
                record();
                foreach (var waiter in _waiters.Where(w => w.Done()).ToList())
                {
                    _waiters.Remove(waiter);
                    waiter.Signal.TrySetResult();
                }
            }

            return Task.CompletedTask;
        });

        // A world with two writers may never reach what a test is waiting for, so say why at once.
        private void FailWaiters()
        {
            _overlap ??= new InvalidOperationException("Two pieces of world work ran at once.");
            foreach (var waiter in _waiters)
                waiter.Signal.TrySetException(_overlap);
            _waiters.Clear();
        }

        private async Task<uint> WhenAsync(Func<bool> done, Func<uint> result)
        {
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate)
            {
                if (_overlap is not null)
                    signal.SetException(_overlap);
                else if (done())
                    signal.SetResult();
                else
                    _waiters.Add((done, signal));
            }

            await signal.Task.WaitAsync(GameHost.Timeout);
            lock (_gate)
                return result();
        }
    }

    internal sealed class ErrorLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error && logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
                Entries.Enqueue($"{formatter(state, exception)} {exception}");
        }

        public void Dispose() { }
    }
}
