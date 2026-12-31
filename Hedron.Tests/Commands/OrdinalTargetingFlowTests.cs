using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Events;
using Hedron.Core.Modules.Abilities.Events;
using Hedron.Core.Modules.Combat.Events;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Economy.Components;
using Hedron.Core.Modules.Items.Events;
using Hedron.Core.Modules.Items.Systems;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Progression.Events;
using Hedron.Core.Modules.Shopping;
using Hedron.Core.Modules.Shopping.Components;
using Hedron.Core.Modules.Shopping.Events;
using Hedron.Core.Systems.Selection;
using Hedron.Tests.Playtest;
using Xunit;

namespace Hedron.Tests.Commands
{
    /// <summary>
    /// Tier 3 — flow tests for the ordinal-targeting leg of Flow 3: a bot types <c>N.keyword</c>
    /// through the real dispatcher in a playtest world, and the command picks the Nth instance of
    /// the observer's ordered view, refuses an ineligible pick without skipping to the next match,
    /// and publishes its existing event carrying the picked instance (P6–P10, P13).
    ///
    /// <para>Spawns run through the setup session in the start room, so entity ids — and the room
    /// view's order — follow the spawn lines. The start room already holds the keeper (keyword
    /// <c>keeper</c>) and a pebble, neither of which matches these keywords.</para>
    /// </summary>
    public sealed class OrdinalTargetingFlowTests
    {
        private const string FieldRat = "mob.ot.fieldrat";
        private const string Rat = "mob.ot.rat";
        private const string RatCatcher = "mob.ot.ratcatcher";
        private const string RustySword = "item.ot.rustysword";
        private const string Longsword = "item.ot.longsword";
        private const string WoodenSword = "item.ot.woodensword";
        private const string RatPelt = "item.ot.ratpelt";
        private const string Ring = "item.ot.ring";
        private const string SilverRing = "item.ot.silverring";
        private const string HideBoots = "item.ot.hideboots";

        // ── Harness ──────────────────────────────────────────────────────────────

        private sealed class Recorder<T> : IEventHandler<T> where T : IEvent
        {
            public List<T> Seen { get; } = new();
            public int Priority => int.MaxValue;
            public Task HandleAsync(T @event) { Seen.Add(@event); return Task.CompletedTask; }
        }

        private sealed class Scene : IAsyncDisposable
        {
            private readonly PlaytestFixtureContent _fixture;
            private readonly CapturingEngineComposer _composer;

            public PlaytestWorld World { get; }
            public BotId Bot { get; }
            public EntityService Ecs => _composer.Get<EntityService>();
            public IEventBus Bus => _composer.Get<IEventBus>();
            public T Get<T>() where T : notnull => _composer.Get<T>();

            private Scene(PlaytestFixtureContent fixture, CapturingEngineComposer composer, PlaytestWorld world, BotId bot)
            {
                _fixture = fixture;
                _composer = composer;
                World = world;
                Bot = bot;
            }

            public static async Task<Scene> StartAsync(params string[] setup)
            {
                var fixture = new PlaytestFixtureContent();
                WriteBlueprints(fixture.Directory);
                var composer = new CapturingEngineComposer();
                var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
                var bot = await world.AddBotAsync("Bota");
                if (setup.Length > 0)
                    await world.RunSetupAsync(setup);
                world.Drain(bot);
                var scene = new Scene(fixture, composer, world, bot);
                scene.PlaceSpawnedItems();
                return scene;
            }

            /// <summary>
            /// <c>spawn</c> places only mobs; a spawned item is left unplaced, so drop each one on
            /// the start-room floor in spawn (id) order.
            /// </summary>
            private void PlaceSpawnedItems()
            {
                var room = Ecs.Get<LocationComponent>(Player).RoomEntityId;
                var held = Ecs.GetAllComponents<InventoryComponent>().SelectMany(i => i.Component.ItemEntityIds).ToHashSet();
                foreach (var (id, _) in Ecs.GetAllComponents<ItemDataComponent>().OrderBy(i => i.EntityId).ToList())
                {
                    if (Ecs.HasComponent<LocationComponent>(id) || held.Contains(id)) continue;
                    Ecs.AddComponent(id, new LocationComponent { RoomEntityId = room });
                }
            }

