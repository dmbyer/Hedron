using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Server.Playtest;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Configuration;

namespace Hedron.Tests.Playtest
{
    /// <summary>Shared construction for playtest-world tests.</summary>
    public static class PlaytestHarness
    {
        public static IConfiguration BaseConfiguration(IReadOnlyDictionary<string, string?>? extra = null)
        {
            var settings = new Dictionary<string, string?>(TestComposition.BaseSettings);
            if (extra != null)
                foreach (var (k, v) in extra) settings[k] = v;
            return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        }

        public static PlaytestWorldOptions Options(string contentDirectory, int seed = 1, string label = "test") =>
            new(seed, contentDirectory, label, BaseConfiguration());

        public static Task<PlaytestWorld> CreateAsync(PlaytestWorldOptions options, IPlaytestEngineComposer? composer = null) =>
            new PlaytestWorldFactory(composer ?? new PlaytestEngineComposer()).CreateAsync(options);

        /// <summary>The <c>type</c> discriminator of each observation.</summary>
        public static IReadOnlyList<string> Types(IEnumerable<Observation> observations) =>
            observations.Select(o => Parse(o).GetProperty("type").GetString()!).ToList();

        public static JsonElement Parse(Observation observation) =>
            JsonDocument.Parse(observation.Json).RootElement.Clone();

        /// <summary>Concatenated text-ish content of all observations (for loose "did X appear" checks).</summary>
        public static string Transcript(IEnumerable<Observation> observations) =>
            string.Join("\n", observations.Select(o => o.Json));
    }
}
