using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// Default <see cref="IBalanceStandardsRegistry"/>. Dense-fills the document's sparse-authored
    /// <see cref="BalanceStandardsDocument.Cells"/> at construction so every (Tier, Band) lookup in
    /// range always resolves (seed OQ4) — missing cells get a <b>derived</b> reference build
    /// (<see cref="ReferenceLadder.Derive"/>, gap slice 5d) and no outcomes override, so
    /// <see cref="OutcomesFor"/> falls through to the document's global tolerances for them. An
    /// authored cell whose <c>GearBonuses</c> is present overrides the derived build.
    /// </summary>
    public sealed class BalanceStandardsRegistry : DefinitionRegistry<PowerBand, BalanceStandard>, IBalanceStandardsRegistry
    {
        private static readonly ReferenceBuildDefinition DerivedReferenceBuild =
            new(GearBonuses: null, System.Array.Empty<string>());

        private readonly OutcomeTolerances _globalOutcomes;
        private readonly Dictionary<PowerBand, IReadOnlyDictionary<ScoreId, int>> _resolvedBonuses = new();

        public PowerBudgetTunables Tunables { get; }
        public int BandDriftTolerance { get; }
        public HuntingLadder HuntingLadder { get; }
        public GearBudget GearBudget { get; }
        public PlaytestExpectations PlaytestExpectations { get; }
        public IReadOnlyList<PowerBand> OverriddenCells { get; }

        public BalanceStandardsRegistry(BalanceStandardsDocument document)
            : base(BuildDenseCells(document), cell => new PowerBand(cell.Tier, cell.Band))
        {
            Tunables = document.Tunables;
            BandDriftTolerance = document.BandDriftTolerance;
            HuntingLadder = document.HuntingLadder;
            GearBudget = new GearBudget(document.GearSlotUnits);
            PlaytestExpectations = document.PlaytestExpectations;
            _globalOutcomes = document.Outcomes;

            var overridden = new List<PowerBand>();
            foreach (var cell in All)
            {
                var key = new PowerBand(cell.Tier, cell.Band);
                if (cell.ReferenceBuild.GearBonuses is { } authored)
                {
                    _resolvedBonuses[key] = authored;
                    overridden.Add(key);
                }
                else
                {
                    _resolvedBonuses[key] = ReferenceLadder.Derive(Tunables, cell.Tier, cell.Band);
                }
            }

            OverriddenCells = overridden
                .OrderBy(cell => cell.Tier)
                .ThenBy(cell => cell.Band)
                .ToList();
        }

        public OutcomeTolerances OutcomesFor(int tier, int band)
            => TryGet(new PowerBand(tier, band), out var cell) && cell.OutcomesOverride is not null
                ? cell.OutcomesOverride
                : _globalOutcomes;

        public bool IsReferenceOverridden(int tier, int band)
            => TryGet(new PowerBand(tier, band), out var cell) && cell.ReferenceBuild.GearBonuses is not null;

        public IReadOnlyDictionary<ScoreId, int> ReferenceBonuses(int tier, int band)
            => _resolvedBonuses.TryGetValue(new PowerBand(tier, band), out var bonuses)
                ? bonuses
                : new Dictionary<ScoreId, int>();

        public PowerSnapshot ReferenceSnapshot(int tier, int band)
            => ReferenceLadder.Compose(Tunables, ReferenceBonuses(tier, band));

        private static IEnumerable<BalanceStandard> BuildDenseCells(BalanceStandardsDocument document)
        {
            var authored = new Dictionary<PowerBand, BalanceStandard>();
            foreach (var cell in document.Cells)
                authored[new PowerBand(cell.Tier, cell.Band)] = cell;

            for (var tier = 0; tier <= document.Tunables.MaxTier; tier++)
            {
                for (var band = 1; band <= document.Tunables.BandsPerTier; band++)
                {
                    var key = new PowerBand(tier, band);
                    yield return authored.TryGetValue(key, out var cell)
                        ? cell
                        : new BalanceStandard(tier, band, DerivedReferenceBuild, OutcomesOverride: null);
                }
            }
        }
    }
}
