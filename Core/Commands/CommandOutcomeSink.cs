namespace Hedron.Core.Commands
{
    /// <summary>
    /// One per dispatch, created by <see cref="CommandDispatcher"/> and referenced only by that
    /// dispatch's <see cref="CommandContext"/>. A command marks it through
    /// <see cref="CommandContext.RefuseAsync"/>; the dispatcher reads it after
    /// <see cref="ICommand.ExecuteAsync"/> returns and publishes
    /// <see cref="CommandOutcome.Rejected"/> instead of <see cref="CommandOutcome.Success"/>.
    /// Confined to the dispatching flow (a session or a playtest tick driver); never shared.
    /// </summary>
    public sealed class CommandOutcomeSink
    {
        /// <summary>Whether the command refused the request with a typed refusal.</summary>
        public bool Rejected { get; private set; }

        /// <summary>Marks this dispatch as rejected.</summary>
        public void MarkRejected() => Rejected = true;
    }
}
