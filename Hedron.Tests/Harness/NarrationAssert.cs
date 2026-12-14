using System;
using System.Collections.Generic;
using Hedron.Core.Output;
using Xunit;

namespace Hedron.Tests.Harness
{
    /// <summary>
    /// Characterization helpers for narration handlers (PT-1 T27): each converted site must emit
    /// the expected typed message (whole-record equality pins kind, perspective, facts and the
    /// pre-conversion <c>Text</c>) to the same audience as before.
    /// </summary>
    public static class NarrationAssert
    {
        /// <summary>Who a room send reaches among the actor, a second participant and a bystander.</summary>
        public static (bool Actor, bool Other, bool Bystander) Reach(Func<uint, bool>? audience, uint actor, uint other, uint bystander) =>
            (audience?.Invoke(actor) ?? true, audience?.Invoke(other) ?? true, audience?.Invoke(bystander) ?? true);

        public static void Sent(
            IReadOnlyList<(uint RoomEntityId, IOutputMessage Message, Func<uint, bool>? Audience)> sends,
            int index,
            IOutputMessage expected,
            uint actor, uint other, uint bystander,
            (bool Actor, bool Other, bool Bystander) reach)
        {
            var (_, message, audience) = sends[index];
            Assert.Equal(expected, message);
            Assert.Equal(reach, Reach(audience, actor, other, bystander));
        }
    }
}
