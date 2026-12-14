namespace Hedron.Core.Commands
{
    /// <summary>Result classification published on every <c>CommandExecutedEvent</c>.</summary>
    public enum CommandOutcome
    {
        /// <summary>The command ran and did not refuse.</summary>
        Success,

        /// <summary>The verb was unknown or ambiguous, or its arguments did not parse; the command never ran.</summary>
        ParseFailed,

        /// <summary>The invoker lacks a required privilege; the command never ran.</summary>
        Unauthorized,

        /// <summary>The command threw; the dispatcher logged it and wrote a generic error.</summary>
        Threw,

        /// <summary>
        /// The command was refused because the invoker is currently incapacitated and
        /// the command does not have <c>UsableWhileIncapacitated = true</c>. The dispatcher's
        /// gate; the command never ran. Distinct from <see cref="Rejected"/>.
        /// </summary>
        Refused,

        /// <summary>
        /// The command ran and rejected the request with a typed
        /// <see cref="Hedron.Core.Output.CommandRefusalMessage"/> written through
        /// <see cref="CommandContext.RefuseAsync"/> (any <c>RefusalKind</c>, including
        /// <c>Declined</c>). Distinct from <see cref="Refused"/> (the dispatcher's gate).
        /// </summary>
        Rejected,
    }
}
