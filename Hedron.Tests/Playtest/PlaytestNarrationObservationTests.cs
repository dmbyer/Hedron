using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Progression.Commands;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// PT-1 T28(b) — the agent view: a bot driving kill / list / buy / get / wear / consider in a
    /// playtest world observes the typed narration (combat, currency, shop, item, consider) as structured JSON (discriminator, kind, and
    /// player-visible facts), not prose to scrape.
    /// </summary>
    public sealed class PlaytestNarrationObservationTests
    {
        private static async Task<List<JsonElement>> Run(PlaytestWorld world, BotId bot, params string[] lines)
        {
            var seen = new List<JsonElement>();
            foreach (var line in lines)
            {
                world.Enqueue(bot, line);
                await world.StepAsync();
                seen.AddRange(world.Drain(bot).Select(PlaytestHarness.Parse));
            }
            return seen;
        }

        private static IEnumerable<JsonElement> OfType(IEnumerable<JsonElement> seen, string type) =>
            seen.Where(o => o.GetProperty("type").GetString() == type);

        [Fact]
        public async Task A_kill_is_observed_as_combat_currency_and_progression_narration()
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory, seed: 3), composer);
            var bot = await world.AddBotAsync("Bota");
            await Run(world, bot, "east");

            // Make the fight short: the inspection seam drops the rat to 1 HP.
            var ecs = composer.Get<EntityService>();
            var rat = ecs.GetAllComponents<MobDataComponent>().Single(m => m.Component.Name == "a training rat").EntityId;
            Assert.True(ecs.TryGet<PoolsComponent>(rat, out var pools));
            pools!.CurrentHp = 1;

            var seen = await Run(world, bot, "kill rat");
            for (var i = 0; i < 40 && !OfType(seen, "combatNarration").Any(o => o.GetProperty("kind").GetString() == "slain"); i++)
                seen.AddRange(await Run(world, bot, "look"));

            var combat = OfType(seen, "combatNarration").ToList();
            var engaged = Assert.Single(combat, o => o.GetProperty("kind").GetString() == "engaged");
            Assert.Equal("self", engaged.GetProperty("perspective").GetString());
            Assert.Equal("a training rat", engaged.GetProperty("targetName").GetString());
            var slain = Assert.Single(combat, o => o.GetProperty("kind").GetString() == "slain");
            Assert.Equal("self", slain.GetProperty("perspective").GetString());
            Assert.Equal("You have slain a training rat!", slain.GetProperty("text").GetString());

            var award = Assert.Single(OfType(seen, "currencyAwarded"));
            Assert.InRange(award.GetProperty("amount").GetInt64(), 3, 6);
            Assert.Equal("coin", award.GetProperty("currency").GetString());

            // The fixture rat is trivial for a fresh character, so anti-grind awards no XP here; the
            // xpAwarded line is pinned at the handler (T27). The hit carries its damage as a fact.
            var hit = Assert.Single(combat, o => o.GetProperty("kind").GetString() == "hit" && o.GetProperty("perspective").GetString() == "self");
            Assert.True(hit.GetProperty("damage").GetInt32() > 0);
            Assert.DoesNotContain(seen, o => o.ToString().Contains("EntityId"));
        }

        [Fact]
        public async Task Shopping_and_items_are_observed_as_typed_listings_transactions_and_item_narration()
        {
            using var fixture = new PlaytestFixtureContent();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory));
            var bot = await world.AddBotAsync("Bota");
            await world.RunSetupAsync(new[] { "setwallet Bota coin 50" });

            var seen = await Run(world, bot, "list", "buy stick", "wear stick", "get pebble");

            var listing = Assert.Single(OfType(seen, "shopListing"));
            var lines = listing.GetProperty("lines").EnumerateArray().ToList();
            Assert.NotEmpty(lines);
            Assert.All(lines, l => Assert.Equal("training stick", l.GetProperty("itemName").GetString()));
            var line = lines[0];
            Assert.Equal("training stick", line.GetProperty("itemName").GetString());
            Assert.True(line.GetProperty("price").GetInt64() > 0);
            Assert.False(line.GetProperty("isBuyBack").GetBoolean());

            var bought = Assert.Single(OfType(seen, "shopTransaction"));
            Assert.Equal("bought", bought.GetProperty("kind").GetString());
            Assert.Equal("self", bought.GetProperty("perspective").GetString());
            Assert.Equal(line.GetProperty("price").GetInt64(), bought.GetProperty("price").GetInt64());

            var items = OfType(seen, "itemNarration").Select(o => o.GetProperty("kind").GetString()).ToList();
            Assert.Contains("worn", items);
            Assert.Contains("pickedUp", items);
        }

        [Fact]
        public async Task Score_carries_the_wallet_as_an_object_keyed_by_currency_and_the_walker_state_reads_it()
        {
            using var fixture = new PlaytestFixtureContent();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory));
            var bot = await world.AddBotAsync("Bota");
            await world.RunSetupAsync(new[] { "setwallet Bota coin 50" });

            world.Enqueue(bot, "score");
            await world.StepAsync();
            var drained = world.Drain(bot);

            var score = Assert.Single(drained.Select(PlaytestHarness.Parse), o => o.GetProperty("type").GetString() == "scoreDisplay");
            var wallet = score.GetProperty("walletBalances");
            Assert.Equal(JsonValueKind.Object, wallet.ValueKind);
            Assert.Equal(50, wallet.GetProperty("coin").GetInt64()); // base units, keyed by the camelCased currency name

            // ...and that is exactly what the walker's observed state folds (INV-32: a typed, player-visible fact).
            var state = new Hedron.Core.Modules.Playtest.Policies.BotObservedState("Bota");
            state.Fold(drained.Select(Hedron.Core.Modules.Playtest.Policies.ObservationView.Parse));
            Assert.Equal(50, state.CoinBalance);
        }

        // The prompt that trails a flush is typed: the HP pool is what a resting bot reads.
        [Fact]
        public async Task A_blank_line_flushes_a_typed_prompt_with_the_HP_pool_and_no_command_fact()
        {
            using var fixture = new PlaytestFixtureContent();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory));
            var bot = await world.AddBotAsync("Bota");
            world.Drain(bot);

            world.Enqueue(bot, string.Empty);
            await world.StepAsync();
            var observed = world.Drain(bot).Select(PlaytestHarness.Parse).ToList();

            var prompt = Assert.Single(observed, o => o.GetProperty("type").GetString() == "prompt");
            var hp = Assert.Single(prompt.GetProperty("pools").EnumerateArray(), p => p.GetProperty("name").GetString() == "HP");
            Assert.True(hp.GetProperty("max").GetInt32() > 0);
            Assert.DoesNotContain(world.Record.Facts, f => f.Kind == FactKind.Command && f.Verb is null or "");
        }

        [Fact]
        public async Task Consider_is_observed_with_its_label_and_the_phrase_as_text()
        {
            using var fixture = new PlaytestFixtureContent();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory));
            var bot = await world.AddBotAsync("Bota");

            var seen = await Run(world, bot, "east", "consider rat");

            var consider = Assert.Single(OfType(seen, "considerNarration"));
            var label = consider.GetProperty("label");
            Assert.Equal(JsonValueKind.String, label.ValueKind);
            var parsed = System.Enum.GetValues<RelativePowerLabel>()
                .Single(l => JsonNamingPolicy.CamelCase.ConvertName(l.ToString()) == label.GetString());
            var target = consider.GetProperty("targetName").GetString()!;
            Assert.Equal("a training rat", target, ignoreCase: true);
            Assert.Equal(ConsiderCommand.Phrase(parsed, target), consider.GetProperty("text").GetString());
        }
    }
}
