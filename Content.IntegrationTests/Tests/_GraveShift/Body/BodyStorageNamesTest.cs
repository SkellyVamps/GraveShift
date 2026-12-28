// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Shared.Body;
using Content.Shared.Body.Systems;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Only the body system may know how limbs and organs are stored. This reads the source files of the game and looks for
/// the names of the containers in all other files. The list of organs in official's BodyComponent is not among them,
/// because too much else is called Organs. It cannot see code that finds a limb or organ through any container
/// or through the parent of its transform, so that is still for people to watch.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedBodySystem))]
public sealed class BodyStorageNamesTest
{
    private const string Self = "Content.IntegrationTests/Tests/_GraveShift/Body/BodyStorageNamesTest.cs";

    /// <summary>
    /// The files of the body system itself, which may use the names.
    /// </summary>
    private static readonly string[] BodySystemFiles =
    [
        "Content.Shared/Body/Systems/SharedBodySystem",
        "Content.Shared/_Shitmed/Body/Systems/SharedBodySystem",
        "Content.Shared/_GraveShift/Body/Systems/SharedBodySystem",
        // Official's part of it.
        "Content.Shared/Body/BodyComponent.cs",
        "Content.Shared/Body/BodySystem",
        "Content.Shared/Body/InitialBodySystem.cs",
    ];

    /// <summary>
    /// Other files that may use the names, and why.
    /// </summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        ["Content.IntegrationTests/Tests/Body/InitialBodySpawnTest.cs"] = "Official's test of the container itself.",
        ["Content.Shared/Body/SharedVisualBodySystem.Modifiers.cs"] = "Official's file, unchanged. It copies looks from one body to another.",
        [Self] = "Has the names to look for.",
    };

    private static readonly Regex Names = new(
        @"\b(SeveredContainerId|BodyComponent\.ContainerID)\b|body_organs|severed_limb" +
        // The names from before limbs and organs were stored official's way. Goob's code still comes with them.
        @"|\b(PartSlotContainerIdPrefix|OrganSlotContainerIdPrefix|BodyRootContainerId|GetPartSlotContainerId\w*|GetOrganContainerId|GetPartContainers|GetBodyContainers|RootPartSlot)\b" +
        @"|\.RootContainer\b|\bRootContainer(\.\w+)*\s*:" + // The second is for patterns such as "is { RootContainer: ... }".
        @"|body_part_slot|body_organ_slot|body_root_part",
        RegexOptions.CultureInvariant);

    [Test]
    [Description("If this fails, use a function of SharedBodySystem instead, see SharedBodySystem.Storage.cs.")]
    public void OnlyTheBodySystemKnowsTheContainers()
    {
        var program = Path.GetDirectoryName(typeof(BodyStorageNamesTest).Assembly.Location)!;
        var root = Path.GetFullPath(Path.Combine(program, "..", ".."));
        var inBodySystem = 0;
        var used = new HashSet<string>();
        var wrong = new List<string>();
        foreach (var file in SourceFiles(root))
        {
            var text = File.ReadAllText(file);
            if (!Names.IsMatch(text))
                continue;

            var name = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (BodySystemFiles.Any(start => name.StartsWith(start, StringComparison.Ordinal)))
                inBodySystem++;
            else if (Exceptions.ContainsKey(name))
                used.Add(name);
            else
                wrong.AddRange(WrongLines(name, text));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(inBodySystem, Is.GreaterThan(0), $"Found no names in the body system itself, so the search in {root} does not work.");
            Assert.That(wrong, Is.Empty, "Only the body system may know how limbs and organs are stored.");
            Assert.That(used, Is.EquivalentTo(Exceptions.Keys), "An exception that is no longer needed has to go.");
        }
    }

    private static IEnumerable<string> WrongLines(string name, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (Names.IsMatch(lines[i]))
                yield return $"{name}:{i + 1}: {lines[i].Trim()}";
        }
    }

    /// <summary>
    /// All C# files of the game's own projects, without what the build makes.
    /// </summary>
    private static IEnumerable<string> SourceFiles(string root)
    {
        return Directory.EnumerateDirectories(root, "Content.*")
            .SelectMany(Directory.EnumerateDirectories)
            .Where(folder => Path.GetFileName(folder) is not ("bin" or "obj"))
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateDirectories(root, "Content.*").SelectMany(project => Directory.EnumerateFiles(project, "*.cs")));
    }
}
