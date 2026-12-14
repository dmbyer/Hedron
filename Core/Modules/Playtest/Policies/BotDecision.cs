namespace Hedron.Core.Modules.Playtest.Policies
{
    /// <summary>A policy's decision for one step: issue a command, wait, or finish.</summary>
    public abstract record BotDecision
    {
        private BotDecision() { }

        /// <summary>Issue <see cref="Line"/>. When <see cref="Expect"/> is set, the runner records it for grading.</summary>
        public sealed record Command(string Line, StepExpectation? Expect = null) : BotDecision;

        /// <summary>Issue nothing this step.</summary>
        public sealed record Wait : BotDecision;

        /// <summary>The bot is finished.</summary>
        public sealed record Done : BotDecision;

        public static BotDecision WaitStep => new Wait();

        public static BotDecision Finished => new Done();
    }
}
