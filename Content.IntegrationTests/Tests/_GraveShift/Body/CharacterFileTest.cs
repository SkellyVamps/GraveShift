// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Characters in files: ours from before official's form of looks and since, and those of official servers.
/// </summary>
[TestOf(typeof(HumanoidProfileExportV1))]
[TestOf(typeof(HumanoidProfileExportV2))]
public sealed class CharacterFileTest : GameTest
{
    private static readonly ProtoId<MarkingPrototype> Hair = "HumanHairAfro";
    private static readonly ProtoId<MarkingPrototype> Beard = "HumanFacialHairFullbeard";
    private static readonly ProtoId<SpeciesPrototype> Dwarf = "Dwarf";
    private const string Marking = "TattooHiveChest";

    private const string OldFile = "old-character-export.yml";
    private const string Eyes = "#1020C0FF";
    private const string Skin = "#C09070FF";
    private const string Red = "#C01020FF";
    private const string Green = "#10C020FF";
    private const string Blue = "#2030D080";

    /// <summary>
    /// As an official server writes it: without size, bark and the voices that are ours. {0} is the version, {1} the looks.
    /// </summary>
    private const string OfficialFile = """
        version: {0}
        forkId: wizards
        profile:
          _jobPriorities:
            Captain: High
            Passenger: Low
          _antagPreferences:
          - Traitor
          _traitPreferences: []
          _loadouts: {{}}
          name: Urist McFile
          flavorText: Hello
          species: Dwarf
          age: 42
          sex: Female
          gender: Epicene
          spawnPriority: Arrivals
          preferenceUnavailable: StayInLobby
          appearance:
            eyeColor: '#1020C0FF'
            skinColor: '#C09070FF'
        {1}
        """;

    private static readonly string OldLooksOfOfficial = $"""
            hair: {Hair}
            hairColor: '{Red}'
            facialHair: {Beard}
            facialHairColor: '{Green}'
            markings:
            - markingId: {Marking}
              markingColor:
              - '{Blue}'
              visible: True
        """;

    // The organ and the layer of the last marking are wrong on purpose.
    private static readonly string NewLooksOfOfficial = $"""
            markings:
              Head:
                Hair:
                - markingId: {Hair}
                  markingColor: ['{Red}']
                FacialHair:
                - markingId: {Beard}
                  markingColor: ['{Green}']
              ArmLeft:
                TailOverlay:
                - markingId: {Marking}
                  markingColor: ['{Blue}']
        """;

    [SidedDependency(Side.Server)] private readonly SharedHumanoidAppearanceSystem _humanoids = default!;
    [SidedDependency(Side.Client)] private readonly SharedHumanoidAppearanceSystem _clientHumanoids = default!;
    [SidedDependency(Side.Client)] private readonly IPlayerManager _clientPlayers = default!;
    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly ISerializationManager _serialization = default!;
    [SidedDependency(Side.Server)] private readonly IDependencyCollection _dependencies = default!;
    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;

    private MarkingCatalog Catalog => new(_markings);

    // The server's thread does the work, the asserts are on the thread of the test. See SavedCharacterTest.
    private async Task<T> Read<T>(Func<T> get)
    {
        var result = default(T)!;
        await Server.WaitPost(() => result = get());
        return result;
    }

    private HumanoidCharacterProfile Import(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return _humanoids.FromStream(stream, ServerSession!);
    }

    private HumanoidCharacterProfile MakePlayed(HumanoidCharacterProfile character)
    {
        var played = new HumanoidCharacterProfile(character);
        played.EnsureValid(ServerSession!, _dependencies);
        return played;
    }

