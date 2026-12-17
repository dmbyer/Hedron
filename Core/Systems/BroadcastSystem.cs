using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hedron.Core;
using Hedron.Core.ECS;
using Hedron.Core.ECS.Components;
using Hedron.Core.Output;
using Hedron.Core.Sessions;
using Hedron.Core.Systems.Selection;

namespace Hedron.Core.Systems
{
    /// <summary>
    /// Delivers typed output to rooms, all sessions, or a single player by composing
    /// <see cref="IOutputWriterFactory"/> per recipient so every message goes through the
    /// transport-correct formatter pipeline.
    /// </summary>
    public class BroadcastSystem : IBroadcastSystem
    {
        private readonly EntityService _entityService;
        private readonly ISessionManager _sessionManager;
        private readonly IOutputWriterFactory _writerFactory;
        private readonly IRoomContentsSystem _roomContents;

        public BroadcastSystem(
            EntityService entityService,
            ISessionManager sessionManager,
            IOutputWriterFactory writerFactory,
            IRoomContentsSystem roomContents)
        {
            _entityService = entityService;
            _sessionManager = sessionManager;
            _writerFactory = writerFactory;
            _roomContents = roomContents;
        }

        public async Task SendToRoomAsync(
            uint roomEntityId,
            IOutputMessage message,
            Func<uint, bool>? audienceFilter = null)
        {
            foreach (var (entityId, location) in _entityService.GetAllComponents<LocationComponent>())
            {
                if (location.RoomEntityId != roomEntityId) continue;
                if (!_entityService.HasComponent<PlayerComponent>(entityId)) continue;
                if (audienceFilter != null && !audienceFilter(entityId)) continue;

                var session = _sessionManager.GetSession(entityId);
                if (session == null) continue;

                await _writerFactory.Create(session).WriteAsync(message).ConfigureAwait(false);
            }
        }

        public async Task SendToEntityAsync(uint playerEntityId, IOutputMessage message)
        {
            var session = _sessionManager.GetSession(playerEntityId);
            if (session == null) return;

            await _writerFactory.Create(session).WriteAsync(message).ConfigureAwait(false);
        }

        public async Task SendToAllAsync(IOutputMessage message)
        {
            foreach (var session in _sessionManager.GetAll())
                await _writerFactory.Create(session).WriteAsync(message).ConfigureAwait(false);
        }

        public async Task SendRoomDescriptionAsync(uint playerEntityId, uint roomEntityId)
        {
            if (!_entityService.TryGet<RoomComponent>(roomEntityId, out var room))
                return;

            var session = _sessionManager.GetSession(playerEntityId);
            if (session == null) return;

            var exits = new Dictionary<Direction, string>();
            foreach (var kvp in room.Exits)
                exits[kvp.Key] = kvp.Key.ToString().ToLower();

            // The room view is the observer's ordered, stacked view — the same one every room
            // finder counts, so `2.rat` is the second rat this listing shows (ordinal targeting).
            var occupants = new List<string>();
            foreach (var row in _roomContents.GetPlayers(playerEntityId, roomEntityId))
                occupants.Add(EntityMatchText.NameOf(_entityService, row.First));
            var mobs = Rows(_roomContents.GetMobs(playerEntityId, roomEntityId));
            var items = Rows(_roomContents.GetItems(playerEntityId, roomEntityId));

            var msg = new RoomDescriptionMessage(
                roomEntityId, room.Name, room.Description, exits, occupants, items, mobs);

            await _writerFactory.Create(session).WriteAsync(msg).ConfigureAwait(false);
        }

        private List<ListingRow> Rows(IReadOnlyList<StackRow<uint>> rows)
        {
            var result = new List<ListingRow>(rows.Count);
            foreach (var row in rows)
                result.Add(new ListingRow(EntityMatchText.NameOf(_entityService, row.First), row.Count));
            return result;
        }
    }
}
