// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Content.Shared.Body;
using Content.Shared.Humanoid;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Searches the C# source for code outside the humanoid folders that reads or changes the looks of somebody by itself instead of
/// asking <see cref="SharedHumanoidAppearanceSystem"/>. Naming the component, for example to ask "is this a humanoid", is fine.
/// </summary>
/// <remarks>
/// This is a text search, so it doesn't know types. It finds:
/// <list type="bullet">
/// <item>a field of the component, used on a name that the same file gets from TryComp, Resolve, Comp, a parameter, a query or an
/// Entity of this component, or directly behind Comp and the like;</item>
/// <item>the same behind a loop over a list of such entities, behind var (uid, comp), and in a pattern like "is { Sex: ... }";</item>
/// <item>the fields in <see cref="TellingFields"/>, whatever they are used on.</item>
/// </list>
/// It misses a component that came in another way, for example from a field or function in another file. It can wrongly report a file that uses one name for the component in one
/// place and for something else in another. Then choose another name.
/// </remarks>
[TestFixture]
public sealed class LooksDoorsTest
{
    /// <summary>
    /// The components that hold looks, and their fields. The traits in <see cref="HumanoidProfileComponent"/> aren't guarded, official
    /// code reads them too, and nobody else can write them.
    /// </summary>
    private static readonly Guard[] Guards =
    [
        new(nameof(HumanoidAppearanceComponent), typeof(HumanoidAppearanceComponent)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(member => member is FieldInfo or PropertyInfo)
            .Select(member => member.Name)),
        new(nameof(VisualOrganComponent), [nameof(VisualOrganComponent.Data), nameof(VisualOrganComponent.Profile)]),
        new(nameof(VisualOrganMarkingsComponent), [nameof(VisualOrganMarkingsComponent.Markings)]),
    ];

    /// <summary>
    /// The files that own the looks.
    /// </summary>
    private static readonly string[] Owners =
    [
        "Content.Shared/Humanoid/",
        "Content.Server/Humanoid/",
        "Content.Client/Humanoid/",
        "Content.Shared/_GraveShift/Humanoid/",
        "Content.Shared/Body/SharedVisualBodySystem",
        "Content.Client/Body/VisualBodySystem.cs",
        "Content.Shared/_GraveShift/Body/",
        "Content.Client/_GraveShift/Body/",
        "Content.Shared/_Shitmed/Body/Systems/SharedBodySystem.PartAppearance.cs",
    ];

