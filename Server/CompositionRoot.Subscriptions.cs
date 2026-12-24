using Hedron.Core.Commands.Events;
using Hedron.Core.Modules.Account.Handlers;
using Hedron.Core.Modules.Admin.Events;
using Hedron.Core.Modules.Admin.Handlers;
using Hedron.Core.Modules.Attributes.Events;
using Hedron.Core.Modules.Items.Events;
using Hedron.Core.Modules.Items.Handlers;
using Hedron.Core.Modules.Chat.Events;
using Hedron.Core.Modules.Chat.Handlers;
using Hedron.Core.Modules.Death.Events;
using Hedron.Core.Modules.Death.Handlers;
using Hedron.Core.Modules.Movement.Events;
using Hedron.Core.Modules.Movement.Handlers;
using Hedron.Core.Modules.Session.Events;
using Hedron.Core.Modules.Session.Handlers;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Combat.Handlers;
using Hedron.Core.Modules.Spawn.Systems;
using Hedron.Core.Modules.Spawn.Handlers;
using Hedron.Core.Modules.Abilities.Events;
using Hedron.Core.Modules.Abilities.Handlers;
using Hedron.Core.Modules.Attributes.Handlers;
using Hedron.Core.Modules.Regeneration.Handlers;
using Hedron.Core.Modules.Effects.Events;
using Hedron.Core.Modules.Effects.Handlers;
using Hedron.Core.Modules.Time.Events;
using Hedron.Core.Modules.World.Events;
using Hedron.Core.Events;
using Hedron.Core.Handlers;
using Hedron.Core.Modules.Economy.Events;
using Hedron.Core.Modules.Economy.Handlers;
using Hedron.Core.Modules.Mobs.Events;
using Hedron.Core.Modules.Ascension.Events;
using Hedron.Core.Modules.Ascension.Handlers;
using Hedron.Core.Modules.Progression.Handlers;
using Hedron.Core.Modules.Progression.Events;
using Hedron.Core.Modules.Shopping.Events;
using Hedron.Core.Modules.Shopping.Handlers;
using Hedron.Core.Modules.Playtest.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Hedron.Server;

