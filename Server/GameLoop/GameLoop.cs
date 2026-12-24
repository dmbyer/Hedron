using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hedron.Server;

/// <summary>
/// <see cref="IGameLoop"/> over a channel with a single consuming task.
/// </summary>
/// <remarks>
/// The queue is unbounded because each caller has at most one item outstanding.
/// </remarks>
public sealed class GameLoop : IGameLoop, IHostedService
{
    internal static readonly TimeSpan SlowItemThreshold = TimeSpan.FromMilliseconds(200);
    internal static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(5);

    private readonly ILogger<GameLoop> _logger;
    private readonly TimeProvider _time;
    private readonly Channel<WorkItem> _queue = Channel.CreateUnbounded<WorkItem>();

    // Instance, not static: several worlds may share a process, and one loop's item may post to another's.
    private readonly AsyncLocal<Marker?> _current = new();

    // Guards taking an item against abandoning the queue, so nothing starts after the stop limit.
    private readonly object _gate = new();
    private WorkItem? _running;
    private bool _abandoned;
    private Task? _loop;

    public GameLoop(ILogger<GameLoop> logger, TimeProvider time)
    {
        _logger = logger;
        _time = time;
    }

    public Task RunAsync(string label, Func<Task> work, CancellationToken ct = default) =>
        RunAsync(label, async () =>
        {
            await work().ConfigureAwait(false);
            return true;
        }, ct);

    public Task<T> RunAsync<T>(string label, Func<Task<T>> work, CancellationToken ct = default)
    {
        // Waiting on a second item from inside the first would never finish.
        if (_current.Value is { Finished: false })
            throw new InvalidOperationException(
                $"'{label}' was posted from inside a running game loop item.");

        if (ct.IsCancellationRequested)
            return Task.FromCanceled<T>(ct);

        var item = new WorkItem<T>(label, work);
        item.CancelWith(ct);
        if (!_queue.Writer.TryWrite(item))
            item.Fault(new GameLoopClosedException());

        return item.Task;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _loop = Task.Run(ConsumeAsync, CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Writer.TryComplete();

        if (_loop is null)
        {
            Abandon();
            return;
        }

        using var timerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var limit = Task.Delay(StopLimit, _time, timerCts.Token);
        if (await Task.WhenAny(_loop, limit).ConfigureAwait(false) == _loop)
        {
            timerCts.Cancel();
            return;
        }

        _logger.LogError(
            "GameLoop: did not drain within {Limit}; faulting the remaining items (running: {Label}).",
            StopLimit,
            _running?.Label ?? "none");
        Abandon();
    }

    private void Abandon()
    {
        lock (_gate)
        {
            _abandoned = true;
            var closed = new GameLoopClosedException();
            _running?.Fault(closed);
            while (_queue.Reader.TryRead(out var item))
                item.Fault(closed);
        }
    }

    private async Task ConsumeAsync()
    {
        while (await _queue.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            WorkItem? item;
            lock (_gate)
            {
                if (_abandoned)
                    return;
                if (!_queue.Reader.TryRead(out item) || !item.TryStart())
                    continue;
                _running = item;
            }

            await RunItemAsync(item).ConfigureAwait(false);

            lock (_gate)
                _running = null;
        }
    }

    // Async so that the marker set here does not flow back to the consumer.
    private async Task RunItemAsync(WorkItem item)
    {
        var marker = new Marker();
        _current.Value = marker;
        var started = _time.GetTimestamp();

        await item.ExecuteAsync(() =>
        {
            // Before the caller's task completes, so work the item detached may post again.
            marker.Finished = true;

            var elapsed = _time.GetElapsedTime(started);
            if (elapsed >= SlowItemThreshold)
                _logger.LogWarning(
                    "GameLoop: slow item {Label} took {ElapsedMs} ms.",
                    item.Label,
                    (long)elapsed.TotalMilliseconds);
        }).ConfigureAwait(false);
    }

    private sealed class Marker
    {
        public volatile bool Finished;
    }

    private abstract class WorkItem
    {
        private const int Queued = 0;
        private const int Started = 1;
        private const int Cancelled = 2;

        private int _state = Queued;
        protected CancellationTokenRegistration Cancellation;

        protected WorkItem(string label) => Label = label;

        public string Label { get; }

        /// <summary>Claims the item for the loop; false when its caller cancelled it first.</summary>
        public bool TryStart()
        {
            if (Interlocked.CompareExchange(ref _state, Started, Queued) != Queued)
                return false;
            Cancellation.Dispose();
            return true;
        }

        protected bool TryCancel() =>
            Interlocked.CompareExchange(ref _state, Cancelled, Queued) == Queued;

        public abstract void Fault(Exception error);

        /// <summary>Runs the work, calls <paramref name="ended"/>, then completes the caller's task.</summary>
        public abstract Task ExecuteAsync(Action ended);
    }

    private sealed class WorkItem<T> : WorkItem
    {
        private readonly Func<Task<T>> _work;

        // Asynchronous continuations keep a caller's next step off the loop.
        private readonly TaskCompletionSource<T> _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public WorkItem(string label, Func<Task<T>> work)
            : base(label) => _work = work;

        public Task<T> Task => _completion.Task;

        public void CancelWith(CancellationToken ct) =>
            Cancellation = ct.Register(() =>
            {
                if (TryCancel())
                    _completion.TrySetCanceled(ct);
            });

        public override void Fault(Exception error) => _completion.TrySetException(error);

        public override async Task ExecuteAsync(Action ended)
        {
            T result;
            try
            {
                result = await _work().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                ended();
                _completion.TrySetException(ex);
                return;
            }

            ended();
            _completion.TrySetResult(result);
        }
    }
}
