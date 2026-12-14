using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>What a caller decides about one playtest world.</summary>
    /// <param name="Seed">Seeds the world's <c>IRandom</c>; same seed + content + script → same observations.</param>
    /// <param name="ContentSourceDirectory">The content tree to boot. It is copied to a scratch directory and never written.</param>
    /// <param name="Label">A human label carried in every log scope (R28).</param>
    /// <param name="BaseConfiguration">The configuration the world overlays; <c>null</c> = engine defaults.</param>
    /// <param name="StartingRoomFallbackId">Optional <c>World:StartingRoomBlueprintId</c> fallback (a manifest still wins).</param>
    /// <param name="CommandsPerBotPerStep">The most queued lines one bot dispatches per step.</param>
    /// <param name="KeepScratch">Keep the scratch directory on dispose (for inspection).</param>
    /// <param name="LoggerFactory">Shared by every world a caller creates; defaults to a null factory.</param>
    /// <param name="SetupCharacterName">The privileged setup actor's character name.</param>
    public sealed record PlaytestWorldOptions(
        int Seed,
        string ContentSourceDirectory,
        string Label,
        IConfiguration? BaseConfiguration = null,
        string? StartingRoomFallbackId = null,
        int CommandsPerBotPerStep = 1,
        bool KeepScratch = false,
        ILoggerFactory? LoggerFactory = null,
        string SetupCharacterName = "Setup",
        string? StandardsSourcePath = null);
}
