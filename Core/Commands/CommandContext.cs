using System;
using System.Threading.Tasks;
using Hedron.Core.Output;
using Hedron.Core.Sessions;

namespace Hedron.Core.Commands
{
    /// <summary>
    /// Passed to every <see cref="ICommand.ExecuteAsync"/> invocation. Replaces the old
    /// <c>(ISession, string)</c> pair with typed parsed arguments and a typed output writer.
    /// The record stays immutable: <paramref name="OutcomeSink"/> is a dispatcher-owned,
    /// per-dispatch object the context only references. A context built without one (direct
    /// command tests) still writes refusals; it just reports no outcome.
    /// </summary>
    public sealed record CommandContext(
        ISession Session,
        uint InvokerEntityId,
        ParsedArguments Args,
        IOutputWriter Output,
        IServiceProvider Services,
        CommandOutcomeSink? OutcomeSink = null)
    {
        /// <summary>
        /// Writes a typed refusal unchanged and marks the dispatch <see cref="CommandOutcome.Rejected"/>.
        /// The only way a <see cref="CommandRefusalMessage"/> is written (guarded).
        /// </summary>
        public async Task RefuseAsync(CommandRefusalMessage message)
        {
            await Output.WriteAsync(message).ConfigureAwait(false);
            OutcomeSink?.MarkRejected();
        }
    }
}
