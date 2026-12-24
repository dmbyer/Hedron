using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Events;
using Hedron.Core.Modules.Account.Events;
using Hedron.Core.Modules.Account.Systems;
using Hedron.Core.Modules.Session;
using Hedron.Core.Modules.Session.Events;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Session
{
    /// <summary>
    /// Handler tier (Initiator) — <see cref="SessionEntry"/> (PT-1 T7/T8, Postcondition 6): the
    /// transport-neutral create / enter / leave path both telnet and playtest bots use.
    /// </summary>
    public sealed class SessionEntryTests
    {
        private const uint AccountId = 7;
        private const uint CharacterId = 42;

        // ── Fakes ──────────────────────────────────────────────────────────────

        private sealed class StubAccountSystem : IAccountSystem
        {
            public bool UsernameExists(string username) => false;
            public bool CharacterNameExists(string characterName) => false;
            public string? ValidateUsername(string username) => null;
            public string? ValidatePassword(string password) => null;
            public string? ValidateCharacterName(string characterName) => null;
            public Task<uint> CreateAccountAsync(string u, string p, CancellationToken ct = default) => Task.FromResult(AccountId);
            public uint? TryCreateAccount(string u, string h) => AccountId;
            public AccountCredentials? FindCredentials(string u) => new AccountCredentials(AccountId, "");
            public Task<uint> CreateCharacterAsync(uint a, string n, CancellationToken ct = default) => Task.FromResult(CharacterId);
            public IReadOnlyList<CharacterSummary> GetCharacterList(uint a) => Array.Empty<CharacterSummary>();
            public void RecordLogout(uint c) { }
        }

        private sealed class RecordingPersistence : IPersistenceSystem
        {
            public List<uint> Saved { get; } = new();
            public Task SaveEntityAsync(uint entityId, CancellationToken ct = default) { Saved.Add(entityId); return Task.CompletedTask; }
            public Task FlushAllAsync(CancellationToken ct = default) => Task.CompletedTask;
            public Task FlushDirtyAsync(CancellationToken ct = default) => Task.CompletedTask;
            public Task<IReadOnlyList<uint>> LoadAllAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<uint>>(Array.Empty<uint>());
        }

        private sealed class FakeSessionManager : ISessionManager
        {
            private readonly Dictionary<uint, ISession> _sessions = new();
            public void Register(ISession session) => _sessions[session.PlayerEntityId] = session;
            public void Unregister(uint id) => _sessions.Remove(id);
            public ISession? GetSession(uint id) => _sessions.TryGetValue(id, out var s) ? s : null;
            public IReadOnlyCollection<ISession> GetAll() => _sessions.Values.ToList();
        }

        private sealed class CountingWriterFactory : IOutputWriterFactory
        {
            public int Flushes { get; private set; }
            public IOutputWriter Create(ISession session) => new Writer(this);
            private sealed class Writer : IOutputWriter
            {
                private readonly CountingWriterFactory _owner;
                public Writer(CountingWriterFactory owner) => _owner = owner;
                public Task WriteAsync(IOutputMessage message) => Task.CompletedTask;
                public Task FlushAsync() { _owner.Flushes++; return Task.CompletedTask; }
                public void DeferFlush() { }
            }
        }

        private sealed class StubSession : ISession
        {
            public Guid SessionId { get; } = Guid.NewGuid();
            public uint PlayerEntityId { get; set; }
            public string TransportKey => "test";
            public bool SupportsColor => false;
            public Task SendLineAsync(string text) => Task.CompletedTask;
        }

        /// <summary>Records whether the session was already registered when the event dispatched.</summary>
        private sealed class RegistrationProbe : IEventHandler<PlayerConnectedEvent>, IEventHandler<PlayerDisconnectedEvent>
        {
            private readonly ISessionManager _sessions;
            public RegistrationProbe(ISessionManager sessions) => _sessions = sessions;
            public bool? RegisteredOnConnect { get; private set; }
            public bool? RegisteredOnDisconnect { get; private set; }
            public int Priority => 0;
            public Task HandleAsync(PlayerConnectedEvent e) { RegisteredOnConnect = _sessions.GetSession(e.PlayerEntityId) != null; return Task.CompletedTask; }
            public Task HandleAsync(PlayerDisconnectedEvent e) { RegisteredOnDisconnect = _sessions.GetSession(e.PlayerEntityId) != null; return Task.CompletedTask; }
        }

        private static (SessionEntry entry, RecordingEventBus bus, RecordingPersistence persistence, FakeSessionManager sessions, CountingWriterFactory writers) Build()
        {
            var bus = new RecordingEventBus(dispatch: true);
            var persistence = new RecordingPersistence();
            var sessions = new FakeSessionManager();
            var writers = new CountingWriterFactory();
            return (new SessionEntry(new StubAccountSystem(), persistence, bus, sessions, writers), bus, persistence, sessions, writers);
        }

        // ── T7: CreateCharacterAsync ──────────────────────────────────────────

        [Fact]
        public async Task CreateCharacterAsync_saves_character_then_account_and_returns_the_id()
        {
            var (entry, _, persistence, _, _) = Build();

            var id = await entry.CreateCharacterAsync(AccountId, "Thorn", newAccountUsername: null);

            Assert.Equal(CharacterId, id);
            Assert.Equal(new[] { CharacterId, AccountId }, persistence.Saved);
        }

        [Fact]
        public async Task CreateCharacterAsync_with_new_account_publishes_AccountCreated_before_CharacterCreated()
        {
            var (entry, bus, _, _, _) = Build();

            await entry.CreateCharacterAsync(AccountId, "Thorn", newAccountUsername: "thorn_user");

            Assert.Collection(bus.Published,
                e =>
                {
                    var account = Assert.IsType<AccountCreatedEvent>(e);
                    Assert.Equal(AccountId, account.AccountEntityId);
                    Assert.Equal("thorn_user", account.Username);
                },
                e => Assert.IsType<CharacterCreatedEvent>(e));
        }

        [Fact]
        public async Task CreateCharacterAsync_without_new_account_publishes_only_CharacterCreated()
        {
            var (entry, bus, _, _, _) = Build();

            await entry.CreateCharacterAsync(AccountId, "Thorn", newAccountUsername: null);

            var created = Assert.IsType<CharacterCreatedEvent>(Assert.Single(bus.Published));
            Assert.Equal(CharacterId, created.CharacterEntityId);
        }

        // ── T8: EnterWorldAsync / LeaveWorldAsync ──────────────────────────────

        [Fact]
        public async Task EnterWorldAsync_registers_before_publishing_then_flushes()
        {
            var (entry, bus, _, sessions, writers) = Build();
            var probe = new RegistrationProbe(sessions);
            bus.Subscribe<PlayerConnectedEvent>(probe);
            var session = new StubSession { PlayerEntityId = CharacterId };

            await entry.EnterWorldAsync(session, AccountId, "Thorn");

            Assert.True(probe.RegisteredOnConnect);
            var connected = Assert.IsType<PlayerConnectedEvent>(Assert.Single(bus.Published));
            Assert.Equal(CharacterId, connected.PlayerEntityId);
            Assert.Equal(AccountId, connected.AccountEntityId);
            Assert.Equal(1, writers.Flushes);
        }

        [Fact]
        public async Task EnterWorldAsync_requires_a_bound_session()
        {
            var (entry, _, _, _, _) = Build();
            await Assert.ThrowsAsync<InvalidOperationException>(() => entry.EnterWorldAsync(new StubSession(), AccountId, "Thorn"));
        }

        [Fact]
        public async Task LeaveWorldAsync_publishes_while_registered_then_unregisters()
        {
            var (entry, bus, _, sessions, _) = Build();
            var probe = new RegistrationProbe(sessions);
            bus.Subscribe<PlayerDisconnectedEvent>(probe);
            var session = new StubSession { PlayerEntityId = CharacterId };
            await entry.EnterWorldAsync(session, AccountId, "Thorn");

            await entry.LeaveWorldAsync(session, "Thorn");

            Assert.True(probe.RegisteredOnDisconnect);
            Assert.Null(sessions.GetSession(CharacterId));
            Assert.IsType<PlayerDisconnectedEvent>(bus.Published.Last());
        }

        [Fact]
        public async Task LeaveWorldAsync_by_a_replaced_session_keeps_the_newer_one_and_publishes_nothing()
        {
            var (entry, bus, _, sessions, _) = Build();
            var older = new StubSession { PlayerEntityId = CharacterId };
            var newer = new StubSession { PlayerEntityId = CharacterId };
            await entry.EnterWorldAsync(older, AccountId, "Thorn");
            await entry.EnterWorldAsync(newer, AccountId, "Thorn");

            await entry.LeaveWorldAsync(older, "Thorn");

            Assert.Same(newer, sessions.GetSession(CharacterId));
            Assert.DoesNotContain(bus.Published, e => e is PlayerDisconnectedEvent);

            await entry.LeaveWorldAsync(newer, "Thorn");
            await entry.LeaveWorldAsync(older, "Thorn");

            Assert.Single(bus.Published.OfType<PlayerDisconnectedEvent>());
        }

        [Fact]
        public async Task LeaveWorldAsync_is_a_no_op_for_an_unbound_session()
        {
            var (entry, bus, _, _, _) = Build();

            await entry.LeaveWorldAsync(new StubSession(), "Nobody");

            Assert.Empty(bus.Published);
        }
    }
}
