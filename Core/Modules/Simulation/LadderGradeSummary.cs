using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation
{
    /// <summary>One graded (or descriptive) <c>huntingLadder</c> verdict, with the scenario it came from.</summary>
    public sealed record LadderGradeLine(string ScenarioName, bool? Passed, LadderGrade Grade);

    /// <summary>
    /// A reference cell's descriptive mean: the mean win rate over its <b>graded</b> mobs (descriptive,
    /// out-of-ladder rows excluded). <see cref="Mean"/> is <see langword="null"/> and
    /// <see cref="GradedMobs"/> is 0 when the cell has no graded mob ("no mobs (ungraded)").
    /// </summary>
    public sealed record LadderCellMean(PowerBand Cell, double? Mean, int GradedMobs);

    /// <summary>
    /// The ladder-grading roll-up over a set of reports (balance-calibration, R4): every
    /// <c>huntingLadder</c> line, plus each reference cell's mean, from (0,1) up to the highest
    /// graded reference cell — a cell with no graded mob is listed as ungraded rather than passed.
    /// Reads only <see cref="SimVerdict.Grade"/>, never verdict prose. Shared by the CLI's
    /// <c>simulate --all</c> and the Standards page's Ladder grading panel (INV-19).
    /// </summary>
    public sealed record LadderGradeSummary(IReadOnlyList<LadderGradeLine> Lines, IReadOnlyList<LadderCellMean> CellMeans)
    {
        public static LadderGradeSummary From(IEnumerable<SimulationReport> reports, PowerBudgetTunables tunables)
        {
            var lines = new List<LadderGradeLine>();
            foreach (var report in reports)
            {
                foreach (var verdict in report.Verdicts)
                {
                    if (verdict.Grade is { } grade)
                        lines.Add(new LadderGradeLine(report.Scenario.Name, verdict.Passed, grade));
                }
            }

            var graded = lines.Where(l => l.Grade.IsGraded).ToList();
            var means = new List<LadderCellMean>();
            if (graded.Count > 0)
            {
                var highest = graded.Max(l => tunables.GlobalBandIndex(l.Grade.ReferenceCell.Tier, l.Grade.ReferenceCell.Band));
                for (var index = 0; index <= highest; index++)
                {
                    var cell = tunables.CellAt(index);
                    var rates = graded.Where(l => l.Grade.ReferenceCell == cell).Select(l => l.Grade.WinRate).ToList();
                    means.Add(new LadderCellMean(cell, rates.Count > 0 ? rates.Average() : null, rates.Count));
                }
            }

            return new LadderGradeSummary(lines, means);
        }
    }
}
