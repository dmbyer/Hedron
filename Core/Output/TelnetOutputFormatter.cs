using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.Economy;
using Hedron.Core.Modules.Effects;
using Hedron.Core.Modules.Preferences;
using Hedron.Core.Sessions;

namespace Hedron.Core.Output
{
    /// <summary>
    /// Renders <see cref="IOutputMessage"/> shapes to ANSI-colored strings for telnet clients.
    /// Palette: four named semantic roles (<c>system</c>, <c>error</c>, <c>room-name</c>,
    /// <c>direction</c>).  Inline markers use XML-like syntax: <c>&lt;role&gt;text&lt;/role&gt;</c>.
    /// All color is stripped when <see cref="ISession.SupportsColor"/> is <c>false</c>.
    /// </summary>
    public sealed class TelnetOutputFormatter : IOutputFormatter
    {
        private readonly ICurrencyRegistry _currencyRegistry;

        public TelnetOutputFormatter(ICurrencyRegistry currencyRegistry)
        {
            _currencyRegistry = currencyRegistry;
        }

        public string TransportKey => "telnet";

        // ANSI escape sequences for the four semantic roles.
        private const string Reset     = "\x1B[0m";
        private const string System    = "\x1B[96m";  // bright cyan
        private const string Error     = "\x1B[91m";  // bright red
        private const string RoomName  = "\x1B[93m";  // bright yellow
        private const string Direction = "\x1B[32m";  // green

        private static readonly Regex MarkerPattern = new(
            @"<(system|error|room-name|direction)>(.*?)</\1>",
            RegexOptions.Singleline | RegexOptions.Compiled,
            TimeSpan.FromSeconds(1));

        public string Format(IOutputMessage message, ISession session)
        {
            bool color = session.SupportsColor;
            return message switch
            {
                PlainMessage m            => FormatPlain(m, color),
                // Every narration subclass renders exactly as the PlainMessage it replaced (parity by construction).
                NarrationMessage m        => FormatPlain(new PlainMessage(m.Text, m.Severity, m.Category), color),
                RoomDescriptionMessage m  => FormatRoom(m, color),
                MovementMessage m         => FormatMovement(m, color),
                HelpIndexMessage m        => FormatHelpIndex(m, color),
                HelpEntryMessage m        => FormatHelpEntry(m, color),
                HelpTopicMessage m        => FormatHelpTopic(m, color),
                HelpTopicIndexMessage m   => FormatHelpTopicIndex(m, color),
                HelpTopicOriginMessage m  => Colorize(System, m.Label, color),
                InventoryListMessage m    => FormatInventoryList(m, color),
                EquipmentDisplayMessage m => FormatEquipmentDisplay(m, color),
                ScoreDisplayMessage m     => FormatScore(m, color),
                ProgressDisplayMessage m  => FormatProgress(m, color),
                PowerReadoutMessage m     => FormatPowerReadout(m, color),
                PowerbandMessage m        => FormatPowerband(m, color),
                EffectDisplayMessage m      => m.Format(),
                AbilityDisplayMessage m    => m.Format(),
                PreferenceListMessage m   => ApplyColor(m.Format(), color),
                PromptMessage m           => FormatPrompt(m, color),
                _                         => message.ToString() ?? string.Empty,
            };
        }

        // ── Per-type renderers ────────────────────────────────────────────────

        private string FormatPlain(PlainMessage m, bool color)
        {
            var marked = m.Severity switch
            {
                OutputSeverity.Error        => $"<error>{m.Text}</error>",
                OutputSeverity.System       => $"<system>{m.Text}</system>",
                _                           => m.Text,
            };
            return ApplyColor(marked, color);
        }

