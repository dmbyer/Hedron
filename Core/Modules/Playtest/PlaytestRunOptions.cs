using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// How to run a scenario: the world to copy, the standards file the scenario names (or <c>null</c> for the
    /// world's own, resolved decision 9), scratch retention, logging, and the base configuration the world
    /// boots over (its <c>Balance:StandardsPath</c> is never consulted: the world overlay replaces it).
    /// <paramref name="ScenarioDisplayPath"/> and <paramref name="BotCopies"/> exist only for each finding's replay
    /// line (the scenario path to print, and the <c>--bots</c> count the run used); they never change the run.
    /// </summary>
    public sealed record PlaytestRunOptions(
        string ContentSourceDirectory,
        string? StandardsSourcePath = null,
        bool KeepScratch = false,
        ILoggerFactory? LoggerFactory = null,
        IConfiguration? BaseConfiguration = null,
        string? ScenarioDisplayPath = null,
        int BotCopies = 1);

    /// <summary>
    /// A scenario names content the world does not have (Post. 3). Thrown after boot and before any bot
    /// enters; the CLI exits <c>2</c>.
    /// </summary>
    public sealed class PlaytestScenarioContentException : Exception
    {
        public PlaytestScenarioContentException(IReadOnlyList<string> misses)
            : base("playtest scenario names content the world does not have:" + Environment.NewLine + "  - " +
                   string.Join(Environment.NewLine + "  - ", misses))
        {
            Misses = misses;
        }

        public IReadOnlyList<string> Misses { get; }
    }
}
