// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Actions;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Compares every creature that has a body, right after it spawned, with the recorded file BodyLayouts.txt: limbs in
/// order, slots, organs, hands and legs. Compares what every organ does to a human who gets it with OrganEffects.txt.
/// </summary>
/// <remarks>
/// A wanted change is recorded by running these tests once with the environment variable
/// GRAVESHIFT_UPDATE_BODY_LAYOUTS set to 1. They write the files next to this source file. Look at the difference in git
/// before you commit it.
/// </remarks>
[TestOf(typeof(SharedBodySystem))]
public sealed class BodyLayoutRecordTest : GameTest
{
    private const string UpdateVariable = "GRAVESHIFT_UPDATE_BODY_LAYOUTS";
    private const string MobStart = "MOB ";
    private const string BodyStart = "BODY ";
    private const string OrganStart = "ORGAN ";
    private const string SlotStart = "SLOT ";
    private const string Human = "MobHuman";

    // What these leave behind or break when they are taken out today looks like a fault and isn't checked.
    private static readonly HashSet<string> UncleanOrgans =
    [
        "OrganDubiousAA", // takes the access reader with it
        "OrganDubiousArtifact", // leaves its action
        "OrganDubiousHealth", // takes the own healing with it
        "OrganMagicSlaughterHeart", // leaves an action and takes speech with it
        "OrganSlaughterHeart", // leaves an action
        "UpgradedCyberneticLungs", // leaves a component that goes later
    ];

    [SidedDependency(Side.Server)] private readonly SharedBodySystem _body = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = default!;

    private readonly record struct Entry(string Id, string Group, string Text);

    [Test]
    public async Task EveryBodyIsAsRecorded()
    {
        var map = await Pair.CreateTestMap();
        var creatures = new List<Entry>();
        await Server.WaitPost(() =>
        {
            foreach (var (prototype, _) in Pair.GetPrototypesWithComponent<BodyComponent>())
            {
                var uid = SEntMan.SpawnAtPosition(prototype.ID, map.GridCoords);
                creatures.Add(new Entry(prototype.ID, BodyLayoutAccess.BodyName(SEntMan, uid), Describe(uid)));
                SEntMan.DeleteEntity(uid);
            }
        });

        await Compare(creatures,
            "BodyLayouts.txt",
            BodyStart,
            MobStart,
            "# Every creature with a body as it is right after spawning. Written by BodyLayoutRecordTest, see there.\n"
            + "# Limbs are in the order in which the game lists them.\n");
    }