            public Recorder<T> Record<T>() where T : IEvent
            {
                var recorder = new Recorder<T>();
                Bus.Subscribe(recorder);
                return recorder;
            }

            public async Task<List<JsonElement>> Send(string line)
            {
                World.Enqueue(Bot, line);
                await World.StepAsync();
                return World.Drain(Bot).Select(PlaytestHarness.Parse).ToList();
            }

            public uint Player =>
                Ecs.GetAllComponents<PlayerComponent>().Single(p => p.Component.DisplayName == "Bota").EntityId;

            /// <summary>Ids of the entities spawned from <paramref name="blueprint"/>, ascending.</summary>
            public List<uint> Spawned(string blueprint) =>
                Ecs.GetAllComponents<BlueprintComponent>()
                    .Where(b => b.Component.BlueprintId == blueprint)
                    .Select(b => b.EntityId)
                    .OrderBy(id => id)
                    .ToList();

            public uint Keeper =>
                Ecs.GetAllComponents<ShopComponent>().Single().EntityId;

            public async ValueTask DisposeAsync()
            {
                await World.DisposeAsync();
                _fixture.Dispose();
            }
        }

        private static string Spawn(string blueprint) => $"spawn {blueprint}";

        private static JsonElement Refusal(IEnumerable<JsonElement> seen) =>
            Assert.Single(seen, o => o.GetProperty("type").GetString() == "commandRefusal");

        private static string Kind(JsonElement refusal) => refusal.GetProperty("kind").GetString()!;

        private static string Text(IEnumerable<JsonElement> seen) =>
            string.Join("\n", seen.Where(o => o.TryGetProperty("text", out _)).Select(o => o.GetProperty("text").GetString()));

        private static void WriteBlueprints(string root)
        {
            static string MobYaml(string id, string name, string keywords, string protection = "") => $"""
                blueprintId: {id}
                name: {name}
                description: {name} description.
                keywords:
                {keywords}
                type: Creature
                level: 0
                maxHp: 200
                mind: 10
                body: 10
                spirit: 10
                attunement: 10
                maxMana: 0
                maxStamina: 0
                maxAstra: 0
                currencyLoot:
                protection:{protection}
                tier:
                band: 1
                xpScale:
                shop:
                """;
            static string ItemYaml(string id, string name, string keywords, long value, string slots = "") => $"""
                blueprintId: {id}
                name: {name}
                description: {name} description.
                keywords:
                {keywords}
                itemType: Weapon
                wornSlots:{slots}
                statBonuses:
                value: {value}
                tier:
                band: 1
                """;

            File.WriteAllText(Path.Combine(root, "mobs", $"{FieldRat}.yaml"), MobYaml(FieldRat, "a field rat", "- rat\n- field"));
            File.WriteAllText(Path.Combine(root, "mobs", $"{Rat}.yaml"), MobYaml(Rat, "a rat", "- rat"));
            File.WriteAllText(Path.Combine(root, "mobs", $"{RatCatcher}.yaml"),
                MobYaml(RatCatcher, "a rat-catcher", "- rat\n- catcher", "\n- Untargetable"));
            File.WriteAllText(Path.Combine(root, "items", $"{RustySword}.yaml"),
                ItemYaml(RustySword, "a rusty sword", "- sword", 10, "\n- mainhand"));
            File.WriteAllText(Path.Combine(root, "items", $"{Longsword}.yaml"),
                ItemYaml(Longsword, "a longsword", "- sword", 1000, "\n- mainhand"));
            File.WriteAllText(Path.Combine(root, "items", $"{WoodenSword}.yaml"),
                ItemYaml(WoodenSword, "a wooden sword", "- sword", 0));
            File.WriteAllText(Path.Combine(root, "items", $"{RatPelt}.yaml"),
                ItemYaml(RatPelt, "a rat pelt", "- rat\n- pelt", 1));
            File.WriteAllText(Path.Combine(root, "items", $"{Ring}.yaml"),
                ItemYaml(Ring, "a copper ring", "- ring", 1, "\n- finger"));
            File.WriteAllText(Path.Combine(root, "items", $"{SilverRing}.yaml"),
                ItemYaml(SilverRing, "a silver ring", "- ring", 1, "\n- finger2"));
            File.WriteAllText(Path.Combine(root, "items", $"{HideBoots}.yaml"),
                ItemYaml(HideBoots, "a pair of hide boots", "- boots", 1, "\n- feet"));
        }

