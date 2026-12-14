using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>Which character entities are this world's bots. The recorder records facts only for them.</summary>
    public interface IPlaytestBotRegistry
    {
        bool TryGetBot(uint entityId, out BotId bot);
    }

    /// <summary>
    /// The per-world bot registry, written by <see cref="PlaytestWorld.AddBotAsync"/> once the character
    /// exists and before it enters the world. The setup actor is never registered. Confined to the world's
    /// one logical writer (INV-31).
    /// </summary>
    public sealed class PlaytestBotRegistry : IPlaytestBotRegistry
    {
        private readonly Dictionary<uint, BotId> _bots = new();

        public void Register(uint characterEntityId, BotId bot) => _bots[characterEntityId] = bot;

        public bool TryGetBot(uint entityId, out BotId bot) => _bots.TryGetValue(entityId, out bot);
    }
}
