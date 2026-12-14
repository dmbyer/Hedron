using System;
using System.Text.Json;

namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>
    /// One observation's JSON, parsed once: its <c>type</c> discriminator, its <c>kind</c> and its other
    /// typed string fields. The only JSON reader policies use. Policies branch on these typed facts,
    /// never on the prose <c>text</c> (G5).
    /// </summary>
    public sealed class ObservationView
    {
        private readonly JsonElement _root;

        private ObservationView(JsonElement root, long tick)
        {
            _root = root;
            Tick = tick;
            Type = GetString("type") ?? string.Empty;
            Kind = GetString("kind");
        }

        public long Tick { get; }

        /// <summary>The message type discriminator, e.g. <c>combatNarration</c>.</summary>
        public string Type { get; }

        /// <summary>The message's <c>kind</c> (camelCase), or <c>null</c> when it has none.</summary>
        public string? Kind { get; }

        public static ObservationView Parse(Observation observation)
        {
            using var document = JsonDocument.Parse(observation.Json);
            return new ObservationView(document.RootElement.Clone(), observation.Tick);
        }

        /// <summary>A string property, or <c>null</c> when absent or not a string.</summary>
        public string? GetString(string name) =>
            _root.ValueKind == JsonValueKind.Object
            && _root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        public bool Is(string type, string? kind = null) =>
            string.Equals(Type, type, StringComparison.Ordinal)
            && (kind is null || string.Equals(Kind, kind, StringComparison.Ordinal));

        /// <summary>True when the string property equals <paramref name="expected"/>, ignoring case.</summary>
        public bool Names(string property, string? expected) =>
            expected is not null && string.Equals(GetString(property), expected, StringComparison.OrdinalIgnoreCase);
    }
}
