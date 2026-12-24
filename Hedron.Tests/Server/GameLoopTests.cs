using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Server;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Logging;
using Xunit;

// Not Hedron.Tests.Server: that namespace would hide Hedron.Server inside Hedron.Tests.
namespace Hedron.Tests.GameServer
{
    public sealed class GameLoopTests
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly FakeTimeProvider _time = new();
        private readonly CapturingLogger _log = new();

        private GameLoop NewLoop() => new(_log, _time);

        private async Task<GameLoop> StartedLoopAsync()
        {
            var loop = NewLoop();
            await loop.StartAsync(CancellationToken.None);
            return loop;
        }

        private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Posts an item that holds the loop until <c>Release</c> is set.</summary>
        private static async Task<(Task Item, TaskCompletionSource Release)> BlockAsync(GameLoop loop)
        {
            var entered = Signal();
            var release = Signal();
            var item = loop.RunAsync("blocker", async () =>
            {
                entered.SetResult();
                await release.Task;
            });
            await entered.Task.WaitAsync(Timeout);
            return (item, release);
        }

        [Fact]
        public async Task Items_run_in_posted_order_and_never_overlap_across_an_await()
        {
            var loop = await StartedLoopAsync();
            var steps = new ConcurrentQueue<string>();
            var (blocker, release) = await BlockAsync(loop);

            var items = Enumerable.Range(0, 20).Select(i => loop.RunAsync("item", async () =>
            {
                steps.Enqueue($"enter {i}");
                await Task.Yield();
                steps.Enqueue($"leave {i}");
                return i;
            })).ToList();
            Assert.Empty(steps);
            release.SetResult();

            var results = await Task.WhenAll(items).WaitAsync(Timeout);
            await blocker.WaitAsync(Timeout);

            Assert.Equal(Enumerable.Range(0, 20), results);
            Assert.Equal(
                Enumerable.Range(0, 20).SelectMany(i => new[] { $"enter {i}", $"leave {i}" }),
                steps);
        }

        [Fact]
        public async Task A_throwing_item_faults_only_its_caller()
        {
            var loop = await StartedLoopAsync();

            var failing = loop.RunAsync("boom", () => throw new FormatException());
            var next = loop.RunAsync("next", () => Task.FromResult(7));

            await Assert.ThrowsAsync<FormatException>(() => failing.WaitAsync(Timeout));
            Assert.Equal(7, await next.WaitAsync(Timeout));
        }

        [Fact]
        public async Task Posting_from_inside_a_running_item_throws()
        {
            var loop = await StartedLoopAsync();

            var outer = loop.RunAsync("outer", async () =>
            {
                await Task.Yield();
                await loop.RunAsync("inner", () => Task.CompletedTask);
            });

            await Assert.ThrowsAsync<InvalidOperationException>(() => outer.WaitAsync(Timeout));
        }

        [Fact]
        public async Task Work_detached_by_an_item_may_post_after_the_item_ends()
        {
            var loop = await StartedLoopAsync();
            var itemEnded = Signal();
            Task<int>? detached = null;

            await loop.RunAsync("outer", () =>
            {
                detached = Task.Run(async () =>
                {
                    await itemEnded.Task;
                    return await loop.RunAsync("later", () => Task.FromResult(1));
                });
                return Task.CompletedTask;
            }).WaitAsync(Timeout);
            itemEnded.SetResult();

            Assert.Equal(1, await detached!.WaitAsync(Timeout));
        }

        [Fact]
        public async Task Cancelling_stops_only_an_item_that_has_not_started()
        {
            var loop = await StartedLoopAsync();
            using var startedCts = new CancellationTokenSource();
            using var queuedCts = new CancellationTokenSource();
            var entered = Signal();
            var release = Signal();
            var ran = false;

            var started = loop.RunAsync("started", async () =>
            {
                entered.SetResult();
                await release.Task;
            }, startedCts.Token);
            await entered.Task.WaitAsync(Timeout);
            var queued = loop.RunAsync("queued", () =>
            {
                ran = true;
                return Task.CompletedTask;
            }, queuedCts.Token);

            startedCts.Cancel();
            queuedCts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(Timeout));
            Assert.False(started.IsCompleted);
            release.SetResult();
            await started.WaitAsync(Timeout);
            await loop.StopAsync(CancellationToken.None).WaitAsync(Timeout);
            Assert.False(ran);
        }

        [Fact]
        public async Task Stopping_finishes_accepted_items_and_refuses_later_posts()
        {
            var loop = await StartedLoopAsync();
            var (blocker, release) = await BlockAsync(loop);
            var queued = loop.RunAsync("queued", () => Task.FromResult(1));

            var stop = loop.StopAsync(CancellationToken.None);
            var late = loop.RunAsync("late", () => Task.CompletedTask);
            release.SetResult();

            await stop.WaitAsync(Timeout);
            await blocker.WaitAsync(Timeout);
            Assert.Equal(1, await queued.WaitAsync(Timeout));
            await Assert.ThrowsAsync<GameLoopClosedException>(() => late.WaitAsync(Timeout));
            Assert.DoesNotContain(_log.Entries, e => e.Level == LogLevel.Error);
        }

        [Fact]
        public async Task Stopping_a_loop_that_never_started_faults_queued_items()
        {
            var loop = NewLoop();
            var queued = loop.RunAsync("queued", () => Task.CompletedTask);

            await loop.StopAsync(CancellationToken.None).WaitAsync(Timeout);

            await Assert.ThrowsAsync<GameLoopClosedException>(() => queued.WaitAsync(Timeout));
        }

        [Fact]
        public async Task An_expired_stop_limit_faults_callers_and_starts_nothing_more()
        {
            var loop = await StartedLoopAsync();
            var (running, release) = await BlockAsync(loop);
            var ran = false;
            var queued = loop.RunAsync("queued", () =>
            {
                ran = true;
                return Task.CompletedTask;
            });

            var stop = loop.StopAsync(CancellationToken.None);
            await _time.WhenTimersArmedAsync().WaitAsync(Timeout);
            _time.Advance(GameLoop.StopLimit);
            await stop.WaitAsync(Timeout);

            await Assert.ThrowsAsync<GameLoopClosedException>(() => running.WaitAsync(Timeout));
            await Assert.ThrowsAsync<GameLoopClosedException>(() => queued.WaitAsync(Timeout));
            Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error);

            // A second stop returns once the consumer itself has exited.
            release.SetResult();
            await loop.StopAsync(CancellationToken.None).WaitAsync(Timeout);
            Assert.False(ran);
        }

        [Theory]
        [InlineData(199, false)]
        [InlineData(200, true)]
        public async Task An_item_at_or_over_the_threshold_logs_a_warning(int milliseconds, bool warns)
        {
            var loop = await StartedLoopAsync();

            await loop.RunAsync("slow one", () =>
            {
                _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
                return Task.CompletedTask;
            }).WaitAsync(Timeout);

            var warnings = _log.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
            if (!warns)
            {
                Assert.Empty(warnings);
                return;
            }

            var message = Assert.Single(warnings).Message;
            Assert.Contains("slow one", message);
            Assert.Contains(milliseconds.ToString(), message);
        }

        private sealed class CapturingLogger : ILogger<GameLoop>
        {
            private readonly ConcurrentQueue<(LogLevel Level, string Message)> _entries = new();

            public IReadOnlyCollection<(LogLevel Level, string Message)> Entries => _entries.ToArray();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                _entries.Enqueue((logLevel, formatter(state, exception)));
        }
    }
}