        private string FormatRoom(RoomDescriptionMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine(ApplyColor($"<room-name>{m.Name}</room-name>", color));
            sb.AppendLine(m.Description);

            var exitList = m.Exits.Count > 0
                ? string.Join(", ", m.Exits.Keys.Select(d =>
                    ApplyColor($"<direction>{d.ToString().ToLower()}</direction>", color)))
                : "none";
            sb.Append($"Exits: {exitList}");

            // Output-standards A8 / D6: characters (players, then mobs) before items, one row per
            // line as a sentence; a stack leads with (xN).
            foreach (var occupant in m.OccupantNames)
                sb.AppendLine().Append($"{occupant} is here.");

            foreach (var mob in m.Mobs)
                sb.AppendLine().Append($"{ListingRow.StackPrefix(mob.Count)}{Capitalize(mob.Name)} is here.");

            foreach (var item in m.Items)
                sb.AppendLine().Append($"{ListingRow.StackPrefix(item.Count)}{Capitalize(item.Name)} lies here.");

            return sb.ToString();
        }

        private static string Capitalize(string text) =>
            string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text[1..];

        private string FormatMovement(MovementMessage m, bool color)
        {
            var text = m.Kind switch
            {
                MovementDirectionKind.Blocked => "You cannot go that way.",
                _                             => "You cannot go that way.",
            };
            return ApplyColor($"<system>{text}</system>", color);
        }

        private string FormatHelpIndex(HelpIndexMessage m, bool color)
        {
            var sb = new StringBuilder();
            var groups = m.Entries
                .GroupBy(e => e.Category)
                .OrderBy(g => (int)g.Key);

            var first = true;
            foreach (var group in groups)
            {
                if (!first) sb.AppendLine();
                first = false;
                sb.AppendLine(ApplyColor($"<system>=== {group.Key} ===</system>", color));
                foreach (var entry in group.OrderBy(e => e.Verb))
                {
                    var label = entry.Aliases.Count > 0
                        ? $"{entry.Verb}  (aliases: {string.Join(", ", entry.Aliases)})"
                        : entry.Verb;
                    // Pad before colorizing so terminal column alignment is correct.
                    var paddedLabel = label.PadRight(22);
                    var coloredVerb = ApplyColor($"<room-name>{paddedLabel}</room-name>", color);
                    sb.AppendLine($"  {coloredVerb} {entry.ShortDescription}");
                }
            }
            return sb.ToString().TrimEnd();
        }

        private string FormatHelpEntry(HelpEntryMessage m, bool color)
        {
            var sb = new StringBuilder();
            var header = m.Aliases.Count > 0
                ? $"[{m.Verb}]  (aliases: {string.Join(", ", m.Aliases)})"
                : $"[{m.Verb}]";
            sb.AppendLine(ApplyColor($"<room-name>{header}</room-name>", color));
            sb.AppendLine(m.LongDescription);
            if (!string.IsNullOrEmpty(m.Usage))
            {
                sb.AppendLine();
                sb.Append($"Usage: {m.Usage}");
            }
            return sb.ToString();
        }

        // Authored topic text is rendered literally: it never passes through ApplyColor, so a
        // title or body containing <error>…</error> shows those characters instead of colouring.
        private string FormatHelpTopic(HelpTopicMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Colorize(RoomName, $"[{m.Title}]", color));
            sb.Append(m.Body);
            if (m.SeeAlso.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine();
                sb.Append($"See also: {string.Join(", ", m.SeeAlso.Select(id => $"help {id}"))}");
            }
            return sb.ToString();
        }

        private string FormatHelpTopicIndex(HelpTopicIndexMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine(ApplyColor("<system>=== Topics ===</system>", color));
            foreach (var topic in m.Topics)
                sb.AppendLine($"  {Colorize(RoomName, topic.Id.PadRight(22), color)} {topic.Title}");
            return sb.ToString().TrimEnd();
        }

        private string FormatInventoryList(InventoryListMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine(ApplyColor("<system>You are carrying:</system>", color));
            foreach (var row in m.Items)
                sb.AppendLine($"  {ListingRow.StackPrefix(row.Count)}{row.Name}");
            return sb.ToString().TrimEnd();
        }

