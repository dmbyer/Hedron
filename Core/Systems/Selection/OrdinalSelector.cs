using System;
using System.Collections.Generic;
using System.Linq;

namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// Picks the Nth matching instance from an already-ordered sequence. Pure; no domain types.
    /// An instance matches when its name or any keyword starts with the spec's keyword, ignoring
    /// case; typed text of several words also matches when each word begins a word of the name or a
    /// keyword (<c>field rat</c> for "a field rat", <c>hide boots</c> for "a pair of hide boots").
    /// It counts once however many of its aliases match. The order given is the order counted —
    /// callers pass a view's expanded order so the ordinal a player counts from a listing is the
    /// one selected.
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
            var texts = matchText.ToList();
            if (texts.Any(text => Begins(text, keyword))) return true;

            // A typed article asks for the name as shown: "a rat" is not "a field rat".
            var typed = keyword.Split(' ');
            if (typed.Length < 2 || typed[0].ToLowerInvariant() is "a" or "an" or "the") return false;

            var words = texts.SelectMany(text => text.Split(' ')).ToList();
            return typed.All(t => words.Any(word => Begins(word, t)));
        }

        private static bool Begins(string text, string typed) =>
            text.StartsWith(typed, StringComparison.OrdinalIgnoreCase);
    }
}
