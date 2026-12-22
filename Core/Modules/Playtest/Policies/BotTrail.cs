using System;
using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>
    /// The bot's own route from where it started: the movement steps it typed, each naming the room it led to.
    /// Returning to a room already on the trail cuts the loop. The starting room is never an entry, so a loop back
    /// through it is not cut: the replay is longer but still correct. Pure.
    /// </summary>
    internal sealed class BotTrail
    {
        private readonly List<WalkerStep> _steps = new();

        public IReadOnlyList<WalkerStep> Steps => _steps;

        /// <summary>Records a <c>movedTo</c> step; any other step is ignored.</summary>
        public void Record(WalkerStep step)
        {
            if (step.Expect.Kind != StepExpectationKind.MovedTo)
                return;

            var reached = _steps.FindIndex(s => string.Equals(s.Expect.RoomId, step.Expect.RoomId, StringComparison.OrdinalIgnoreCase));
            if (reached >= 0)
                TruncateTo(reached + 1);
            else
                _steps.Add(step);
        }

        /// <summary>Keeps the first <paramref name="count"/> steps.</summary>
        public void TruncateTo(int count)
        {
            if (count < _steps.Count)
                _steps.RemoveRange(count, _steps.Count - count);
        }

        public void Clear() => _steps.Clear();
    }
}
