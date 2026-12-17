using System.Collections.Generic;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;

namespace Hedron.Core.Systems.Selection
{
    /// <summary>
    /// The one match-text rule for every targetable entity: an item's or mob's name plus its
    /// keywords; a player's display name. Read-only.
    /// </summary>
    public static class EntityMatchText
    {
        public static IEnumerable<string> Of(EntityService entities, uint entityId)
        {
            if (entities.TryGet<ItemDataComponent>(entityId, out var item))
            {
                yield return item.Name;
                foreach (var keyword in item.Keywords) yield return keyword;
                yield break;
            }

            if (entities.TryGet<MobDataComponent>(entityId, out var mob))
            {
                yield return mob.Name;
                foreach (var keyword in mob.Keywords) yield return keyword;
                yield break;
            }

            if (entities.TryGet<PlayerComponent>(entityId, out var player))
                yield return player.DisplayName;
        }

        /// <summary>The entity's displayed name (item/mob name, player display name), or empty.</summary>
        public static string NameOf(EntityService entities, uint entityId)
        {
            if (entities.TryGet<ItemDataComponent>(entityId, out var item)) return item.Name;
            if (entities.TryGet<MobDataComponent>(entityId, out var mob)) return mob.Name;
            if (entities.TryGet<PlayerComponent>(entityId, out var player)) return player.DisplayName;
            return string.Empty;
        }
    }

    /// <summary>Stack keys for <see cref="EntityStacker"/>.</summary>
    public static class StackKeys
    {
        /// <summary>
        /// Same base entity = same blueprint and same displayed name (INV-21: the blueprint is an
        /// origin record, so a renamed copy lists separately). Players, and entities without a
        /// blueprint, get <c>null</c> and never stack.
        /// </summary>
        public static object? Default(EntityService entities, uint entityId)
        {
            if (entities.HasComponent<PlayerComponent>(entityId)) return null;
            if (!entities.TryGet<BlueprintComponent>(entityId, out var blueprint) ||
                string.IsNullOrEmpty(blueprint.BlueprintId))
                return null;
            return (blueprint.BlueprintId, EntityMatchText.NameOf(entities, entityId));
        }
    }
}
