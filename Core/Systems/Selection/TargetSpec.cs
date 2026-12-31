using System;

namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// A parsed entity-target argument: the keyword text a player typed and the ordinal that
    /// picks one of its matches (<c>2.rat</c> → keyword <c>rat</c>, ordinal 2; <c>rat</c> → ordinal 1).
    /// Syntax only — which entities are candidates, and whether the command accepts the pick,
    /// belong to the command and its domain systems (see <c>features/commands/command-framework.md</c>,
    /// Targeting).
    ///
    /// <para>A neutral core-tier value type, so domain finders can take it without depending on
    /// <c>Core/Commands</c>. Later grammar (<c>all.x</c>, quantities) becomes extra init properties
    /// with defaults, so existing call sites do not change.</para>
    /// </summary>
    public sealed record TargetSpec(string Keyword, int Ordinal = 1)
    {
        /// <summary>
        /// True when this spec can match anything: a positive ordinal and a non-empty keyword.
        /// <c>0.rat</c> and <c>2.</c> are misses (the command's not-found text).
        /// </summary>
        public bool CanMatch => Ordinal >= 1 && Keyword.Length > 0;

        /// <summary>
        /// Parses <paramref name="text"/>. A leading run of ASCII digits followed by a dot is an
        /// ordinal (keywords never contain a dot); anything else is a keyword with ordinal 1.
        /// <c>-1.sword</c> is therefore the keyword <c>-1.sword</c>. Digits too large for an
        /// <see cref="int"/> clamp to <see cref="int.MaxValue"/> (a miss in practice). Words stay
        /// separated by one space, however they were typed, so a rest-of-line target such as <c>2.field rat</c> keeps the keyword
        /// <c>field rat</c>. Text opening with a double quote is read up to the closing one, so a
        /// quoted name means the same however the argument is bound.
        /// </summary>
        public static TargetSpec Parse(string text)
        {
            var trimmed = (text ?? string.Empty).Trim();
            if (trimmed.StartsWith('"'))
                trimmed = trimmed[1..].Split('"')[0];
            trimmed = string.Join(' ', trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

            var digits = 0;
            while (digits < trimmed.Length && trimmed[digits] >= '0' && trimmed[digits] <= '9')
                digits++;

            if (digits == 0 || digits >= trimmed.Length || trimmed[digits] != '.')
                return new TargetSpec(trimmed);

            var ordinal = int.TryParse(trimmed.AsSpan(0, digits), out var n) ? n : int.MaxValue;
            return new TargetSpec(trimmed[(digits + 1)..].Trim(), ordinal);
        }

        /// <summary>The spec as a player would type it (<c>2.rat</c>, or <c>rat</c> for ordinal 1).</summary>
        public override string ToString() => Ordinal == 1 ? Keyword : $"{Ordinal}.{Keyword}";
    }
}
