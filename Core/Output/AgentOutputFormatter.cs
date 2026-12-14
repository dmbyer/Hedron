using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Hedron.Core.Sessions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hedron.Core.Output
{
    /// <summary>
    /// The <c>playtest</c> transport's formatter: one compact JSON object per output message, for
    /// automated agents. A <see cref="PlainMessage"/> renders as
    /// <c>{type:"plain", category, severity, text}</c>; any other message renders as its runtime
    /// type's public properties (camelCase, enums as camelCase names) after a <c>type</c>
    /// discriminator — the type name, camelCased, minus a <c>Message</c> suffix. Members marked
    /// <see cref="JsonIgnoreAttribute"/> are omitted; the rule is that every public property of a
    /// typed message is player-visible or <c>[JsonIgnore]</c> (R4), so an agent perceives exactly
    /// what a telnet player does. A message that cannot be serialized renders as
    /// <c>{type, category, error}</c> and is logged, never thrown.
    /// Registered after the telnet formatter, so the registry's fallback stays telnet.
    /// </summary>
    public sealed class AgentOutputFormatter : IOutputFormatter
    {
        public const string TransportKeyValue = "playtest";

        private static readonly JsonSerializerOptions Options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
            WriteIndented = false,
        };

        private readonly ILogger<AgentOutputFormatter> _logger;

        public AgentOutputFormatter(ILogger<AgentOutputFormatter>? logger = null)
        {
            _logger = logger ?? NullLogger<AgentOutputFormatter>.Instance;
        }

        public string TransportKey => TransportKeyValue;

        /// <summary>The <c>type</c> discriminator for a message type.</summary>
        public static string Discriminator(Type messageType)
        {
            var name = messageType.Name;
            if (name.EndsWith("Message", StringComparison.Ordinal) && name.Length > "Message".Length)
                name = name[..^"Message".Length];
            return JsonNamingPolicy.CamelCase.ConvertName(name);
        }

        public string Format(IOutputMessage message, ISession session)
        {
            var type = message.GetType();
            var discriminator = Discriminator(type);
            try
            {
                var result = new JsonObject { ["type"] = discriminator };
                if (message is PlainMessage plain)
                {
                    result["category"] = JsonSerializer.SerializeToNode(plain.Category, Options);
                    result["severity"] = JsonSerializer.SerializeToNode(plain.Severity, Options);
                    result["text"] = plain.Text;
                }
                else if (JsonSerializer.SerializeToNode(message, type, Options) is JsonObject body)
                {
                    foreach (var (key, value) in body)
                        result[key == "type" ? "messageType" : key] = value?.DeepClone();
                }
                return result.ToJsonString(Options);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "AgentOutputFormatter: could not serialize {MessageType}.", type.FullName);
                var error = new JsonObject
                {
                    ["type"] = discriminator,
                    ["category"] = SafeCategory(message),
                    ["error"] = $"{ex.GetType().Name}: {ex.Message}",
                };
                return error.ToJsonString(Options);
            }
        }

        private static JsonNode? SafeCategory(IOutputMessage message)
        {
            try { return JsonSerializer.SerializeToNode(message.Category, Options); }
            catch (Exception) { return null; }
        }
    }
}
