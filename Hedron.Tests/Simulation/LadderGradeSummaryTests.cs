using Hedron.Core.Systems.Statistics;
using System;
using System.Linq;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 1 — <see cref="LadderGradeSummary"/> roll-up (balance-calibration WP2, Postcondition 13).</summary>
    public sealed class LadderGradeSummaryTests
    {
        private static SimulationReport Report(string name, params SimVerdict[] verdicts)
        {
            var empty = DistributionStats.From(Array.Empty<int>());
            var scenario = new ScenarioDefinition(ScenarioKind.Combat, name, 1, 10, 10, Array.Empty<ScenarioSide>());
            return new SimulationReport(1, scenario, DateTime.UnixEpoch, 0, 0, 0, 0, 0, empty, empty, empty, verdicts);
        }

        // Reasons are deliberately nonsense: the summary must read only the grade.
        private static SimVerdict Graded(PowerBand reference, double rate, bool passed = true) =>
            new("huntingLadder", passed, "ignored", new LadderGrade(reference, reference, 0, rate, 0.75, 0.98));

        private static SimVerdict Descriptive(PowerBand reference, double rate) =>
            new("huntingLadder", null, "ignored", new LadderGrade(reference, reference, 3, rate, null, null));

        [Fact]
        public void Lines_cover_every_ladder_verdict_and_nothing_else()
        {
            var summary = LadderGradeSummary.From(new[]
            {
                Report("a", Graded(new PowerBand(0, 1), 0.80)),
                Report("b", Descriptive(new PowerBand(0, 1), 0.10)),
                Report("c", new SimVerdict("equalCellWinRate", true, "x")),
            }, PowerBudgetTunables.Default);

            Assert.Equal(new[] { "a", "b" }, summary.Lines.Select(l => l.ScenarioName));
        }

        [Fact]
        public void A_cell_mean_covers_only_graded_mobs()
        {
            var summary = LadderGradeSummary.From(new[]
            {
                Report("a", Graded(new PowerBand(0, 1), 0.80)),
                Report("b", Graded(new PowerBand(0, 1), 0.90, passed: false)),
                Report("c", Descriptive(new PowerBand(0, 1), 0.10)),
            }, PowerBudgetTunables.Default);

            var mean = Assert.Single(summary.CellMeans);
            Assert.Equal(new PowerBand(0, 1), mean.Cell);
            Assert.Equal(2, mean.GradedMobs);
            Assert.Equal(0.85, mean.Mean!.Value, precision: 9);
        }

        [Fact]
        public void Cells_up_to_the_highest_graded_reference_with_no_mobs_are_listed_ungraded()
        {
            var summary = LadderGradeSummary.From(new[]
            {
                Report("a", Graded(new PowerBand(0, 1), 0.80)),
                Report("b", Graded(new PowerBand(1, 1), 0.85)),
            }, PowerBudgetTunables.Default);

            Assert.Equal(4, summary.CellMeans.Count); // (0,1) (0,2) (0,3) (1,1)
            Assert.Equal(new PowerBand(1, 1), summary.CellMeans[^1].Cell);
            Assert.All(summary.CellMeans.Skip(1).Take(2), m => { Assert.Null(m.Mean); Assert.Equal(0, m.GradedMobs); });
        }

        [Fact]
        public void No_graded_mobs_means_no_cell_rows()
        {
            var summary = LadderGradeSummary.From(new[] { Report("a", Descriptive(new PowerBand(0, 1), 0.5)) }, PowerBudgetTunables.Default);

            Assert.Single(summary.Lines);
            Assert.Empty(summary.CellMeans);
        }
    }
}
