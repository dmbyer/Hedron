using Hedron.Core;
using Hedron.Core.Commands;
using Microsoft.Extensions.Configuration;
using Hedron.Core.Commands.Authorization;
using Hedron.Core.Commands.Events;
using Hedron.Core.ECS;
using Hedron.Core.Events;
using Hedron.Core.Handlers;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.Account.Handlers;
using Hedron.Core.Modules.Admin;
using Hedron.Core.Modules.Authoring;
using Hedron.Core.Modules.Admin.Events;
using Hedron.Core.Modules.Admin.Handlers;
using Hedron.Core.Modules.Items;
using Hedron.Core.Modules.Items.Events;
using Hedron.Core.Modules.Items.Handlers;
using Hedron.Core.Modules.Attributes;
using Hedron.Core.Modules.Attributes.Events;
using Hedron.Core.Modules.EntityState;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Modules.Mobs;
using Hedron.Core.Modules.Mobs.Events;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Chat.Commands;
using Hedron.Core.Modules.Chat.Events;
using Hedron.Core.Modules.Chat.Handlers;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Death.Commands;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Death.Handlers;
using Hedron.Core.Modules.Help;
using Hedron.Core.Modules.Movement.Commands;
using Hedron.Core.Modules.Movement.Events;
using Hedron.Core.Modules.Movement.Handlers;
using Hedron.Core.Modules.Movement.Systems;
using Hedron.Core.Modules.Persistence;
using Hedron.Core.Modules.Preferences;
using Hedron.Core.Modules.Session;
using Hedron.Core.Modules.Session.Events;
using Hedron.Core.Modules.Session.Handlers;
using Hedron.Core.Modules.Combat;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Handlers;
using Hedron.Core.Modules.Spawn;
using Hedron.Core.Modules.Spawn.Handlers;
using Hedron.Core.Modules.Spawn.Systems;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Abilities.Events;
using Hedron.Core.Modules.Abilities.Handlers;
using Hedron.Core.Modules.Aspects;
using Hedron.Core.Modules.Regeneration;
using Hedron.Core.Modules.Regeneration.Handlers;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Effects.Events;
using Hedron.Core.Modules.Effects.Handlers;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Ascension;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Shopping;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Modules.Time;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Modules.World;
using Hedron.Core.Modules.World.Events;
using Hedron.Core.Output;
using Hedron.Core.Modules.Prompt.Systems;
using Hedron.Core.Sessions;
using Hedron.Core.Systems;
using Hedron.Server.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hedron.Server;

