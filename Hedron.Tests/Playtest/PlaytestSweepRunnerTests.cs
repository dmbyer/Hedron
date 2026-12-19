using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>Tier 3 — the sweep runner over the fixture world (P19–P22): determinism under parallelism, failure isolation, validation first.</summary>
    public sealed class PlaytestSweepRunnerTests : IDisposable
    {
        private readonly PlaytestFixtureContent _fixture = new();
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-sweep-" + Guid.NewGuid().ToString("N"));

        public PlaytestSweepRunnerTests() => Directory.CreateDirectory(_temp);

        public void Dispose()
        {
            _fixture.Dispose();
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private const string Plan = """
            schemaVersion: 1
            name: sweep-fixture
            seed: 1
            maxTicks: 400
            criteria: [A1, A2, A8]
            bots:
              - name: Bota
                policy: acceptanceWalker
                plan:
                  - phase: onboard
                    steps:
                      - { do: look }
                      - { do: east, expect: { movedTo: room.fx.yard } }
                  - { phase: hunt, tier: 0, band: 1, target: mob.fx.rat, kills: 1, maxTicks: 200 }
            """;

        private PlaytestScenario Load(string yaml)
        {
            var path = Path.Combine(_temp, "scenario.yaml");
            File.WriteAllText(path, yaml);
            return PlaytestRunnerTests.Store().Load(path);
        }

        private PlaytestRunOptions Options(int copies = 1) =>
            new(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration(), ScenarioDisplayPath: "scenario.yaml", BotCopies: copies);

        private static PlaytestSweepRunner Sweeper() => new(PlaytestRunnerTests.Runner());

        [Fact]
        public async Task A_parallel_sweep_and_a_serial_sweep_produce_byte_identical_summaries()
        {
            var scenario = Load(Plan);
            var ids = PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario);

            var serial = await Sweeper().RunAsync(scenario, ids, Options(), 1, 3, maxParallel: 1);
            var parallel = await Sweeper().RunAsync(scenario, ids, Options(), 1, 3, maxParallel: 3);

            var aggregator = new PlaytestSweepAggregator();
            Assert.Equal(
                PlaytestSweepWriter.Serialize(aggregator.Aggregate(scenario.Name, 1, serial)),
                PlaytestSweepWriter.Serialize(aggregator.Aggregate(scenario.Name, 1, parallel)));
            Assert.Equal(new[] { 1, 2, 3 }, parallel.Select(r => r.Seed));
            Assert.All(parallel, r => Assert.False(r.Failed));
        }

        [Fact]
        public async Task Each_runs_report_equals_the_single_run_report_for_its_seed()
        {
            var scenario = Load(Plan);
            var ids = PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario);

            var sweep = await Sweeper().RunAsync(scenario, ids, Options(), 2, 3, maxParallel: 2);
            var single = await PlaytestRunnerTests.Runner().RunAsync(scenario with { Seed = 3 }, ids, Options());

            Assert.Equal(PlaytestReportJson.Serialize(single), PlaytestReportJson.Serialize(sweep.Single(r => r.Seed == 3).Result!.Report));
        }

        [Fact]
        public async Task A_seed_whose_run_throws_is_recorded_failed_while_the_others_complete()
        {
            var scenario = Load(Plan);
            var ids = PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario);
            var runner = PlaytestRunnerTests.Runner();

            Task<PlaytestRunResult> Seam(PlaytestScenario s, int seed, CancellationToken ct) =>
                seed == 2
                    ? throw new InvalidOperationException("seed two exploded")
                    : runner.RunWithFindingsAsync(s with { Seed = seed }, ids, Options(), ct);

            var runs = await new PlaytestSweepRunner(runner).RunAsync(scenario, ids, Options(), 1, 3, maxParallel: 3, runSeed: Seam);

            Assert.Equal(new[] { false, true, false }, runs.Select(r => r.Failed));
            Assert.Contains("seed two exploded", runs[1].Error);
            Assert.All(new[] { runs[0], runs[2] }, r => Assert.Equal(PlaytestRunStatus.Completed, r.Result!.Report.Status));

            var summary = new PlaytestSweepAggregator().Aggregate(scenario.Name, 1, runs);
            Assert.Equal(1, summary.Failed);
            Assert.Equal(2, summary.Completed);
        }

        [Fact]
        public async Task A_validation_failure_stops_the_sweep_before_any_run_starts()
        {
            var scenario = Load(Plan.Replace("mob.fx.rat", "mob.does.not.exist"));
            var ids = PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario);
            var started = 0;

            Task<PlaytestRunResult> Seam(PlaytestScenario s, int seed, CancellationToken ct)
            {
                Interlocked.Increment(ref started);
                throw new InvalidOperationException("must not run");
            }

            var ex = await Assert.ThrowsAsync<PlaytestScenarioContentException>(() =>
                Sweeper().RunAsync(scenario, ids, Options(), 1, 3, maxParallel: 2, runSeed: Seam));

            Assert.Contains(ex.Misses, m => m.Contains("mob.does.not.exist"));
            Assert.Equal(0, started);
        }

        [Fact]
        public async Task A_reversed_range_or_zero_parallelism_is_refused()
        {
            var scenario = Load(Plan);
            var ids = PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario);

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Sweeper().RunAsync(scenario, ids, Options(), 3, 1, maxParallel: 1));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Sweeper().RunAsync(scenario, ids, Options(), 1, 1, maxParallel: 0));
        }
    }
}
