using System;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Events;
using Hedron.Core.Modules.Account.Events;
using Hedron.Core.Modules.Account.Systems;
using Hedron.Core.Modules.Session.Events;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Session
{
    /// <inheritdoc cref="ISessionEntry"/>
    public sealed class SessionEntry : ISessionEntry
    {
        private readonly IAccountSystem _accountSystem;
        private readonly IPersistenceSystem _persistence;
        private readonly IEventBus _eventBus;
        private readonly ISessionManager _sessionManager;
        private readonly IOutputWriterFactory _outputWriterFactory;

        public SessionEntry(
            IAccountSystem accountSystem,
            IPersistenceSystem persistence,
            IEventBus eventBus,
            ISessionManager sessionManager,
            IOutputWriterFactory outputWriterFactory)
        {
            _accountSystem = accountSystem;
            _persistence = persistence;
            _eventBus = eventBus;
            _sessionManager = sessionManager;
            _outputWriterFactory = outputWriterFactory;
        }

        public async Task<uint> CreateCharacterAsync(
            uint accountId, string name, string? newAccountUsername, CancellationToken ct = default)
        {
            var charId = await _accountSystem.CreateCharacterAsync(accountId, name, ct).ConfigureAwait(false);

            // Character written before account: if the process dies between the two writes, an
            // orphaned character row is recoverable; an account pointing at a missing character is not.
            await _persistence.SaveEntityAsync(charId, ct).ConfigureAwait(false);
            await _persistence.SaveEntityAsync(accountId, ct).ConfigureAwait(false);

            if (newAccountUsername is not null)
                await _eventBus.PublishAsync(new AccountCreatedEvent(accountId, newAccountUsername)).ConfigureAwait(false);

            await _eventBus.PublishAsync(new CharacterCreatedEvent(charId, accountId, name)).ConfigureAwait(false);
            return charId;
        }

        public async Task EnterWorldAsync(ISession session, uint accountId, string name)
        {
            if (session.PlayerEntityId == 0)
                throw new InvalidOperationException("EnterWorldAsync requires a session bound to a character.");

            _sessionManager.Register(session);
            await _eventBus.PublishAsync(new PlayerConnectedEvent(session.PlayerEntityId, name, accountId))
                .ConfigureAwait(false);
            await _outputWriterFactory.Create(session).FlushAsync().ConfigureAwait(false);
        }

        public async Task LeaveWorldAsync(ISession session, string name)
        {
            // A connection that was replaced, or never entered, must not take another's character out.
            if (!ReferenceEquals(_sessionManager.GetSession(session.PlayerEntityId), session)) return;

            await _eventBus.PublishAsync(new PlayerDisconnectedEvent(session.PlayerEntityId, name))
                .ConfigureAwait(false);
            _sessionManager.Unregister(session.PlayerEntityId);
        }
    }
}
