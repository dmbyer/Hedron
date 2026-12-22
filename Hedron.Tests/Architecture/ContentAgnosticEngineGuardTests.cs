using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Hedron.Core.Modules.Authoring;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Architecture
{
    /// <summary>
    /// Architecture guard for INV-33 — the engine is content-agnostic: no <c>Core/</c> source line
    /// carries a world blueprint id as a whole string literal (<c>"&lt;kind&gt;.&lt;segment&gt;…"</c>, kind = a
    /// <see cref="ContentKind"/>), except an engine-reserved id on the reviewed allowlist.
    /// </summary>
    /// <remarks>
    /// Known limits: lines whose trimmed text starts with <c>//</c> (ordinary and XML doc comments)
    /// are skipped; interpolated fragments (<c>$"room.{x}"</c>) and <c>/* */</c> block comments are not
    /// scanned. <c>Server/</c> and <c>Hedron.Web/</c> are outside the invariant's scope. A catalog
    /// <em>prefix</em> such as <c>"room.adhoc."</c> never matches, because an id character must come
    /// right before the closing quote.
    /// </remarks>
    public sealed class ContentAgnosticEngineGuardTests
    {
        /// <summary>
        /// Engine-reserved ids: (file name, literal) → why it is not world content. Keep each entry
        /// to a one-line "engine-reserved" rationale.
        /// </summary>
        private static readonly IReadOnlyDictionary<(string File, string Literal), string> Allowlist =
            new Dictionary<(string File, string Literal), string>
            {
                [("StartingRoomResolver.cs", "room.void")] =
                    "engine-seeded empty-world room and the resolver's convention fallback, not world content",
            };

        private static readonly string[] Kinds =
            Enum.GetValues<ContentKind>().Select(k => k.ToString().ToLowerInvariant()).ToArray();

        private static readonly Regex WorldIdLiteral = new(
            "\"(?<id>(?:" + string.Join("|", Kinds) + @")\.[A-Za-z0-9_\-]+(?:\.[A-Za-z0-9_\-]+)*)""",
            RegexOptions.Compiled);

        /// <summary>The world-id literals on one source line, minus allowlisted ones for that file.</summary>
        internal static IEnumerable<string> Violations(string fileName, string line)
        {
            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                yield break;
            foreach (Match m in WorldIdLiteral.Matches(line))
            {
                var id = m.Groups["id"].Value;
                if (!Allowlist.ContainsKey((fileName, id)))
                    yield return id;
            }
        }

        private static string CoreDirectory() => Path.Combine(TestComposition.FindRepositoryRoot(), "Core");

        private static IEnumerable<string> CoreSourceFiles() =>
            Directory.EnumerateFiles(CoreDirectory(), "*.cs", SearchOption.AllDirectories)
                .Where(f =>
                {
                    var rel = Path.GetRelativePath(CoreDirectory(), f).Replace('\\', '/');
                    return !rel.StartsWith("bin/", StringComparison.Ordinal)
                        && !rel.StartsWith("obj/", StringComparison.Ordinal)
                        && !rel.Contains("/bin/", StringComparison.Ordinal)
                        && !rel.Contains("/obj/", StringComparison.Ordinal);
                });

        [Fact]
        public void Core_source_directory_is_found_and_non_empty()
        {
            Assert.True(Directory.Exists(CoreDirectory()), $"Core/ not found at {CoreDirectory()}.");
            Assert.NotEmpty(CoreSourceFiles());
        }

        [Fact]
        public void No_world_blueprint_id_literals_in_core()
        {
            var files = CoreSourceFiles().ToList();
            Assert.NotEmpty(files); // never pass on an empty scan

            var violations = new List<string>();
            foreach (var file in files)
            {
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                    foreach (var id in Violations(Path.GetFileName(file), lines[i]))
                        violations.Add($"{Path.GetRelativePath(CoreDirectory(), file)}:{i + 1}: \"{id}\"");
            }

            Assert.True(violations.Count == 0,
                "INV-33: Core/ names world blueprint ids (take them from content or configuration instead):\n"
                + string.Join("\n", violations));
        }

        [Theory]
        [InlineData("var x = \"mob.east_fields.rat\";", "mob.east_fields.rat")]
        [InlineData("Resolve(\"room.hub.square\");", "room.hub.square")]
        [InlineData("const string A = \"area.greywood\";", "area.greywood")]
        [InlineData("var i = \"item.east_fields.old_bone\";", "item.east_fields.old_bone")]
        [InlineData("var prefix = \"room.adhoc.\";", null)]
        [InlineData("/// <c>\"room.hub.square\"</c>", null)]
        [InlineData("    // \"mob.east_fields.rat\"", null)]
        [InlineData("var y = \"roomy.thing\";", null)]
        [InlineData("var z = \"room\";", null)]
        public void Matcher_flags_world_ids_and_ignores_prefixes_and_comments(string line, string? expected)
        {
            var found = Violations("Anything.cs", line).ToList();

            if (expected is null)
                Assert.Empty(found);
            else
                Assert.Equal(new[] { expected }, found);
        }

        [Fact]
        public void Reserved_id_is_allowed_only_in_its_home_file()
        {
            const string line = "public const string VoidRoomBlueprintId = \"room.void\";";

            Assert.Empty(Violations("StartingRoomResolver.cs", line));
            Assert.Equal(new[] { "room.void" }, Violations("SomethingElse.cs", line).ToList());
        }

        [Fact]
        public void Every_allowlist_entry_is_still_present()
        {
            var files = CoreSourceFiles().ToList();
            foreach (var (file, literal) in Allowlist.Keys)
            {
                var home = files.Where(f => Path.GetFileName(f) == file).ToList();
                Assert.True(home.Count > 0, $"Allowlisted file {file} no longer exists in Core/.");
                Assert.True(home.Any(f => File.ReadAllText(f).Contains("\"" + literal + "\"", StringComparison.Ordinal)),
                    $"Allowlisted literal \"{literal}\" no longer occurs in {file}; drop the entry.");
            }
        }

        /// <summary>
        /// Pins the kind set the guard scans. A new <see cref="ContentKind"/> is picked up
        /// automatically, but it fails here first so someone reviews what its ids look like.
        /// </summary>
        [Fact]
        public void Guard_kind_set_is_reviewed()
        {
            Assert.Equal(new[] { "area", "item", "mob", "room" }, Kinds.OrderBy(k => k, StringComparer.Ordinal));
        }
    }
}
