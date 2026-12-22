using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.BalanceInspection;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.World
{
    /// <summary>
    /// The game world's committed standards file states the signed-off playtest limits and nothing else: every
    /// other standards value stays the compiled default. It is edited by hand, because the Standards page saves
    /// every value.
    /// </summary>
    public sealed class GameWorldStandardsTests : IDisposable
    {
        private readonly string _temp = Path.Combine(Path.GetTempPath(), $"hedron-world-standards-{Guid.NewGuid():N}");

        public GameWorldStandardsTests() => Directory.CreateDirectory(_temp);

        public void Dispose() => Directory.Delete(_temp, recursive: true);

        private static string Committed => Path.Combine(TestComposition.GameWorldDirectory(), "balance", "standards.yaml");

        private static BalanceStandardsStore Store(string path) => new(
            Options.Create(new BalanceOptions { StandardsPath = path }),
            Options.Create(new CharacterDefaultsOptions()),
            new AbilityRegistry());

        private static List<string> Flatten(PlaytestExpectations expectations) =>
            expectations.Global
                .Select(t => $"{PlaytestMetrics.Key(t.Key)} {t.Value.Min}..{t.Value.Max}")
                .Concat(expectations.Bands.SelectMany(b => b.Thresholds.Select(t =>
                    $"T{b.Tier}B{b.Band} {PlaytestMetrics.Key(t.Key)} {t.Value.Min}..{t.Value.Max}")))
                .OrderBy(line => line, StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void The_committed_file_states_the_nine_signed_off_limits()
        {
            Assert.True(File.Exists(Committed));

            var (document, _) = Store(Committed).Load();

            var expected = new[]
            {
                "gameTimeToFirstKill ..300",
                "gameTimeToFirstImprovement ..1800",
                "killsToFirstImprovement ..10",
                "killsPerImprovement ..8",
                "coinToFirstUpgrade ..120",
                "recoveryTime ..300",
                "failedCommandRate ..0.05",
                "T0B1 lossRate ..0.25",
                "T0B3 lossRate 0.3..",
            };
            Assert.Equal(expected.OrderBy(line => line, StringComparer.Ordinal), Flatten(document.PlaytestExpectations));
        }

        [Fact]
        public async Task Without_its_expectations_the_committed_file_saves_as_the_compiled_defaults()
        {
            var (document, _) = Store(Committed).Load();
            var stripped = Path.Combine(_temp, "stripped.yaml");
            var defaults = Path.Combine(_temp, "defaults.yaml");

            Assert.True((await Store(stripped).SaveAsync(document with { PlaytestExpectations = PlaytestExpectations.Empty })).Success);
            Assert.True((await Store(defaults).SaveAsync(BalanceStandardsDefaults.Document)).Success);

            Assert.Equal(File.ReadAllText(defaults), File.ReadAllText(stripped));
        }

        [Fact]
        public async Task The_expectations_survive_a_save_and_reload()
        {
            var (document, _) = Store(Committed).Load();
            var copy = Path.Combine(_temp, "copy.yaml");

            Assert.True((await Store(copy).SaveAsync(document)).Success);

            Assert.Equal(Flatten(document.PlaytestExpectations), Flatten(Store(copy).Load().Document.PlaytestExpectations));
        }
    }
}
