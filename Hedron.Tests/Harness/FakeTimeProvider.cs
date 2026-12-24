using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Hedron.Tests.Harness
{
    /// <summary>
    /// Manual <see cref="TimeProvider"/> with timers (INV-26): time moves only on
    /// <see cref="Advance"/>, which fires due timers on the calling thread. Works with
    /// <c>Task.Delay(delay, provider)</c>.
    /// </summary>
    public sealed class FakeTimeProvider : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<FakeTimer> _armed = new();
        private readonly List<(int Count, TaskCompletionSource Signal)> _waiters = new();
        private DateTimeOffset _now = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => GetUtcNow().Ticks;

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
                return _now;
        }

        /// <summary>
        /// Completes once at least <paramref name="count"/> timers are waiting to fire, so a test
        /// can advance only after the code under test has started waiting.
        /// </summary>
        public Task WhenTimersArmedAsync(int count = 1)
        {
            lock (_gate)
            {
                if (_armed.Count >= count)
                    return Task.CompletedTask;
                var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiters.Add((count, signal));
                return signal.Task;
            }
        }

        public void Advance(TimeSpan delta)
        {
            DateTimeOffset target;
            lock (_gate)
                target = _now + delta;

            while (true)
            {
                FakeTimer? due;
                lock (_gate)
                {
                    due = _armed.Where(t => t.Due <= target).OrderBy(t => t.Due).FirstOrDefault();
                    if (due is null)
                    {
                        _now = target;
                        return;
                    }

                    _now = due.Due;
                    if (due.Period > TimeSpan.Zero)
                        due.Due += due.Period;
                    else
                        _armed.Remove(due);
                }

                due.Fire();
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new FakeTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        private sealed class FakeTimer : ITimer
        {
            private readonly FakeTimeProvider _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;

            public FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
            }

            public DateTimeOffset Due { get; set; }
            public TimeSpan Period { get; private set; }

            public void Fire() => _callback(_state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (_owner._gate)
                {
                    _owner._armed.Remove(this);
                    if (dueTime == Timeout.InfiniteTimeSpan)
                        return true;

                    Due = _owner._now + dueTime;
                    Period = period;
                    _owner._armed.Add(this);

                    foreach (var waiter in _owner._waiters.Where(w => _owner._armed.Count >= w.Count).ToList())
                    {
                        _owner._waiters.Remove(waiter);
                        waiter.Signal.TrySetResult();
                    }
                }

                return true;
            }

            public void Dispose()
            {
                lock (_owner._gate)
                    _owner._armed.Remove(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
