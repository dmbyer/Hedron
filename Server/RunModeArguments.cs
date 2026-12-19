using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Hedron.Server;

/// <summary>
/// The shared argument parser of the headless run modes (<c>generate</c>, <c>simulate</c>, <c>playtest</c>).
/// <c>args[0]</c> is the verb; the rest are declared value flags (<c>--name value</c>) and switches
/// (<c>--name</c>). An unknown flag or a value flag with no value is one usage error, reported as
/// <see cref="Error"/> prefixed with the verb. A repeated flag keeps its last value. Typed reads
/// (<see cref="TryGetInt"/>) report their own error in the same form. Pure.
/// </summary>
public sealed class RunModeArguments
{
    private readonly Dictionary<string, string> _values;
    private readonly HashSet<string> _switches;

    private RunModeArguments(string verb, Dictionary<string, string> values, HashSet<string> switches, string? error)
    {
        Verb = verb;
        _values = values;
        _switches = switches;
        Error = error;
    }

    public string Verb { get; }

    /// <summary>The usage error, e.g. <c>simulate: unrecognized argument '--x'.</c>; <c>null</c> when the arguments parsed.</summary>
    public string? Error { get; }

    public static RunModeArguments Parse(
        string[] args, IReadOnlyCollection<string> valueFlags, IReadOnlyCollection<string>? switches = null)
    {
        var verb = args.Length > 0 ? args[0] : string.Empty;
        switches ??= Array.Empty<string>();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var set = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (valueFlags.Contains(arg))
            {
                // A following flag is not a value: "--scenario --list" is a missing scenario path.
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    return Failed(verb, $"{verb}: {arg} needs a value.");
                values[arg] = args[++i];
            }
            else if (switches.Contains(arg))
            {
                set.Add(arg);
            }
            else
            {
                return Failed(verb, $"{verb}: unrecognized argument '{arg}'.");
            }
        }

        return new RunModeArguments(verb, values, set, null);
    }

    /// <summary>The flag's value, or <c>null</c> when it was not given.</summary>
    public string? Value(string flag) => _values.TryGetValue(flag, out var value) ? value : null;

    /// <summary>True when the switch was given.</summary>
    public bool Has(string flag) => _switches.Contains(flag);

    /// <summary>
    /// Reads an integer flag. Absent → <c>true</c> with <paramref name="value"/> <c>null</c>; not an integer →
    /// <c>false</c> with <c>"&lt;verb&gt;: --flag must be an integer, got 'x'."</c> in <paramref name="error"/>.
    /// </summary>
    public bool TryGetInt(string flag, out int? value, out string? error)
    {
        value = null;
        error = null;
        if (Value(flag) is not { } raw)
            return true;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            value = parsed;
            return true;
        }
        error = $"{Verb}: {flag} must be an integer, got '{raw}'.";
        return false;
    }

    /// <summary>
    /// Reads an inclusive integer range flag written <c>A-B</c> (both bounds non-negative integers, <c>A</c> ≤ <c>B</c>).
    /// Absent → <c>true</c> with <paramref name="range"/> <c>null</c>; malformed or reversed → <c>false</c> with
    /// <c>"&lt;verb&gt;: --flag must be a range like 1-20, got 'x'."</c> in <paramref name="error"/>.
    /// </summary>
    public bool TryGetIntRange(string flag, out (int First, int Last)? range, out string? error)
    {
        range = null;
        error = null;
        if (Value(flag) is not { } raw)
            return true;
        var parts = raw.Split('-');
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var last)
            && first <= last)
        {
            range = (first, last);
            return true;
        }
        error = $"{Verb}: {flag} must be a range like 1-20 (first ≤ last), got '{raw}'.";
        return false;
    }

    private static RunModeArguments Failed(string verb, string error) =>
        new(verb, new Dictionary<string, string>(), new HashSet<string>(), error);
}
