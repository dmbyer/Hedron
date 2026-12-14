using Hedron.Server;
using Xunit;

namespace Hedron.Tests.Composition
{
    /// <summary>U13 — the shared run-mode argument parser (resolved decision 10).</summary>
    public sealed class RunModeArgumentsTests
    {
        private static readonly string[] Values = { "--scenario", "--seed" };
        private static readonly string[] Switches = { "--list" };

        [Fact]
        public void A_declared_value_flag_and_switch_parse_and_the_verb_is_skipped()
        {
            var parsed = RunModeArguments.Parse(new[] { "playtest", "--scenario", "a.yaml", "--list", "--seed", "7" }, Values, Switches);

            Assert.Null(parsed.Error);
            Assert.Equal("playtest", parsed.Verb);
            Assert.Equal("a.yaml", parsed.Value("--scenario"));
            Assert.True(parsed.Has("--list"));
            Assert.True(parsed.TryGetInt("--seed", out var seed, out _));
            Assert.Equal(7, seed);
            Assert.Null(parsed.Value("playtest"));
        }

        [Fact]
        public void An_absent_int_flag_is_null_and_not_an_error()
        {
            var parsed = RunModeArguments.Parse(new[] { "playtest" }, Values, Switches);

            Assert.True(parsed.TryGetInt("--seed", out var seed, out var error));
            Assert.Null(seed);
            Assert.Null(error);
            Assert.False(parsed.Has("--list"));
        }

        [Fact]
        public void An_unknown_flag_is_a_usage_error_naming_it()
        {
            var parsed = RunModeArguments.Parse(new[] { "playtest", "--bogus" }, Values, Switches);

            Assert.Contains("--bogus", parsed.Error);
        }

        [Fact]
        public void A_value_flag_with_no_value_is_a_usage_error_naming_it()
        {
            Assert.Contains("--scenario", RunModeArguments.Parse(new[] { "playtest", "--scenario" }, Values, Switches).Error);
            Assert.Contains("--scenario", RunModeArguments.Parse(new[] { "playtest", "--scenario", "--list" }, Values, Switches).Error);
        }

        [Fact]
        public void A_non_integer_seed_is_a_usage_error_naming_the_flag_and_value()
        {
            var parsed = RunModeArguments.Parse(new[] { "playtest", "--seed", "seven" }, Values, Switches);

            Assert.False(parsed.TryGetInt("--seed", out _, out var error));
            Assert.Contains("--seed", error);
            Assert.Contains("seven", error);
        }
    }
}
