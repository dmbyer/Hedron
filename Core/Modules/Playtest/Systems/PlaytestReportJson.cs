using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>The report's JSON shape: indented, camelCase properties and enum values (the <c>SimReportJson</c> precedent).</summary>
    public static class PlaytestReportJson
    {
        public static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        };

        public static string Serialize(PlaytestReport report) => JsonSerializer.Serialize(report, Options);

        public static string Serialize(PlaytestFindingsFile findings) => JsonSerializer.Serialize(findings, Options);
    }
}
