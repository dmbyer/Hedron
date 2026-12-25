using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Hedron.Core.Events
{
    /// <summary>
    /// In-memory <see cref="IEventBus"/> implementation.
    /// </summary>
    /// <remarks>
    /// Subscribers are kept sorted by <see cref="IEventHandler{TEvent}.Priority"/>, equal priorities
    /// in subscription order. A
    /// publish takes a snapshot of the subscriber list under lock and dispatches outside
    /// the lock so handlers can subscribe/unsubscribe as a side effect without deadlock.
    /// Not yet tuned for high-throughput contention — see the Phase 4 hardening pass.
    /// </remarks>
    public class EventBus : IEventBus
    {
        private readonly Dictionary<Type, List<object>> _handlers = new();
        private readonly object _lock = new();

        public void Subscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent
        {
            if (handler is null) throw new ArgumentNullException(nameof(handler));

            lock (_lock)
            {
                if (!_handlers.TryGetValue(typeof(TEvent), out var list))
                {
                    list = new List<object>();
                    _handlers[typeof(TEvent)] = list;
                }

                // Insertion, not List.Sort: the sort is unstable, and equal priorities must keep
                // subscription order (INV-7).
                var index = list.FindLastIndex(h => ((IEventHandler<TEvent>)h).Priority <= handler.Priority);
                list.Insert(index + 1, handler);
            }
        }

        public void Unsubscribe<TEvent>(IEventHandler<TEvent> handler) where TEvent : IEvent
        {
            if (handler is null) throw new ArgumentNullException(nameof(handler));

            lock (_lock)
            {
                if (_handlers.TryGetValue(typeof(TEvent), out var list))
                    list.Remove(handler);
            }
        }

        /// <summary>
        /// Read-only inspection: a snapshot of every subscription as
        /// <c>(event type, handler type, priority)</c>, grouped by event type and listed in
        /// dispatch (priority) order within each type. Taken under the lock. Lives on the
        /// concrete type only — <see cref="IEventBus"/> is unchanged — and exists so composition
        /// guards can compare two containers' wiring.
        /// </summary>
        public IReadOnlyList<(Type EventType, Type HandlerType, int Priority)> GetSubscriptions()
        {
            lock (_lock)
            {
                var result = new List<(Type, Type, int)>();
                foreach (var (eventType, list) in _handlers.OrderBy(p => p.Key.FullName, StringComparer.Ordinal))
                {
                    var priority = typeof(IEventHandler<>).MakeGenericType(eventType).GetProperty(nameof(IEventHandler<IEvent>.Priority))!;
                    foreach (var handler in list)
                        result.Add((eventType, handler.GetType(), (int)priority.GetValue(handler)!));
                }
                return result;
            }
        }

        public async Task PublishAsync<TEvent>(TEvent @event) where TEvent : IEvent
        {
            if (@event is null) throw new ArgumentNullException(nameof(@event));

            IEventHandler<TEvent>[] snapshot;
            lock (_lock)
            {
                if (!_handlers.TryGetValue(typeof(TEvent), out var list) || list.Count == 0)
                    return;

                snapshot = list.Cast<IEventHandler<TEvent>>().ToArray();
            }

            foreach (var handler in snapshot)
                await handler.HandleAsync(@event).ConfigureAwait(false);
        }

        public void Publish<TEvent>(TEvent @event) where TEvent : IEvent
        {
            PublishAsync(@event).GetAwaiter().GetResult();
        }
    }
}
