namespace Hedron.Core.Modules.World
{
    /// <summary>
    /// Settings bound from the <c>World:</c> configuration section.
    /// Override via environment variable: <c>HEDRON_World__ContentDirectory</c>,
    /// <c>HEDRON_World__StartingRoomBlueprintId</c>.
    /// </summary>
    public sealed class WorldOptions
    {
        /// <summary>
        /// Root directory for authored YAML content (rooms, items, mobs, areas).
        /// Absolute, or relative to the Hedron root; when unset in configuration the host derives it
        /// as <c>&lt;Paths:DataDirectory&gt;/content</c> (see <c>Server/DataPaths</c>). The class default
        /// below only applies when the options are constructed directly (tests).
        /// </summary>
        public string ContentDirectory { get; set; } = "data/content/";

        /// <summary>
        /// Blueprint ID of the room players are placed in when their saved room cannot be found: the
        /// fallback behind the world manifest's <c>startingRoomId</c>, which wins. The value comes from
        /// <c>appsettings.json</c>; the compiled default is empty because the engine never names a
        /// world blueprint id (INV-33).
        /// </summary>
        public string StartingRoomBlueprintId { get; set; } = "";
    }
}