        private string FormatEquipmentDisplay(EquipmentDisplayMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine(ApplyColor("<system>You are wearing:</system>", color));
            foreach (var (slotLabel, itemName) in m.Rows)
                sb.AppendLine($"  {slotLabel,-14} {itemName}");
            return sb.ToString().TrimEnd();
        }

        private string FormatScore(ScoreDisplayMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine(ApplyColor($"<room-name>[ {m.CharacterName} ]</room-name>", color));
            if (m.IsIncapacitated)
                sb.AppendLine(ApplyColor("<error>** INCAPACITATED — bleeding out **</error>", color));
            sb.AppendLine($"  Level     : {m.Level}");
            sb.AppendLine($"  HP        : {m.CurrentHp}/{m.MaxHp}");
            sb.AppendLine($"  Mana      : {m.CurrentMana}/{m.MaxMana}");
            sb.AppendLine($"  Stamina   : {m.CurrentStamina}/{m.MaxStamina}");
            sb.AppendLine($"  Astra     : {m.CurrentAstra}/{m.MaxAstra}");
            sb.AppendLine($"  Mind      : {m.Mind}");
            sb.AppendLine($"  Body      : {m.Body}");
            sb.AppendLine($"  Spirit    : {m.Spirit}");
            sb.AppendLine($"  Attunement: {m.Attunement}");
            sb.AppendLine($"  Attack    : {m.AttackPower}");
            sb.AppendLine($"  Defense   : {m.Defense}");
            var respawnLabel = string.IsNullOrEmpty(m.RespawnRoomBlueprintId)
                ? "(starting room)"
                : m.RespawnRoomBlueprintId;
            sb.AppendLine($"  Respawn   : {respawnLabel}");

            // Wallet balances — rendered up the denomination ladder via shared CurrencyFormatter.
            if (m.WalletBalances != null && m.WalletBalances.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(ApplyColor("<system>  Wallet</system>", color));
                foreach (var (currency, baseAmount) in m.WalletBalances)
                {
                    var formatted = CurrencyFormatter.FormatAmount(baseAmount, currency, _currencyRegistry);
                    sb.Append($"    {currency,-10}: {formatted}");
                }
            }
            else
            {
                sb.Append("  Wallet    : (empty)");
            }

            return ApplyColor(sb.ToString(), color);
        }

        private string FormatProgress(ProgressDisplayMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine(ApplyColor("<system>Progression</system>", color));

            if (m.Rows.Count == 0 && m.AbilityRows.Count == 0)
            {
                sb.Append("  (no tracks earned yet)");
                return sb.ToString();
            }

            foreach (var row in m.Rows)
            {
                sb.AppendLine($"  {row.Track.Score,-10}: improvements {row.ImprovementCount,-4} xp {row.CumulativeXp,-6} (next in {row.XpToNextThreshold})");
            }

            // Ability tracks are shown separately because their rank is display-only — it grants
            // no power, unlike the score improvements above.
            if (m.AbilityRows.Count > 0)
            {
                sb.AppendLine(ApplyColor("<system>Abilities</system>", color));
                foreach (var row in m.AbilityRows)
                {
                    sb.AppendLine($"  {row.Track.AbilityId,-16}: rank {row.ImprovementCount,-4} xp {row.CumulativeXp,-6} (next in {row.XpToNextThreshold})");
                }
            }

            return sb.ToString().TrimEnd();
        }