        // ── get / drop / wear / remove ───────────────────────────────────────────

        [Fact]
        public async Task Get_2_sword_takes_the_second_instance_and_leaves_a_stack_of_two()
        {
            await using var scene = await Scene.StartAsync(Spawn(RustySword), Spawn(RustySword), Spawn(RustySword));
            var swords = scene.Spawned(RustySword);
            var picked = scene.Record<ItemPickedUpEvent>();

            var seen = await scene.Send("get 2.sword");

            Assert.Equal(swords[1], Assert.Single(picked.Seen).ItemEntityId);
            var room = scene.Ecs.Get<LocationComponent>(scene.Player).RoomEntityId;
            var row = Assert.Single(scene.Get<IRoomContentsSystem>().GetItems(scene.Player, room),
                r => scene.Ecs.Get<ItemDataComponent>(r.First).Name == "a rusty sword");
            Assert.Equal(2, row.Count);
            Assert.DoesNotContain("2.", Text(seen)); // narration names the item, never the ordinal (R18)

            var miss = await scene.Send("get 3.sword");
            Assert.Equal("targetNotFound", Kind(Refusal(miss)));
            Assert.Single(picked.Seen);
        }

        [Fact]
        public async Task Drop_wear_and_remove_pick_the_nth_carried_or_worn_instance()
        {
            await using var scene = await Scene.StartAsync(Spawn(RustySword), Spawn(WoodenSword), Spawn(RustySword), Spawn(Ring), Spawn(SilverRing));
            foreach (var line in new[] { "get sword", "get sword", "get sword", "get ring", "get ring" })
                await scene.Send(line);
            var rusty = scene.Spawned(RustySword);
            var wooden = scene.Spawned(WoodenSword).Single();
            var silver = scene.Spawned(SilverRing).Single();
            var dropped = scene.Record<ItemDroppedEvent>();
            var equipped = scene.Record<ItemEquippedEvent>();
            var unequipped = scene.Record<ItemUnequippedEvent>();

            // Inventory (list order): rusty#1, rusty#2, wooden, copper, silver — `get sword` took
            // the room's first match each time, and the room view stacks the two rusty swords.
            Assert.Equal("notWearable", Kind(Refusal(await scene.Send("wear 3.sword")))); // refused, not skipped
            Assert.Empty(equipped.Seen);

            await scene.Send("wear 2.sword");
            Assert.Equal(rusty[1], Assert.Single(equipped.Seen).ItemEntityId);

            // Worn items count in slot order: copper (Finger) before silver (Finger2).
            await scene.Send("wear ring");
            await scene.Send("wear ring");
            await scene.Send("remove 2.ring");
            Assert.Equal(silver, Assert.Single(unequipped.Seen).ItemEntityId);

            await scene.Send("drop 2.sword"); // carried swords now rusty#1, wooden
            Assert.Equal(wooden, Assert.Single(dropped.Seen).ItemEntityId);
        }

        // ── kill / consider ──────────────────────────────────────────────────────

        [Fact]
        public async Task Kill_3_rat_counts_the_stacked_room_view_and_hits_the_plain_rat()
        {
            await using var scene = await Scene.StartAsync(Spawn(FieldRat), Spawn(Rat), Spawn(FieldRat));
            var rat = scene.Spawned(Rat).Single();
            var started = scene.Record<CombatStartedEvent>();

            // P6: the room view stacks the two field rats into one row ahead of the plain rat, and
            // its expanded order (field, field, rat) is the order `3.rat` counts.
            var view = (await scene.Send("look")).Single(o => o.GetProperty("type").GetString() == "roomDescription");
            var mobs = view.GetProperty("mobs").EnumerateArray()
                .Select(r => (r.GetProperty("name").GetString(), r.GetProperty("count").GetInt32()))
                .Where(r => r.Item1!.EndsWith("rat", StringComparison.Ordinal)) // the hub also holds its shopkeeper
                .ToList();
            Assert.Equal(new (string?, int)[] { ("a field rat", 2), ("a rat", 1) }, mobs);

            await scene.Send("kill 3.rat");

            Assert.Equal(rat, Assert.Single(started.Seen).DefenderEntityId);
        }

