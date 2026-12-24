using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Abilities.Systems;
using Hedron.Core.Modules.Account.Components;
using Hedron.Core.Modules.Attributes.Systems;
using Hedron.Core.Systems;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hedron.Core.Modules.Account.Systems
{
    /// <summary>
    /// Domain system for account and character lifecycle. Singleton — maintains a lazy
    /// in-memory index of usernames and character names to avoid full ECS scans on every
    /// registration attempt. Index is populated on first access and updated in-call on writes.
    /// </summary>
    /// <remarks>
    /// This system creates entities and attaches components but does not call persistence.
    /// Persistence is the responsibility of the Initiator (<c>LoginFlow</c>) after each
    /// domain method returns (INV-5: domain systems do not touch the event bus or persistence).
    /// </remarks>
    public sealed class AccountSystem : IAccountSystem
    {
        private readonly EntityService _entityService;
        private readonly IPasswordHasher _passwordHasher;
        private readonly WorldConfiguration _worldConfig;
        private readonly CharacterDefaultsOptions _characterDefaults;
        private readonly IAbilitySystem _abilitySystem;
        private readonly IAttributeSystem _attributeSystem;
        private readonly IClock _clock;
        private readonly ILogger<AccountSystem> _logger;

        private HashSet<string>? _usernameIndex;
        private HashSet<string>? _characterNameIndex;

        public AccountSystem(
            EntityService entityService,
            IPasswordHasher passwordHasher,
            WorldConfiguration worldConfig,
            IOptions<CharacterDefaultsOptions> characterDefaults,
            IAbilitySystem abilitySystem,
            IAttributeSystem attributeSystem,
            IClock clock,
            ILogger<AccountSystem> logger)
        {
            _entityService = entityService;
            _passwordHasher = passwordHasher;
            _worldConfig = worldConfig;
            _characterDefaults = characterDefaults.Value;
            _abilitySystem = abilitySystem;
            _attributeSystem = attributeSystem;
            _clock = clock;
            _logger = logger;
        }

        public bool UsernameExists(string username)
            => GetUsernameIndex().Contains(username.ToLowerInvariant());

        public bool CharacterNameExists(string characterName)
            => GetCharacterNameIndex().Contains(characterName.ToLowerInvariant());

        public string? ValidateUsername(string username)
        {
            if (username.Length < 3 || username.Length > 20)
                return "Username must be between 3 and 20 characters.";
            foreach (var c in username)
                if (!char.IsLetterOrDigit(c) && c != '_')
                    return "Username may only contain letters, digits, and underscores.";
            return null;
        }

        public string? ValidatePassword(string password)
            => password.Length < 6 ? "Password must be at least 6 characters." : null;

        public string? ValidateCharacterName(string characterName)
        {
            if (characterName.Length < 2 || characterName.Length > 16)
                return "Character name must be between 2 and 16 characters.";
            foreach (var c in characterName)
                if (!char.IsLetter(c))
                    return "Character name may only contain letters.";
            if (CharacterNameExists(characterName))
                return "That character name is already taken.";
            return null;
        }

        public uint? TryCreateAccount(string username, string passwordHash)
        {
            var normalizedUsername = username.ToLowerInvariant();
            if (!GetUsernameIndex().Add(normalizedUsername))
                return null;

            var entity = _entityService.CreateEntity();
            _entityService.AddComponent(entity.Id, new AccountComponent
            {
                Username = normalizedUsername,
                PasswordHash = passwordHash,
                CreatedAtUtc = _clock.UtcNow,
            });
            _entityService.AddComponent(entity.Id, new PersistentEntity());

            return entity.Id;
        }

        public AccountCredentials? FindCredentials(string username)
        {
            var normalizedUsername = username.ToLowerInvariant();
            foreach (var (entityId, account) in _entityService.GetAllComponents<AccountComponent>())
            {
                if (account.Username == normalizedUsername)
                    return new AccountCredentials(entityId, account.PasswordHash);
            }
            return null;
        }

        public Task<uint> CreateAccountAsync(string username, string password, CancellationToken ct = default)
        {
            var accountId = TryCreateAccount(username, _passwordHasher.Hash(password))
                ?? throw new InvalidOperationException($"Username '{username}' is already taken.");
            return Task.FromResult(accountId);
        }

        public Task<uint> CreateCharacterAsync(uint accountEntityId, string characterName, CancellationToken ct = default)
        {
            var entity = _entityService.CreateEntity();
            var now = _clock.UtcNow;

            _entityService.AddComponent(entity.Id, new CharacterComponent
            {
                AccountEntityId = accountEntityId,
                CharacterName = characterName,
                CreatedAtUtc = now,
                LastLoginUtc = now,
            });
            // One snapshot read seeds both Location and Respawn (INV-31; R15).
            var start = _worldConfig.StartingRoom;

            _entityService.AddComponent(entity.Id, new LocationComponent
            {
                RoomEntityId = start.EntityId,
                RoomBlueprintId = start.BlueprintId,
            });
            _entityService.AddComponent(entity.Id, new InventoryComponent());
            _entityService.AddComponent(entity.Id, new EquipmentComponent());
            _entityService.AddComponent(entity.Id, new AttributesComponent
            {
                Mind = _characterDefaults.AttributeDefault,
                Body = _characterDefaults.AttributeDefault,
                Spirit = _characterDefaults.AttributeDefault,
                Attunement = _characterDefaults.AttributeDefault,
            });
            _entityService.AddComponent(entity.Id, new PoolsComponent
            {
                MaxHp = _characterDefaults.MaxHp,
                CurrentHp = _characterDefaults.MaxHp,
                MaxMana = _characterDefaults.MaxMana,
                CurrentMana = _characterDefaults.MaxMana,
                MaxStamina = _characterDefaults.MaxStamina,
                CurrentStamina = _characterDefaults.MaxStamina,
                MaxAstra = _characterDefaults.MaxAstra,
                CurrentAstra = _characterDefaults.MaxAstra,
            });
            _entityService.AddComponent(entity.Id, new RespawnComponent
            {
                RoomBlueprintId = start.BlueprintId,
            });
            _entityService.AddComponent(entity.Id, new AspectAffinitiesComponent());
            _entityService.AddComponent(entity.Id, new PersistentEntity());

            if (_entityService.TryGet<AccountComponent>(accountEntityId, out var account))
                account.CharacterEntityIds.Add(entity.Id);

            foreach (var abilityId in _characterDefaults.StartingAbilities)
            {
                if (!_abilitySystem.Learn(entity.Id, abilityId))
                    _logger.LogWarning("Unknown starting ability id '{AbilityId}' — skipped.", abilityId);
            }

            // Start full at the *effective* cap, after the starting abilities are learned so a
            // passive max bonus (e.g. toughness) is counted. The initiator then does the construction save.
            _attributeSystem.RestoreAllToFraction(entity.Id, 1.0);

            GetCharacterNameIndex().Add(characterName.ToLowerInvariant());
            return Task.FromResult(entity.Id);
        }

        public IReadOnlyList<CharacterSummary> GetCharacterList(uint accountEntityId)
        {
            if (!_entityService.TryGet<AccountComponent>(accountEntityId, out var account))
                return Array.Empty<CharacterSummary>();

            var list = new List<CharacterSummary>(account.CharacterEntityIds.Count);
            foreach (var charId in account.CharacterEntityIds)
            {
                if (_entityService.TryGet<CharacterComponent>(charId, out var character))
                    list.Add(new CharacterSummary(charId, character.CharacterName));
            }
            return list;
        }

        public void RecordLogout(uint characterEntityId)
        {
            if (_entityService.TryGet<CharacterComponent>(characterEntityId, out var character))
                character.LastLoginUtc = _clock.UtcNow;
        }

        private HashSet<string> GetUsernameIndex()
        {
            if (_usernameIndex != null)
                return _usernameIndex;

            _usernameIndex = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (_, account) in _entityService.GetAllComponents<AccountComponent>())
                _usernameIndex.Add(account.Username);
            return _usernameIndex;
        }

        private HashSet<string> GetCharacterNameIndex()
        {
            if (_characterNameIndex != null)
                return _characterNameIndex;

            _characterNameIndex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, character) in _entityService.GetAllComponents<CharacterComponent>())
                _characterNameIndex.Add(character.CharacterName);
            return _characterNameIndex;
        }
    }
}
