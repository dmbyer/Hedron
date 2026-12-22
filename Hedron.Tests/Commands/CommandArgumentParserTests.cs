using System.Collections.Generic;
using Hedron.Core.Commands;
using Hedron.Core.Systems.Selection;
using Xunit;

namespace Hedron.Tests.Commands
{
    /// <summary>
    /// Characterization of <see cref="CommandArgumentParser"/>'s <see cref="CommandArgumentKind.RestOfLine"/>
    /// contract: the builder verbs (<c>set</c>, <c>areaset</c>, <c>setmob</c>, <c>setitem</c>) take
    /// authored prose as the rest of the line, verbatim and unquoted. The write-world-prose apply driver
    /// sends values on that contract, so a change here would corrupt applied prose. The ordinal-targeting
    /// slice extends this file for <see cref="CommandArgumentKind.Token"/> resolution.
    /// </summary>
    public sealed class CommandArgumentParserTests
    {
        private static readonly CommandArgumentSchema RestOnly = new(new[]
        {
            new CommandArgument("value", typeof(string), CommandArgumentKind.RestOfLine, Required: true, HelpText: null),
        });

        // The setitem / setmob / areaset shape: blueprint id, property, then the value.
        private static readonly CommandArgumentSchema BuilderVerb = new(new[]
        {
            new CommandArgument("blueprintId", typeof(string), CommandArgumentKind.Token, Required: true, HelpText: null),
            new CommandArgument("property", typeof(string), CommandArgumentKind.Token, Required: true, HelpText: null),
            new CommandArgument("value", typeof(string), CommandArgumentKind.RestOfLine, Required: true, HelpText: null),
        });

        private static ParsedArguments ParseOk(CommandArgumentSchema schema, string rawTail)
        {
            var result = new CommandArgumentParser().Parse(schema, rawTail, default);
            return Assert.IsType<ParseResult.Success>(result).Args;
        }

        [Theory]
        [InlineData("Shelves of rope, oil and boot leather crowd a low room; it smells of tallow.")]
        [InlineData("'list' shows what is for sale, 'buy <item>' purchases it, and 'sell <item>' trades it.")]
        [InlineData("A sign reads \"No credit\" in faded paint.")]
        [InlineData("an old bone")]
        public void RestOfLine_returns_punctuated_prose_verbatim(string prose)
        {
            var args = ParseOk(RestOnly, prose);

            Assert.Equal(prose, args.Get<string>("value"));
        }

        [Fact]
        public void RestOfLine_keeps_a_leading_double_quote_literally()
        {
            // Unlike a Token, RestOfLine never strips quotes, so a driver must not wrap values in them.
            var args = ParseOk(RestOnly, "\"quoted\" stays quoted");

            Assert.Equal("\"quoted\" stays quoted", args.Get<string>("value"));
        }

        [Fact]
        public void RestOfLine_skips_leading_whitespace_and_trims_trailing_whitespace()
        {
            var args = ParseOk(RestOnly, "   A low room.  \t ");

            Assert.Equal("A low room.", args.Get<string>("value"));
        }

        [Fact]
        public void RestOfLine_keeps_inner_whitespace_runs()
        {
            var args = ParseOk(RestOnly, "two  spaces");

            Assert.Equal("two  spaces", args.Get<string>("value"));
        }

        [Fact]
        public void Builder_verb_shape_binds_id_property_and_the_whole_sentence()
        {
            var args = ParseOk(BuilderVerb,
                "item.east_fields.old_bone description A gnawed bone, dry and cracked; it smells faintly of earth.");

            Assert.Equal("item.east_fields.old_bone", args.Get<string>("blueprintId"));
            Assert.Equal("description", args.Get<string>("property"));
            Assert.Equal("A gnawed bone, dry and cracked; it smells faintly of earth.", args.Get<string>("value"));
        }

        [Fact]
        public void Builder_verb_shape_passes_space_separated_keywords_as_one_value()
        {
            var args = ParseOk(BuilderVerb, "mob.east_fields.rat keywords vole field");

            Assert.Equal("vole field", args.Get<string>("value"));
        }

        [Fact]
        public void Missing_required_rest_of_line_fails()
        {
            var result = new CommandArgumentParser().Parse(BuilderVerb, "mob.east_fields.rat name", default);

            Assert.IsType<ParseResult.Failure>(result);
        }
    
        // ── Ordinal targeting: TargetSpec arguments (P1/P2) ────────────────────────

        private sealed class TwoNamesResolver : IArgumentResolver
        {
            public IReadOnlyList<ResolvedCandidate>? GetCandidates(CommandArgumentResolverContext context) => new[]
            {
                new ResolvedCandidate("rat", "a rat"),
                new ResolvedCandidate("rat", "a field rat"),
            };
        }

        [Fact]
        public void TargetSpec_token_binds_the_ordinal_and_leaves_the_rest()
        {
            var schema = new CommandArgumentSchema(new[]
            {
                new CommandArgument("item", typeof(TargetSpec), CommandArgumentKind.Token, Required: true, HelpText: null),
                new CommandArgument("tail", typeof(string), CommandArgumentKind.RestOfLine, Required: false, HelpText: null),
            });

            var args = ParseOk(schema, "2.sword now");

            Assert.Equal(new TargetSpec("sword", 2), args.Get<TargetSpec>("item"));
            Assert.Equal("now", args.Get<string>("tail"));
        }

        [Fact]
        public void TargetSpec_rest_of_line_keeps_a_multi_word_keyword()
        {
            var schema = new CommandArgumentSchema(new[]
            {
                new CommandArgument("target", typeof(TargetSpec), CommandArgumentKind.RestOfLine, Required: true, HelpText: null),
            });

            Assert.Equal(new TargetSpec("field rat", 2), ParseOk(schema, "2.field rat").Get<TargetSpec>("target"));
        }

        [Fact]
        public void A_TargetSpec_keyword_matching_two_names_is_never_ambiguous()
        {
            var schema = new CommandArgumentSchema(new[]
            {
                new CommandArgument("item", typeof(TargetSpec), CommandArgumentKind.Token, Required: true, HelpText: null,
                    Resolver: new TwoNamesResolver()),
            });

            Assert.Equal(new TargetSpec("rat"), ParseOk(schema, "rat").Get<TargetSpec>("item"));
        }

        [Fact]
        public void A_non_entity_string_resolver_keeps_its_ambiguity_rule()
        {
            var schema = new CommandArgumentSchema(new[]
            {
                new CommandArgument("spell", typeof(string), CommandArgumentKind.Token, Required: true, HelpText: null,
                    Resolver: new TwoNamesResolver()),
            });

            var result = new CommandArgumentParser().Parse(schema, "rat", default);

            Assert.IsType<ParseResult.Failure>(result);
        }
    }
}