    [Test]
    [Description("""
        Brains are not here, OrganTest has them. Today a new brain that was never in a body doesn't help someone who
        lost the own one, which looks like a fault.
        """)]
    public async Task EveryOrganDoesWhatIsRecorded()
    {
        var map = await Pair.CreateTestMap();
        var organs = new List<Entry>();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (prototype, _) in Pair.GetPrototypesWithComponent<SurgicalOrganComponent>())
            {
                var organ = SEntMan.SpawnAtPosition(prototype.ID, map.GridCoords);
                if (SEntMan.HasComponent<BrainComponent>(organ))
                {
                    SEntMan.DeleteEntity(organ);
                    continue;
                }

                var body = SEntMan.SpawnAtPosition(Human, map.GridCoords);
                var slot = BodyLayoutAccess.OwnSlot(SEntMan, organ);
                organs.Add(new Entry(prototype.ID, slot, slot == "" ? "  fits nowhere\n" : Effects(body, organ, slot)));
                SEntMan.DeleteEntity(body);
                SEntMan.DeleteEntity(organ);
            }
        }));

        await Compare(organs,
            "OrganEffects.txt",
            SlotStart,
            OrganStart,
            "# What changes on a human who gets an organ in the place of the own one. Written by BodyLayoutRecordTest, see there.\n"
            + "# When the organ is taken out again, all of it has to be undone.\n");
    }

    private string Effects(EntityUid body, EntityUid organ, string slot)
    {
        var limb = _body.GetBodyChildren(body).Select(p => p.Id).FirstOrDefault(p => _body.CanInsertOrgan(p, slot));
        if (limb.IsValid())
        {
            if (BodyLayoutAccess.OrganIn(SEntMan, limb, slot) is { } own)
                Assert.That(_body.RemoveOrgan(own));
        }
        else
        {
            limb = _body.GetBodyChildrenOfType(body, BodyPartType.Chest).Single().Id;
            Assert.That(_body.TryCreateOrganSlot(limb, slot, out _));
        }

        var before = Features(body);
        Assert.That(_body.InsertOrgan(limb, organ, slot), Prototype(organ));
        var inside = Features(body);
        Assert.That(_body.RemoveOrgan(organ), Prototype(organ));
        var after = Features(body);

        if (!UncleanOrgans.Contains(Prototype(organ)!))
        {
            Assert.That(after.Intersect(inside).Except(before), Is.Empty, $"{Prototype(organ)} leaves something behind.");
            Assert.That(before.Except(after), Is.Empty, $"{Prototype(organ)} takes something with it.");
        }

        var text = new StringBuilder();
        Line("gives", inside.Except(before));
        Line("takes away", before.Except(inside));
        return text.Length == 0 ? "  no effect on the body\n" : text.ToString();

        void Line(string name, IEnumerable<string> what)
        {
            var list = string.Join(", ", what.Order(StringComparer.Ordinal));
            if (list != "")
                text.Append($"  {name}: {list}\n");
        }
    }

    /// <summary>
    /// The names of the components and actions that someone has.
    /// </summary>
    private HashSet<string> Features(EntityUid uid)
    {
        return SEntMan.GetComponents(uid)
            .Where(c => c.LifeStage <= ComponentLifeStage.Running)
            .Select(c => SEntMan.ComponentFactory.GetComponentName(c.GetType()))
            .Concat(_actions.GetActions(uid).Select(a => $"{Prototype(a)}"))
            .ToHashSet();
    }

    private static async Task Compare(List<Entry> entries, string file, string groupStart, string entryStart, string header)
    {
        Assert.That(entries, Is.Not.Empty);
        var path = RecordPath(file);
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            await File.WriteAllTextAsync(path, RecordedData.TrimLineEnds(Write(entries, groupStart, entryStart, header)));
            Assert.Pass($"Wrote {path}");
        }

        Assert.That(File.Exists(path), $"{path} is missing.");
        var expected = Read(await File.ReadAllTextAsync(path), entryStart);
        var difference = Difference(expected, entries.ToDictionary(e => e.Id, e => RecordedData.TrimLineEnds(e.Text)));
        Assert.That(difference,
            Is.Empty,
            $"The game differs from {file}. If that is wanted, run this test with {UpdateVariable}=1.");
    }

    /// <summary>
    /// The record is read from the source tree, like the game's resources are.
    /// </summary>
    private static string RecordPath(string file)
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
        {
            var folder = Path.Combine(dir.FullName, "Content.IntegrationTests", "Tests", "_GraveShift", "Body");
            if (Directory.Exists(folder))
                return Path.Combine(folder, file);
        }

        throw new DirectoryNotFoundException("The source tree is not above the test's folder.");
    }

    private string? Prototype(EntityUid uid)
    {
        return SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }

    private static string Kind(BodyPartType type, BodyPartSymmetry symmetry)
    {
        return symmetry == BodyPartSymmetry.None ? $"{type}" : $"{symmetry} {type}";
    }

    private string Describe(EntityUid uid)
    {
        var text = new StringBuilder();
        var hands = _hands.EnumerateHands(uid)
            .Select(h => _hands.TryGetHand(uid, h, out var hand) ? $"{BodyLayoutAccess.HandName(h)} ({hand.Value.Location})" : $"{h} (?)");
        text.Append($"  hands: {string.Join(", ", hands)}\n");
        var (legs, required) = BodyLayoutAccess.Legs(SEntMan, uid);
        text.Append($"  legs: {legs}, needed: {required}\n");

        foreach (var (limb, comp) in _body.GetBodyChildren(uid))
        {
            text.Append($"  {Prototype(limb)}: {Kind(comp.PartType, comp.Symmetry)}");
            if (_body.TryGetParentBodyPart(limb, out var parent, out _))
                text.Append($", on {Prototype(parent.Value)} in \"{_body.GetParentPartAndSlotOrNull(limb)?.Slot}\"");
            text.Append('\n');

            foreach (var slot in BodyLayoutAccess.LimbSlots(comp))
            {
                text.Append($"    limb slot \"{slot.Id}\": {Kind(slot.Type, slot.Symmetry)}\n");
            }

            foreach (var (slot, organ) in BodyLayoutAccess.OrganSlots(SEntMan, limb))
            {
                text.Append($"    organ slot \"{slot}\": {(organ == null ? "empty" : Prototype(organ.Value))}");
                if (organ != null && BodyLayoutAccess.BodyOf(SEntMan, organ.Value) != uid)
                    text.Append(", doesn't know its body");
                text.Append('\n');
            }
        }

        return text.ToString();
    }

    private static string Write(List<Entry> entries, string groupStart, string entryStart, string header)
    {
        var text = new StringBuilder(header);
        foreach (var group in entries.GroupBy(e => e.Group).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            text.Append($"\n{groupStart}{group.Key}\n");
            var same = group.GroupBy(e => e.Text)
                .Select(g => (Ids: g.Select(e => e.Id).Order(StringComparer.Ordinal).ToArray(), Text: g.Key))
                .OrderBy(g => g.Ids[0], StringComparer.Ordinal);
            foreach (var (ids, lines) in same)
            {
                foreach (var id in ids)
                {
                    text.Append($"{entryStart}{id}\n");
                }

                text.Append(lines);
            }
        }

        return text.ToString();
    }

    private static Dictionary<string, string> Read(string text, string entryStart)
    {
        var entries = new Dictionary<string, string>();
        var ids = new List<string>();
        var inText = false;
        // Git may give the file Windows line ends.
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith(entryStart, StringComparison.Ordinal))
            {
                // Those with the same text are listed one after the other above it.
                if (inText)
                    ids.Clear();
                inText = false;
                ids.Add(line[entryStart.Length..]);
                entries.Add(ids[^1], string.Empty);
            }
            else if (line.StartsWith("  ", StringComparison.Ordinal))
            {
                inText = true;
                foreach (var id in ids)
                {
                    entries[id] += line + "\n";
                }
            }
        }

        return entries;
    }

    /// <summary>
    /// Lists what changed, once for all with the same change.
    /// </summary>
    private static string Difference(Dictionary<string, string> expected, Dictionary<string, string> actual)
    {
        var changes = new Dictionary<string, List<string>>();
        foreach (var id in expected.Keys.Union(actual.Keys).Order(StringComparer.Ordinal))
        {
            var was = expected.GetValueOrDefault(id);
            var now = actual.GetValueOrDefault(id);
            if (was == now)
                continue;

            var change = was == null ? "  is not in the record.\n"
                : now == null ? "  is in the record but no longer in the game.\n"
                : Lines(was, now);
            if (!changes.TryGetValue(change, out var ids))
                changes[change] = ids = [];
            ids.Add(id);
        }

        return string.Concat(changes.Select(c => $"\n{string.Join(' ', c.Value)}\n{c.Key}"));
    }

    private static string Lines(string was, string now)
    {
        var a = was.TrimEnd('\n').Split('\n');
        var b = now.TrimEnd('\n').Split('\n');

        // Longest common run of lines, so that one lost limb shows as that limb only.
        var common = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                common[i, j] = a[i] == b[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
            }
        }

        var text = new StringBuilder();
        for (int i = 0, j = 0; i < a.Length || j < b.Length;)
        {
            if (i < a.Length && j < b.Length && a[i] == b[j])
            {
                i++;
                j++;
            }
            else if (j == b.Length || i < a.Length && common[i + 1, j] >= common[i, j + 1])
                text.Append($"  recorded, line {i + 1}: {a[i++].TrimStart()}\n");
            else
                text.Append($"  now, line {j + 1}: {b[j++].TrimStart()}\n");
        }

        return text.ToString();
    }
}
