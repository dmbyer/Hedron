using System;
using System.Collections.Generic;

namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// Picks the Nth matching instance from an already-ordered sequence. Pure; no domain types.
    /// An instance matches when its name or any keyword starts with the spec's keyword, ignoring
    /// case, and it counts once however many of its aliases match. The order given is the order
    /// counted — callers pass a view's expanded order so the ordinal a player counts from a listing
    /// is the one selected.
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
            foreach (var text in matchText)
                if (text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }
}
