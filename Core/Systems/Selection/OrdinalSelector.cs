using System;
using System.Collections.Generic;

namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// Picks the Nth matching instance from an already-ordered sequence. Pure; no domain types.
    /// An instance matches when its name or any keyword starts with the spec's keyword, ignoring
    /// case; typed text of several words also matches a name without its leading article
    /// (<c>field rat</c> for "a field rat"). It counts once however many of its aliases match. The
    /// order given is the order counted — callers pass a view's expanded order so the ordinal a
    /// player counts from a listing is the one selected.
    /// </summary>
    public static class OrdinalSelector
    {
        public static bool TrySelect<T>(
            IEnumerable<T> ordered,
            TargetSpec spec,
            Func<T, IEnumerable<string>> matchTextOf,
            out T selected)
        {
            selected = default!;
            if (!spec.CanMatch) return false;

            var seen = 0;
            foreach (var instance in ordered)
            {
                if (!Matches(matchTextOf(instance), spec.Keyword)) continue;
                if (++seen != spec.Ordinal) continue;
                selected = instance;
                return true;
            }
            return false;
        }

        private static bool Matches(IEnumerable<string> matchText, string keyword)
        {
            // A single word keeps to names and keywords as authored: were "horn" to match
            // "a horn-studded cap", it would take an ordinal from the things called horn.
            var severalWords = keyword.Contains(' ');
            foreach (var text in matchText)
            {
                if (text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)) return true;
                if (severalWords &&
                    WithoutLeadingArticle(text).StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string WithoutLeadingArticle(string text)
        {
            ReadOnlySpan<string> articles = ["a ", "an ", "the "];
            foreach (var article in articles)
                if (text.StartsWith(article, StringComparison.OrdinalIgnoreCase))
                    return text[article.Length..].TrimStart();
            return text;
        }
    }
}