public static partial class CompositionRoot
{
    public static IServiceCollection Register(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OutputConfiguration>(
            configuration.GetSection("Output"));
        services.Configure<TelnetOptions>(
            configuration.GetSection(TelnetOptions.SectionName));
        services.Configure<DeathOptions>(
            configuration.GetSection("Death"));
        services.Configure<WorldOptions>(
            configuration.GetSection("World"));
        services.Configure<PersistenceOptions>(
            configuration.GetSection("Persistence"));
        services.Configure<CharacterDefaultsOptions>(
            configuration.GetSection("CharacterDefaults"));
        services.Configure<ShopOptions>(
            configuration.GetSection("Shop"));
        services.Configure<BalanceOptions>(
            configuration.GetSection("Balance"));
        services.Configure<SimulationOptions>(
            configuration.GetSection("Simulation"));
        services.Configure<HelpOptions>(
            configuration.GetSection("Help"));
        services.Configure<PlaytestOptions>(
            configuration.GetSection("Playtest"));
        // Validated on first read of .Value, not at host startup: a bad interval fails only what uses it.
        services.AddOptions<HeartbeatOptions>()
            .Bind(configuration.GetSection(HeartbeatOptions.SectionName))
            .Validate(HeartbeatOptions.IsValid, HeartbeatOptions.InvalidIntervalMessage);
        // One rule for every data location (Paths:DataDirectory + per-location overrides,
        // relative to the Hedron root) — see DataPaths.
        services.AddDataPaths(configuration, AppContext.BaseDirectory);
        // ECS world — one per container; there is no process-global world accessor, because
        // many worlds (playtest worlds, sim sandboxes) may share a process (INV-12).
        var world = new EntityService();
        services.AddSingleton(world);
        services.AddSingleton<IArchetypeRegistry, ArchetypeRegistry>();

        services.AddSingleton<IEventBus, EventBus>();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        // CommandDispatcher implements IVerbRegistry; expose the same singleton under both interfaces.
        services.AddSingleton<IVerbRegistry>(sp =>
            (IVerbRegistry)sp.GetRequiredService<ICommandDispatcher>());
        services.AddSingleton<ISessionManager, SessionManager>();

        // Command framework — argument parser and output writer factory
        services.AddSingleton<ICommandArgumentParser, CommandArgumentParser>();
        // Output formatters — register concrete formatters before the registry.
        services.AddSingleton<IOutputFormatter, TelnetOutputFormatter>();
        // Agent formatter for the playtest transport — registered second, so the fallback stays telnet.
        services.AddSingleton<IOutputFormatter, AgentOutputFormatter>();
        services.AddSingleton<IOutputFormatterRegistry, OutputFormatterRegistry>();
        services.AddSingleton<IOutputWriterFactory, OutputWriterFactory>();
        services.AddSingleton<ISessionBufferRegistry, SessionBufferRegistry>();
        services.AddSingleton<IPromptSource, PromptComposerSystem>();

        // Systems
        services.AddSingleton<IRandom, SystemRandom>();
        services.AddSingleton<IClock, SystemClock>();
        // Selection substrate — the observer-scoped ordered views every listing and finder read
        // (ordinal targeting). Core tier: BroadcastSystem reads the room-contents view (INV-2).
        services.AddSingleton<Hedron.Core.Systems.Selection.IPerceptionSystem, Hedron.Core.Systems.Selection.PerceptionSystem>();
        services.AddSingleton<Hedron.Core.Systems.Selection.IRoomContentsSystem, Hedron.Core.Systems.Selection.RoomContentsSystem>();
        services.AddSingleton<IBroadcastSystem, BroadcastSystem>();
        services.AddSingleton<IMovementSystem, MovementSystem>();

        // World configuration — populated by WorldContentLoader before the listener starts.
        var worldConfig = new WorldConfiguration();
        services.AddSingleton(worldConfig);

        // Handlers
        services.AddSingleton<PlayerSessionHandler>();
        // Transport-neutral session entry (create / enter / leave) — telnet and playtest bots.
        services.AddSingleton<ISessionEntry, SessionEntry>();
        services.AddSingleton<PlayerMovedHandler>();
        services.AddSingleton<PlayerSaidHandler>();
        services.AddSingleton<CommandLoggingHandler>();
        services.AddSingleton<OutputFlushTickHandler>();

        // Player-facing commands
        services.AddSingleton<ICommand, SayCommand>();
        foreach (var dir in Enum.GetValues<Direction>())
        {
            var captured = dir;
            services.AddSingleton<ICommand>(sp => new MoveCommand(
                captured,
                sp.GetRequiredService<IMovementSystem>(),
                sp.GetRequiredService<IEntityStateService>(),
                sp.GetRequiredService<IEventBus>()));
        }

        // Modules — Account, World, Admin (registers IAuthorizationChecker), Help, Items
        services.AddAccountModule();
        services.AddPersistenceModule();
        services.AddWorldModule();
        services.AddAuthoringModule();
        services.AddAdminModule();
        services.AddHelpModule();
        services.AddItemsModule();
        services.AddMobsModule();
        services.AddAttributesModule();
        services.AddEntityStateModule();
        services.AddTimeModule();
        services.AddStatsModule();
        services.AddAspectsModule();
        services.AddEffectsModule();
        services.AddAbilitiesModule();
        services.AddCombatModule();
        services.AddSpawnModule();
        services.AddDeathModule();
        services.AddRegenerationModule();
        services.AddEconomyModule();
        services.AddShoppingModule();
        services.AddPreferencesModule();
        services.AddProgressionModule();
        services.AddAscensionModule();
        services.AddBalanceInspectionModule();
        services.AddSimulationModule();
        services.AddPlaytestModule();
        services.AddSingleton<IPlaytestEngineComposer, Hedron.Server.Playtest.PlaytestEngineComposer>();

        return services;
    }

