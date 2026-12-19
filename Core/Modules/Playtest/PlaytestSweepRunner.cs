using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest.Systems;

namespace Hedron.Core.Modules.Playtest
{
    /// <summary>
    /// Runs one scenario once per seed (P19). A harness Initiator beside <see cref="PlaytestRunner"/>: it validates once, then
    /// runs the seeds under bounded parallelism, each task owning one <see cref="PlaytestRunner"/> call and so one world end to
    /// end. It reads no clock and does no I/O: the degree of parallelism arrives as an argument, and aggregation and every file
    /// write happen on the caller after the join (INV-31). Each task captures its own exception into its seed's slot, so one
    /// throwing run neither cancels nor hides the others.
    /// </summary>
    public sealed class PlaytestSweepRunner
    {
        private readonly PlaytestRunner _runner;

        public PlaytestSweepRunner(PlaytestRunner runner)
        {
            _runner = runner;
        }

        /// <summary>
        /// Validates the scenario once (a boot and probe; a miss throws <see cref="PlaytestScenarioContentException"/> before any
        /// run starts), then runs seeds <paramref name="firstSeed"/>–<paramref name="lastSeed"/> with at most
        /// <paramref name="maxParallel"/> worlds alive at once. Returns one slot per seed in seed order, whatever the completion order.
        /// <paramref name="runSeed"/> is the per-seed seam (defaults to <see cref="PlaytestRunner.RunWithFindingsAsync"/>); a test
        /// replaces it to make a chosen seed throw.
        /// </summary>
        public async Task<IReadOnlyList<PlaytestSweepRun>> RunAsync(
            PlaytestScenario scenario,
            IReadOnlyCollection<string> referencedIds,
            PlaytestRunOptions options,
            int firstSeed,
            int lastSeed,
            int maxParallel,
            Func<PlaytestScenario, int, CancellationToken, Task<PlaytestRunResult>>? runSeed = null,
            CancellationToken ct = default)
        {
            if (lastSeed < firstSeed)
                throw new ArgumentOutOfRangeException(nameof(lastSeed), "the last seed must not be below the first.");
            if (maxParallel < 1)
                throw new ArgumentOutOfRangeException(nameof(maxParallel), "at least one run must be allowed at a time.");

            await _runner.ValidateAsync(scenario, referencedIds, options, ct).ConfigureAwait(false);

            runSeed ??= (s, seed, token) => _runner.RunWithFindingsAsync(s with { Seed = seed }, referencedIds, options, token);

            var span = (long)lastSeed - firstSeed + 1;
            if (span > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(lastSeed), "the seed range is too large to sweep.");
            var count = (int)span;
            var slots = new PlaytestSweepRun[count];
            await Parallel.ForEachAsync(
                Enumerable.Range(0, count),
                new ParallelOptions { MaxDegreeOfParallelism = maxParallel, CancellationToken = ct },
                async (index, token) =>
                {
                    var seed = firstSeed + index;
                    try
                    {
                        slots[index] = new PlaytestSweepRun(seed, await runSeed(scenario, seed, token).ConfigureAwait(false));
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        slots[index] = new PlaytestSweepRun(seed, null, $"{ex.GetType().Name}: {ex.Message}");
                    }
                }).ConfigureAwait(false);
            return slots;
        }
    }
}