        [Theory]
        [InlineData("kill 4.rat")]
        [InlineData("kill 0.rat")]
        [InlineData("kill 2.")]
        public async Task A_bad_ordinal_is_the_usual_not_found(string line)
        {
            await using var scene = await Scene.StartAsync(Spawn(FieldRat), Spawn(Rat), Spawn(FieldRat));
            var started = scene.Record<CombatStartedEvent>();

            Assert.Equal("targetNotFound", Kind(Refusal(await scene.Send(line))));
            Assert.Empty(started.Seen);
        }

        [Fact]
        public async Task An_untargetable_first_match_is_refused_never_skipped()
        {
            await using var scene = await Scene.StartAsync(Spawn(RatCatcher), Spawn(FieldRat));
            var started = scene.Record<CombatStartedEvent>();
            var considered = scene.Record<MobConsideredEvent>();

            Assert.Equal("targetProtected", Kind(Refusal(await scene.Send("kill rat"))));
            Assert.Empty(started.Seen);

            var protectedConsider = Refusal(await scene.Send("consider rat"));
            Assert.Equal("targetProtected", Kind(protectedConsider));
            Assert.Equal("A rat-catcher is not something you can fight.", protectedConsider.GetProperty("text").GetString());

            var reading = Assert.Single(await scene.Send("consider 2.rat"), o => o.GetProperty("type").GetString() == "considerNarration");
            Assert.Equal("A field rat", reading.GetProperty("targetName").GetString());
            Assert.Equal(FieldRat, Assert.Single(considered.Seen).MobBlueprintId);
        }

        [Theory]
        [InlineData("consider dragon", "You don't see that here.")]
        [InlineData("consider sword", "You can only size up creatures.")]
        public async Task Consider_misses_are_typed_not_found(string line, string text)
        {
            await using var scene = await Scene.StartAsync(Spawn(RustySword));

            var refusal = Refusal(await scene.Send(line));

            Assert.Equal("targetNotFound", Kind(refusal));
            Assert.Equal(text, refusal.GetProperty("text").GetString());
        }

        // ── the displayed name, without its article ──────────────────────────────

        /// <summary>
        /// The miss these tests pin hid behind an assumption that players type keywords: every
        /// earlier test did, while the name was matched only with its article in front.
        /// </summary>
        [Fact]
        public async Task Kill_and_consider_accept_the_name_the_room_shows()
        {
            await using var scene = await Scene.StartAsync(Spawn(Rat), Spawn(FieldRat), Spawn(FieldRat));
            var fieldRats = scene.Spawned(FieldRat);
            var considered = scene.Record<MobConsideredEvent>();
            var started = scene.Record<CombatStartedEvent>();

            await scene.Send("consider field rat");
            Assert.Equal(FieldRat, Assert.Single(considered.Seen).MobBlueprintId);

            Assert.Equal("targetNotFound", Kind(Refusal(await scene.Send("kill 3.field rat")))); // the plain rat takes no ordinal
            await scene.Send("kill 2.field rat");
            Assert.Equal(fieldRats[1], Assert.Single(started.Seen).DefenderEntityId);
        }

        [Fact]
        public async Task Kill_field_rat_attacks_the_first_field_rat()
        {
            await using var scene = await Scene.StartAsync(Spawn(Rat), Spawn(FieldRat));
            var started = scene.Record<CombatStartedEvent>();

            await scene.Send("kill field rat");

            Assert.Equal(scene.Spawned(FieldRat).Single(), Assert.Single(started.Seen).DefenderEntityId);
        }

