using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Account;
using Hedron.Core.Modules.Ascension;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Hedron.Core.Systems.Definitions;
using Microsoft.Extensions.Options;
using YamlDotNet.Serialization;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// YAML-based <see cref="IBalanceStandardsStore"/>. Domain-tier (BalanceInspection) — legally
    /// imports the <c>Ascension</c>/<c>Account</c> modules to run the mirror-drift comparison and
    /// <c>Abilities</c> to validate ability-kit ids, unlike the core-tier oracle itself (INV-2).
    /// </summary>
    public sealed class BalanceStandardsStore : IBalanceStandardsStore
    {
        private readonly string _path;
        private readonly IOptions<CharacterDefaultsOptions> _characterDefaults;
        private readonly IAbilityRegistry _abilityRegistry;
        private readonly YamlDocumentFile<StandardsFileDto> _file;

        public BalanceStandardsStore(
            IOptions<BalanceOptions> options,
            IOptions<CharacterDefaultsOptions> characterDefaults,
            IAbilityRegistry abilityRegistry)
        {
            _path = options.Value.StandardsPath;
            _characterDefaults = characterDefaults;
            _abilityRegistry = abilityRegistry;
            _file = new YamlDocumentFile<StandardsFileDto>(_path);
        }

        public (BalanceStandardsDocument Document, IReadOnlyList<string> Warnings) Load()
        {
            var errors = new List<string>();

            BalanceStandardsDocument document;
            var read = _file.Read();
            if (!read.Exists)
            {
                document = BalanceStandardsDefaults.Document;
            }
            else
            {
                // Load's contract throws on unparseable YAML: rethrow the original exception.
                if (read.Fault is not null)
                    ExceptionDispatchInfo.Capture(read.Fault).Throw();
                document = ToDomain(read.Dto ?? new StandardsFileDto(), errors);
            }

            ValidateStructural(document, errors);
            if (errors.Count > 0)
                throw DefinitionValidation.Failed($"Balance standards file '{_path}'", errors);

            var warnings = new List<string>();
            CollectDriftWarnings(document, warnings);
            CollectAbilityKitWarnings(document, warnings);
            CollectLadderWarnings(document.HuntingLadder, warnings);

            return (document, warnings);
        }

        public async Task<BalanceStandardsSaveResult> SaveAsync(BalanceStandardsDocument document, CancellationToken ct = default)
        {
            var errors = new List<string>();
            ValidateStructural(document, errors);
            if (errors.Count > 0)
                return new BalanceStandardsSaveResult(false, errors, Array.Empty<string>());

            var warnings = new List<string>();
            CollectDriftWarnings(document, warnings);
            CollectAbilityKitWarnings(document, warnings);
            CollectLadderWarnings(document.HuntingLadder, warnings);

            await _file.WriteAsync(ToDto(document), ct).ConfigureAwait(false);

            return new BalanceStandardsSaveResult(true, Array.Empty<string>(), warnings);
        }

        // ── Structural validation (shared by Load and SaveAsync) ──────────────────

        private static void ValidateStructural(BalanceStandardsDocument document, List<string> errors)
        {
            var tunables = document.Tunables;

            if (tunables.BandsPerTier < 1)
                errors.Add($"tunables.bandsPerTier must be >= 1 (was {tunables.BandsPerTier}).");
            if (tunables.MaxTier < 0)
                errors.Add($"tunables.maxTier must be >= 0 (was {tunables.MaxTier}).");

            if (tunables.BandsPerTier >= 1)
            {
                var tierSpan = tunables.TierSpan();
                var thirdStep = tunables.BandStep();
                if (thirdStep <= 0)
                {
                    errors.Add(
                        $"tunables band step (tierSpan/bandsPerTier = {tierSpan}/{tunables.BandsPerTier} = {thirdStep}) " +
                        "must be > 0 or bands and the contribution ladder have no width.");
                }
                if (tunables.BandSpan >= thirdStep)
                {
                    errors.Add(
                        $"tunables.bandSpan ({tunables.BandSpan}) must be strictly below " +
                        $"tierSpan/bandsPerTier ({tierSpan}/{tunables.BandsPerTier} = {thirdStep}) or the " +
                        "band subdivision stops being strictly ordered.");
                }
            }

            foreach (var (kind, fraction) in tunables.ContributionLadder)
            {
                if (double.IsNaN(fraction) || double.IsInfinity(fraction))
                    errors.Add($"tunables.contributionLadder.{KindName(kind)} must be a finite number (was {fraction}).");
                else if (fraction <= 0)
                    errors.Add($"tunables.contributionLadder.{KindName(kind)} must be > 0 (was {fraction}).");
            }

            foreach (var (scale, offset) in tunables.ScaleOffsets)
            {
                if (double.IsNaN(offset) || double.IsInfinity(offset))
                    errors.Add($"tunables.scaleOffsets.{ScaleName(scale)} must be a finite number (was {offset}).");
                else if (offset < 0)
                    errors.Add($"tunables.scaleOffsets.{ScaleName(scale)} must be >= 0 (was {offset}).");
                else if (scale == PowerScale.Character && offset != 0)
                    errors.Add($"tunables.scaleOffsets.character must be 0 — the character scale is the reference (was {offset}).");
            }

            if (document.BandDriftTolerance < 0)
                errors.Add($"bandDriftTolerance must be >= 0 (was {document.BandDriftTolerance}).");

            ValidateLadder(document.HuntingLadder, errors);

            foreach (var (slot, units) in document.GearSlotUnits)
            {
                if (double.IsNaN(units) || double.IsInfinity(units))
                    errors.Add($"gearSlotUnits.{SlotName(slot)} must be a finite number (was {units}).");
                else if (units <= 0)
                    errors.Add($"gearSlotUnits.{SlotName(slot)} must be > 0 — every slot carries part of the gear budget (was {units}).");
            }

            ValidateTolerances(document.Outcomes, "outcomes", errors);

            ValidateExpectations(document.PlaytestExpectations, tunables, errors);

            var seenCells = new HashSet<(int Tier, int Band)>();
            foreach (var cell in document.Cells)
            {
                var label = $"cell (tier {cell.Tier}, band {cell.Band})";

                if (cell.Tier < 0 || cell.Tier > tunables.MaxTier)
                    errors.Add($"{label}: tier out of range 0-{tunables.MaxTier}.");
                if (cell.Band < 1 || cell.Band > tunables.BandsPerTier)
                    errors.Add($"{label}: band out of range 1-{tunables.BandsPerTier}.");
                if (!seenCells.Add((cell.Tier, cell.Band)))
                    errors.Add($"{label}: duplicate cell.");
                if (cell.OutcomesOverride is not null)
                    ValidateTolerances(cell.OutcomesOverride, $"{label}.outcomes", errors);
            }
        }

        // Hunting ladder (gap slice 5d, R1–R5): structural errors refuse a save and fail a load.
        private static void ValidateLadder(HuntingLadder ladder, List<string> errors)
        {
            var seenOffsets = new HashSet<int>();
            var hasInCellTarget = false;
            foreach (var rung in ladder.Rungs)
            {
                var label = $"huntingLadder rung (offset {rung.Offset})";

                if (!seenOffsets.Add(rung.Offset))
                    errors.Add($"{label}: duplicate offset.");
                if (rung.Min is null && rung.Max is null)
                    errors.Add($"{label}: needs a min, a max, or both.");
                if (rung.Min is { } min && !InUnitInterval(min))
                    errors.Add($"{label}.min must be within [0, 1] (was {min}).");
                if (rung.Max is { } max && !InUnitInterval(max))
                    errors.Add($"{label}.max must be within [0, 1] (was {max}).");
                if (rung.Min is { } lo && rung.Max is { } hi && lo > hi)
                    errors.Add($"{label}: min ({lo}) must not exceed max ({hi}).");
                if (rung.Target is { } target &&
                    (!InUnitInterval(target) || target < (rung.Min ?? 0) || target > (rung.Max ?? 1)))
                {
                    errors.Add($"{label}.target ({target}) must lie inside its window " +
                               $"[{rung.Min?.ToString() ?? "0"}, {rung.Max?.ToString() ?? "1"}].");
                }
                if (rung.Offset == 0 && rung.Target is not null)
                    hasInCellTarget = true;
            }

            if (!hasInCellTarget)
                errors.Add("huntingLadder must have an in-cell rung (offset 0) with a target.");
        }

        private static bool InUnitInterval(double value)
            => !double.IsNaN(value) && value >= 0 && value <= 1;

        // A harder rung (higher offset) should expect a lower win rate: warn (never block) when a
        // window or target rises with the offset.
        private static void CollectLadderWarnings(HuntingLadder ladder, List<string> warnings)
        {
            var rungs = ladder.Rungs.OrderBy(rung => rung.Offset).ToList();
            for (var i = 1; i < rungs.Count; i++)
            {
                var (lower, higher) = (rungs[i - 1], rungs[i]);
                if (Rises(lower.Min, higher.Min) || Rises(lower.Max, higher.Max) || Rises(lower.Target, higher.Target))
                {
                    warnings.Add(
                        $"huntingLadder: the offset {higher.Offset} rung expects a higher win rate than the " +
                        $"offset {lower.Offset} rung — windows should fall as the offset rises.");
                }
            }
        }

        private static bool Rises(double? lower, double? higher)
            => lower is { } a && higher is { } b && b > a;

        private static void ValidateTolerances(OutcomeTolerances tolerances, string label, List<string> errors)
        {
            if (tolerances.EqualCellWinRate < 0)
                errors.Add($"{label}.equalCellWinRate must be >= 0 (was {tolerances.EqualCellWinRate}).");
            if (tolerances.WinRateTolerance < 0)
                errors.Add($"{label}.winRateTolerance must be >= 0 (was {tolerances.WinRateTolerance}).");
            if (tolerances.HigherBandWinRateFloor < 0)
                errors.Add($"{label}.higherBandWinRateFloor must be >= 0 (was {tolerances.HigherBandWinRateFloor}).");
        }

        // ── Mirror-drift + ability-kit warnings (never block) ─────────────────────

        private void CollectDriftWarnings(BalanceStandardsDocument document, List<string> warnings)
        {
            var tunables = document.Tunables;

            if (tunables.MaxTier != AscensionConstants.MaxTier)
            {
                warnings.Add(
                    $"tunables.maxTier ({tunables.MaxTier}) drifted from AscensionConstants.MaxTier " +
                    $"({AscensionConstants.MaxTier}).");
            }

            if (tunables.TierBaselineStep != AscensionConstants.TierBaselineStep)
            {
                warnings.Add(
                    $"tunables.tierBaselineStep ({tunables.TierBaselineStep}) drifted from " +
                    $"AscensionConstants.TierBaselineStep ({AscensionConstants.TierBaselineStep}).");
            }

            if (!SameScores(tunables.TrackedScores, AscensionConstants.TrackedScores))
            {
                warnings.Add(
                    $"tunables.trackedScores ([{string.Join(", ", tunables.TrackedScores)}]) drifted from " +
                    $"AscensionConstants.TrackedScores ([{string.Join(", ", AscensionConstants.TrackedScores)}]).");
            }

            var expectedBase = ExpectedReferenceBaseScores(_characterDefaults.Value);
            foreach (var (score, expected) in expectedBase)
            {
                var hasActual = tunables.ReferenceBaseScores.TryGetValue(score, out var actual);
                if (!hasActual || actual != expected)
                {
                    warnings.Add(
                        $"tunables.referenceBaseScores[{score}] " +
                        $"({(hasActual ? actual.ToString() : "absent")}) drifted from the " +
                        $"CharacterDefaultsOptions-derived value ({expected}).");
                }
            }
        }

        private void CollectAbilityKitWarnings(BalanceStandardsDocument document, List<string> warnings)
        {
            foreach (var cell in document.Cells)
            {
                foreach (var abilityId in cell.ReferenceBuild.AbilityKit)
                {
                    if (!_abilityRegistry.TryGet(abilityId, out _))
                    {
                        warnings.Add(
                            $"cell (tier {cell.Tier}, band {cell.Band}): unknown ability id " +
                            $"'{abilityId}' in abilityKit.");
                    }
                }
            }
        }

        private static bool SameScores(IReadOnlyList<ScoreId> a, IReadOnlyList<ScoreId> b)
            => a.Count == b.Count && !a.Except(b).Any();

        // Mirrors the pre-slice PowerBudgetConstants.ReferenceBaseScores comment: attributes from
        // CharacterDefaultsOptions.AttributeDefault, pools from Max{Hp,Mana,Stamina,Astra}, plus
        // the same base derivations IStatSystem uses (AttackPower = Body/2, Defense = Body/4).
        private static Dictionary<ScoreId, int> ExpectedReferenceBaseScores(CharacterDefaultsOptions defaults)
        {
            var body = defaults.AttributeDefault;
            return new Dictionary<ScoreId, int>
            {
                [ScoreId.Mind] = defaults.AttributeDefault,
                [ScoreId.Body] = body,
                [ScoreId.Spirit] = defaults.AttributeDefault,
                [ScoreId.Attunement] = defaults.AttributeDefault,
                [ScoreId.HpMax] = defaults.MaxHp,
                [ScoreId.ManaMax] = defaults.MaxMana,
                [ScoreId.StaminaMax] = defaults.MaxStamina,
                [ScoreId.AstraMax] = defaults.MaxAstra,
                [ScoreId.AttackPower] = body / 2,
                [ScoreId.Defense] = body / 4,
            };
        }

        // ── DTO ⇄ domain conversion ────────────────────────────────────────────────

        private BalanceStandardsDocument ToDomain(StandardsFileDto dto, List<string> errors)
        {
            var defaults = PowerBudgetTunables.Default;
            var tunablesDto = dto.Tunables;

            // Weights/ReferenceBaseScores are merged over the compiled defaults, not replaced
            // wholesale — authoring one score's weight must not silently zero out every other
            // score's weight (and likewise for reference base scores).
            var weights = tunablesDto?.Weights is not null
                ? MergeScoreMap(defaults.Weights, tunablesDto.Weights, "tunables.weights", errors)
                : new Dictionary<ScoreId, int>(defaults.Weights);

            var referenceBaseScores = tunablesDto?.ReferenceBaseScores is not null
                ? MergeScoreMap(defaults.ReferenceBaseScores, tunablesDto.ReferenceBaseScores, "tunables.referenceBaseScores", errors)
                : new Dictionary<ScoreId, int>(defaults.ReferenceBaseScores);

            var trackedScores = tunablesDto?.TrackedScores is not null
                ? ParseScoreList(tunablesDto.TrackedScores, "tunables.trackedScores", errors)
                : new List<ScoreId>(defaults.TrackedScores);

            // The contribution ladder merges sparsely too: an omitted kind inherits its compiled
            // default (so the merged ladder is always complete); an unknown kind is an error.
            var contributionLadder = new Dictionary<ContributionKind, double>(defaults.ContributionLadder);
            if (tunablesDto?.ContributionLadder is not null)
            {
                foreach (var (key, value) in tunablesDto.ContributionLadder)
                {
                    if (Enum.TryParse<ContributionKind>(key, ignoreCase: true, out var kind) && Enum.IsDefined(kind))
                        contributionLadder[kind] = value;
                    else
                        errors.Add($"tunables.contributionLadder: unknown contribution kind '{key}'.");
                }
            }

            // Scale offsets merge sparsely like the contribution ladder: an omitted scale inherits
            // its compiled default; an unknown scale is an error.
            var scaleOffsets = new Dictionary<PowerScale, double>(defaults.ScaleOffsets);
            if (tunablesDto?.ScaleOffsets is not null)
            {
                foreach (var (key, value) in tunablesDto.ScaleOffsets)
                {
                    if (Enum.TryParse<PowerScale>(key, ignoreCase: true, out var scale) && Enum.IsDefined(scale))
                        scaleOffsets[scale] = value;
                    else
                        errors.Add($"tunables.scaleOffsets: unknown power scale '{key}'.");
                }
            }

            var tunables = new PowerBudgetTunables(
                Weights: weights,
                BandSpan: tunablesDto?.BandSpan ?? defaults.BandSpan,
                BandsPerTier: tunablesDto?.BandsPerTier ?? defaults.BandsPerTier,
                ReferenceBaseScores: referenceBaseScores,
                MaxTier: tunablesDto?.MaxTier ?? defaults.MaxTier,
                TierBaselineStep: tunablesDto?.TierBaselineStep ?? defaults.TierBaselineStep,
                TrackedScores: trackedScores,
                ContributionLadder: contributionLadder,
                ScaleOffsets: scaleOffsets);

            var outcomes = ToOutcomeTolerances(dto.Outcomes) ?? BalanceStandardsDefaults.Outcomes;

            var cells = new List<BalanceStandard>();
            if (dto.Cells is not null)
            {
                foreach (var cellDto in dto.Cells)
                {
                    var label = $"cell (tier {cellDto.Tier}, band {cellDto.Band}).gearBonuses";
                    // Presence is the override (gap slice 5d, R7): an absent gearBonuses key means
                    // the cell's reference is derived; a present map — even empty — overrides it.
                    var gearBonuses = cellDto.GearBonuses is not null
                        ? ParseScoreMap(cellDto.GearBonuses, label, errors)
                        : null;

                    var abilityKit = cellDto.AbilityKit is not null
                        ? new List<string>(cellDto.AbilityKit)
                        : new List<string>();

                    cells.Add(new BalanceStandard(
                        cellDto.Tier,
                        cellDto.Band,
                        new ReferenceBuildDefinition(gearBonuses, abilityKit),
                        ToOutcomeTolerances(cellDto.Outcomes)));
                }
            }

            // Slot units merge sparsely like the contribution ladder: an omitted slot inherits its
            // compiled default (so every slot is priced); an unknown slot is an error.
            var gearSlotUnits = new Dictionary<WornSlot, double>(BalanceStandardsDefaults.GearSlotUnits);
            if (dto.GearSlotUnits is not null)
            {
                foreach (var (key, value) in dto.GearSlotUnits)
                {
                    if (Enum.TryParse<WornSlot>(key, ignoreCase: true, out var slot) && Enum.IsDefined(slot))
                        gearSlotUnits[slot] = value;
                    else
                        errors.Add($"gearSlotUnits: unknown worn slot '{key}'.");
                }
            }

            var huntingLadder = dto.HuntingLadder is not null
                ? new HuntingLadder(dto.HuntingLadder
                    .Select(rung => new LadderRung(rung.Offset, rung.Target, rung.Min, rung.Max))
                    .ToList())
                : BalanceStandardsDefaults.HuntingLadder;

            return new BalanceStandardsDocument(
                tunables,
                dto.BandDriftTolerance ?? BalanceStandardsDefaults.BandDriftTolerance,
                outcomes,
                cells,
                huntingLadder,
                gearSlotUnits,
                ToPlaytestExpectations(dto.PlaytestExpectations, errors));
        }

        // ── Playtest expectations (PT-2, Post. 4) ─────────────────────────────────

        // Parse-level errors (an unknown metric, a malformed row) are reported here; the
        // bound/range/scope rules are structural and shared with SaveAsync (ValidateExpectations).
        private static PlaytestExpectations ToPlaytestExpectations(PlaytestExpectationsDto? dto, List<string> errors)
        {
            if (dto is null)
                return PlaytestExpectations.Empty;

            var global = new Dictionary<PlaytestMetricId, MetricThreshold>();
            if (dto.Global is not null)
            {
                foreach (var (key, value) in dto.Global)
                {
                    if (PlaytestMetrics.TryParse(key, out var metric))
                        global[metric] = ToThreshold(value, $"playtestExpectations.global.{key}", errors);
                    else
                        errors.Add($"playtestExpectations.global: unknown metric '{key}'.");
                }
            }

            var bands = new List<BandPlaytestExpectations>();
            if (dto.Bands is not null)
            {
                for (var i = 0; i < dto.Bands.Count; i++)
                {
                    var row = dto.Bands[i];
                    var label = $"playtestExpectations.bands[{i}]";
                    if (row is null)
                    {
                        errors.Add($"{label}: empty row.");
                        continue;
                    }

                    int? tier = null, band = null;
                    var thresholds = new Dictionary<PlaytestMetricId, MetricThreshold>();
                    foreach (var (key, value) in row)
                    {
                        if (string.Equals(key, "tier", StringComparison.OrdinalIgnoreCase))
                            tier = ToInt(value, $"{label}.tier", errors);
                        else if (string.Equals(key, "band", StringComparison.OrdinalIgnoreCase))
                            band = ToInt(value, $"{label}.band", errors);
                        else if (PlaytestMetrics.TryParse(key, out var metric))
                            thresholds[metric] = ToThreshold(value, $"{label}.{key}", errors);
                        else
                            errors.Add($"{label}: unknown metric '{key}'.");
                    }

                    if (tier is null || band is null)
                    {
                        errors.Add($"{label}: a band row needs both 'tier' and 'band'.");
                        continue;
                    }

                    bands.Add(new BandPlaytestExpectations(tier.Value, band.Value, thresholds));
                }
            }

            return new PlaytestExpectations(global, bands);
        }

        private static int? ToInt(object? value, string label, List<string> errors)
        {
            if (value is not null
                && int.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
                    System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            errors.Add($"{label}: must be an integer.");
            return null;
        }

        private static MetricThreshold ToThreshold(object? value, string label, List<string> errors)
        {
            if (value is not IDictionary<object, object> map)
            {
                errors.Add($"{label}: must be a {{ min, max }} map.");
                return new MetricThreshold(null, null);
            }

            double? min = null, max = null;
            foreach (var (rawKey, rawValue) in map)
            {
                var key = Convert.ToString(rawKey, System.Globalization.CultureInfo.InvariantCulture);
                var text = Convert.ToString(rawValue, System.Globalization.CultureInfo.InvariantCulture);
                if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number))
                {
                    errors.Add($"{label}.{key}: must be a number.");
                    continue;
                }

                if (string.Equals(key, "min", StringComparison.OrdinalIgnoreCase)) min = number;
                else if (string.Equals(key, "max", StringComparison.OrdinalIgnoreCase)) max = number;
                else errors.Add($"{label}: unknown bound '{key}' (use min and/or max).");
            }

            return new MetricThreshold(min, max);
        }

        private static void ValidateExpectations(PlaytestExpectations expectations, PowerBudgetTunables tunables, List<string> errors)
        {
            foreach (var (metric, threshold) in expectations.Global)
            {
                var label = $"playtestExpectations.global.{PlaytestMetrics.Key(metric)}";
                if (!PlaytestMetrics.IsGlobal(metric))
                    errors.Add($"{label}: '{PlaytestMetrics.Key(metric)}' is measured per band only; put it in a band row.");
                ValidateThreshold(threshold, label, errors);
            }

            var seen = new HashSet<(int Tier, int Band)>();
            foreach (var row in expectations.Bands)
            {
                var label = $"playtestExpectations.bands (tier {row.Tier}, band {row.Band})";
                if (row.Tier < 0 || row.Tier > tunables.MaxTier)
                    errors.Add($"{label}: tier out of range 0-{tunables.MaxTier}.");
                if (row.Band < 1 || row.Band > tunables.BandsPerTier)
                    errors.Add($"{label}: band out of range 1-{tunables.BandsPerTier}.");
                if (!seen.Add((row.Tier, row.Band)))
                    errors.Add($"{label}: duplicate band row.");

                foreach (var (metric, threshold) in row.Thresholds)
                {
                    var metricLabel = $"{label}.{PlaytestMetrics.Key(metric)}";
                    if (!PlaytestMetrics.IsBandScoped(metric))
                        errors.Add($"{metricLabel}: '{PlaytestMetrics.Key(metric)}' is not measured per band; put it in the global section.");
                    ValidateThreshold(threshold, metricLabel, errors);
                }
            }
        }

        private static void ValidateThreshold(MetricThreshold threshold, string label, List<string> errors)
        {
            if (threshold.Min is null && threshold.Max is null)
                errors.Add($"{label}: state min, max or both (an unbounded threshold grades nothing — omit the metric instead).");
            if (threshold.Min is { } min && (double.IsNaN(min) || double.IsInfinity(min)))
                errors.Add($"{label}.min must be a finite number (was {min}).");
            if (threshold.Max is { } max && (double.IsNaN(max) || double.IsInfinity(max)))
                errors.Add($"{label}.max must be a finite number (was {max}).");
            if (threshold.Min is { } lo && threshold.Max is { } hi && lo > hi)
                errors.Add($"{label}: min ({lo}) is greater than max ({hi}).");
        }

        private static PlaytestExpectationsDto? ToPlaytestExpectationsDto(PlaytestExpectations expectations)
        {
            if (expectations.IsEmpty)
                return null;

            return new PlaytestExpectationsDto
            {
                Global = expectations.Global.Count == 0
                    ? null
                    : expectations.Global
                        .OrderBy(entry => entry.Key)
                        .ToDictionary(entry => PlaytestMetrics.Key(entry.Key), entry => (object?)ToThresholdDto(entry.Value)),
                Bands = expectations.Bands.Count == 0
                    ? null
                    : expectations.Bands
                        .OrderBy(row => row.Tier).ThenBy(row => row.Band)
                        .Select(Dictionary<string, object?>? (row) =>
                        {
                            var map = new Dictionary<string, object?> { ["tier"] = row.Tier, ["band"] = row.Band };
                            foreach (var (metric, threshold) in row.Thresholds.OrderBy(entry => entry.Key))
                                map[PlaytestMetrics.Key(metric)] = ToThresholdDto(threshold);
                            return map;
                        })
                        .ToList(),
            };
        }

        // Only the stated bounds are written, so a file reads "{ max: 600 }", not "{ min: null, max: 600 }".
        private static Dictionary<string, double> ToThresholdDto(MetricThreshold threshold)
        {
            var map = new Dictionary<string, double>();
            if (threshold.Min is { } min) map["min"] = min;
            if (threshold.Max is { } max) map["max"] = max;
            return map;
        }

        private static OutcomeTolerances? ToOutcomeTolerances(OutcomeTolerancesDto? dto)
        {
            if (dto is null)
                return null;

            return new OutcomeTolerances(
                dto.EqualCellWinRate ?? BalanceStandardsDefaults.Outcomes.EqualCellWinRate,
                dto.WinRateTolerance ?? BalanceStandardsDefaults.Outcomes.WinRateTolerance,
                dto.HigherBandWinRateFloor ?? BalanceStandardsDefaults.Outcomes.HigherBandWinRateFloor);
        }

        private static Dictionary<ScoreId, int> ParseScoreMap(
            Dictionary<string, int> raw, string label, List<string> errors)
        {
            var result = new Dictionary<ScoreId, int>();
            foreach (var (key, value) in raw)
            {
                if (Enum.TryParse<ScoreId>(key, ignoreCase: true, out var score))
                    result[score] = value;
                else
                    errors.Add($"{label}: unknown score id '{key}'.");
            }
            return result;
        }

        // Like ParseScoreMap, but starts from a copy of the compiled defaults and overlays only
        // the authored entries — sparse authoring of one score must not drop every other score.
        private static Dictionary<ScoreId, int> MergeScoreMap(
            IReadOnlyDictionary<ScoreId, int> defaults, Dictionary<string, int> raw, string label, List<string> errors)
        {
            var result = new Dictionary<ScoreId, int>(defaults);
            foreach (var (key, value) in raw)
            {
                if (Enum.TryParse<ScoreId>(key, ignoreCase: true, out var score))
                    result[score] = value;
                else
                    errors.Add($"{label}: unknown score id '{key}'.");
            }
            return result;
        }

        private static List<ScoreId> ParseScoreList(List<string> raw, string label, List<string> errors)
        {
            var result = new List<ScoreId>();
            foreach (var name in raw)
            {
                if (Enum.TryParse<ScoreId>(name, ignoreCase: true, out var score))
                    result.Add(score);
                else
                    errors.Add($"{label}: unknown score id '{name}'.");
            }
            return result;
        }

        private static StandardsFileDto ToDto(BalanceStandardsDocument document)
        {
            return new StandardsFileDto
            {
                Tunables = new TunablesDto
                {
                    Weights = ToScoreMapDto(document.Tunables.Weights),
                    BandSpan = document.Tunables.BandSpan,
                    BandsPerTier = document.Tunables.BandsPerTier,
                    ReferenceBaseScores = ToScoreMapDto(document.Tunables.ReferenceBaseScores),
                    MaxTier = document.Tunables.MaxTier,
                    TierBaselineStep = document.Tunables.TierBaselineStep,
                    TrackedScores = document.Tunables.TrackedScores.Select(ScoreName).ToList(),
                    ContributionLadder = document.Tunables.ContributionLadder
                        .ToDictionary(entry => KindName(entry.Key), entry => entry.Value),
                    ScaleOffsets = document.Tunables.ScaleOffsets
                        .ToDictionary(entry => ScaleName(entry.Key), entry => entry.Value),
                },
                HuntingLadder = document.HuntingLadder.Rungs
                    .OrderBy(rung => rung.Offset)
                    .Select(rung => new LadderRungDto
                    {
                        Offset = rung.Offset,
                        Target = rung.Target,
                        Min = rung.Min,
                        Max = rung.Max,
                    })
                    .ToList(),
                GearSlotUnits = Enum.GetValues<WornSlot>()
                    .Where(slot => document.GearSlotUnits.ContainsKey(slot))
                    .ToDictionary(SlotName, slot => document.GearSlotUnits[slot]),
                BandDriftTolerance = document.BandDriftTolerance,
                Outcomes = ToOutcomeTolerancesDto(document.Outcomes),
                PlaytestExpectations = ToPlaytestExpectationsDto(document.PlaytestExpectations),
                Cells = document.Cells.Select(cell => new CellDto
                {
                    Tier = cell.Tier,
                    Band = cell.Band,
                    GearBonuses = cell.ReferenceBuild.GearBonuses is { } gear ? ToScoreMapDto(gear) : null,
                    AbilityKit = cell.ReferenceBuild.AbilityKit.Count > 0
                        ? new List<string>(cell.ReferenceBuild.AbilityKit)
                        : null,
                    Outcomes = cell.OutcomesOverride is not null
                        ? ToOutcomeTolerancesDto(cell.OutcomesOverride)
                        : null,
                }).ToList(),
            };
        }

        private static OutcomeTolerancesDto ToOutcomeTolerancesDto(OutcomeTolerances tolerances) => new()
        {
            EqualCellWinRate = tolerances.EqualCellWinRate,
            WinRateTolerance = tolerances.WinRateTolerance,
            HigherBandWinRateFloor = tolerances.HigherBandWinRateFloor,
        };

        private static Dictionary<string, int> ToScoreMapDto(IReadOnlyDictionary<ScoreId, int> scores)
        {
            var result = new Dictionary<string, int>();
            foreach (var (score, value) in scores)
                result[ScoreName(score)] = value;
            return result;
        }

        private static string ScoreName(ScoreId score) => score.ToString().ToLowerInvariant();

        private static string KindName(ContributionKind kind) => kind.ToString().ToLowerInvariant();

        private static string ScaleName(PowerScale scale) => scale.ToString().ToLowerInvariant();

        private static string SlotName(WornSlot slot) => slot.ToString().ToLowerInvariant();

        // ── YAML DTOs ──────────────────────────────────────────────────────────────

        private sealed class StandardsFileDto
        {
            public TunablesDto? Tunables { get; set; }
            public int? BandDriftTolerance { get; set; }
            public OutcomeTolerancesDto? Outcomes { get; set; }
            public List<LadderRungDto>? HuntingLadder { get; set; }
            public Dictionary<string, double>? GearSlotUnits { get; set; }
            public List<CellDto>? Cells { get; set; }

            // Omitted when empty so a document without playtest expectations saves byte-identical to before.
            [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
            public PlaytestExpectationsDto? PlaytestExpectations { get; set; }
        }

        private sealed class PlaytestExpectationsDto
        {
            // metric key → { min, max } map (parsed by ToThreshold, like a band row's values).
            public Dictionary<string, object?>? Global { get; set; }

            // A band row is a map: 'tier', 'band', then one key per band-scoped metric.
            public List<Dictionary<string, object?>?>? Bands { get; set; }
        }


        private sealed class LadderRungDto
        {
            public int Offset { get; set; }
            [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
            public double? Target { get; set; }
            [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
            public double? Min { get; set; }
            [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
            public double? Max { get; set; }
        }

        private sealed class TunablesDto
        {
            public Dictionary<string, int>? Weights { get; set; }
            public int? BandSpan { get; set; }
            public int? BandsPerTier { get; set; }
            public Dictionary<string, int>? ReferenceBaseScores { get; set; }
            public int? MaxTier { get; set; }
            public int? TierBaselineStep { get; set; }
            public List<string>? TrackedScores { get; set; }
            public Dictionary<string, double>? ContributionLadder { get; set; }
            public Dictionary<string, double>? ScaleOffsets { get; set; }
        }

        private sealed class OutcomeTolerancesDto
        {
            public double? EqualCellWinRate { get; set; }
            public double? WinRateTolerance { get; set; }
            public double? HigherBandWinRateFloor { get; set; }
        }

        private sealed class CellDto
        {
            public int Tier { get; set; }
            public int Band { get; set; }
            // Omitted when null: absence means "derived", so it must round-trip as absence.
            [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
            public Dictionary<string, int>? GearBonuses { get; set; }
            public List<string>? AbilityKit { get; set; }
            public OutcomeTolerancesDto? Outcomes { get; set; }
        }
    }
}