public static partial class CompositionRoot
{
    /// <summary>
    /// Wires every gameplay handler to the event bus. The single subscription home for every
    /// composition that runs gameplay: the telnet host (<c>Program.Main</c>) and each playtest
    /// world (<c>PlaytestEngineComposer</c>). Call once per container, after it is built and before
    /// any hosted service starts. The order below is dispatch-neutral (the bus sorts by priority)
    /// but is kept stable so subscription inspection stays readable.
    /// </summary>
    /// <remarks>
    /// Guarded: <c>Program.cs</c> holds no <c>Subscribe</c> call, and every DI-registered
    /// <c>IEventHandler&lt;T&gt;</c> must be subscribed here for each <c>T</c> it implements
    /// (<c>CompositionGuardTests</c>). A slice adding a handler subscribes it here, except a
    /// playtest-only observer, which subscribes in <see cref="SubscribePlaytestObservers"/>.
    /// </remarks>
    public static IServiceProvider SubscribeGameplayHandlers(this IServiceProvider services)
    {
        var bus = services.GetRequiredService<IEventBus>();
        bus.Subscribe<PlayerConnectedEvent>(services.GetRequiredService<PlayerSessionHandler>());
        bus.Subscribe<PlayerDisconnectedEvent>(services.GetRequiredService<PlayerSessionHandler>());
        bus.Subscribe<PlayerMovedEvent>(services.GetRequiredService<PlayerMovedHandler>());
        bus.Subscribe<PlayerTeleportedByAdminEvent>(services.GetRequiredService<PlayerMovedHandler>());
        bus.Subscribe<PlayerSaidEvent>(services.GetRequiredService<PlayerSaidHandler>());

        var effectTick = services.GetRequiredService<EffectTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(effectTick);

        var abilityCooldownTick = services.GetRequiredService<AbilityCooldownTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(abilityCooldownTick);

        var combatTick = services.GetRequiredService<CombatTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(combatTick);

        var regenTick = services.GetRequiredService<RegenerationTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(regenTick);

        var poolReconcileTick = services.GetRequiredService<PoolReconcileTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(poolReconcileTick);

        var outputFlushTick = services.GetRequiredService<OutputFlushTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(outputFlushTick);

        var combatOutput = services.GetRequiredService<CombatHandler>();
        bus.Subscribe<CombatStartedEvent>(combatOutput);
        bus.Subscribe<CombatRoundEvent>(combatOutput);
        bus.Subscribe<CombatEndedEvent>(combatOutput);

        var combatMobDeath = services.GetRequiredService<CombatMobDeathHandler>();
        bus.Subscribe<CombatEndedEvent>(combatMobDeath);

        var combatReload = services.GetRequiredService<CombatReloadHandler>();
        bus.Subscribe<WorldContentReadyEvent>(combatReload);

        var abilityStrike = services.GetRequiredService<AbilityStrikeHandler>();
        bus.Subscribe<AbilityStrikeResolvedEvent>(abilityStrike);

        var abilityInvocation = services.GetRequiredService<AbilityInvocationHandler>();
        bus.Subscribe<AbilityActivatedEvent>(abilityInvocation);

        var deathTick = services.GetRequiredService<DeathTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(deathTick);

        var playerDeath = services.GetRequiredService<PlayerDeathHandler>();
        bus.Subscribe<PlayerDiedEvent>(playerDeath);

        var deathNarration = services.GetRequiredService<DeathNarrationHandler>();
        bus.Subscribe<PlayerIncapacitatedEvent>(deathNarration);
        bus.Subscribe<PlayerBleedingEvent>(deathNarration);
        bus.Subscribe<PlayerDiedEvent>(deathNarration);
        bus.Subscribe<PlayerRespawnedEvent>(deathNarration);

        var audit = services.GetRequiredService<AdminAuditHandler>();
        bus.Subscribe<EntitySpawnedByAdminEvent>(audit);
        bus.Subscribe<PlayerTeleportedByAdminEvent>(audit);
        bus.Subscribe<RoomExitAuthoredByAdminEvent>(audit);
        bus.Subscribe<RoomCreatedByAdminEvent>(audit);
        bus.Subscribe<RoomPropertySetByAdminEvent>(audit);
        bus.Subscribe<ContentReloadedEvent>(audit);
        bus.Subscribe<ItemCreatedByAdminEvent>(audit);
        bus.Subscribe<ItemPropertySetByAdminEvent>(audit);
        bus.Subscribe<MobCreatedByAdminEvent>(audit);
        bus.Subscribe<MobPropertySetByAdminEvent>(audit);
        bus.Subscribe<PlayerAttributeSetByAdminEvent>(audit);
        bus.Subscribe<CombatEndedEvent>(audit);
        bus.Subscribe<EffectAppliedByAdminEvent>(audit);
        bus.Subscribe<PlayerRespawnSetByAdminEvent>(audit);
        bus.Subscribe<AbilityTaughtByAdminEvent>(audit);
        bus.Subscribe<RoomAreaAssignedByAdminEvent>(audit);
        bus.Subscribe<AreaPropertySetByAdminEvent>(audit);
        bus.Subscribe<AreaCreatedByAdminEvent>(audit);
        bus.Subscribe<WalletSetByAdminEvent>(audit);
        bus.Subscribe<PlayerAscendedByAdminEvent>(audit);
        bus.Subscribe<StartingRoomSetByAdminEvent>(audit);
        bus.Subscribe<SpawnRuleAuthoredByAdminEvent>(audit);

        var characterHydration = services.GetRequiredService<CharacterHydrationHandler>();
        bus.Subscribe<WorldContentReadyEvent>(characterHydration);

        var shopkeeperSpawn = services.GetRequiredService<ShopkeeperSpawnHandler>();
        bus.Subscribe<WorldContentReadyEvent>(shopkeeperSpawn);

        var itemInteraction = services.GetRequiredService<ItemInteractionHandler>();
        bus.Subscribe<ItemPickedUpEvent>(itemInteraction);
        bus.Subscribe<ItemDroppedEvent>(itemInteraction);

        var equipmentInteraction = services.GetRequiredService<EquipmentInteractionHandler>();
        bus.Subscribe<ItemEquippedEvent>(equipmentInteraction);
        bus.Subscribe<ItemUnequippedEvent>(equipmentInteraction);

        var commandLogging = services.GetRequiredService<CommandLoggingHandler>();
        bus.Subscribe<CommandExecutedEvent>(commandLogging);

        var spawnSystem = services.GetRequiredService<SpawnSystem>();
        bus.Subscribe<WorldContentReadyEvent>(spawnSystem);
        bus.Subscribe<MobDiedEvent>(spawnSystem);
        bus.Subscribe<ItemPickedUpEvent>(spawnSystem);
        bus.Subscribe<HeartbeatTickEvent>(spawnSystem);

        var itemContext = services.GetRequiredService<ItemContextHandler>();
        bus.Subscribe<ItemPickedUpEvent>(itemContext);
        bus.Subscribe<ItemDroppedEvent>(itemContext);
        bus.Subscribe<ItemBoughtEvent>(itemContext);
        bus.Subscribe<ItemSoldEvent>(itemContext);

        var shopInteraction = services.GetRequiredService<ShopInteractionHandler>();
        bus.Subscribe<ItemBoughtEvent>(shopInteraction);
        bus.Subscribe<ItemSoldEvent>(shopInteraction);

        var currencyLoot = services.GetRequiredService<CurrencyLootHandler>();
        bus.Subscribe<MobDiedEvent>(currencyLoot);

        // One handler over every XP trigger, dispatching through the advancement-rule table.
        var advancement = services.GetRequiredService<AdvancementHandler>();
        bus.Subscribe<MobDiedEvent>(advancement);
        bus.Subscribe<AbilityActivatedEvent>(advancement);
        bus.Subscribe<CombatRoundEvent>(advancement);
        bus.Subscribe<AbilityStrikeResolvedEvent>(advancement);

        var progressionNarration = services.GetRequiredService<ProgressionNarrationHandler>();
        bus.Subscribe<ExperienceAwardedEvent>(progressionNarration);
        bus.Subscribe<TrackImprovedEvent>(progressionNarration);

        var ascensionNarration = services.GetRequiredService<AscensionNarrationHandler>();
        bus.Subscribe<AscendedEvent>(ascensionNarration);

        var currencyAwardNarration = services.GetRequiredService<CurrencyAwardNarrationHandler>();
        bus.Subscribe<CurrencyAwardedEvent>(currencyAwardNarration);

        var shopRestock = services.GetRequiredService<ShopRestockTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(shopRestock);

        var shopExpiry = services.GetRequiredService<ShopExpiryTickHandler>();
        bus.Subscribe<HeartbeatTickEvent>(shopExpiry);

        return services;
    }
    /// <summary>
    /// Wires the playtest-only observers (<see cref="PlaytestRecorder"/>) to the bus, when the container
    /// registers them. Only a playtest world's container does (<c>PlaytestWorldFactory</c>'s overrides);
    /// the live host never calls this, and <c>Register</c> registers no playtest handler. Called by
    /// <c>PlaytestEngineComposer</c> right after <see cref="SubscribeGameplayHandlers"/>.
    /// </summary>
    public static IServiceProvider SubscribePlaytestObservers(this IServiceProvider services)
    {
        var recorder = services.GetService<PlaytestRecorder>();
        if (recorder is null)
            return services;

        var bus = services.GetRequiredService<IEventBus>();
        bus.Subscribe<CommandExecutedEvent>(recorder);
        bus.Subscribe<PlayerMovedEvent>(recorder);
        bus.Subscribe<MobDiedEvent>(recorder);
        bus.Subscribe<ExperienceAwardedEvent>(recorder);
        bus.Subscribe<TrackImprovedEvent>(recorder);
        bus.Subscribe<CurrencyAwardedEvent>(recorder);
        bus.Subscribe<ItemPickedUpEvent>(recorder);
        bus.Subscribe<ItemEquippedEvent>(recorder);
        bus.Subscribe<ItemBoughtEvent>(recorder);
        bus.Subscribe<ItemSoldEvent>(recorder);
        bus.Subscribe<CombatStartedEvent>(recorder);
        bus.Subscribe<CombatEndedEvent>(recorder);
        bus.Subscribe<PlayerIncapacitatedEvent>(recorder);
        bus.Subscribe<PlayerDiedEvent>(recorder);
        bus.Subscribe<PlayerRespawnedEvent>(recorder);
        bus.Subscribe<MobConsideredEvent>(recorder);
        return services;
    }
}
