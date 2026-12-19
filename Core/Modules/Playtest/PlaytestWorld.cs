using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.World.Templates;
using Hedron.Core.Modules.Account.Systems;
using Hedron.Core.Modules.Session;
using Hedron.Core.Modules.Spawn.Systems;
using Hedron.Core.Systems;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// One isolated, headless, seeded engine world, playable only through the player command path.
    /// Bots enter through <see cref="ISessionEntry"/> exactly as a telnet player does, act by queued
    /// command lines, and perceive only their JSON observations (R4: no entity, provider or system
    /// is exposed). Confined to one logical writer: every member enters a re-entrancy guard, and a
    /// concurrent call throws <see cref="InvalidOperationException"/> (INV-31).
    /// Created by <see cref="PlaytestWorldFactory"/>.
    /// </summary>
    public sealed class PlaytestWorld : IAsyncDisposable
    {
        /// <summary>Every harness account shares this password; it is verified, never emitted.</summary>
        internal const string HarnessPassword = "playtest-harness";

        private readonly IPlaytestEngine _engine;
        private readonly SqliteConnection _keeper;
        private readonly string _scratchRoot;
        private readonly bool _keepScratch;
        private readonly ILogger _logger;
        private readonly SteppedClock _clock;
        private readonly PlaytestTickDriver _driver;
        private readonly ICommandDispatcher _dispatcher;
        private readonly IAccountSystem _accounts;
        private readonly ISessionEntry _entry;
        private readonly HashSet<string> _privilegedNames;
        private readonly string _setupName;
        private readonly List<BotEntry> _bots = new();
        private readonly PlaytestWorldSeams _seams;
        private readonly EntityService _entities;
        private readonly ITemplateRegistry _templates;
        private readonly ISpawnSystem _spawns;
        private BotEntry? _setup;
        private int _busy;
        private bool _disposed;

        internal PlaytestWorld(
            PlaytestWorldOptions options,
            IPlaytestEngine engine,
            SqliteConnection keeper,
            string scratchRoot,
            SteppedClock clock,
            TimeSpan interval,
            ILogger logger,
            PlaytestWorldSeams seams)
        {
            Label = options.Label;
            Seed = options.Seed;
            ScratchDirectory = scratchRoot;
            _engine = engine;
            _keeper = keeper;
            _scratchRoot = scratchRoot;
            _keepScratch = options.KeepScratch;
            _logger = logger;
            _clock = clock;
            _setupName = options.SetupCharacterName;
            _seams = seams;

            var services = engine.Services;
            _dispatcher = Resolve<ICommandDispatcher>(services);
            _accounts = Resolve<IAccountSystem>(services);
            _entry = Resolve<ISessionEntry>(services);
            _entities = Resolve<EntityService>(services);
            _templates = Resolve<ITemplateRegistry>(services);
            _spawns = Resolve<ISpawnSystem>(services);

            Info = new PlaytestWorldInfo(
                Resolve<WorldConfiguration>(services).StartingRoomEntityId,
                interval,
                options.Seed,
                Resolve<IBalanceStandardsRegistry>(services).PlaytestExpectations);

            var configuration = Resolve<IConfiguration>(services);
            _privilegedNames = new HashSet<string>(
                configuration.GetSection("Admin:PrivilegedNames").GetChildren()
                    .Select(c => c.Value)
                    .Where(v => !string.IsNullOrWhiteSpace(v))!,
                StringComparer.OrdinalIgnoreCase);

            _driver = new PlaytestTickDriver(
                _dispatcher,
                Resolve<Hedron.Core.Events.IEventBus>(services),
                clock,
                interval,
                options.CommandsPerBotPerStep,
                logger,
                seams.TickSource);
        }

        public string Label { get; }

        public int Seed { get; }

        /// <summary>The world's scratch root (its content copy lives in <c>content/</c>).</summary>
        public string ScratchDirectory { get; }

        /// <summary>The id of the last tick published.</summary>
        public long Tick => _driver.Tick;

        /// <summary>Tick publishes that threw (caught and logged).</summary>
        public int TickFaults => _driver.TickFaults;

        /// <summary>
        /// Runner-only measurement surface: the booted world's starting room, step interval, seed and
        /// playtest expectations. Never handed to a bot or policy (R4).
        /// </summary>
        public PlaytestWorldInfo Info { get; }

        /// <summary>
        /// Runner-only measurement surface: a snapshot of the facts the recorder has appended so far.
        /// Facts carry entity ids for correlation inside the harness; never handed to a bot or policy (R4).
        /// </summary>
        public PlaytestRecord Record
        {
            get
            {
                using var _ = Enter();
                return _seams.Buffer.Snapshot();
            }
        }

        /// <summary>
        /// Runner-only measurement surface: the facts appended at or after <paramref name="seq"/>, so a per-step
        /// reader need not snapshot the whole record. Never handed to a bot or policy (R4).
        /// </summary>
        public IReadOnlyList<PlaytestFact> RecordSince(int seq)
        {
            using var _ = Enter();
            return _seams.Buffer.Since(seq);
        }

        /// <summary>
        /// Runner-only, write-only: appends a harness fact between steps. Only <see cref="FactKind.Stuck"/> is
        /// accepted; domain facts come from the recorder alone. The one writer is the runner (INV-31).
        /// </summary>
        public void AppendHarnessFact(PlaytestFact fact)
        {
            using var _ = Enter();
            if (fact.Kind != FactKind.Stuck)
                throw new ArgumentException($"Only a {nameof(FactKind.Stuck)} fact is a harness fact; got {fact.Kind}.", nameof(fact));
            _seams.Buffer.Append(fact);
        }

        /// <summary>
        /// Runner-only measurement surface: the spawn rules of a room (by entity id), each with its blueprint,
        /// slot count, live count and whether a respawn is pending. Never handed to a bot or policy (R4).
        /// </summary>
        public IReadOnlyList<PlaytestSpawnSlot> SpawnStatus(uint roomEntityId)
        {
            using var _ = Enter();
            return _spawns.DescribeRoom(roomEntityId)
                .Select(s => new PlaytestSpawnSlot(s.BlueprintId, s.Count, s.Live, s.NextRespawnAt.HasValue))
                .ToList();
        }

        /// <summary>
        /// Runner-only measurement surface: the blueprint id of a room entity, or <c>null</c> when it has none.
        /// Used only when a stuck event is recorded, so reports name rooms by blueprint, never entity id.
        /// </summary>
        public string? RoomBlueprintId(uint roomEntityId)
        {
            using var _ = Enter();
            return _entities.TryGet<BlueprintComponent>(roomEntityId, out var blueprint) ? blueprint!.BlueprintId : null;
        }

        /// <summary>
        /// Runner-only measurement surface: whether <paramref name="blueprintId"/> names an authored mob,
        /// item or room, with its display name, first keyword, (Tier, Band) for a mob, and the spawned
        /// entity id for a room. A definition read, never a live-state query.
        /// </summary>
        public DefinitionProbe Probe(string blueprintId)
        {
            using var _ = Enter();
            if (!_templates.TryGet(blueprintId, out var template))
                return DefinitionProbe.Missing;

            return template switch
            {
                MobTemplate mob => new DefinitionProbe(true, DefinitionKind.Mob, mob.Name, FirstKeyword(mob.Keywords), mob.Tier, mob.Band, null),
                ItemTemplate item => new DefinitionProbe(true, DefinitionKind.Item, item.Name, FirstKeyword(item.Keywords), null, null, null),
                RoomTemplate room => new DefinitionProbe(true, DefinitionKind.Room, room.Name, null, null, null, RoomEntityId(blueprintId)),
                _ => DefinitionProbe.Missing,
            };
        }

        /// <summary>
        /// Creates a fresh account and character named <paramref name="name"/> and enters it into
        /// the world on a <see cref="BotSession"/>. An invalid name is a harness error
        /// (<see cref="ArgumentException"/> carrying the validator's text); a privileged name is
        /// refused (<see cref="InvalidOperationException"/>). Either is thrown before any entity exists.
        /// </summary>
        public async Task<BotId> AddBotAsync(string name)
        {
            using var _ = Enter();
            using var scope = BeginScope();

            var error = _accounts.ValidateCharacterName(name);
            if (error != null)
                throw new ArgumentException(error, nameof(name));
            if (_privilegedNames.Contains(name))
                throw new InvalidOperationException(
                    $"'{name}' is a privileged name; a bot is never privileged (setup runs through RunSetupAsync).");

            var bot = await CreateAndEnterAsync(_bots.Count + 1, name).ConfigureAwait(false);
            _bots.Add(bot);
            _driver.AddBot(bot.Session);
            return new BotId(bot.Session.Index);
        }

        /// <summary>Queues one command line for the bot; the next step dispatches it.</summary>
        public void Enqueue(BotId bot, string line)
        {
            using var _ = Enter();
            Bot(bot).Session.EnqueueInput(line);
        }

        /// <summary>Advances the world <paramref name="steps"/> steps.</summary>
        public async Task StepAsync(int steps = 1)
        {
            using var _ = Enter();
            for (var i = 0; i < steps; i++)
            {
                using var scope = BeginScope();
                await _driver.StepAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Returns and clears the bot's observations so far.</summary>
        public IReadOnlyList<Observation> Drain(BotId bot)
        {
            using var _ = Enter();
            return Bot(bot).Session.DrainObservations();
        }

        /// <summary>Harness metadata about the bot; never world state (R4).</summary>
        public BotStatus GetStatus(BotId bot)
        {
            using var _ = Enter();
            var entry = Bot(bot);
            return new BotStatus(bot, entry.Session.Name, _driver.Tick, _clock.Elapsed,
                entry.Session.PendingInputCount, entry.Session.PlayerEntityId != 0);
        }

        /// <summary>
        /// Runs privileged setup lines (R6) through the setup session: it enters like any player,
        /// dispatches each line through the ordinary command path (admin verbs pass the privilege
        /// gate because its name is on the world's <c>Admin:PrivilegedNames</c>), then leaves.
        /// Returns the setup session's transcript.
        /// </summary>
        public async Task<IReadOnlyList<Observation>> RunSetupAsync(IReadOnlyList<string> lines)
        {
            using var _ = Enter();
            using var scope = BeginScope();

            if (_setup == null)
            {
                // The setup name is caller-supplied (PlaytestWorldOptions), so it passes the same
                // name rule as every creation path before the character exists.
                var error = _accounts.ValidateCharacterName(_setupName);
                if (error != null)
                    throw new ArgumentException(error, nameof(PlaytestWorldOptions.SetupCharacterName));
                _setup = await CreateAndEnterAsync(0, _setupName).ConfigureAwait(false);
            }
            else
            {
                _setup.Session.Bind(_setup.CharacterId);
                await _entry.EnterWorldAsync(_setup.Session, _setup.AccountId, _setupName).ConfigureAwait(false);
            }

            foreach (var line in lines)
                await _dispatcher.DispatchAsync(_setup.Session, line).ConfigureAwait(false);

            await LeaveAsync(_setup).ConfigureAwait(false);
            return _setup.Session.DrainObservations();
        }

        /// <summary>
        /// Every bot leaves (the session-end save lands in the in-memory DB), the engine stops,
        /// the database is released and the scratch directory deleted unless kept.
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            using var _ = Enter(allowDisposed: true);
            if (_disposed) return;
            _disposed = true;

            using (BeginScope())
            {
                try
                {
                    foreach (var bot in _bots)
                        await LeaveAsync(bot).ConfigureAwait(false);
                }
                finally
                {
                    await _engine.DisposeAsync().ConfigureAwait(false);
                    _keeper.Dispose();
                    if (!_keepScratch)
                        TryDeleteScratch();
                }
            }
        }

        private async Task<BotEntry> CreateAndEnterAsync(int index, string name)
        {
            var username = "bot_" + name;
            var accountId = await _accounts.CreateAccountAsync(username, HarnessPassword).ConfigureAwait(false);
            var characterId = await _entry.CreateCharacterAsync(accountId, name, username).ConfigureAwait(false);

            var session = new BotSession(index, name, () => _driver.StampTick);
            session.Bind(characterId);
            // Register a bot before it enters, so the recorder sees its entry-time events (never the setup actor, index 0).
            if (index > 0)
                _seams.Bots.Register(characterId, new BotId(index));
            await _entry.EnterWorldAsync(session, accountId, name).ConfigureAwait(false);
            return new BotEntry(session, accountId, characterId);
        }

        private async Task LeaveAsync(BotEntry entry)
        {
            if (entry.Session.PlayerEntityId == 0) return;
            await _entry.LeaveWorldAsync(entry.Session, entry.Session.Name).ConfigureAwait(false);
            entry.Session.Unbind();
        }

        private uint? RoomEntityId(string blueprintId)
        {
            foreach (var (entityId, blueprint) in _entities.GetAllComponents<BlueprintComponent>())
            {
                if (string.Equals(blueprint.BlueprintId, blueprintId, StringComparison.OrdinalIgnoreCase)
                    && _entities.HasComponent<RoomComponent>(entityId))
                    return entityId;
            }
            return null;
        }

        private static string? FirstKeyword(IReadOnlyList<string> keywords) =>
            keywords.FirstOrDefault(k => !string.IsNullOrWhiteSpace(k));

        private BotEntry Bot(BotId bot)
        {
            var i = bot.Index - 1;
            if (i < 0 || i >= _bots.Count)
                throw new ArgumentException($"Unknown bot {bot} in world '{Label}'.", nameof(bot));
            return _bots[i];
        }

        private IDisposable? BeginScope() =>
            _logger.BeginScope("PlaytestWorld={Label} Seed={Seed}", Label, Seed);

        private Guard Enter(bool allowDisposed = false)
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
                throw new InvalidOperationException(
                    $"Playtest world '{Label}' is confined to one logical writer; a call overlapped another in flight.");
            if (_disposed && !allowDisposed)
            {
                Volatile.Write(ref _busy, 0);
                throw new ObjectDisposedException(nameof(PlaytestWorld));
            }
            return new Guard(this);
        }

        private void TryDeleteScratch()
        {
            try
            {
                if (Directory.Exists(_scratchRoot))
                    Directory.Delete(_scratchRoot, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "PlaytestWorld: could not delete scratch directory {Scratch}.", _scratchRoot);
            }
        }

        private static T Resolve<T>(IServiceProvider services) where T : notnull =>
            (T?)services.GetService(typeof(T))
            ?? throw new InvalidOperationException($"The playtest engine did not register {typeof(T).Name}.");

        private readonly struct Guard : IDisposable
        {
            private readonly PlaytestWorld _world;
            public Guard(PlaytestWorld world) => _world = world;
            public void Dispose() => Volatile.Write(ref _world._busy, 0);
        }

        private sealed record BotEntry(BotSession Session, uint AccountId, uint CharacterId);
    }
}
