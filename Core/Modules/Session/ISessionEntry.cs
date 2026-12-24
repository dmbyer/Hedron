using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Sessions;

namespace Hedron.Core.Modules.Session
{
    /// <summary>
    /// The transport-neutral "character is created / enters / leaves the world" path. Every
    /// transport that puts a player in the world goes through it — the telnet login wizard and
    /// playtest bots alike — so a bot exercises exactly the creation → arrival code a telnet
    /// player does. Initiator tier: it publishes events and performs the construction-time saves.
    /// </summary>
    public interface ISessionEntry
    {
        /// <summary>
        /// Creates a character on the account, saves the character and then the account
        /// (INV-22 category 1: construction-time save, character first for crash-safety), then
        /// publishes <c>AccountCreatedEvent</c> when <paramref name="newAccountUsername"/> is given,
        /// then <c>CharacterCreatedEvent</c>. Returns the new character entity id. The caller has
        /// already applied the name rule (<c>IAccountSystem.ValidateCharacterName</c>).
        /// </summary>
        Task<uint> CreateCharacterAsync(
            uint accountId, string name, string? newAccountUsername, CancellationToken ct = default);

        /// <summary>
        /// Puts a bound session in the world: registers it, then publishes
        /// <c>PlayerConnectedEvent</c> (so handlers can already resolve the session), then flushes
        /// its output. Precondition: <see cref="ISession.PlayerEntityId"/> is bound.
        /// </summary>
        Task EnterWorldAsync(ISession session, uint accountId, string name);

        /// <summary>
        /// Takes a session out of the world: publishes <c>PlayerDisconnectedEvent</c>, then
        /// unregisters it. A no-op unless the session manager holds this session for its character:
        /// one that never entered, or that a newer connection replaced.
        /// </summary>
        Task LeaveWorldAsync(ISession session, string name);
    }
}
