using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Hedron.Core.Modules.Account.Systems
{
    /// <summary>
    /// Domain system for account and character lifecycle: creation, authentication,
    /// character roster management, and logout recording. Never touches the event bus.
    /// </summary>
    public interface IAccountSystem
    {
        bool UsernameExists(string username);
        bool CharacterNameExists(string characterName);

        /// <summary>
        /// The username shape rule: 3–20 letters, digits or underscores. Returns the player-facing
        /// error text, or <c>null</c> when valid. Does not check uniqueness (<see cref="UsernameExists"/>).
        /// </summary>
        string? ValidateUsername(string username);

        /// <summary>The password rule: at least 6 characters. Returns the error text, or <c>null</c>.</summary>
        string? ValidatePassword(string password);

        /// <summary>
        /// The character-name rule: 2–16 letters, and not already taken. Returns the player-facing
        /// error text, or <c>null</c> when valid. Applied by every creation path (telnet wizard, bots).
        /// </summary>
        string? ValidateCharacterName(string characterName);

        /// <summary>
        /// Creates an account entity and returns its id, or <c>null</c> when the username is taken.
        /// Takes a finished hash so that hashing can happen away from the world's writer.
        /// </summary>
        uint? TryCreateAccount(string username, string passwordHash);

        /// <summary>The account id and stored hash for a username, or <c>null</c> when unknown.</summary>
        AccountCredentials? FindCredentials(string username);

        /// <summary>
        /// Hashes and creates in one call, for callers with no game loop (playtest, tests).
        /// Throws <see cref="System.InvalidOperationException"/> when the username is taken.
        /// </summary>
        Task<uint> CreateAccountAsync(string username, string password, CancellationToken ct = default);

        /// <summary>
        /// Creates a character entity (attaches <c>CharacterComponent</c> and
        /// <c>LocationComponent</c>), registers it on the account, and marks both dirty.
        /// Returns the new character entity id.
        /// </summary>
        Task<uint> CreateCharacterAsync(uint accountEntityId, string characterName, CancellationToken ct = default);

        /// <summary>Returns the character roster for the given account.</summary>
        IReadOnlyList<CharacterSummary> GetCharacterList(uint accountEntityId);

        /// <summary>Updates <c>LastLoginUtc</c> and marks the character entity dirty.</summary>
        void RecordLogout(uint characterEntityId);
    }

    public readonly record struct AccountCredentials(uint AccountEntityId, string PasswordHash);
    public readonly record struct CharacterSummary(uint CharacterEntityId, string CharacterName);
}
