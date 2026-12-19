using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>One scenario file found by <see cref="IPlaytestScenarioStore.List"/>; <see cref="Error"/> is set when it fails to parse.</summary>
    public sealed record PlaytestScenarioSummary(string Path, string FileName, string Name, string? Error);

    /// <summary>
    /// Loads playtest scenario YAML through the shared definition store (Post. 1, Post. 2). Read-only:
    /// scenarios are authored as files; the editor page is PT-5.
    /// </summary>
    public interface IPlaytestScenarioStore
    {
        /// <summary>
        /// Loads the scenario at <paramref name="path"/> (any path). <c>world:</c> and <c>standards:</c>
        /// resolve against the file's directory and come back absolute. Throws
        /// <see cref="System.InvalidOperationException"/> listing every structural error at once
        /// (a missing or malformed file included). <paramref name="seedOverride"/> replaces the file seed.
        /// </summary>
        PlaytestScenario Load(string path, int? seedOverride = null);

        /// <summary>
        /// Expands each bot into <paramref name="copies"/> copies named <c>&lt;name&gt;A</c>, <c>&lt;name&gt;B</c>, … (letters only, because
        /// character names are; 1–26 copies), each carrying <see cref="BotSpec.BaseName"/> = the original name. One copy returns the
        /// scenario unchanged. Throws <see cref="System.InvalidOperationException"/> listing every expanded name that breaks the name
        /// rule or duplicates another. Pure.
        /// </summary>
        PlaytestScenario ExpandBots(PlaytestScenario scenario, int copies);

        /// <summary>Throws <see cref="System.InvalidOperationException"/> listing every structural error of <paramref name="scenario"/>.</summary>
        void Validate(PlaytestScenario scenario);

        /// <summary>The scenarios in <paramref name="directory"/> (default <c>Playtest:ScenarioDirectory</c>), ordinal by path. Never throws.</summary>
        IReadOnlyList<PlaytestScenarioSummary> List(string? directory = null);

        /// <summary>Every blueprint id the scenario names (movedTo rooms, hunt/seekDeath targets, collect/sell/buy items), ordinal and distinct.</summary>
        IReadOnlyCollection<string> ReferencedBlueprintIds(PlaytestScenario scenario);
    }
}
