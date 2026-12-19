using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Hedron.Core.Commands;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.Economy.Components;
using Hedron.Core.Modules.EntityState.Systems;
using Hedron.Core.Output;
using Hedron.Tests.Harness;
using Xunit;
using Hedron.Core.Systems.Selection;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// PT-1 T28(a) — table-driven characterization of all 31 <see cref="CommandRefusalMessage"/>
    /// sites (kill 5, flee 1, buy 5, sell 5, list 2, wear 3, get 3, consider 4 and, since PT-3 P8, rest 2 and stand 1 — typed by
    /// ordinal targeting, P13, so the walker can tell a protected pick from a miss). Each row arranges the refusal
    /// condition in a playtest world (bot command lines, setup lines, or a state tweak through the
    /// inspection seam), then runs the command directly — past the dispatcher's own argument and
    /// incapacitation gates, which would otherwise answer first — and pins the verb, the
    /// <see cref="RefusalKind"/>, the severity and the pre-conversion text.
    /// </summary>
    public sealed class CommandRefusalCharacterizationTests
    {
        public sealed record Row(
            string Verb,
            RefusalKind Kind,
            OutputSeverity Severity,
            string Text,
            string? Arg = null,
            string[]? Arrange = null,
            string[]? Setup = null,
            bool StripLocation = false,
            bool Incapacitate = false,
            bool EmptyTill = false)
        {
            public override string ToString() => $"{Verb}:{Kind}";
        }

        private const OutputSeverity Sys = OutputSeverity.System;
        private const OutputSeverity Err = OutputSeverity.Error;

        private static readonly Row[] Rows =
        {
            // kill (5)
            new("kill", RefusalKind.MissingArgument, Sys, "Kill what?"),
            new("kill", RefusalKind.AlreadyInCombat, Sys, "You are already fighting!", "rat", Arrange: new[] { "east", "kill rat" }),
            new("kill", RefusalKind.TargetNotFound, Sys, "You don't see that here.", "dragon"),
            new("kill", RefusalKind.TargetProtected, Sys, "the keeper is protected and cannot be attacked.", "keeper"),
            new("kill", RefusalKind.StateBlocked, Sys, "You cannot enter combat while incapacitated.", "rat", Arrange: new[] { "east" }, Incapacitate: true),
            // flee (1)
            new("flee", RefusalKind.NotInCombat, Sys, "You are not in combat."),
            // buy (5)
            new("buy", RefusalKind.NoLocation, Err, "You have no location.", "stick", StripLocation: true),
            new("buy", RefusalKind.MissingArgument, Sys, "Buy what?"),
            new("buy", RefusalKind.NoShopkeeper, Sys, "There is no shopkeeper here.", "stick", Arrange: new[] { "east" }),
            new("buy", RefusalKind.NotStocked, Sys, "The shopkeeper does not have that.", "sword"),
            new("buy", RefusalKind.Declined, Sys, "You cannot afford that.", "stick", Setup: new[] { "setwallet Bota coin 0" }),
            // sell (5)
            new("sell", RefusalKind.NoLocation, Err, "You have no location.", "pebble", StripLocation: true),
            new("sell", RefusalKind.MissingArgument, Sys, "Sell what?"),
            new("sell", RefusalKind.NoShopkeeper, Sys, "There is no shopkeeper here.", "pebble", Arrange: new[] { "get pebble", "east" }),
            new("sell", RefusalKind.NotCarrying, Sys, "You aren't carrying that.", "sword"),
            new("sell", RefusalKind.Declined, Sys, "The shopkeeper cannot afford to buy that right now.", "pebble", Arrange: new[] { "get pebble" }, EmptyTill: true),
            // list (2)
            new("list", RefusalKind.NoLocation, Err, "You have no location.", StripLocation: true),
            new("list", RefusalKind.NoShopkeeper, Sys, "There is no shopkeeper here.", Arrange: new[] { "east" }),
            // wear (3)
            new("wear", RefusalKind.MissingArgument, Sys, "Wear what?"),
            new("wear", RefusalKind.NotCarrying, Sys, "You aren't carrying that.", "sword"),
            new("wear", RefusalKind.NotWearable, Sys, "You can't wear that.", "pebble", Arrange: new[] { "get pebble" }),
            // get (3)
            new("get", RefusalKind.NoLocation, Err, "You have no location.", "pebble", StripLocation: true),
            new("get", RefusalKind.MissingArgument, Sys, "Get what?"),
            new("get", RefusalKind.TargetNotFound, Sys, "You don't see that here.", "sword"),
            // consider (4) — the pre-conversion PlainMessage text, unchanged
            new("consider", RefusalKind.MissingArgument, Sys, "Consider whom?"),
            new("consider", RefusalKind.TargetNotFound, Sys, "You don't see that here.", "dragon"),
            new("consider", RefusalKind.TargetNotFound, Sys, "You can only size up creatures.", "pebble"),
            new("consider", RefusalKind.TargetProtected, Sys, "The keeper is not something you can fight.", "keeper"),
            // rest (2) and stand (1) — PT-3 P8: converted from PlainMessage (outcome Success) so a bot can branch on them
            new("rest", RefusalKind.StateBlocked, Sys, "You are already resting.", Arrange: new[] { "rest" }),
            new("rest", RefusalKind.StateBlocked, Sys, "You cannot rest while in combat.", Arrange: new[] { "east", "kill rat" }),
            new("stand", RefusalKind.StateBlocked, Sys, "You are already standing."),
        };

        public static TheoryData<Row> AllRows()
        {
            var data = new TheoryData<Row>();
            foreach (var row in Rows) data.Add(row);
            return data;
        }

        [Fact]
        public void The_table_covers_all_31_refusal_sites()
        {
            Assert.Equal(31, Rows.Length);
            Assert.Equal(
                new Dictionary<string, int> { ["kill"] = 5, ["flee"] = 1, ["buy"] = 5, ["sell"] = 5, ["list"] = 2, ["wear"] = 3, ["get"] = 3, ["consider"] = 4, ["rest"] = 2, ["stand"] = 1 },
                Rows.GroupBy(r => r.Verb).ToDictionary(g => g.Key, g => g.Count()));
        }

        [Theory]
        [MemberData(nameof(AllRows))]
        public async Task Each_refusal_site_emits_its_typed_refusal_with_the_original_text(Row row)
        {
            using var fixture = new PlaytestFixtureContent();
            var composer = new CapturingEngineComposer();
            await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory), composer);
            var bot = await world.AddBotAsync("Bota");
            if (row.Setup != null)
                await world.RunSetupAsync(row.Setup);
            foreach (var line in row.Arrange ?? Array.Empty<string>())
            {
                world.Enqueue(bot, line);
                await world.StepAsync();
            }

            var ecs = composer.Get<EntityService>();
            var (id, player) = ecs.GetAllComponents<PlayerComponent>().Single(p => p.Component.DisplayName == "Bota");
            if (row.StripLocation)
                ecs.RemoveComponent<LocationComponent>(id);
            if (row.Incapacitate)
                Assert.True(composer.Get<IEntityStateService>().TryEnterState(id, EntityStateFlags.Incapacitated, out _));

            if (row.EmptyTill)
                foreach (var (_, wallet) in ecs.GetAllComponents<WalletComponent>().Where(w => w.EntityId != id).ToList())
                    wallet.Balances.Clear();

            var command = composer.Services!.GetServicesOf<ICommand>().Single(c => c.Name == row.Verb);
            var output = new RecordingOutput();
            var sink = new CommandOutcomeSink();
            await command.ExecuteAsync(new CommandContext(
                player.Session!, id, Args(row.Verb, row.Arg), output.WriterFor(id), composer.Services!, OutcomeSink: sink));

            var refusal = Assert.IsType<CommandRefusalMessage>(Assert.Single(output.All).Message);
            Assert.Equal(new CommandRefusalMessage(row.Verb, row.Kind, row.Text, row.Severity), refusal);
            // PT-2 (Post. 6): every typed refusal goes through RefuseAsync, so the dispatch reports Rejected.
            Assert.True(sink.Rejected, $"{row.Verb}: the refusal did not mark the outcome sink.");
        }

        private static ParsedArguments Args(string verb, string? value)
        {
            var values = new Dictionary<string, object?>();
            if (value != null)
                values[verb switch { "kill" or "consider" => "target", "list" => "shopkeeper", _ => "item" }] =
                    TargetSpec.Parse(value);
            var ctor = typeof(ParsedArguments).GetConstructor(
                BindingFlags.NonPublic | BindingFlags.Instance, binder: null,
                types: new[] { typeof(IReadOnlyDictionary<string, object?>) }, modifiers: null)!;
            return (ParsedArguments)ctor.Invoke(new object[] { values });
        }
    }

    internal static class ServiceProviderExtensions
    {
        public static IEnumerable<T> GetServicesOf<T>(this IServiceProvider services) =>
            (IEnumerable<T>)services.GetService(typeof(IEnumerable<T>))!;
    }
}
