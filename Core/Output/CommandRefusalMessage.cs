namespace Hedron.Core.Output
{
    /// <summary>
    /// Why a command declined to act. A closed vocabulary shared by the converted command
    /// refusals so a bot can branch on the reason rather than the prose.
    /// <para>Known shape smell, accepted for now: this framework enum holds domain words from
    /// several modules (<see cref="NoShopkeeper"/>, <see cref="NotWearable"/>). When a command outside
    /// the ten converted so far (kill, flee, buy, sell, list, wear, get, consider, rest, stand) needs
    /// a new <em>kind</em>, or the enum passes about 20 values, <c>Kind</c> becomes a namespaced string
    /// code owned by each module (<c>"shopping.no-shopkeeper"</c>); the names map 1:1, so the JSON wire
    /// form stays stable. Reusing an existing kind (as <c>rest</c>/<c>stand</c> reuse
    /// <see cref="StateBlocked"/>) does not fire the trigger.</para>
    /// </summary>
    public enum RefusalKind
    {
        MissingArgument,
        NoLocation,
        TargetNotFound,
        AlreadyInCombat,
        NotInCombat,
        TargetProtected,
        StateBlocked,
        NoShopkeeper,
        NotStocked,
        NotCarrying,
        NotWearable,

        /// <summary>The deciding system declined; <c>Text</c> carries its <c>FailureReason</c>.</summary>
        Declined,
    }

    /// <summary>
    /// A command's business refusal, written to the invoker: the verb, why
    /// (<see cref="RefusalKind"/>), and the original prose and severity.
    /// </summary>
    public sealed record CommandRefusalMessage(
        string Verb,
        RefusalKind Kind,
        string Text,
        OutputSeverity Severity,
        OutputCategory Category = OutputCategory.System)
        : NarrationMessage(Text, Severity, Category);
}
