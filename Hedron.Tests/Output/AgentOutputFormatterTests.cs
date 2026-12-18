using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Hedron.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hedron.Tests.Output
{
    /// <summary>T20 — the agent formatter's JSON shape.</summary>
    public sealed class AgentOutputFormatterTests
    {
        private static readonly ISession Session = new BotSession(1, "Bota", () => 0);
        private readonly AgentOutputFormatter _formatter = new();

        [Fact]
        public void Plain_message_renders_type_category_severity_and_text()
        {
            var json = Parse(_formatter.Format(
                new PlainMessage("You cannot afford that.", OutputSeverity.Error, OutputCategory.System), Session));

            Assert.Equal("plain", json.GetProperty("type").GetString());
            Assert.Equal("system", json.GetProperty("category").GetString());
            Assert.Equal("error", json.GetProperty("severity").GetString());
            Assert.Equal("You cannot afford that.", json.GetProperty("text").GetString());
            Assert.Equal(4, json.EnumerateObject().Count());
        }

        [Fact]
        public void Typed_message_renders_camelCase_properties_string_enums_and_a_discriminator()
        {
            var raw = _formatter.Format(new SampleShapeMessage("Bota", 7, OutputSeverity.System, 99), Session);
            var json = Parse(raw);

            Assert.StartsWith("{\"type\":\"sampleShape\"", raw);
            Assert.Equal("Bota", json.GetProperty("actorName").GetString());
            Assert.Equal(7, json.GetProperty("amount").GetInt32());
            Assert.Equal("system", json.GetProperty("severity").GetString());
            Assert.Equal("combat", json.GetProperty("category").GetString());
            Assert.False(json.TryGetProperty("hiddenEntityId", out _)); // [JsonIgnore] honored
            Assert.DoesNotContain('\n', raw);
        }

        [Fact]
        public void A_combat_line_to_its_target_serializes_perspective_as_target()
        {
            var json = Parse(_formatter.Format(new Hedron.Core.Modules.Combat.CombatNarrationMessage(
                Hedron.Core.Modules.Combat.CombatNarrationKind.Hit, NarrationPerspective.Target,
                "a rat", "Bota", 4, "a rat hits you for 4 damage."), Session));

            Assert.Equal("combatNarration", json.GetProperty("type").GetString());
            Assert.Equal("hit", json.GetProperty("kind").GetString());
            Assert.Equal("target", json.GetProperty("perspective").GetString());
            Assert.Equal("Bota", json.GetProperty("targetName").GetString());
        }

        [Fact]
        public void An_unserializable_message_renders_an_error_object_and_never_throws()
        {
            var json = Parse(_formatter.Format(new UnserializableMessage(typeof(string)), Session));

            Assert.Equal("unserializable", json.GetProperty("type").GetString());
            Assert.Equal("system", json.GetProperty("category").GetString());
            Assert.False(string.IsNullOrEmpty(json.GetProperty("error").GetString()));
        }

        // ── Ordinal targeting: stacked listing rows carry a count (P11, INV-32) ──

        [Fact]
        public void Room_and_inventory_rows_carry_name_and_count_and_no_entity_id()
        {
            var room = _formatter.Format(new RoomDescriptionMessage(
                42, "Hub", "A square.", new Dictionary<Hedron.Core.Direction, string>(), new[] { "Ann" },
                new[] { new ListingRow("a rusty sword", 2) },
                new[] { new ListingRow("a field rat", 2), new ListingRow("a rat") }), Session);
            var inventory = _formatter.Format(new InventoryListMessage(
                new[] { new ListingRow("a rusty sword", 2), new ListingRow("a torch") }), Session);

            var roomJson = Parse(room);
            var mob = roomJson.GetProperty("mobs")[0];
            Assert.Equal("a field rat", mob.GetProperty("name").GetString());
            Assert.Equal(2, mob.GetProperty("count").GetInt32());
            Assert.Equal(1, roomJson.GetProperty("mobs")[1].GetProperty("count").GetInt32());
            Assert.Equal(2, roomJson.GetProperty("items")[0].GetProperty("count").GetInt32());
            var carried = Parse(inventory).GetProperty("items")[0];
            Assert.Equal("a rusty sword", carried.GetProperty("name").GetString());
            Assert.Equal(2, carried.GetProperty("count").GetInt32());
            Assert.DoesNotContain("EntityId", room, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("stackPrefix", room);
        }

        [Fact]
        public void Discriminator_strips_the_Message_suffix_and_camelCases()
        {
            Assert.Equal("roomDescription", AgentOutputFormatter.Discriminator(typeof(RoomDescriptionMessage)));
            Assert.Equal("prompt", AgentOutputFormatter.Discriminator(typeof(PromptMessage)));
            Assert.Equal("plain", AgentOutputFormatter.Discriminator(typeof(PlainMessage)));
        }

        internal static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

        private sealed record SampleShapeMessage(
            string ActorName,
            int Amount,
            OutputSeverity Severity,
            [property: JsonIgnore] uint HiddenEntityId) : IOutputMessage
        {
            public OutputCategory Category => OutputCategory.Combat;
        }

        private sealed record UnserializableMessage(Type Payload) : IOutputMessage
        {
            public OutputCategory Category => OutputCategory.System;
        }
    }

    /// <summary>T21 — every output message type in Core serializes for agents without leaking entity ids.</summary>
    public sealed class AgentOutputCoverageTests
    {
        private static IReadOnlyList<Type> MessageTypes() =>
            typeof(IOutputMessage).Assembly.GetTypes()
                .Where(t => typeof(IOutputMessage).IsAssignableFrom(t) && t.IsClass && !t.IsAbstract && !t.IsGenericTypeDefinition)
                .OrderBy(t => t.FullName, StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void Every_output_message_type_serializes_for_agents()
        {
            var formatter = new AgentOutputFormatter();
            var session = new BotSession(1, "Bota", () => 0);
            var failures = new List<string>();

            foreach (var type in MessageTypes())
            {
                var instance = (IOutputMessage)RuntimeHelpers.GetUninitializedObject(type);
                var json = AgentOutputFormatterTests.Parse(formatter.Format(instance, session));
                if (json.TryGetProperty("error", out var error))
                    failures.Add($"{type.FullName}: {error.GetString()}");
                foreach (var name in PropertyNames(json).Where(n => n.EndsWith("EntityId", StringComparison.OrdinalIgnoreCase)))
                    failures.Add($"{type.FullName}: emits '{name}' (entity ids are not player-visible; mark it [JsonIgnore])");
            }

            Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        }

        [Fact]
        public void No_public_message_property_named_EntityId_is_serialized()
        {
            var leaks = MessageTypes()
                .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.Name.EndsWith("EntityId", StringComparison.Ordinal) && p.GetCustomAttribute<JsonIgnoreAttribute>() == null)
                    .Select(p => $"{t.FullName}.{p.Name}"))
                .ToList();

            Assert.True(leaks.Count == 0, string.Join(Environment.NewLine, leaks));
        }

        [Fact]
        public void Discriminators_are_unique()
        {
            var duplicates = MessageTypes()
                .GroupBy(AgentOutputFormatter.Discriminator)
                .Where(g => g.Count() > 1)
                .Select(g => $"{g.Key}: {string.Join(", ", g.Select(t => t.FullName))}")
                .ToList();

            Assert.True(duplicates.Count == 0, string.Join(Environment.NewLine, duplicates));
        }

        private static IEnumerable<string> PropertyNames(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    yield return property.Name;
                    foreach (var nested in PropertyNames(property.Value))
                        yield return nested;
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                foreach (var nested in PropertyNames(item))
                    yield return nested;
            }
        }
    }

    /// <summary>T22 / T10b — the composition registers telnet first, the agent formatter second.</summary>
    public sealed class OutputFormatterRegistryTests
    {
        [Fact]
        public void Composition_root_formatter_order_keeps_telnet_as_the_fallback()
        {
            var (_, provider) = TestComposition.Build(subscribe: false);
            using (provider)
            {
                var formatters = provider.GetServices<IOutputFormatter>().ToList();
                Assert.Collection(formatters,
                    f => Assert.IsType<TelnetOutputFormatter>(f),
                    f => Assert.IsType<AgentOutputFormatter>(f));

                var registry = provider.GetRequiredService<IOutputFormatterRegistry>();
                Assert.IsType<TelnetOutputFormatter>(registry.Resolve(new KeyedSession("smoke-signal")));
                Assert.IsType<TelnetOutputFormatter>(registry.Resolve(new KeyedSession("telnet")));
                Assert.IsType<AgentOutputFormatter>(registry.Resolve(new KeyedSession("playtest")));
            }
        }

        private sealed class KeyedSession : ISession
        {
            public KeyedSession(string key) => TransportKey = key;
            public Guid SessionId { get; } = Guid.Empty;
            public uint PlayerEntityId => 0;
            public string TransportKey { get; }
            public bool SupportsColor => false;
            public System.Threading.Tasks.Task SendLineAsync(string text) => System.Threading.Tasks.Task.CompletedTask;
        }
    }
}
