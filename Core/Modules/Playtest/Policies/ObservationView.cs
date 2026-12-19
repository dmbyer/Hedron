using System;
using System.Collections.Generic;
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

        /// <summary>A whole-number property, or <c>null</c> when absent or not an integer.</summary>
        public long? GetInt64(string name) =>
            _root.ValueKind == JsonValueKind.Object
            && _root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var number)
                ? number
                : null;

        /// <summary>A boolean property; <c>false</c> when absent or not a boolean.</summary>
        public bool GetBool(string name) =>
            _root.ValueKind == JsonValueKind.Object
            && _root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.True;

        /// <summary>The objects of an array property as views (non-objects skipped); empty when absent or not an array.</summary>
        public IReadOnlyList<ObservationView> GetObjects(string name)
        {
            var result = new List<ObservationView>();
            if (_root.ValueKind == JsonValueKind.Object
                && _root.TryGetProperty(name, out var value)
                && value.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in value.EnumerateArray())
                {
                    if (element.ValueKind == JsonValueKind.Object)
                        result.Add(new ObservationView(element, Tick));
                }
            }
            return result;
        }

        /// <summary>
        /// The whole-number members of an object property (e.g. <c>walletBalances</c>), in document order;
        /// <c>null</c> when the property is absent or not an object.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, long>>? GetNumberMap(string name)
        {
            if (_root.ValueKind != JsonValueKind.Object
                || !_root.TryGetProperty(name, out var value)
                || value.ValueKind != JsonValueKind.Object)
                return null;

            var result = new List<KeyValuePair<string, long>>();
            foreach (var member in value.EnumerateObject())
            {
                if (member.Value.ValueKind == JsonValueKind.Number && member.Value.TryGetInt64(out var number))
                    result.Add(new KeyValuePair<string, long>(member.Name, number));
            }
            return result;
        }

        public bool Is(string type, string? kind = null) =>
            string.Equals(Type, type, StringComparison.Ordinal)
            && (kind is null || string.Equals(Kind, kind, StringComparison.Ordinal));

        /// <summary>True when the string property equals <paramref name="expected"/>, ignoring case.</summary>
        public bool Names(string property, string? expected) =>
            expected is not null && string.Equals(GetString(property), expected, StringComparison.OrdinalIgnoreCase);
    }
}
