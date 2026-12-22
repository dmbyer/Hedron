using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hedron.Core;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Systems.Definitions;
using Microsoft.Extensions.Options;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// Reads playtest scenario YAML through the shared <see cref="YamlDefinitionDirectory{TDto}"/>
    /// (Post. 1): it builds no YamlDotNet (de)serializer of its own. Every structural error is
    /// collected and thrown once (Post. 2). Stateless and safe from any thread (INV-31).
    /// </summary>
    public sealed class PlaytestScenarioStore : IPlaytestScenarioStore
    {
        public const int SupportedSchemaVersion = 1;

        private readonly IReadOnlyCollection<string> _knownPolicyIds;
        private readonly string _defaultDirectory;

        public PlaytestScenarioStore(IEnumerable<IBotPolicy> policies, IOptions<PlaytestOptions> options)
        {
            _knownPolicyIds = policies.Select(p => p.PolicyId).ToList();
            _defaultDirectory = options.Value.ScenarioDirectory;
        }

        public PlaytestScenario Load(string path, int? seedOverride = null)
        {
            var fullPath = Path.GetFullPath(path);
            var read = new YamlDefinitionDirectory<ScenarioDto>(Path.GetDirectoryName(fullPath)!).Read(fullPath);
            if (!read.Exists)
                throw Invalid(fullPath, new[] { "scenario file not found." });
            if (read.Error is not null)
                throw Invalid(fullPath, new[] { read.Error });
            if (read.Dto is null)
                throw Invalid(fullPath, new[] { "scenario YAML is empty." });

            var errors = new List<string>();
            var scenario = ToModel(read.Dto, Path.GetDirectoryName(fullPath)!, errors);
            if (seedOverride is { } seed)
                scenario = scenario with { Seed = seed };

            errors.AddRange(CollectErrors(scenario));
            if (errors.Count > 0)
                throw Invalid(fullPath, errors);

            return scenario;
        }

        public void Validate(PlaytestScenario scenario)
        {
            var errors = CollectErrors(scenario);
            if (errors.Count > 0)
                throw new InvalidOperationException(
                    $"playtest scenario '{scenario.Name}' is invalid:{Environment.NewLine}  - " +
                    string.Join($"{Environment.NewLine}  - ", errors));
        }

        public PlaytestScenario ExpandBots(PlaytestScenario scenario, int copies)
        {
            var errors = new List<string>();
            if (copies is < 1 or > MaxBotCopies)
                errors.Add($"--bots must be 1–{MaxBotCopies} (got {copies}).");
            if (errors.Count > 0)
                throw ExpansionError(scenario, errors);
            if (copies == 1)
                return scenario;

            var expanded = new List<BotSpec>();
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var bot in scenario.Bots)
            {
                for (var copy = 0; copy < copies; copy++)
                {
                    var name = bot.Name + (char)('A' + copy);
                    if (!IsValidBotName(name))
                        errors.Add($"bot '{bot.Name}': the expanded name '{name}' must be 2–16 letters (a base name of {MaxBotNameLength - 1} letters or fewer, so a copy suffix fits).");
                    else if (seen.TryGetValue(name, out var owner))
                        errors.Add($"bot '{bot.Name}': the expanded name '{name}' duplicates a copy of '{owner}' (names compare case-insensitively).");
                    else
                        seen[name] = bot.Name;
                    expanded.Add(bot with { Name = name, BaseName = bot.BaseName });
                }
            }

            if (errors.Count > 0)
                throw ExpansionError(scenario, errors);
            return scenario with { Bots = expanded };
        }

        private static InvalidOperationException ExpansionError(PlaytestScenario scenario, IReadOnlyList<string> errors) =>
            new($"playtest scenario '{scenario.Name}' cannot be expanded:{Environment.NewLine}  - " +
                string.Join($"{Environment.NewLine}  - ", errors));

        public IReadOnlyList<PlaytestScenarioSummary> List(string? directory = null)
        {
            try
            {
                return new YamlDefinitionDirectory<ScenarioDto>(directory ?? _defaultDirectory)
                    .List(dto => dto.Name)
                    .Select(e => new PlaytestScenarioSummary(e.Path, e.FileName, e.Name, e.Error))
                    .ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return Array.Empty<PlaytestScenarioSummary>();
            }
        }

        public IReadOnlyCollection<string> ReferencedBlueprintIds(PlaytestScenario scenario)
        {
            var ids = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var bot in scenario.Bots)
            {
                if (bot.Plan is null)
                    continue;
                foreach (var phase in WalkerPlan.Flatten(bot.Plan.Phases))
                {
                    if (!string.IsNullOrWhiteSpace(phase.Target))
                        ids.Add(phase.Target);
                    if (!string.IsNullOrWhiteSpace(phase.Item))
                        ids.Add(phase.Item);
                    if (!string.IsNullOrWhiteSpace(phase.Goal?.Item))
                        ids.Add(phase.Goal.Item);
                    foreach (var step in phase.Steps)
                    {
                        if (step.Expect.Kind == StepExpectationKind.MovedTo && !string.IsNullOrWhiteSpace(step.Expect.RoomId))
                            ids.Add(step.Expect.RoomId);
                    }
                }
            }
            return ids;
        }

        private static InvalidOperationException Invalid(string path, IEnumerable<string> errors) =>
            new($"playtest scenario '{path}' is invalid:{Environment.NewLine}  - " +
                string.Join($"{Environment.NewLine}  - ", errors));

        // --- structural validation over the model (Post. 2) ---

        private List<string> CollectErrors(PlaytestScenario scenario)
        {
            var errors = new List<string>();

            if (scenario.SchemaVersion != SupportedSchemaVersion)
                errors.Add($"schemaVersion: expected {SupportedSchemaVersion}, got {scenario.SchemaVersion}.");
            if (string.IsNullOrWhiteSpace(scenario.Name))
                errors.Add("name: required.");
            if (scenario.MaxTicks <= 0)
                errors.Add($"maxTicks: must be > 0 (got {scenario.MaxTicks}).");
            if (scenario.StuckWindow <= 0)
                errors.Add($"stuckWindow: must be > 0 (got {scenario.StuckWindow}).");
            if (scenario.Bots.Count == 0)
                errors.Add("bots: at least one bot is required.");

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var b = 0; b < scenario.Bots.Count; b++)
            {
                var bot = scenario.Bots[b];
                var where = $"bots[{b}]";

                if (!IsValidBotName(bot.Name))
                    errors.Add($"{where}.name: '{bot.Name}' must be 2–16 letters.");
                else if (!seen.Add(bot.Name))
                    errors.Add($"{where}.name: duplicate bot name '{bot.Name}'.");

                if (!_knownPolicyIds.Contains(bot.PolicyId, StringComparer.Ordinal))
                    errors.Add($"{where}.policy: unknown policy id '{bot.PolicyId}' (known: {string.Join(", ", _knownPolicyIds.OrderBy(p => p, StringComparer.Ordinal))}).");

                if (bot.Plan is null)
                    continue;

                for (var p = 0; p < bot.Plan.Phases.Count; p++)
                {
                    CollectPhaseErrors(bot.Plan.Phases[p], $"{where}.plan[{p}]", insideRepeat: false, errors);
                    if (bot.RecoverFromDeath)
                        CollectUnnamedMoves(bot.Plan.Phases[p], $"{where}.plan[{p}]", errors);
                }
            }

            return errors;
        }

        private static void CollectPhaseErrors(WalkerPhase phase, string where, bool insideRepeat, List<string> errors)
        {
            if (insideRepeat && phase.Kind == WalkerPhaseKind.Repeat)
                errors.Add($"{where}: a repeat cannot contain another repeat.");
            if (insideRepeat && phase.Kind == WalkerPhaseKind.Onboard)
                errors.Add($"{where}: an onboard phase cannot be inside a repeat.");

            switch (phase.Kind)
            {
                case WalkerPhaseKind.Onboard or WalkerPhaseKind.Walk:
                    if (phase.Steps.Count == 0)
                        errors.Add($"{where}: a {Key(phase.Kind)} phase needs at least one step.");
                    for (var s = 0; s < phase.Steps.Count; s++)
                    {
                        if (string.IsNullOrWhiteSpace(phase.Steps[s].Do))
                            errors.Add($"{where}.steps[{s}]: missing 'do'.");
                        if (phase.Steps[s].Expect.Kind == StepExpectationKind.Poll)
                            errors.Add($"{where}.steps[{s}].expect: 'poll' is generated by the walker and cannot be written in a plan.");
                    }
                    break;
                case WalkerPhaseKind.Hunt or WalkerPhaseKind.SeekDeath:
                    if (string.IsNullOrWhiteSpace(phase.Target))
                        errors.Add($"{where}: a {Key(phase.Kind)} phase needs a 'target' mob id.");
                    if (phase.Kind == WalkerPhaseKind.Hunt && phase.Goal is null && phase.Kills <= 0)
                        errors.Add($"{where}: kills must be > 0 (got {phase.Kills}).");
                    break;
                case WalkerPhaseKind.Collect or WalkerPhaseKind.Sell or WalkerPhaseKind.Buy:
                    if (string.IsNullOrWhiteSpace(phase.Item))
                        errors.Add($"{where}: a {Key(phase.Kind)} phase needs an 'item' id.");
                    break;
                case WalkerPhaseKind.Wait:
                    if (phase.Ticks <= 0)
                        errors.Add($"{where}: a wait phase needs ticks > 0 (got {phase.Ticks}).");
                    break;
                case WalkerPhaseKind.Rest:
                    if (phase.UntilHpPercent is < 1 or > 100)
                        errors.Add($"{where}: untilHp must be 1–100 (got {phase.UntilHpPercent}).");
                    break;
                case WalkerPhaseKind.Repeat:
                    if (phase.Children.Count == 0)
                        errors.Add($"{where}: a repeat needs at least one child phase under 'phases'.");
                    if (phase.Goal is null)
                        errors.Add($"{where}: a repeat needs exactly one goal (kills, untilImprovement, untilCoin or untilAffordable).");
                    for (var c = 0; c < phase.Children.Count; c++)
                        CollectPhaseErrors(phase.Children[c], $"{where}.phases[{c}]", insideRepeat: true, errors);
                    break;
                case WalkerPhaseKind.Recover:
                    errors.Add($"{where}: a recover phase is generated by the walker and cannot be written in a plan.");
                    break;
            }

            if (phase.Goal is { } goal)
            {
                if (goal.Kind == PhaseGoalKind.Kills && goal.Amount <= 0)
                    errors.Add($"{where}: kills must be > 0 (got {goal.Amount}).");
                if (goal.Kind == PhaseGoalKind.UntilCoin && goal.Amount <= 0)
                    errors.Add($"{where}: untilCoin must be > 0 (got {goal.Amount}).");
                if (goal.Kind == PhaseGoalKind.UntilAffordable && string.IsNullOrWhiteSpace(goal.Item))
                    errors.Add($"{where}: untilAffordable needs an item id.");
            }

            if (phase.MaxTicks <= 0)
                errors.Add($"{where}: maxTicks must be > 0 (got {phase.MaxTicks}).");
        }

        /// <summary>
        /// A recovering bot replays its route from the rooms its steps named, so each movement step must name one.
        /// </summary>
        private static void CollectUnnamedMoves(WalkerPhase phase, string where, List<string> errors)
        {
            for (var s = 0; s < phase.Steps.Count; s++)
            {
                var step = phase.Steps[s];
                if (IsMovement(step.Do) && step.Expect.Kind != StepExpectationKind.MovedTo)
                    errors.Add($"{where}.steps[{s}]: '{step.Do}' needs expect: {{ movedTo: <room id> }} because this bot has recoverFromDeath.");
            }
            for (var c = 0; c < phase.Children.Count; c++)
                CollectUnnamedMoves(phase.Children[c], $"{where}.phases[{c}]", errors);
        }

        /// <summary>A line whose first word is a prefix of a direction name: the full names and the one-letter aliases.</summary>
        private static bool IsMovement(string line)
        {
            var word = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return word is not null
                   && Enum.GetNames<Direction>().Any(d => d.StartsWith(word, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsValidBotName(string name) =>
            name.Length is >= 2 and <= MaxBotNameLength && name.All(char.IsLetter);

        private const int MaxBotNameLength = 16;
        private const int MaxBotCopies = 26;

        private static string Key(WalkerPhaseKind kind) =>
            char.ToLowerInvariant(kind.ToString()[0]) + kind.ToString()[1..];

        // --- DTO → model (parse errors: unknown names and forms) ---

        private static PlaytestScenario ToModel(ScenarioDto dto, string scenarioDirectory, List<string> errors)
        {
            var criteria = new List<AcceptanceCriterion>();
            foreach (var raw in dto.Criteria ?? new List<string?>())
            {
                if (TryParseName<AcceptanceCriterion>(raw, out var criterion))
                {
                    if (!criteria.Contains(criterion))
                        criteria.Add(criterion);
                }
                else
                {
                    errors.Add($"criteria: unknown criterion '{raw}' (known: A1–A8).");
                }
            }

            var bots = new List<BotSpec>();
            var botDtos = dto.Bots ?? new List<BotDto?>();
            for (var b = 0; b < botDtos.Count; b++)
            {
                var botDto = botDtos[b] ?? new BotDto();
                WalkerPlan? plan = null;
                if (botDto.Plan is not null)
                {
                    var phases = new List<WalkerPhase>();
                    for (var p = 0; p < botDto.Plan.Count; p++)
                    {
                        var phase = ToPhase(botDto.Plan[p] ?? new PhaseDto(), $"bots[{b}].plan[{p}]", errors);
                        if (phase is not null)
                            phases.Add(phase);
                    }
                    plan = new WalkerPlan(WalkerPlan.AssignIndexes(phases));
                }

                bots.Add(new BotSpec(botDto.Name?.Trim() ?? string.Empty, botDto.Policy?.Trim() ?? string.Empty, plan)
                {
                    RecoverFromDeath = botDto.RecoverFromDeath ?? false,
                });
            }

            return new PlaytestScenario(
                dto.SchemaVersion,
                dto.Name?.Trim() ?? string.Empty,
                Resolve(dto.World, scenarioDirectory),
                Resolve(dto.Standards, scenarioDirectory),
                dto.Seed,
                dto.MaxTicks,
                criteria,
                (dto.Setup ?? new List<string?>()).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Trim()).ToList(),
                bots)
            {
                StuckWindow = dto.StuckWindow ?? PlaytestScenario.DefaultStuckWindow,
            };
        }

        private static WalkerPhase? ToPhase(PhaseDto dto, string where, List<string> errors)
        {
            if (!TryParseName<WalkerPhaseKind>(dto.Phase, out var kind))
            {
                errors.Add($"{where}.phase: unknown phase kind '{dto.Phase}' (known: onboard, walk, hunt, collect, sell, buy, seekDeath, wait, rest, repeat).");
                return null;
            }

            var steps = new List<WalkerStep>();
            var stepDtos = dto.Steps ?? new List<StepDto?>();
            for (var s = 0; s < stepDtos.Count; s++)
            {
                var step = stepDtos[s] ?? new StepDto();
                steps.Add(new WalkerStep(step.Do?.Trim() ?? string.Empty, ToExpectation(step.Expect, $"{where}.steps[{s}].expect", errors)));
            }

            var children = new List<WalkerPhase>();
            var childDtos = dto.Phases ?? new List<PhaseDto?>();
            if (kind != WalkerPhaseKind.Repeat && childDtos.Count > 0)
                errors.Add($"{where}.phases: only a repeat has child phases.");
            for (var c = 0; c < childDtos.Count && kind == WalkerPhaseKind.Repeat; c++)
            {
                var child = ToPhase(childDtos[c] ?? new PhaseDto(), $"{where}.phases[{c}]", errors);
                if (child is not null)
                    children.Add(child);
            }

            var (goal, kills) = ToGoal(dto, kind, where, errors);
            if (dto.UntilHp is not null && kind != WalkerPhaseKind.Rest)
                errors.Add($"{where}: untilHp applies only to a rest phase.");

            var maxTicks = dto.MaxTicks ?? WalkerPhase.DefaultMaxTicksFor(kind);
            if (kind == WalkerPhaseKind.Repeat && dto.MaxTicks is null)
            {
                errors.Add($"{where}: a repeat needs an explicit maxTicks.");
                maxTicks = WalkerPhase.DefaultMaxTicks; // placeholder: the missing field is already reported
            }

            return new WalkerPhase(
                kind,
                steps,
                dto.Tier,
                dto.Band,
                dto.Target?.Trim(),
                kills,
                dto.Item?.Trim(),
                dto.Wear ?? false,
                dto.Ticks ?? 0,
                maxTicks)
            {
                Children = children,
                Goal = goal,
                UntilHpPercent = dto.UntilHp ?? 100,
            };
        }

        /// <summary>
        /// Reads the goal fields of a phase: <c>kills</c>, <c>untilImprovement</c>, <c>untilCoin</c>, <c>untilAffordable</c>.
        /// A repeat takes exactly one (a plain <c>kills</c> hunt keeps the PT-2 shape, no <c>Goal</c>); a hunt takes
        /// <c>kills</c> (default 1) or one other goal, never both; no other kind takes a goal.
        /// </summary>
        private static (PhaseGoal? Goal, int Kills) ToGoal(PhaseDto dto, WalkerPhaseKind kind, string where, List<string> errors)
        {
            var goals = new List<PhaseGoal>();
            if (dto.Kills is { } k && kind == WalkerPhaseKind.Repeat)
                goals.Add(new PhaseGoal(PhaseGoalKind.Kills, k));
            if (dto.UntilImprovement == true)
                goals.Add(new PhaseGoal(PhaseGoalKind.UntilImprovement));
            if (dto.UntilCoin is { } coin)
                goals.Add(new PhaseGoal(PhaseGoalKind.UntilCoin, coin));
            if (!string.IsNullOrWhiteSpace(dto.UntilAffordable))
                goals.Add(new PhaseGoal(PhaseGoalKind.UntilAffordable, Item: dto.UntilAffordable.Trim()));

            switch (kind)
            {
                case WalkerPhaseKind.Repeat:
                    if (goals.Count > 1)
                        errors.Add($"{where}: a repeat takes exactly one goal (got {goals.Count}).");
                    return (goals.Count >= 1 ? goals[0] : null, 0);

                case WalkerPhaseKind.Hunt:
                    if (goals.Count > 1)
                        errors.Add($"{where}: a hunt takes one goal (got {goals.Count}).");
                    if (goals.Count >= 1 && dto.Kills is not null)
                        errors.Add($"{where}: a hunt takes either kills or a goal, not both.");
                    return goals.Count >= 1 && dto.Kills is null ? (goals[0], 0) : (null, dto.Kills ?? 1);

                default:
                    if (goals.Count > 0)
                        errors.Add($"{where}: a {Key(kind)} phase takes no goal.");
                    return (null, dto.Kills ?? 1);
            }
        }

        private static StepExpectation ToExpectation(object? raw, string where, List<string> errors)
        {
            switch (raw)
            {
                case null:
                    return StepExpectation.Succeeded;
                case string text when text.Trim().Equals("succeeded", StringComparison.OrdinalIgnoreCase):
                    return StepExpectation.Succeeded;
                case string text when text.Trim().Equals("moved", StringComparison.OrdinalIgnoreCase):
                    return new StepExpectation(StepExpectationKind.Moved);
                case IDictionary<object, object> map
                    when map.Count == 1
                         && map.Keys.Single() is string key
                         && key.Equals("movedTo", StringComparison.OrdinalIgnoreCase)
                         && map.Values.Single() is string room
                         && !string.IsNullOrWhiteSpace(room):
                    return new StepExpectation(StepExpectationKind.MovedTo, room.Trim());
                default:
                    errors.Add($"{where}: unknown expect form '{Describe(raw)}' (known: succeeded, moved, {{ movedTo: <room id> }}).");
                    return StepExpectation.Succeeded;
            }
        }

        private static string Describe(object raw) => raw switch
        {
            IDictionary<object, object> map => "{ " + string.Join(", ", map.Select(kv => $"{kv.Key}: {kv.Value}")) + " }",
            _ => raw.ToString() ?? string.Empty,
        };

        /// <summary>Parses an enum by name only (case-insensitive); a numeric string is not a name.</summary>
        private static bool TryParseName<TEnum>(string? raw, out TEnum value) where TEnum : struct, Enum
        {
            value = default;
            var text = raw?.Trim();
            return !string.IsNullOrEmpty(text)
                   && !char.IsDigit(text[0]) && text[0] != '-'
                   && Enum.TryParse(text, ignoreCase: true, out value)
                   && Enum.IsDefined(value);
        }

        private static string? Resolve(string? relative, string scenarioDirectory) =>
            string.IsNullOrWhiteSpace(relative)
                ? null
                : Path.GetFullPath(Path.Combine(scenarioDirectory, relative.Trim()));

        // --- YAML DTOs (camelCase, unmatched keys ignored: the shared codec) ---

        private sealed class ScenarioDto
        {
            public int SchemaVersion { get; set; }
            public string? Name { get; set; }
            public string? World { get; set; }
            public string? Standards { get; set; }
            public int Seed { get; set; }
            public int MaxTicks { get; set; }
            public int? StuckWindow { get; set; }
            public List<string?>? Criteria { get; set; }
            public List<string?>? Setup { get; set; }
            public List<BotDto?>? Bots { get; set; }
        }

        private sealed class BotDto
        {
            public string? Name { get; set; }
            public string? Policy { get; set; }
            public bool? RecoverFromDeath { get; set; }
            public List<PhaseDto?>? Plan { get; set; }
        }

        private sealed class PhaseDto
        {
            public string? Phase { get; set; }
            public List<StepDto?>? Steps { get; set; }
            public int? Tier { get; set; }
            public int? Band { get; set; }
            public string? Target { get; set; }
            public int? Kills { get; set; }
            public string? Item { get; set; }
            public bool? Wear { get; set; }
            public int? Ticks { get; set; }
            public int? MaxTicks { get; set; }
            public int? UntilHp { get; set; }
            public bool? UntilImprovement { get; set; }
            public long? UntilCoin { get; set; }
            public string? UntilAffordable { get; set; }
            public List<PhaseDto?>? Phases { get; set; }
        }

        private sealed class StepDto
        {
            public string? Do { get; set; }
            public object? Expect { get; set; }
        }
    }
}
