using System;
using System.Collections.Generic;

namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// One listing row: the instances that share a stack key, in view order. A row sits at its
    /// <see cref="First"/> member's position. <see cref="Count"/> ≥ 2 renders as <c>(xN)</c>.
    /// </summary>
    public sealed record StackRow<T>(T First, IReadOnlyList<T> Members)
    {
        public int Count => Members.Count;
    }

    /// <summary>
    /// Groups an ordered instance sequence into listing rows by a caller-supplied key, keeping
    /// order. Pure. A <c>null</c> key never stacks. <see cref="Expand{T}"/> lists each row's
    /// members in turn — the order <see cref="OrdinalSelector"/> counts, so a listing and its
    /// finder can never disagree about what <c>N.keyword</c> means.
    /// </summary>
    public static class EntityStacker
    {
        public static IReadOnlyList<StackRow<T>> Stack<T>(IEnumerable<T> ordered, Func<T, object?> keyOf)
        {
            var rows = new List<(T First, List<T> Members)>();
            var rowByKey = new Dictionary<object, int>();

            foreach (var instance in ordered)
            {
                var key = keyOf(instance);
                if (key is not null && rowByKey.TryGetValue(key, out var index))
                {
                    rows[index].Members.Add(instance);
                    continue;
                }

                if (key is not null) rowByKey[key] = rows.Count;
                rows.Add((instance, new List<T> { instance }));
            }

            var result = new List<StackRow<T>>(rows.Count);
            foreach (var (first, members) in rows)
                result.Add(new StackRow<T>(first, members));
            return result;
        }

        public static IEnumerable<T> Expand<T>(IReadOnlyList<StackRow<T>> rows)
        {
            foreach (var row in rows)
                foreach (var member in row.Members)
                    yield return member;
        }
    }
}
