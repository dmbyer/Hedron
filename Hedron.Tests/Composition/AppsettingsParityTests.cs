using System.IO;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.Death;
using Hedron.Core.Modules.Time;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Hedron.Tests.Composition
{
    /// <summary>
    /// Config characterization (gap slice 5e, Postcondition 1): the shipped <c>appsettings.json</c>
    /// files restate the compiled <see cref="CharacterDefaultsOptions"/>, <see cref="DeathOptions"/>
    /// and <see cref="HeartbeatOptions"/> defaults, and configuration overrides the compiled defaults at runtime — so a half-converted
    /// pair would create old-scale characters while the standards mirror check only warns at boot.
    /// Each file must bind field-for-field equal to the compiled defaults.
    /// </summary>
    public sealed class AppsettingsParityTests
    {
        public static TheoryData<string> ShippedFiles => new()
        {
            "Server/appsettings.json",
            "Hedron.Web/appsettings.json",
        };

        private static IConfiguration Load(string relativePath) => new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(TestComposition.FindRepositoryRoot(), relativePath), optional: false)
            .Build();

        [Theory]
        [MemberData(nameof(ShippedFiles))]
        public void CharacterDefaults_section_equals_the_compiled_defaults(string relativePath)
        {
            var bound = Load(relativePath).GetSection("CharacterDefaults").Get<CharacterDefaultsOptions>();
            var compiled = new CharacterDefaultsOptions();

            Assert.NotNull(bound);
            Assert.Equal(compiled.AttributeDefault, bound!.AttributeDefault);
            Assert.Equal(compiled.MaxHp, bound.MaxHp);
            Assert.Equal(compiled.MaxMana, bound.MaxMana);
            Assert.Equal(compiled.MaxStamina, bound.MaxStamina);
            Assert.Equal(compiled.MaxAstra, bound.MaxAstra);
            // The binder appends a bound array onto the initializer's, so configuration owns the
            // starter list and the compiled initializer is empty: the bound list is exact, never doubled.
            Assert.Empty(compiled.StartingAbilities);
            Assert.Equal(new[] { "kick", "empower" }, bound.StartingAbilities);
        }

        [Theory]
        [MemberData(nameof(ShippedFiles))]
        public void Heartbeat_section_equals_the_compiled_defaults(string relativePath)
        {
            var bound = Load(relativePath).GetSection(HeartbeatOptions.SectionName).Get<HeartbeatOptions>();

            Assert.NotNull(bound);
            Assert.Equal(HeartbeatOptions.DefaultIntervalMs, bound!.IntervalMs);
        }

        [Theory]
        [MemberData(nameof(ShippedFiles))]
        public void Death_section_equals_the_compiled_defaults(string relativePath)
        {
            var bound = Load(relativePath).GetSection("Death").Get<DeathOptions>();
            var compiled = new DeathOptions();

            Assert.NotNull(bound);
            Assert.Equal(compiled.HpFloor, bound!.HpFloor);
            Assert.Equal(compiled.BleedPerTick, bound.BleedPerTick);
            Assert.Equal(compiled.RespawnPoolPercent, bound.RespawnPoolPercent);
        }
    }
}