    /// <summary>
    /// Files that may do it, and why. Paths from the root of the repository.
    /// </summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        ["Content.IntegrationTests/Tests/_GraveShift/Body/CharacterLooks.cs"] = "Reads the looks for the tests of saved characters.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/Looks/LayerOwnerTest.cs"] = "Checks the pictures in the prototypes of the organs.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/Looks/LooksAccess.cs"] = "Reads the looks for the tests of looks.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/Looks/LooksDoorsTest.cs"] = "Holds the examples below.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/Looks/LooksFacadeTest.cs"] = "Checks what the functions store on the organs.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/Looks/OrganLooksTest.cs"] = "Checks what is stored on the organs.",
    };

    /// <summary>
    /// Fields whose names nothing else uses, so they are found without knowing what they are used on.
    /// </summary>
    private static readonly string[] TellingFields =
    [
        nameof(HumanoidAppearanceComponent.CustomBaseLayers),
        nameof(HumanoidAppearanceComponent.PermanentlyHidden),
        nameof(HumanoidAppearanceComponent.ProfileLoaded),
    ];

    /// <summary>
    /// What stands between the brackets of a call, up to three brackets deep, so that a match never leaves the call.
    /// </summary>
    private const string Inside = @"(?:[^()]|\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))*?";

    private static readonly Regex Comment = new(@"//[^\n]*|/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex Pair = new(@"\bvar\s*\(\s*\w+\s*,\s*(?<name>\w+)\s*\)\s*=\s*(?<entity>\w+)\s*;", RegexOptions.Compiled);
    private static readonly Regex Telling = new($@"[\w)\]?!]\.\s*(?:{string.Join('|', TellingFields)})\b(?!\s*\()", RegexOptions.Compiled);

    [Test]
    public void NobodyTouchesTheLooksDirectlyTest()
    {
        var program = Path.GetDirectoryName(typeof(LooksDoorsTest).Assembly.Location)!;
        var root = Path.GetFullPath(Path.Combine(program, "..", ".."));
        var found = new List<string>();
        var unused = Exceptions.Keys.ToHashSet();
        var files = 0;

        foreach (var project in Directory.EnumerateDirectories(root, "Content.*"))
        {
            foreach (var path in Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories))
            {
                var name = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (name.Contains("/obj/") || name.Contains("/bin/") || Owners.Any(name.StartsWith))
                    continue;

                files++;
                var uses = FindUses(File.ReadAllText(path));
                if (uses.Count == 0 || unused.Remove(name) || Exceptions.ContainsKey(name))
                    continue;

                found.AddRange(uses.Select(use => $"{name}:{use.Line}: {use.Text}"));
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(files, Is.GreaterThan(5000), $"The source of the game wasn't found in {root}.");
            Assert.That(found, Is.Empty, "Use the functions of SharedHumanoidAppearanceSystem instead:\n" + string.Join('\n', found));
            Assert.That(unused, Is.Empty, "These exceptions aren't needed any more.");
        }
    }

    [TestCase("if (TryComp<HumanoidAppearanceComponent>(Get(uid), out var looks))\n    size = looks.Height;", 2)]
    [TestCase("if (!Resolve(uid, ref looks)) return; }\nvoid A(HumanoidAppearanceComponent? looks = null) => looks!.Width = width;", 2)]
    [TestCase("if (TryComp(uid, out HumanoidAppearanceComponent? looks) && looks.BarkVoice == id)", 1)]
    [TestCase("var size = CompOrNull<HumanoidAppearanceComponent>(uid)?.Height;", 1)]
    [TestCase("var looks = EnsureComp<HumanoidAppearanceComponent>(uid);\nlooks.Height = 1f;", 2)]
    [TestCase("void A(Entity<HumanoidAppearanceComponent> ent)\n{\n    ent.Comp.BarkVoice = bark;", 3)]
    [TestCase("void A(Entity<BodyComponent?, HumanoidAppearanceComponent?> ent)\n{ Use(ent.Comp1.Height); Use(ent.Comp2.Height); }", 2)]
    [TestCase("private EntityQuery<HumanoidAppearanceComponent> _looks;\nvoid A() { if (_looks.TryComp(uid, out var it)) Use(it.Height); }", 2)]
    [TestCase("private EntityQuery<HumanoidAppearanceComponent> _looks;\nint A() => _looks.Comp(uid).Height;", 2)]
    [TestCase("var query = EntityQueryEnumerator<ActorComponent, HumanoidAppearanceComponent>();\nwhile (query.MoveNext(out _, out _, out var it))\n    Use(it.Width);", 3)]
    [TestCase("void A(Entity<HumanoidAppearanceComponent> ent)\n{\n    var (uid, looks) = ent;\n    looks.Height = 5;", 4)]
    [TestCase("private HashSet<Entity<HumanoidAppearanceComponent>> _people;\nvoid A() { foreach (var person in _people)\n    Use(person.Comp.Height); }", 3)]
    [TestCase("foreach (var (uid, looks) in _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(place, 5f))\n    Use(looks.Height);", 2)]
    [TestCase("if (TryComp<HumanoidAppearanceComponent>(uid, out var looks) && looks is { Height: 1f })", 1)]
    [TestCase("if (CompOrNull<HumanoidAppearanceComponent>(uid) is { Running: true, Height: 1f })", 1)]
    [TestCase("AddComp(uid, new HumanoidAppearanceComponent { Height = 1f });", 1)]
    [TestCase("if (TryComp<VisualOrganComponent>(limb, out var look))\n    Use(look.Profile.SkinColor);", 2)]
    [TestCase("void A(Entity<VisualOrganComponent> ent) => Use(ent.Comp.Data);", 1)]
    [TestCase("if (TryComp(limb, out VisualOrganMarkingsComponent? worn))\n    Use(worn.Markings);", 2)]
    [TestCase("GetLooks(uid).CustomBaseLayers.Clear();", 1)]
    public void FindsDirectUseTest(string source, int line)
    {
        Assert.That(FindUses(source).Select(use => use.Line), Is.EqualTo(new[] { line }));
    }

    [TestCase("if (HasComp<HumanoidAppearanceComponent>(uid) && TryComp<PersonComponent>(uid, out var person)) Use(person.Height);")]
    [TestCase("if (TryComp<HumanoidAppearanceComponent>(uid, out var looks)) _humanoid.SetSkinColor(uid, profile.SkinColor, humanoid: looks);")]
    [TestCase("void A(Entity<PersonComponent?, HumanoidAppearanceComponent?> ent) => Use(ent.Comp1.Height);")]
    [TestCase("void A(HumanoidAppearanceComponent looks) { } // looks.Height")]
    [TestCase("/* not used\nvoid A(HumanoidAppearanceComponent looks) => Use(looks.Height);\n*/")]
    [TestCase("foreach (var person in _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(place, 5f)) Use(person.Owner, profile.Height);")]
    [TestCase("if (TryComp<HumanoidAppearanceComponent>(uid, out var looks)) Use(looks, profile.Height);")]
    [TestCase("if (_humanoid.TryGetTraits(uid, out var traits)) Use(traits.Age);")]
    public void AllowsHarmlessUseTest(string source)
    {
        Assert.That(FindUses(source), Is.Empty);
    }

    private static List<(int Line, string Text)> FindUses(string source)
    {
        var uses = new SortedDictionary<int, string>();
        if (!Guards.Any(guard => source.Contains(guard.Component)) && !TellingFields.Any(source.Contains))
            return [];

        // Without comments, and with the same number of lines.
        source = Comment.Replace(source, comment => new string('\n', comment.Value.Count(letter => letter == '\n')));
        // Long and short names of the types look the same from here on.
        source = source.Replace("Content.Shared.Humanoid.Markings.", "").Replace("Content.Shared.Humanoid.", "");

        Add(Telling);

        foreach (var guard in Guards.Where(guard => source.Contains(guard.Component)))
        {
            Add(guard.Direct);
            Add(guard.Pattern);

            var names = guard.Names.SelectMany(NamesOf).ToHashSet();
            foreach (var query in NamesOf(guard.QueryName))
            {
                var get = Regex.Escape(query);
                Add(new Regex($@"\b{get}\.(?:Comp|CompOrNull|GetComponent|Get)\({Inside}\)\s*[?!]?\.\s*(?:Comp\.)?{guard.FieldPattern}"));
                names.UnionWith(NamesOf(new Regex($@"\b{get}\.\w+\({Inside}\bout\s+(?:var|\w+\??)\s+(?<name>\w+)")));
            }

            foreach (Match loop in guard.LoopName.Matches(source))
            {
                // MoveNext may give the entity first.
                var position = guard.PlaceOf(loop.Groups["types"].Value);
                var types = loop.Groups["types"].Value.Split(',').Length;
                var moves = new Regex($@"\b{loop.Groups["name"].Value}\.MoveNext\((?<args>[^()]*)\)");
                foreach (Match move in moves.Matches(source))
                {
                    var args = move.Groups["args"].Value.Split(',');
                    if (args.Length == types || args.Length == types + 1) // Otherwise it's another query with the same name.
                        names.Add(args[position + args.Length - types].Trim().Split(' ')[^1]);
                }
            }

            var entities = guard.EntityName.Matches(source).Where(match => !match.Groups["types"].Value.Contains(','))
                .Select(match => match.Groups["name"].Value).ToHashSet();
            var lists = NamesOf(guard.ListName).ToHashSet();
            foreach (Match loop in guard.Loop.Matches(source))
            {
                var list = loop.Groups["list"].Value;
                if (!list.Contains($"<{guard.Component}>") && !lists.Contains(list))
                    continue;

                if (loop.Groups["comp"].Success)
                    names.Add(loop.Groups["comp"].Value);
                else
                    AddNamed([loop.Groups["entity"].Value], $@"\.Comp\.\s*{guard.FieldPattern}");
            }

            foreach (Match pair in Pair.Matches(source))
            {
                if (entities.Contains(pair.Groups["entity"].Value))
                    names.Add(pair.Groups["name"].Value);
            }

            names.Remove("_");
            AddNamed(names, $@"\s*(?:[?!]?\.\s*{guard.FieldPattern}|is\s+(?:not\s+)?{guard.BracesPattern})");

            foreach (Match entity in guard.EntityName.Matches(source))
            {
                var types = entity.Groups["types"].Value;
                var comp = types.Contains(',') ? $"Comp{guard.PlaceOf(types) + 1}" : "Comp";
                AddNamed([entity.Groups["name"].Value], $@"\??\.(?:Value\.)?{comp}\s*[?!]?\.\s*{guard.FieldPattern}");
            }
        }

        return uses.Select(use => (use.Key, use.Value)).ToList();

        IEnumerable<string> NamesOf(Regex regex) => regex.Matches(source).Select(match => match.Groups["name"].Value).Distinct().ToList();

        void AddNamed(IEnumerable<string> named, string use)
        {
            foreach (var name in named)
                Add(new Regex($@"(?<![\w.]){Regex.Escape(name)}{use}"));
        }

        void Add(Regex regex)
        {
            foreach (Match match in regex.Matches(source))
            {
                var end = match.Index + match.Length;
                var line = source.AsSpan(0, end).Count('\n') + 1;
                uses.TryAdd(line, source.Split('\n')[line - 1].Trim());
            }
        }
    }

    /// <summary>
    /// The searches for one component.
    /// </summary>
    private sealed class Guard(string component, IEnumerable<string> fields)
    {
        public readonly string Component = component;
        public readonly string FieldPattern = Field(fields);
        public readonly string BracesPattern = Braces(fields);

        /// <summary>
        /// Ways to give the component a name.
        /// </summary>
        public readonly Regex[] Names =
        [
            new($@"\b{component}>\s*\({Inside}\bout\s+(?:var|{component}\??)\s+(?<name>\w+)", RegexOptions.Compiled),
            new($@"\b{component}\??\s+(?<name>\w+)", RegexOptions.Compiled),
            new($@"\b(?<name>\w+)\s*=\s*[\w.]*<{component}>\s*\(", RegexOptions.Compiled),
        ];

        public readonly Regex Direct = new($@"<{component}>\s*\({Inside}\)\s*[?!]?\.\s*{Field(fields)}", RegexOptions.Compiled);
        public readonly Regex EntityName = new($@"\bEntity<(?<types>[^<>]*\b{component}\b[^<>]*)>\??\s+(?<name>\w+)", RegexOptions.Compiled);
        public readonly Regex QueryName = new($@"\bEntityQuery<{component}>\??\s+(?<name>\w+)|(?<name>\w+)\s*=\s*[\w.]*GetEntityQuery<{component}>", RegexOptions.Compiled);
        public readonly Regex LoopName = new($@"\b(?<name>\w+)\s*=\s*[\w.]*EntityQueryEnumerator<(?<types>[^<>]*\b{component}\b[^<>]*)>", RegexOptions.Compiled);
        public readonly Regex ListName = new($@"<Entity<{component}>>\??\s+(?<name>\w+)", RegexOptions.Compiled);
        public readonly Regex Loop = new(
            $@"\bforeach\s*\(\s*(?:var|Entity<\w+>)\s*(?:\(\s*\w+\s*,\s*(?<comp>\w+)\s*\)|(?<entity>\w+))\s+in\s+(?<list>{Inside})\s*\)", RegexOptions.Compiled);

        /// <summary>
        /// The inside of a pattern or of a new component: { Sex: Sex.Male } or { Sex = Sex.Male }.
        /// </summary>
        private static string Braces(IEnumerable<string> fields) => $@"\{{(?:[^{{}};]*[\s,])?{Field(fields)}\s*(?::|=(?!=))";

        public readonly Regex Pattern = new(
            $@"<{component}>\s*\({Inside}\)\s*is\s+(?:not\s+)?{Braces(fields)}|\b{component}\s*(?:\(\s*\))?\s*{Braces(fields)}", RegexOptions.Compiled);

        public int PlaceOf(string types)
        {
            return Array.FindIndex(types.Split(','), type => type.Trim().TrimEnd('?').EndsWith(Component));
        }

        private static string Field(IEnumerable<string> fields) => $@"(?:{string.Join('|', fields)})\b(?!\s*\()";
    }
}
