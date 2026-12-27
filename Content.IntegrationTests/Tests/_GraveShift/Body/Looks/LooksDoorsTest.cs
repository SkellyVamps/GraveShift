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
/// <item>the fields in <see cref="TellingFields"/>, whatever they are used on;</item>
/// <item>a new MarkingSet, and changes to a name that the same file declares as MarkingSet.</item>
/// </list>
/// It misses a component that came in another way, for example from a field or function in another file. Of those it only knows the forms
/// that a changeling stores. It can wrongly report a file that uses one name for the component in one
/// place and for something else in another. Then choose another name.
/// </remarks>
[TestFixture]
public sealed class LooksDoorsTest
{
    private const string Looks = nameof(HumanoidAppearanceComponent);

    /// <summary>
    /// The files that own the looks.
    /// </summary>
    private static readonly string[] Owners =
    [
        "Content.Shared/Humanoid/",
        "Content.Server/Humanoid/",
        "Content.Client/Humanoid/",
        "Content.Shared/_GraveShift/Humanoid/",
        "Content.Shared/_Shitmed/Body/Part/BodyPartAppearanceComponent.cs",
        "Content.Shared/_Shitmed/Body/Systems/SharedBodySystem.PartAppearance.cs",
    ];

    /// <summary>
    /// Files that may do it, and why. Paths from the root of the repository.
    /// </summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        ["Content.Goobstation.UIKit/UserInterface/Humanoid/MarkingGridPicker.xaml.cs"] =
            "The marking window of the character editor. It edits a set of its own that belongs to nobody yet.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/CharacterLooks.cs"] = "Reads the looks for the tests of saved characters.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/Looks/LooksAccess.cs"] = "Reads the looks for the tests of looks.",
        ["Content.IntegrationTests/Tests/_GraveShift/Body/Looks/LooksDoorsTest.cs"] = "Holds the examples below.",
        ["Content.IntegrationTests/Tests/_GraveShift/Speech/EmoteVoiceTest.cs"] = "Checks what is stored.",
        ["Content.IntegrationTests/Tests/_GraveShift/Speech/EmoteVoiceChangelingTest.cs"] = "Checks what is stored.",
    };

    /// <summary>
    /// Fields whose names nothing else uses, so they are found without knowing what they are used on.
    /// </summary>
    private static readonly string[] TellingFields =
    [
        nameof(HumanoidAppearanceComponent.MarkingSet),
        nameof(HumanoidAppearanceComponent.ClientOldMarkings),
        nameof(HumanoidAppearanceComponent.CustomBaseLayers),
        nameof(HumanoidAppearanceComponent.PermanentlyHidden),
        nameof(HumanoidAppearanceComponent.HideLayersOnEquip),
        nameof(HumanoidAppearanceComponent.MarkingsDisplacement),
        nameof(HumanoidAppearanceComponent.CachedHairColor),
        nameof(HumanoidAppearanceComponent.CachedFacialHairColor),
        nameof(HumanoidAppearanceComponent.ProfileLoaded),
    ];

    /// <summary>
    /// What stands between the brackets of a call, up to three brackets deep, so that a match never leaves the call.
    /// </summary>
    private const string Inside = @"(?:[^()]|\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))*?";

    private static readonly string Field = "(?:" + string.Join('|', typeof(HumanoidAppearanceComponent)
        .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(member => member is FieldInfo or PropertyInfo)
        .Select(member => member.Name)) + @")\b(?!\s*\()";

    private static readonly Regex Comment = new(@"//[^\n]*|/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>
    /// Ways to give the component a name.
    /// </summary>
    private static readonly Regex[] Names =
    [
        new($@"\b{Looks}>\s*\({Inside}\bout\s+(?:var|{Looks}\??)\s+(?<name>\w+)", RegexOptions.Compiled),
        new($@"\b{Looks}\??\s+(?<name>\w+)", RegexOptions.Compiled),
        new($@"\b(?<name>\w+)\s*=\s*[\w.]*<{Looks}>\s*\(", RegexOptions.Compiled),
    ];

    private static readonly Regex Direct = new($@"<{Looks}>\s*\({Inside}\)\s*[?!]?\.\s*{Field}", RegexOptions.Compiled);
    private static readonly Regex EntityName = new($@"\bEntity<(?<types>[^<>]*\b{Looks}\b[^<>]*)>\??\s+(?<name>\w+)", RegexOptions.Compiled);
    private static readonly Regex QueryName = new($@"\bEntityQuery<{Looks}>\??\s+(?<name>\w+)|(?<name>\w+)\s*=\s*[\w.]*GetEntityQuery<{Looks}>", RegexOptions.Compiled);
    private static readonly Regex LoopName = new($@"\b(?<name>\w+)\s*=\s*[\w.]*EntityQueryEnumerator<(?<types>[^<>]*\b{Looks}\b[^<>]*)>", RegexOptions.Compiled);
    private static readonly Regex Pair = new(@"\bvar\s*\(\s*\w+\s*,\s*(?<name>\w+)\s*\)\s*=\s*(?<entity>\w+)\s*;", RegexOptions.Compiled);
    private static readonly Regex ListName = new($@"<Entity<{Looks}>>\??\s+(?<name>\w+)", RegexOptions.Compiled);
    private static readonly Regex Loop = new(
        $@"\bforeach\s*\(\s*(?:var|Entity<\w+>)\s*(?:\(\s*\w+\s*,\s*(?<comp>\w+)\s*\)|(?<entity>\w+))\s+in\s+(?<list>{Inside})\s*\)", RegexOptions.Compiled);

    /// <summary>
    /// The inside of a pattern or of a new component: { Sex: Sex.Male } or { Sex = Sex.Male }.
    /// </summary>
    private static readonly string Braces = $@"\{{(?:[^{{}};]*[\s,])?{Field}\s*(?::|=(?!=))";

    private static readonly Regex Pattern = new(
        $@"<{Looks}>\s*\({Inside}\)\s*is\s+(?:not\s+)?{Braces}|\b{Looks}\s*(?:\(\s*\))?\s*{Braces}", RegexOptions.Compiled);

    /// <summary>
    /// The looks that a changeling stored. The Appearance of a character profile has none of these fields.
    /// </summary>
    private static readonly Regex Stored = new(@"\.Appearance\s*[?!]?\.\s*(?:Species|Sex|Gender|Age|Height|Width|EmoteVoice|BarkVoice)\b", RegexOptions.Compiled);

    private static readonly Regex Telling = new($@"[\w)\]?!]\.\s*(?:{string.Join('|', TellingFields)})\b(?!\s*\()", RegexOptions.Compiled);
    private static readonly Regex NewSet = new(@"\bnew\s+MarkingSet\b|\bMarkingSet\??\s+\w+\s*=\s*new\b", RegexOptions.Compiled);
    private static readonly Regex SetName = new(@"\bMarkingSet\??\s+(?<name>\w+)", RegexOptions.Compiled);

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

    [TestCase("if (TryComp<HumanoidAppearanceComponent>(Get(uid), out var looks))\n    age = looks.Age;", 2)]
    [TestCase("if (!Resolve(uid, ref looks)) return; }\nvoid A(HumanoidAppearanceComponent? looks = null) => looks!.Sex = sex;", 2)]
    [TestCase("if (TryComp(uid, out HumanoidAppearanceComponent? looks) && looks.Species == id)", 1)]
    [TestCase("var sex = CompOrNull<HumanoidAppearanceComponent>(uid)?.Sex;", 1)]
    [TestCase("var looks = EnsureComp<HumanoidAppearanceComponent>(uid);\nlooks.EyeColor = color;", 2)]
    [TestCase("void A(Entity<HumanoidAppearanceComponent> ent)\n{\n    ent.Comp.Gender = gender;", 3)]
    [TestCase("void A(Entity<BodyComponent?, HumanoidAppearanceComponent?> ent)\n{ Use(ent.Comp1.Age); Use(ent.Comp2.Age); }", 2)]
    [TestCase("private EntityQuery<HumanoidAppearanceComponent> _looks;\nvoid A() { if (_looks.TryComp(uid, out var it)) Use(it.Height); }", 2)]
    [TestCase("private EntityQuery<HumanoidAppearanceComponent> _looks;\nint A() => _looks.Comp(uid).Age;", 2)]
    [TestCase("var query = EntityQueryEnumerator<ActorComponent, HumanoidAppearanceComponent>();\nwhile (query.MoveNext(out _, out _, out var it))\n    Use(it.SkinColor);", 3)]
    [TestCase("void A(Entity<HumanoidAppearanceComponent> ent)\n{\n    var (uid, looks) = ent;\n    looks.Age = 5;", 4)]
    [TestCase("private HashSet<Entity<HumanoidAppearanceComponent>> _people;\nvoid A() { foreach (var person in _people)\n    Use(person.Comp.Sex); }", 3)]
    [TestCase("foreach (var (uid, looks) in _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(place, 5f))\n    Use(looks.Sex);", 2)]
    [TestCase("if (TryComp<HumanoidAppearanceComponent>(uid, out var looks) && looks is { Sex: Sex.Male })", 1)]
    [TestCase("if (CompOrNull<HumanoidAppearanceComponent>(uid) is { Running: true, Sex: Sex.Male })", 1)]
    [TestCase("AddComp(uid, new HumanoidAppearanceComponent { Species = id });", 1)]
    [TestCase("var species = data.Appearance.Species;", 1)]
    [TestCase("GetLooks(uid).MarkingSet.Clear();", 1)]
    [TestCase("var set = new MarkingSet();", 1)]
    [TestCase("var set = new Content.Shared.Humanoid.Markings.MarkingSet();", 1)]
    [TestCase("void A(MarkingSet set)\n{\n    set.AddBack(category, marking);", 3)]
    public void FindsDirectUseTest(string source, int line)
    {
        Assert.That(FindUses(source).Select(use => use.Line), Is.EqualTo(new[] { line }));
    }

    [TestCase("if (HasComp<HumanoidAppearanceComponent>(uid) && TryComp<PersonComponent>(uid, out var person)) Use(person.Age);")]
    [TestCase("if (TryComp<HumanoidAppearanceComponent>(uid, out var looks)) _humanoid.SetSkinColor(uid, profile.SkinColor, humanoid: looks);")]
    [TestCase("void A(Entity<PersonComponent?, HumanoidAppearanceComponent?> ent) => Use(ent.Comp1.Age);")]
    [TestCase("void A(HumanoidAppearanceComponent looks) { } // looks.Age")]
    [TestCase("/* not used\nvoid A(HumanoidAppearanceComponent looks) => Use(looks.Age);\n*/")]
    [TestCase("foreach (var person in _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(place, 5f)) Use(person.Owner, profile.Age);")]
    [TestCase("if (TryComp<HumanoidAppearanceComponent>(uid, out var looks)) Use(looks, profile.Appearance.SkinColor);")]
    [TestCase("void A(MarkingSet set) => Use(set.GetForwardEnumerator().ToList());")]
    [TestCase("if (_humanoid.TryGetTraits(uid, out var traits)) Use(traits.Age);")]
    public void AllowsHarmlessUseTest(string source)
    {
        Assert.That(FindUses(source), Is.Empty);
    }

    private static List<(int Line, string Text)> FindUses(string source)
    {
        var uses = new SortedDictionary<int, string>();
        if (!source.Contains(Looks) && !source.Contains(".Appearance") && !TellingFields.Any(source.Contains))
            return [];

        // Without comments, and with the same number of lines.
        source = Comment.Replace(source, comment => new string('\n', comment.Value.Count(letter => letter == '\n')));
        // Long and short names of the types look the same from here on.
        source = source.Replace("Content.Shared.Humanoid.Markings.", "").Replace("Content.Shared.Humanoid.", "");

        Add(Telling);
        Add(Stored);
        Add(NewSet);
        AddNamed(NamesOf(SetName), @"\s*[?!]?\.\s*(?:Add|Remove|Replace|Clear|Ensure|Shift)\w*\s*\(");

        if (source.Contains(Looks))
        {
            Add(Direct);
            Add(Pattern);

            var names = Names.SelectMany(NamesOf).ToHashSet();
            foreach (var query in NamesOf(QueryName))
            {
                var get = Regex.Escape(query);
                Add(new Regex($@"\b{get}\.(?:Comp|CompOrNull|GetComponent|Get)\({Inside}\)\s*[?!]?\.\s*(?:Comp\.)?{Field}"));
                names.UnionWith(NamesOf(new Regex($@"\b{get}\.\w+\({Inside}\bout\s+(?:var|\w+\??)\s+(?<name>\w+)")));
            }

            foreach (Match loop in LoopName.Matches(source))
            {
                // MoveNext may give the entity first.
                var position = PlaceOf(loop.Groups["types"].Value);
                var types = loop.Groups["types"].Value.Split(',').Length;
                var moves = new Regex($@"\b{loop.Groups["name"].Value}\.MoveNext\((?<args>[^()]*)\)");
                foreach (Match move in moves.Matches(source))
                {
                    var args = move.Groups["args"].Value.Split(',');
                    if (args.Length == types || args.Length == types + 1) // Otherwise it's another query with the same name.
                        names.Add(args[position + args.Length - types].Trim().Split(' ')[^1]);
                }
            }

            var entities = EntityName.Matches(source).Where(match => !match.Groups["types"].Value.Contains(','))
                .Select(match => match.Groups["name"].Value).ToHashSet();
            var lists = NamesOf(ListName).ToHashSet();
            foreach (Match loop in Loop.Matches(source))
            {
                var list = loop.Groups["list"].Value;
                if (!list.Contains($"<{Looks}>") && !lists.Contains(list))
                    continue;

                if (loop.Groups["comp"].Success)
                    names.Add(loop.Groups["comp"].Value);
                else
                    AddNamed([loop.Groups["entity"].Value], $@"\.Comp\.\s*{Field}");
            }

            foreach (Match pair in Pair.Matches(source))
            {
                if (entities.Contains(pair.Groups["entity"].Value))
                    names.Add(pair.Groups["name"].Value);
            }

            names.Remove("_");
            AddNamed(names, $@"\s*(?:[?!]?\.\s*{Field}|is\s+(?:not\s+)?{Braces})");

            foreach (Match entity in EntityName.Matches(source))
            {
                var types = entity.Groups["types"].Value;
                var comp = types.Contains(',') ? $"Comp{PlaceOf(types) + 1}" : "Comp";
                AddNamed([entity.Groups["name"].Value], $@"\??\.(?:Value\.)?{comp}\s*[?!]?\.\s*{Field}");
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

    private static int PlaceOf(string types)
    {
        return Array.FindIndex(types.Split(','), type => type.Trim().TrimEnd('?').EndsWith(Looks));
    }
}
