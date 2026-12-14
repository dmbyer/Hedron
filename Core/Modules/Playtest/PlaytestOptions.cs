namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// The <c>Playtest:</c> configuration section. <see cref="ScenarioDirectory"/> and
    /// <see cref="ReportDirectory"/> are data locations, derived from <c>Paths:DataDirectory</c> by
    /// <c>Server/DataPaths</c> (<c>&lt;data&gt;/playtest/{scenarios,reports}</c>). A per-key override resolves
    /// against the Hedron root. <see cref="DefaultWorld"/> is install-relative (it is not data): the world a
    /// scenario plays when neither <c>--content</c> nor the scenario's <c>world:</c> names one.
    /// </summary>
    public sealed class PlaytestOptions
    {
        public string ScenarioDirectory { get; set; } = "data/playtest/scenarios";

        public string ReportDirectory { get; set; } = "data/playtest/reports";

        public const string DefaultWorldPath = "content/dev-world";

        public string DefaultWorld { get; set; } = DefaultWorldPath;
    }
}