    private static MappingDataNode Parse(string text)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(text));
        return (MappingDataNode) stream.Documents[0].RootNode.ToDataNode();
    }

    /// <summary>
    /// A character as the version before wrote it into a file.
    /// </summary>
    private MappingDataNode WriteOld(HumanoidCharacterProfile character)
    {
        var looks = _markings.Looks.ConvertBack(character.Appearance);
        var file = (MappingDataNode) _serialization.WriteValue(new HumanoidProfileExportV2 { ForkId = "", Version = 1, Profile = character }, alwaysWrite: true, notNullableOverride: true);
        file.Get<MappingDataNode>("profile")["appearance"] = new MappingDataNode
        {
            { "skinColor", looks.Skin.ToHex() },
            { "eyeColor", looks.Eyes.ToHex() },
            { "hair", looks.Hair },
            { "hairColor", looks.HairColor.ToHex() },
            { "facialHair", looks.Beard },
            { "facialHairColor", looks.BeardColor.ToHex() },
            {
                "markings", new SequenceDataNode(looks.Markings.Select(DataNode (marking) => new MappingDataNode
                {
                    { "markingColor", new SequenceDataNode(marking.MarkingColors.Select(color => color.ToHex()).ToList()) },
                    { "visible", "True" },
                    { "markingId", marking.MarkingId.Id },
                }).ToList())
            },
        };
        return file;
    }

    [Test]
    [Description("A new file is of official's version 2. The old kind has the fields of the recorded old file, so that the other tests write old files right.")]
    public async Task FilesHaveTheirFields()
    {
        var character = await Read(() => Import(RecordedData.Read(OldFile)));
        var (now, old) = await Read(() => (Parse(_humanoids.ToDataNode(character).ToString()), WriteOld(character)));
        var recorded = Parse(RecordedData.Read(OldFile));
        using (Assert.EnterMultipleScope())
        {
            Assert.That((now["version"].ToString(), old["version"].ToString(), recorded["version"].ToString()), Is.EqualTo(("2", "1", "1")));
            foreach (var part in new[] { "profile", "profile/appearance" })
                Assert.That(Keys(old, part), Is.EquivalentTo(Keys(recorded, part)), part);
            Assert.That(Keys(now, "profile"), Is.EquivalentTo(Keys(recorded, "profile")));
            Assert.That(Keys(now, "profile/appearance"), Is.EquivalentTo(new[] { "eyeColor", "skinColor", "markings" }));
        }

        static IEnumerable<string> Keys(MappingDataNode file, string path)
        {
            return path.Split('/').Aggregate(file, (node, name) => node.Get<MappingDataNode>(name)).Keys;
        }
    }

    [Test]
    [Description("Before any check, the recorded old file has everything that is written in it.")]
    public async Task OurOldFileIsReadWhole()
    {
        var node = Parse(RecordedData.Read(OldFile));
        var (differences, looks) = await Read(() =>
        {
            var profile = _serialization.Read<HumanoidProfileExportV1>(node, notNullableOverride: true).ToV2().Profile;
            var old = _markings.Looks.ConvertBack(profile.Appearance);
            return (_markings.Looks.CompareWorn(old, profile.Appearance, profile.Species, profile.Sex), old);
        });
        var saved = node.Get<MappingDataNode>("profile").Get<MappingDataNode>("appearance");
        var markings = saved.Get<SequenceDataNode>("markings").Cast<MappingDataNode>()
            .Select(marking => $"{marking["markingId"]}@{string.Join(',', marking.Get<SequenceDataNode>("markingColor").Select(color => color.ToString()))}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(differences, Is.Empty);
            Assert.That((looks.Eyes.ToHex(), looks.Skin.ToHex()), Is.EqualTo((saved["eyeColor"].ToString(), saved["skinColor"].ToString())));
            Assert.That((looks.Hair, looks.Beard), Is.EqualTo((HairStyles.DefaultHairStyle.Id, HairStyles.DefaultFacialHairStyle.Id)));
            Assert.That(looks.Markings.Select(LooksConverter.ToText), Is.EquivalentTo(markings));
        }
    }

    [Test]
    [Description("The sample characters, one of every species and the odd ones, in files as the version before wrote them.")]
    public async Task EveryCharacterFromAnOldFileIsAsBefore()
    {
        var (now, before) = await Read(() =>
        {
            var characters = SampleCharacters.Make(SProtoMan, Catalog);
            return (characters.ToDictionary(character => character.Name, character => Catalog.Describe(Import(WriteOld(character).ToString()), true)),
                characters.ToDictionary(character => character.Name, character => Catalog.Describe(MakePlayed(character), true)));
        });
        SavedCharacterTest.AssertSame(now, before);
    }

    [Test]
    [Description("Made with the random button, saved, loaded, exported and imported again. For every species that can be played.")]
    public async Task ACharacterSurvivesTheWholeWay()
    {
        await using var database = await CharacterDatabase.Create(CharacterDatabase.Sqlite, _cfg, _log, _markings);
        var characters = await Read(() => SProtoMan.EnumeratePrototypes<SpeciesPrototype>()
            .Where(species => species.RoundStart)
            .SelectMany(species => Enumerable.Range(0, 4).Select(i =>
            {
                var character = HumanoidCharacterProfile.RandomWithSpecies(species.ID);
                return MakePlayed(character.WithName($"{species.ID} {i}")
                    .WithCharacterAppearance(character.Appearance.WithRandomMarkings(species.ID, character.Sex))
                    .WithHeight(species.MaxHeight)
                    .WithWidth(species.MinWidth));
            }))
            .ToList());
        var db = database.Open();
        await db.InitPrefsAsync(SavedCharacterTest.User, characters[0]);
        for (var i = 0; i < characters.Count; i++)
            await db.SaveCharacterSlotAsync(SavedCharacterTest.User, characters[i], i);

        var loaded = await SavedCharacterTest.Load(database.Open());
        var (now, before) = await Read(() =>
            (loaded.ToDictionary(entry => entry.Key, entry => Catalog.Describe(Import(_humanoids.ToDataNode(entry.Value).ToString()), true)),
                characters.ToDictionary(character => character.Name, character => Catalog.Describe(character, true))));
        SavedCharacterTest.AssertSame(now, before);
    }

    [Test]
    [Description("Official's files of version 1 and 2. The beard keeps its own colour, which official's reading of old characters loses, and what official doesn't have is as usual.")]
    public async Task FilesOfOfficialServersAreRead([Values(1, 2)] int version)
    {
        var text = string.Format(OfficialFile, version, version == 1 ? OldLooksOfOfficial : NewLooksOfOfficial);
        var species = SProtoMan.Index(Dwarf);
        var (profile, looks) = await Read(() =>
        {
            var imported = Import(text);
            return (imported, LooksConverter.Flatten(imported.Appearance.Markings).Select(LooksConverter.ToText).ToList());
        });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(looks, Is.EquivalentTo(new[] { $"{Hair}@{Red}", $"{Beard}@{Green}", $"{Marking}@{Blue}" }));
            Assert.That((profile.Appearance.EyeColor.ToHex(), profile.Appearance.SkinColor.ToHex()), Is.EqualTo((Eyes, Skin)));
            Assert.That((profile.Name, profile.Species, profile.Sex, profile.Age, profile.FlavorText), Is.EqualTo(("Urist McFile", Dwarf, Sex.Female, 42, "Hello")));
            Assert.That(profile.JobPriorities, Has.Count.EqualTo(2));
            Assert.That(profile.AntagPreferences, Has.Count.EqualTo(1));
            Assert.That((profile.Height, profile.Width), Is.EqualTo((species.DefaultHeight, species.DefaultWidth)));
            Assert.That(profile.BarkVoice, Is.EqualTo(SharedHumanoidAppearanceSystem.DefaultBarkVoice));
            Assert.That(profile.Voice, Is.EqualTo(species.DefaultSoundsBySex[(int) Sex.Female]));
            Assert.That((profile.CharacterVoice.IsNeutral, profile.SpeciesVoiceEffect), Is.EqualTo((true, false)));
        }
    }

    [Test]
    [Description("A species this server doesn't have becomes a human, in files of both versions, and the rest of the character stays.")]
    public async Task AnUnknownSpeciesBecomesHuman([Values(1, 2)] int version)
    {
        var text = string.Format(OfficialFile, version, version == 1 ? OldLooksOfOfficial : NewLooksOfOfficial)
            .Replace("species: Dwarf", "species: SpeciesFromAnotherServer");
        Assert.That(text, Does.Contain("SpeciesFromAnotherServer"));
        var profile = await Read(() => Import(text));
        Assert.That((profile.Name, profile.Species, profile.Age), Is.EqualTo(("Urist McFile", HumanoidCharacterProfile.DefaultSpecies, 42)));
    }

    [Test]
    [Description("The client does the reading in the game.")]
    public async Task TheClientReadsFiles()
    {
        var texts = new[] { string.Format(OfficialFile, 1, OldLooksOfOfficial), string.Format(OfficialFile, 2, NewLooksOfOfficial), RecordedData.Read(OldFile) };
        var expected = await Read(() => texts.Select(text => Describe(Import(text))).ToList());
        var found = new List<string>();
        await Client.WaitPost(() =>
        {
            foreach (var text in texts)
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
                var profile = _clientHumanoids.FromStream(stream, _clientPlayers.LocalSession!);
                using var again = new MemoryStream(Encoding.UTF8.GetBytes(_clientHumanoids.ToDataNode(profile).ToString()));
                found.Add(Describe(_clientHumanoids.FromStream(again, _clientPlayers.LocalSession!)));
            }
        });
        Assert.That(found, Is.EqualTo(expected));

        static string Describe(HumanoidCharacterProfile profile)
        {
            return $"{profile.Name} {profile.Species} {profile.Height} {profile.Voice} {string.Join(' ', LooksConverter.Flatten(profile.Appearance.Markings).Select(LooksConverter.ToText))}";
        }
    }

    private static IEnumerable<TestCaseData> BrokenFiles()
    {
        var official = string.Format(OfficialFile, 2, NewLooksOfOfficial);
        yield return Case("empty", "");
        yield return Case("no YAML", "\0\u0001 }{ : [");
        yield return Case("only a text", "hello");
        yield return Case("a list", "- 1\n- 2");
        yield return Case("no character", "version: 2\nmap: {}");
        yield return Case("an empty character", "version: 2\nprofile: null");
        yield return Case("a character that is a list", "version: 1\nprofile: []");
        yield return Case("a later version", official.Replace("version: 2", "version: 3"));
        yield return Case("a wrong version", official.Replace("version: 2", "version: [1]"));
        yield return Case("no such sex", official.Replace("sex: Female", "sex: Nonsense"));
        yield return Case("broken colour", official.Replace(Green, "nonsense"));
        yield return Case("looks that are a text", official[..official.IndexOf("  appearance:", StringComparison.Ordinal)] + "  appearance: none");
        yield return Case("old markings in version 2", string.Format(OfficialFile, 2, OldLooksOfOfficial));
        yield return Case("new markings in version 1", string.Format(OfficialFile, 1, NewLooksOfOfficial));
        yield return Case("broken text", official.Replace("flavorText: Hello", "flavorText: '[bold'"));
        yield return Case("a list in itself", "version: 2\nprofile: &a [*a]");
        yield return Case("a character in itself", "version: 2\nprofile: &a\n  appearance: *a");
        yield return Case("lists in lists", "version: 2\nprofile: " + new string('[', 100000));
        yield return Case("a billion entries",
            "a: &a [1,1,1,1,1,1,1,1,1,1]\n" + string.Concat(Enumerable.Range('b', 9).Select(name => $"{(char) name}: &{(char) name} [{string.Join(',', Enumerable.Repeat($"*{(char) (name - 1)}", 10))}]\n")) + official);

        static TestCaseData Case(string name, string text) => new TestCaseData(text).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(BrokenFiles))]
    [Description("The character editor catches the error and keeps the character it has.")]
    public async Task ABrokenFileIsRefused(string text)
    {
        Assert.That(await Read(() =>
        {
            try
            {
                Import(text);
                return null;
            }
            catch (Exception e)
            {
                return e;
            }
        }), Is.Not.Null);
    }

    [Test]
    [Description("Files that were cut off or have letters changed are refused, or give a character that passes all checks.")]
    public async Task ADamagedFileDoesNoHarm()
    {
        var (faults, read) = await Read(() =>
        {
            var random = new System.Random(8);
            var result = new List<string>();
            var good = 0;
            foreach (var text in new[] { RecordedData.Read(OldFile), string.Format(OfficialFile, 1, OldLooksOfOfficial), string.Format(OfficialFile, 2, NewLooksOfOfficial) })
            {
                for (var i = 0; i < 300; i++)
                {
                    var damaged = new StringBuilder(i % 3 == 0 ? text[..random.Next(text.Length)] : text);
                    for (var j = i % 3 == 0 ? 0 : random.Next(1, 4); j > 0; j--)
                        damaged[random.Next(damaged.Length)] = "0-:[]{}&*'\n aZ#@"[random.Next(16)];

                    HumanoidCharacterProfile profile;
                    try
                    {
                        profile = Import(damaged.ToString());
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    good++;
                    if (Catalog.Describe(profile, true) != Catalog.Describe(MakePlayed(profile), true))
                        result.Add($"A second check changes the character of\n{damaged}");
                }
            }

            return (result, good);
        });
        Assert.That(faults, Is.Empty);
        Assert.That(read, Is.GreaterThan(50), "Hardly any damaged file is read.");
    }

    [Test]
    [Description("What is no number passes every comparison with the limits.")]
    public async Task ASizeThatIsNoNumberIsNotTaken()
    {
        var text = string.Format(OfficialFile, 2, NewLooksOfOfficial).Replace("  age: 42", "  age: 42\n  height: NaN\n  width: 5000");
        var species = SProtoMan.Index(Dwarf);
        var profile = await Read(() => Import(text));
        Assert.That((profile.Height, profile.Width), Is.EqualTo((species.DefaultHeight, species.MaxWidth)));
    }
}