        /// <summary>
        /// The two rings share the keyword <c>ring</c> and neither adjective is a keyword, so only
        /// the whole typed name can tell them apart.
        /// </summary>
        [Fact]
        public async Task Item_commands_read_the_whole_name_not_just_its_first_word()
        {
            await using var scene = await Scene.StartAsync(Spawn(Ring), Spawn(SilverRing));
            var silver = scene.Spawned(SilverRing).Single();
            var picked = scene.Record<ItemPickedUpEvent>();
            var equipped = scene.Record<ItemEquippedEvent>();
            var unequipped = scene.Record<ItemUnequippedEvent>();
            var dropped = scene.Record<ItemDroppedEvent>();

            await scene.Send("get a silver ring");
            Assert.Equal(silver, Assert.Single(picked.Seen).ItemEntityId);
            await scene.Send("get copper ring");
            await scene.Send("wear silver ring");
            Assert.Equal(silver, Assert.Single(equipped.Seen).ItemEntityId);
            await scene.Send("remove silver ring");
            Assert.Equal(silver, Assert.Single(unequipped.Seen).ItemEntityId);
            await scene.Send("drop \"silver ring\"");
            Assert.Equal(silver, Assert.Single(dropped.Seen).ItemEntityId);
        }

        [Theory]
        [InlineData("wear hide boots")]
        [InlineData("wear pair  of hide boots")]
        [InlineData("wear a pair of hide boots")]
        public async Task A_measure_phrase_name_answers_to_its_short_and_full_forms(string line)
        {
            await using var scene = await Scene.StartAsync(Spawn(HideBoots));
            var equipped = scene.Record<ItemEquippedEvent>();

            await scene.Send("get hide boots");
            await scene.Send(line);

            Assert.Equal(scene.Spawned(HideBoots).Single(), Assert.Single(equipped.Seen).ItemEntityId);
        }

        // ── look ─────────────────────────────────────────────────────────────────

        [Fact]
        public async Task Look_counts_mobs_then_room_items_then_carried_items()
        {
            await using var scene = await Scene.StartAsync(Spawn(FieldRat), Spawn(Rat), Spawn(FieldRat), Spawn(RatPelt));
            await scene.Send("get pelt");

            Assert.Contains("a rat\na rat description.", Text(await scene.Send("look 3.rat")));
            Assert.Contains("a rat pelt\na rat pelt description.", Text(await scene.Send("look 4.rat")));
            Assert.Contains("You don't see that here.", Text(await scene.Send("look 5.rat")));
        }

        [Fact]
        public async Task Look_at_a_player_prints_the_fallback_line_to_the_actor_only()
        {
            await using var scene = await Scene.StartAsync();
            var anna = await scene.World.AddBotAsync("Anna");
            scene.World.Drain(anna);

            Assert.Contains("You see nothing special about Anna.", Text(await scene.Send("look anna")));
            await scene.World.StepAsync();
            Assert.DoesNotContain(scene.World.Drain(anna), o => o.Json.Contains("nothing special"));
        }

        // ── buy / sell / list ────────────────────────────────────────────────────

        /// <summary>Moves the spawned items into the keeper's stock; <paramref name="buyBack"/> are flagged Acquired.</summary>
        private static void Stock(Scene scene, IEnumerable<uint> items, params uint[] buyBack)
        {
            var itemSystem = scene.Get<IItemSystem>();
            foreach (var id in items)
            {
                itemSystem.MoveToInventory(id, scene.Keeper);
                scene.Ecs.AddComponent(id, new ShopStockComponent
                {
                    Provenance = buyBack.Contains(id) ? StockProvenance.Acquired : StockProvenance.Base,
                });
            }
        }

        [Fact]
        public async Task Buy_2_sword_buys_the_buy_back_instance_counted_from_the_listing()
        {
            await using var scene = await Scene.StartAsync(Spawn(RustySword), Spawn(RustySword), "setwallet Bota coin 500");
            var swords = scene.Spawned(RustySword);
            Stock(scene, swords, buyBack: swords[1]);
            var bought = scene.Record<ItemBoughtEvent>();

            await scene.Send("buy 2.sword");

            Assert.Equal(swords[1], Assert.Single(bought.Seen).ItemEntityId);
            Assert.Equal("notStocked", Kind(Refusal(await scene.Send("buy 2.sword"))));
        }

