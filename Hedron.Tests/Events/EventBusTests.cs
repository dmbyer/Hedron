using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Events;
using Xunit;

namespace Hedron.Tests.Events
{
    /// <summary>
    /// System-unit tier — <see cref="EventBus.GetSubscriptions"/> (PT-1 T3): the read-only
    /// inspection seam composition guards compare containers with.
    /// </summary>
    public sealed class EventBusTests
    {
        private sealed record PingEvent : IEvent
        {
            public System.Guid EventId { get; } = System.Guid.NewGuid();
            public System.DateTime OccurredAt { get; } = System.DateTime.UtcNow;
        }

        private sealed record PongEvent : IEvent
        {
            public System.Guid EventId { get; } = System.Guid.NewGuid();
            public System.DateTime OccurredAt { get; } = System.DateTime.UtcNow;
        }

        private sealed class Late : IEventHandler<PingEvent>
        {
            public int Priority => 90;
            public Task HandleAsync(PingEvent e) => Task.CompletedTask;
        }

        private sealed class Early : IEventHandler<PingEvent>, IEventHandler<PongEvent>
        {
            int IEventHandler<PingEvent>.Priority => 10;
            int IEventHandler<PongEvent>.Priority => 50;
            public Task HandleAsync(PingEvent e) => Task.CompletedTask;
            public Task HandleAsync(PongEvent e) => Task.CompletedTask;
        }

        [Fact]
        public void GetSubscriptions_lists_event_handler_priority_in_dispatch_order()
        {
            var bus = new EventBus();
            var early = new Early();
            bus.Subscribe<PingEvent>(new Late());
            bus.Subscribe<PingEvent>(early);
            bus.Subscribe<PongEvent>(early);

            var subs = bus.GetSubscriptions();

            Assert.Equal(
                new[]
                {
                    (typeof(PingEvent), typeof(Early), 10),
                    (typeof(PingEvent), typeof(Late), 90),
                    (typeof(PongEvent), typeof(Early), 50),
                },
                subs.Select(s => (s.EventType, s.HandlerType, s.Priority)).ToArray());
        }

        private sealed class Numbered(int number, List<int> order) : IEventHandler<PingEvent>
        {
            public int Priority => 20;
            public Task HandleAsync(PingEvent e) { order.Add(number); return Task.CompletedTask; }
        }

        // 20 handlers: a sort of 16 or fewer is an insertion sort, which keeps ties by accident.
        [Fact]
        public async Task Handlers_of_equal_priority_run_in_subscription_order()
        {
            var bus = new EventBus();
            var order = new List<int>();
            for (var i = 0; i < 20; i++)
                bus.Subscribe<PingEvent>(new Numbered(i, order));

            await bus.PublishAsync(new PingEvent());

            Assert.Equal(Enumerable.Range(0, 20), order);
        }

        [Fact]
        public void GetSubscriptions_reflects_Unsubscribe()
        {
            var bus = new EventBus();
            var late = new Late();
            bus.Subscribe<PingEvent>(late);
            bus.Unsubscribe<PingEvent>(late);

            Assert.Empty(bus.GetSubscriptions());
        }
    }
}
