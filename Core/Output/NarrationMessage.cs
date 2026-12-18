namespace Hedron.Core.Output
{
    /// <summary>
    /// Base for narration a client may need to branch on: <see cref="Text"/> is the canonical
    /// prose (what a telnet player reads, byte-identical to the <see cref="PlainMessage"/> it
    /// replaced), and the subclass carries the same facts as structured, player-visible properties
    /// for bots and structured clients. Telnet renders every subclass exactly as
    /// <c>PlainMessage(Text, Severity, Category)</c>, so converting a site is a one-type change
    /// with parity by construction — the unit of the output structuring ratchet: a fact a bot or
    /// structured client must branch on is a <see cref="NarrationMessage"/> subclass.
    /// Every public property must be player-visible or <c>[JsonIgnore]</c> (the agent formatter's rule).
    /// </summary>
    public abstract record NarrationMessage(string Text, OutputSeverity Severity, OutputCategory Category) : IOutputMessage;

    /// <summary>Who a narration line was written for, relative to its subject.</summary>
    public enum NarrationPerspective
    {
        /// <summary>Written to the acting/affected entity ("You …").</summary>
        Self,

        /// <summary>
        /// Written to everyone else present ("Bota …"). When the line also has a <see cref="Target"/>
        /// send, "everyone else" excludes the target as well.
        /// </summary>
        Others,

        /// <summary>Written to the whole room, including the subject.</summary>
        Room,

        /// <summary>Written to the entity the act was done to, when it differs from the actor ("Bota hits you …").</summary>
        Target,
    }
}
