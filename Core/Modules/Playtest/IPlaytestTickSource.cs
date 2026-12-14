namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// The playtest step tick that facts and observations are stamped with. The world's
    /// <see cref="PlaytestTickDriver"/> writes it at the start of each step, before dispatch, so the
    /// recorder and <see cref="BotSession"/> stamp the same tick. Confined to the world's one logical writer (INV-31).
    /// </summary>
    public interface IPlaytestTickSource
    {
        long CurrentStepTick { get; }
    }

    /// <summary>The per-world tick source: the driver writes it, the recorder reads it.</summary>
    public sealed class PlaytestTickSource : IPlaytestTickSource
    {
        public long CurrentStepTick { get; set; }
    }
}
