using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.ECS;
using Hedron.Core.Events;
using Hedron.Core.Modules.Account.Events;
using Hedron.Core.Modules.Account.Systems;
using Hedron.Core.Modules.Persistence;
using Hedron.Core.Modules.Session;
using Hedron.Core.Modules.Session.Events;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Hedron.Core.Systems;
using Hedron.Server;
using Hedron.Server.Sessions;
using Hedron.Tests.Harness;
using Hedron.Tests.Playtest;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.GameServer
{
    /// <summary>
    /// <see cref="TelnetSession"/> over scripted streams and the real composition: a client that
    /// stops reading, queued output at close, and a connection that ends after a reconnect.
    /// </summary>
    public sealed class TelnetSessionTests
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
        private const string Password = "hunter22";

        // ── T4: a client that stops reading ────────────────────────────────────

        [Fact]
        public async Task A_stalled_client_holds_up_nothing_and_is_disconnected_and_saved()
        {
            await using var world = await World.StartAsync();
            var stalled = new ScriptedStream { Stalled = true };
            var normal = new ScriptedStream();
            stalled.Send("no", "stalled", Password, Password, "Stalla");
            var stalledSession = world.Connect(stalled, capacity: 32);
            var stalledRun = stalledSession.RunAsync(CancellationToken.None);
            var stalledId = await world.Events.ConnectedAsync(1).WaitAsync(Timeout);

            normal.Send("no", "walker", Password, Password, "Walker");
            var normalRun = world.Connect(normal).RunAsync(CancellationToken.None);
            await world.Events.ConnectedAsync(2).WaitAsync(Timeout);

            // The logout stamp is what only a save made on the way out can carry.
            world.Clock.Advance(TimeSpan.FromHours(1));
            for (var i = 0; i < 40; i++)
                normal.Send($"say line {i}");

            await normal.WaitForAsync("line 39").WaitAsync(Timeout);
            await world.Loop.RunAsync("test tick", () => world.Get<IEventBus>().PublishAsync(
                new HeartbeatTickEvent(1, world.Clock.UtcNow, TimeSpan.FromSeconds(2)))).WaitAsync(Timeout);
            await stalledRun.WaitAsync(Timeout);

            Assert.True(stalled.Closed);
            Assert.False(normal.Closed);
            Assert.Equal(new[] { stalledId }, world.Events.Disconnected);
            Assert.Equal(world.Clock.UtcNow, await world.SavedLogoutStampAsync(stalledId));

            normal.EndInput();
            await normalRun.WaitAsync(Timeout);
        }

        // ── T5: close ──────────────────────────────────────────────────────────

        [Fact]
        public async Task Output_queued_before_a_normal_close_reaches_the_client_in_order()
        {
            await using var world = await World.StartAsync();
            var stream = new ScriptedStream();
            stream.Send("yes", "nobody", "wrong-one", "nobody", "wrong-two", "nobody", "wrong-three");
            await using var session = world.Connect(stream);

            await session.RunAsync(CancellationToken.None).WaitAsync(Timeout);

            var text = stream.Written;
            var first = text.IndexOf("2 attempt(s)", StringComparison.Ordinal);
            var second = text.IndexOf("1 attempt(s)", StringComparison.Ordinal);
            var last = text.IndexOf("Too many failed attempts", StringComparison.Ordinal);
            Assert.True(first >= 0 && second > first && last > second, text);
            Assert.True(stream.Closed);
            Assert.Empty(world.Buffers.Live);
        }

        [Fact]
        public async Task A_drain_that_never_finishes_closes_once_the_limit_passes()
        {
            await using var world = await World.StartAsync();
            var time = new FakeTimeProvider();
            var stream = new ScriptedStream { Stalled = true };
            var session = world.Connect(stream, time: time);
            await session.SendLineAsync("never sent");

            var closing = session.DisposeAsync().AsTask();
            await time.WhenTimersArmedAsync().WaitAsync(Timeout);
            Assert.False(stream.Closed);
            time.Advance(TelnetSession.DrainLimit);
            await closing.WaitAsync(Timeout);

            Assert.True(stream.Closed);
            // A send after close is ignored.
            await session.SendLineAsync("late");
        }

        [Fact]
        public async Task A_session_whose_leave_faults_still_closes_and_releases_its_buffer()
        {
            await using var world = await World.StartAsync();
            var time = new FakeTimeProvider();
            var stream = new ScriptedStream();
            stream.Send("no", "faulty", Password, Password, "Faulty");
            var session = world.Connect(stream, time: time,
                entry: new FaultingLeave(world.Get<ISessionEntry>()));
            var run = session.RunAsync(CancellationToken.None);
            await world.Events.ConnectedAsync(1).WaitAsync(Timeout);
            stream.Stalled = true;

            stream.Send("look");
            stream.EndInput();
            await time.WhenTimersArmedAsync().WaitAsync(Timeout);
            time.Advance(TelnetSession.DrainLimit);

            await Assert.ThrowsAsync<InvalidDataException>(() => run.WaitAsync(Timeout));
            Assert.True(stream.Closed);
            Assert.Empty(world.Buffers.Live);
            await session.DisposeAsync();
        }

        // ── T5: reconnect ──────────────────────────────────────────────────────

        [Fact]
        public async Task An_old_connection_ending_after_a_reconnect_leaves_the_new_one_in_the_world()
        {
            await using var world = await World.StartAsync();
            var (old, oldRun, fresh, freshSession, freshRun, id) = await ReconnectAsync(world);

            old.EndInput();
            await oldRun.WaitAsync(Timeout);

            Assert.Same(freshSession, world.Get<ISessionManager>().GetSession(id));
            Assert.Empty(world.Events.Disconnected);

            fresh.EndInput();
            await freshRun.WaitAsync(Timeout);

            Assert.Equal(new[] { id }, world.Events.Disconnected);
            Assert.Empty(world.Buffers.Live);
        }

        [Fact]
        public async Task An_old_connection_ending_after_the_new_one_left_announces_no_second_departure()
        {
            await using var world = await World.StartAsync();
            var (old, oldRun, fresh, _, freshRun, id) = await ReconnectAsync(world);

            fresh.EndInput();
            await freshRun.WaitAsync(Timeout);
            old.EndInput();
            await oldRun.WaitAsync(Timeout);

            Assert.Equal(new[] { id }, world.Events.Disconnected);
            Assert.Null(world.Get<ISessionManager>().GetSession(id));
            Assert.Empty(world.Buffers.Live);
        }

        private static async Task<(ScriptedStream Old, Task OldRun, ScriptedStream Fresh, TelnetSession FreshSession, Task FreshRun, uint Id)>
            ReconnectAsync(World world)
        {
            var old = new ScriptedStream();
            old.Send("no", "returner", Password, Password, "Returner");
            var oldRun = world.Connect(old).RunAsync(CancellationToken.None);
            var id = await world.Events.ConnectedAsync(1).WaitAsync(Timeout);

            var fresh = new ScriptedStream();
            fresh.Send("yes", "returner", Password, "1");
            var freshSession = world.Connect(fresh);
            var freshRun = freshSession.RunAsync(CancellationToken.None);
            await world.Events.ConnectedAsync(2).WaitAsync(Timeout);

            return (old, oldRun, fresh, freshSession, freshRun, id);
        }

        // ── Fixtures ───────────────────────────────────────────────────────────

        /// <summary>The live composition with its bootstraps and game loop; no listener or heartbeat.</summary>
        private sealed class World : IAsyncDisposable
        {
            private readonly PlaytestFixtureContent _content;
            private readonly IHost _host;
            private readonly string _database;

            private World(PlaytestFixtureContent content, IHost host, string database, FakeClock clock)
            {
                _content = content;
                _host = host;
                _database = database;
                Clock = clock;
                Events = new SessionEvents();
                var bus = Get<IEventBus>();
                bus.Subscribe<PlayerConnectedEvent>(Events);
                bus.Subscribe<PlayerDisconnectedEvent>(Events);
            }

            public FakeClock Clock { get; }
            public SessionEvents Events { get; }
            public IGameLoop Loop => Get<IGameLoop>();
            public RecordingBuffers Buffers => (RecordingBuffers)Get<ISessionBufferRegistry>();

            public T Get<T>() where T : notnull => _host.Services.GetRequiredService<T>();

            public static async Task<World> StartAsync()
            {
                var content = new PlaytestFixtureContent();
                var database = Path.Combine(content.Directory, "hedron.db");
                var settings = new Dictionary<string, string?>(TestComposition.BaseSettings)
                {
                    ["Persistence:DatabasePath"] = database,
                    ["World:ContentDirectory"] = content.Directory,
                    ["World:StartingRoomBlueprintId"] = PlaytestFixtureContent.StartRoomId,
                };
                var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
                var clock = new FakeClock();
                var host = new HostBuilder()
                    .ConfigureServices(services =>
                    {
                        services.AddSingleton<IConfiguration>(config);
                        services.Register(config);
                        services.AddSingleton<IClock>(clock);
                        services.AddSingleton<SessionBufferRegistry>();
                        services.AddSingleton<ISessionBufferRegistry>(sp =>
                            new RecordingBuffers(sp.GetRequiredService<SessionBufferRegistry>()));
                        services.AddWorldBootstrapHostedServices();
                        services.AddSingleton(TimeProvider.System);
                        services.AddSingleton<GameLoop>();
                        services.AddSingleton<IGameLoop>(sp => sp.GetRequiredService<GameLoop>());
                        services.AddHostedService(sp => sp.GetRequiredService<GameLoop>());
                    })
                    .Build();
                host.Services.SubscribeGameplayHandlers();
                await host.StartAsync().WaitAsync(Timeout);
                return new World(content, host, database, clock);
            }

            public TelnetSession Connect(
                ScriptedStream stream,
                int capacity = TelnetSession.OutgoingCapacity,
                TimeProvider? time = null,
                ISessionEntry? entry = null)
                => new(stream, stream.Close, capacity, time ?? TimeProvider.System,
                    Get<ICommandDispatcher>(), entry ?? Get<ISessionEntry>(), Get<IAccountSystem>(),
                    Get<IPasswordHasher>(), Get<IOutputWriterFactory>(), Get<IConfiguration>(), Loop,
                    Get<ISessionBufferRegistry>(), NullLogger.Instance, defaultColor: false);

            public async Task<DateTimeOffset> SavedLogoutStampAsync(uint characterId)
            {
                var saved = new EntityService();
                var registry = new ComponentTypeRegistry();
                using var persistence = new PersistenceSystem(
                    saved, registry, new ComponentSerializer(registry),
                    Options.Create(new PersistenceOptions { DatabasePath = _database }),
                    NullLogger<PersistenceSystem>.Instance);
                await persistence.LoadAllAsync();
                return saved.Get<Hedron.Core.Modules.Account.Components.CharacterComponent>(characterId).LastLoginUtc;
            }

            public async ValueTask DisposeAsync()
            {
                await _host.StopAsync().WaitAsync(Timeout);
                _host.Dispose();
                SqliteConnection.ClearAllPools();
                _content.Dispose();
            }
        }

        private sealed class RecordingBuffers : ISessionBufferRegistry
        {
            private readonly ISessionBufferRegistry _inner;
            private readonly ConcurrentDictionary<Guid, bool> _live = new();

            public RecordingBuffers(ISessionBufferRegistry inner) => _inner = inner;

            public ICollection<Guid> Live => _live.Keys;

            public ISessionOutputBuffer GetOrCreate(ISession session)
            {
                _live[session.SessionId] = true;
                return _inner.GetOrCreate(session);
            }

            public void Release(Guid sessionId)
            {
                _live.TryRemove(sessionId, out _);
                _inner.Release(sessionId);
            }

            public Task FlushAllPendingAsync() => _inner.FlushAllPendingAsync();
        }

        private sealed class SessionEvents :
            IEventHandler<PlayerConnectedEvent>, IEventHandler<PlayerDisconnectedEvent>
        {
            private readonly Channel<uint> _connected = Channel.CreateUnbounded<uint>();
            private int _seen;
            private uint _last;

            public ConcurrentQueue<uint> Disconnected { get; } = new();

            // After the domain handlers, so the session is fully in the world when this is seen.
            public int Priority => int.MaxValue;

            /// <summary>Completes with the newest character once <paramref name="count"/> sessions have entered.</summary>
            public async Task<uint> ConnectedAsync(int count)
            {
                while (_seen < count)
                {
                    _last = await _connected.Reader.ReadAsync();
                    _seen++;
                }

                return _last;
            }

            public Task HandleAsync(PlayerConnectedEvent e)
            {
                _connected.Writer.TryWrite(e.PlayerEntityId);
                return Task.CompletedTask;
            }

            public Task HandleAsync(PlayerDisconnectedEvent e)
            {
                Disconnected.Enqueue(e.PlayerEntityId);
                return Task.CompletedTask;
            }
        }

        private sealed class FaultingLeave : ISessionEntry
        {
            private readonly ISessionEntry _inner;
            public FaultingLeave(ISessionEntry inner) => _inner = inner;

            public Task<uint> CreateCharacterAsync(uint accountId, string name, string? newAccountUsername, CancellationToken ct = default)
                => _inner.CreateCharacterAsync(accountId, name, newAccountUsername, ct);
            public Task EnterWorldAsync(ISession session, uint accountId, string name)
                => _inner.EnterWorldAsync(session, accountId, name);
            public Task LeaveWorldAsync(ISession session, string name)
                => Task.FromException(new InvalidDataException("leave failed"));
        }

        /// <summary>
        /// A connection whose input the test scripts and whose output it reads. While
        /// <see cref="Stalled"/>, a write never completes, not even after <see cref="Close"/>.
        /// </summary>
        private sealed class ScriptedStream : Stream
        {
            private readonly Channel<byte[]> _input = Channel.CreateUnbounded<byte[]>();
            private readonly object _gate = new();
            private readonly MemoryStream _output = new();
            private readonly List<(string Text, TaskCompletionSource Signal)> _waiters = new();
            private readonly Task _never = new TaskCompletionSource().Task;

            public volatile bool Stalled;
            public bool Closed { get; private set; }

            public string Written
            {
                get { lock (_gate) return Encoding.UTF8.GetString(_output.ToArray()); }
            }

            public void Send(params string[] lines)
            {
                foreach (var line in lines)
                    _input.Writer.TryWrite(Encoding.UTF8.GetBytes(line + "\r\n"));
            }

            public void EndInput() => _input.Writer.TryComplete();

            public Task WaitForAsync(string text)
            {
                var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (_gate)
                {
                    if (Written.Contains(text, StringComparison.Ordinal))
                        signal.SetResult();
                    else
                        _waiters.Add((text, signal));
                }

                return signal.Task;
            }

            public new void Close()
            {
                Closed = true;
                _input.Writer.TryComplete();
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
            {
                if (!await _input.Reader.WaitToReadAsync(ct)) return 0;
                _input.Reader.TryRead(out var bytes);
                bytes!.CopyTo(buffer);
                return bytes.Length;
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
                => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
            {
                if (Stalled) return new ValueTask(_never);
                lock (_gate)
                {
                    _output.Write(buffer.Span);
                    foreach (var waiter in _waiters.Where(w => Written.Contains(w.Text, StringComparison.Ordinal)).ToList())
                    {
                        _waiters.Remove(waiter);
                        waiter.Signal.TrySetResult();
                    }
                }

                return ValueTask.CompletedTask;
            }

            public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct)
                => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

            public override Task FlushAsync(CancellationToken ct) => Stalled ? _never : Task.CompletedTask;

            // StreamWriter writes its preamble synchronously as it is built; a socket buffers that
            // even for a client that is not reading.
            public override void Write(byte[] buffer, int offset, int count)
            {
                lock (_gate)
                    _output.Write(buffer, offset, count);
            }

            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override bool CanRead => true;
            public override bool CanWrite => true;
            public override bool CanSeek => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
        }
    }
}