        [Fact]
        public async Task Buy_and_sell_accept_the_name_the_listing_shows()
        {
            await using var scene = await Scene.StartAsync(Spawn(RustySword), Spawn(WoodenSword), Spawn(Ring), "setwallet Bota coin 500");
            var ring = scene.Spawned(Ring).Single();
            Stock(scene, scene.Spawned(RustySword).Concat(scene.Spawned(WoodenSword)).Append(ring));
            var bought = scene.Record<ItemBoughtEvent>();
            var sold = scene.Record<ItemSoldEvent>();

            await scene.Send("buy rusty sword");
            await scene.Send("buy copper ring");
            Assert.Equal(new[] { scene.Spawned(RustySword).Single(), ring }, bought.Seen.Select(b => b.ItemEntityId));

            await scene.Send("sell rusty sword");
            Assert.Equal(scene.Spawned(RustySword).Single(), Assert.Single(sold.Seen).ItemEntityId);
        }

        [Fact]
        public async Task An_unaffordable_pick_is_refused_and_the_cheaper_first_match_is_not_bought()
        {
            await using var scene = await Scene.StartAsync(Spawn(RustySword), Spawn(Longsword), "setwallet Bota coin 50");
            var rusty = scene.Spawned(RustySword).Single();
            Stock(scene, scene.Spawned(RustySword).Concat(scene.Spawned(Longsword)));
            var bought = scene.Record<ItemBoughtEvent>();

            Assert.Equal("declined", Kind(Refusal(await scene.Send("buy 2.sword"))));

            Assert.Empty(bought.Seen);
            Assert.Contains(rusty, scene.Ecs.Get<InventoryComponent>(scene.Keeper).ItemEntityIds);
        }

        [Fact]
        public async Task Sell_picks_the_nth_carried_instance_and_refuses_a_valueless_pick()
        {
            await using var scene = await Scene.StartAsync(Spawn(RustySword), Spawn(WoodenSword), Spawn(RustySword));
            foreach (var _ in Enumerable.Range(0, 3)) await scene.Send("get sword");
            var rusty = scene.Spawned(RustySword);
            if (!scene.Ecs.TryGet<WalletComponent>(scene.Keeper, out var till))
            {
                till = new WalletComponent();
                scene.Ecs.AddComponent(scene.Keeper, till);
            }
            till.Balances[CurrencyId.Coin] = 500;
            var sold = scene.Record<ItemSoldEvent>();

            Assert.Equal("declined", Kind(Refusal(await scene.Send("sell 3.sword")))); // the wooden sword
            Assert.Empty(sold.Seen);

            await scene.Send("sell 2.sword");
            Assert.Equal(rusty[1], Assert.Single(sold.Seen).ItemEntityId);
        }

        [Fact]
        public async Task List_refuses_a_named_mob_without_a_shop_and_falls_back_on_a_miss()
        {
            await using var scene = await Scene.StartAsync(Spawn(FieldRat));

            Assert.Equal("noShopkeeper", Kind(Refusal(await scene.Send("list 1.rat"))));
            Assert.Contains(await scene.Send("list foo"), o => o.GetProperty("type").GetString() == "shopListing");
        }

        // ── abilities ────────────────────────────────────────────────────────────

        [Fact]
        public async Task A_skill_verb_targets_the_nth_rat_and_refuses_an_untargetable_pick()
        {
            await using var scene = await Scene.StartAsync(Spawn(RatCatcher), Spawn(FieldRat), Spawn(FieldRat));
            var fieldRats = scene.Spawned(FieldRat);
            var activated = scene.Record<AbilityActivatedEvent>();
            var started = scene.Record<CombatStartedEvent>();

            Assert.Contains("is protected and cannot be attacked.", Text(await scene.Send("kick rat")));
            Assert.Empty(started.Seen);

            await scene.Send("kick 3.rat");
            Assert.Equal(fieldRats[1], Assert.Single(activated.Seen).TargetEntityId);
        }

        [Fact]
        public async Task Useability_resolves_a_mob_keyword_ordinal()
        {
            var lines = new[] { Spawn(FieldRat), Spawn(FieldRat) };
            await using var scene = await Scene.StartAsync(lines);
            var fieldRats = scene.Spawned(FieldRat);
            var activated = scene.Record<AbilityActivatedEvent>();

            await scene.World.RunSetupAsync(new[] { "useability kick 2.rat" });

            Assert.Equal(fieldRats[1], Assert.Single(activated.Seen).TargetEntityId);
        }
    }
}