    /// <summary>
    /// Composes the hosted services for the full gameplay host (the telnet server): startup
    /// bootstraps, the game loop, the periodic persistence flush, the telnet listener, and the
    /// heartbeat.
    /// Kept separate from <see cref="Register"/> (which is pure DI) so that other hosts — e.g.
    /// the content-authoring web host — compose their own hosted-service set without inheriting
    /// the heartbeat/listener. Order matters: bootstraps run before the listener and heartbeat, and
    /// the loop starts before (so stops after) everything that posts to it.
    /// </summary>
    public static IServiceCollection AddGameplayHostedServices(this IServiceCollection services)
    {
        services.AddWorldBootstrapHostedServices();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<GameLoop>();
        services.AddSingleton<IGameLoop>(sp => sp.GetRequiredService<GameLoop>());
        services.AddHostedService(sp => sp.GetRequiredService<GameLoop>());
        services.AddHostedService<PersistenceFlushTimer>();
        services.AddHostedService<TelnetServer>();
        services.AddHostedService<HeartbeatBackgroundService>();

        return services;
    }

    /// <summary>
    /// The three startup bootstraps that bring a gameplay world up, in their one boot order:
    /// <see cref="PersistenceBootstrap"/> → <see cref="WorldContentBootstrap"/> →
    /// <see cref="RegistryValidationBootstrap"/>. Composed by <see cref="AddGameplayHostedServices"/>
    /// for the telnet host and by the playtest engine composer for each playtest world, so boot
    /// order has a single definition.
    /// </summary>
    public static IServiceCollection AddWorldBootstrapHostedServices(this IServiceCollection services)
    {
        services.AddHostedService<PersistenceBootstrap>();
        services.AddHostedService<WorldContentBootstrap>();
        services.AddHostedService<RegistryValidationBootstrap>();

        return services;
    }

    /// <summary>
    /// Composes the hosted services for the content-authoring web host (<c>Hedron.Web</c>): only
    /// the two startup bootstraps that give the editor and the on-demand validator data to work
    /// against — <see cref="WorldContentBootstrap"/> (load + register the authored YAML so the
    /// catalog/preview and registry validation have content) and <see cref="RegistryValidationBootstrap"/>
    /// (fail-fast on bad content at boot).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Deliberately registers <b>neither</b> <c>PersistenceBootstrap</c>/<c>PersistenceFlushTimer</c>
    /// (no SQLite — authoring writes YAML only), <c>TelnetServer</c> (no players), nor
    /// <c>HeartbeatBackgroundService</c> (authoring is off the tick). The web host re-derives a
    /// preview/validation world from YAML; it never marshals world-mutating work onto a game loop.
    /// </para>
    /// <para>
    /// This is the sibling of <see cref="AddGameplayHostedServices"/>: <see cref="Register"/> stays
    /// pure DI and each host composes its own hosted-service set, so the same process can later scale
    /// from authoring-only to the full engine + web superset without reshaping the shared registration.
    /// </para>
    /// </remarks>
    public static IServiceCollection AddContentBootstrapHostedServices(this IServiceCollection services)
    {
        services.AddHostedService<WorldContentBootstrap>();
        services.AddHostedService<RegistryValidationBootstrap>();

        return services;
    }
}