        private string FormatPowerReadout(PowerReadoutMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine(ApplyColor($"<system>Power: {m.TargetLabel}</system>", color));
            if (m.BandSteps.HasValue)
            {
                // Contribution form (item): the part's own power, never a whole-block estimate.
                var steps = m.BandSteps.Value.ToString("+0.00;-0.00;+0.00", CultureInfo.InvariantCulture);
                var power = m.Power.ToString("+0;-0;+0", CultureInfo.InvariantCulture);
                sb.AppendLine($"  Contribution : {power} power ({steps} band)");
                sb.Append($"  Item cell    : {m.Computed.Tier}/{m.Computed.Band}");
            }
            else
            {
                sb.AppendLine($"  Power : {m.Power}");
                sb.Append($"  Tier/Band  : {m.Computed.Tier}/{m.Computed.Band}");
            }
            if (m.AuthoredTier.HasValue && m.AuthoredBand.HasValue)
            {
                sb.Append(m.AuthoredTier.Value == m.Computed.Tier && m.AuthoredBand.Value == m.Computed.Band
                    ? $"  (authored: {m.AuthoredTier.Value}/{m.AuthoredBand.Value}, matches)"
                    : $"  (authored: {m.AuthoredTier.Value}/{m.AuthoredBand.Value}, MISMATCH)");
            }
            if (m.RelationRatio.HasValue)
            {
                sb.AppendLine();
                sb.Append(m.RelationLabel is null
                    ? "  vs you : unreadable"
                    : $"  vs you : ratio {m.RelationRatio.Value.ToString("0.00", CultureInfo.InvariantCulture)}" +
                      (m.RelationBandSteps.HasValue
                          ? $" ({m.RelationBandSteps.Value.ToString("+0.00;-0.00;+0.00", CultureInfo.InvariantCulture)} band steps)"
                          : string.Empty) +
                      $" → {m.RelationLabel}");
            }
            return sb.ToString();
        }

        private string FormatPowerband(PowerbandMessage m, bool color)
        {
            var sb = new StringBuilder();
            sb.AppendLine(ApplyColor("<system>=== Power bands ===</system>", color));
            foreach (var row in m.Rows)
            {
                sb.Append($"  Tier {row.Tier} Band {row.Band}: {row.Range.MinPower}-{row.Range.MaxPower}");
                if (row.ScaleRanges is not null)
                    foreach (var (scale, range) in row.ScaleRanges.OrderBy(entry => entry.Key))
                        sb.Append($"   {scale.ToString().ToLowerInvariant()}: {range.MinPower}-{range.MaxPower}");
                foreach (var (kind, range) in row.ContributionRanges.OrderBy(entry => entry.Key))
                    // The whole budget per kind: for items, a full gear set (one slot gets its share).
                    sb.Append($"   {(kind == Hedron.Core.Systems.ContributionKind.Item ? "item set" : kind.ToString().ToLowerInvariant())}: {range.MinPower}-{range.MaxPower}");
                sb.AppendLine();
            }
            return sb.ToString().TrimEnd();
        }

        private string FormatPrompt(PromptMessage m, bool color)
        {
            var sb = new StringBuilder();
            if (m.StateLabel != null)
            {
                sb.Append(ApplyColor($"<system>{m.StateLabel}</system>", color));
                sb.Append(' ');
            }
            var pools = string.Join("  ", m.Pools.Select(p => $"{p.Name}: {p.Current}/{p.Max}"));
            sb.Append(pools);
            return sb.ToString();
        }

        // ── Color helpers ────────────────────────────────────────────────────

        private string ApplyColor(string text, bool color) =>
            color ? RenderMarkers(text) : StripMarkers(text);

        // Colours literal (authored) text without marker parsing, so its content is never interpreted.
        private static string Colorize(string ansi, string literal, bool color) =>
            color ? $"{ansi}{literal}{Reset}" : literal;

        private static string RenderMarkers(string text) =>
            MarkerPattern.Replace(text, match =>
            {
                var ansi = match.Groups[1].Value switch
                {
                    "system"    => System,
                    "error"     => Error,
                    "room-name" => RoomName,
                    "direction" => Direction,
                    _           => string.Empty,
                };
                return $"{ansi}{match.Groups[2].Value}{Reset}";
            });

        private static string StripMarkers(string text) =>
            MarkerPattern.Replace(text, match => match.Groups[2].Value);
    }
}
