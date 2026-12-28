// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Puts every marking in the game on somebody who may wear it and compares what the client draws with the files in
/// Records/Markings: the pictures, the layer each one lies on, which colour it takes and its shader.
/// </summary>
[TestOf(typeof(MarkingPrototype))]
public sealed class EveryMarkingTest : LooksTest
{
    private const string Folder = "Markings";
    private const string Human = "Human";
    private const string NotDrawn = "not drawn, or not completely, on anybody who may choose it. Probably a fault, see _NotSeen.txt";

    /// <summary>
    /// So many markings are worn by one creature at once. They don't influence each other.
    /// </summary>
    private const int AtOnce = 50;

    private sealed record Worn(MarkingPrototype Marking, SpeciesPrototype Species, Sex Sex, bool Allowed);

    /// <summary>
    /// Everybody who may wear it, one sex for each species. If nobody may, a human shows it.
    /// </summary>
    private List<Worn> FindWearers(MarkingPrototype marking, List<SpeciesPrototype> species)
    {
        var wearers = species
            .Where(kind => kind.Sexes.Any(sex => Looks.CanChoose(marking, kind.ID, sex)))
            .Select(kind => new Worn(marking, kind, SexFor(marking.ID, kind), true))
            .ToList();
        return wearers.Count > 0 ? wearers : [new Worn(marking, species[0], species[0].Sexes[0], false)];
    }

    private static string ColorName(Color color, Color skin)
    {
        if (color == skin)
            return "skin";
        if (color == HairColor)
            return "hair";
        if (color == BeardColor)
            return "beard";
        if (color == EyeColor)
            return "eyes";
        return color == Color.White ? "white" : Hex(color);
    }

    /// <summary>
    /// The colours a marking starts with, or has to have, next to hair, a beard and eyes of known colours.
    /// </summary>
    private string StartingColors(Worn worn)
    {
        var skin = SkinFor(worn.Species);
        var hair = new Marking("HumanHairAfro", [HairColor]);
        var beard = new Marking("HumanFacialHairAbe", [BeardColor]);
        var colors = Looks.FirstColors(worn.Marking, skin, EyeColor, [hair, beard]);
        var text = "starts with " + string.Join(" ", Shorten(colors.Select(c => ColorName(c, skin))));
        if (!Looks.Kinds(worn.Marking).Contains("forced colours"))
            return text;
        if (!worn.Allowed)
            return $"{text}, forced colours";

        var uid = SpawnCharacter(WithMarkings(BareProfile(worn.Species, worn.Sex), [worn.Marking.ID]));
        // Nobody may have a limb for it. Then it is listed as not drawn, without colours.
        var forced = Looks.Markings(uid).Where(m => m.MarkingId == worn.Marking.ID).SelectMany(m => m.MarkingColors).ToList();
        SEntMan.DeleteEntity(uid);
        return $"{text}, always has {string.Join(" ", Shorten(forced.Select(c => ColorName(c, skin))))}";
    }

    private static IEnumerable<string> Shorten(IEnumerable<string> words)
    {
        var list = words.ToList();
        return list.Distinct().Count() == 1 ? list.Take(1) : list;
    }

    [Test]
    [Description("Every marking in the game is drawn as it was recorded.")]
    public async Task EveryMarkingIsDrawnAsRecorded()
    {
        var colors = new Dictionary<string, string>();
        var wearers = new List<List<Worn>>();
        await Server.WaitPost(() =>
        {
            var species = AllSpecies().Where(HasLooks).OrderByDescending(s => s.ID == Human).ToList();
            wearers = MarkingMan.Markings.Values
                .OrderBy(m => m.ID, StringComparer.Ordinal)
                .Select(m => FindWearers(m, species))
                .ToList();
        });

        // Not everybody has a place for every marking. Those that aren't drawn completely are tried on the next species.
        var drawn = new Dictionary<string, Drawn>();
        while (wearers.Count > 0)
        {
            foreach (var (id, now) in await Wear(wearers.Select(w => w[0]).ToList()))
            {
                if (!drawn.TryGetValue(id, out var before) || now.Seen > before.Seen)
                    drawn[id] = now;
            }

            wearers = wearers.Where(w => w.Count > 1 && !drawn[w[0].Marking.ID].Complete).Select(w => w[1..]).ToList();
        }

        await Server.WaitPost(() =>
        {
            foreach (var (id, item) in drawn)
                colors[id] = StartingColors(item.Worn);
        });

        Assert.Multiple(() =>
        {
            foreach (var category in Enum.GetValues<MarkingCategories>())
            {
                // It is fine when one of these is drawn one day, so they stay in their group.
                var faults = LooksRecord.Rewriting ? [] : FaultsIn(category);
                var page = new List<string>
                {
                    $"How the client draws the markings of the kind {category}. {nameof(LooksRecord)} says how to renew this file.",
                    "The pictures of a marking are listed from the back to the front. \"Colours 2 1\" means that the first of them has the second colour that the player chooses.",
                };
                foreach (var group in drawn.Values.Where(d => d.Worn.Marking.MarkingCategory == category)
                             .GroupBy(d => faults.Contains(d.Worn.Marking.ID) ? NotDrawn : Heading(d, colors[d.Worn.Marking.ID]))
                             .OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    page.Add(string.Empty);
                    page.Add($"== {group.Key}");
                    page.AddRange(group.Select(Line).Order(StringComparer.Ordinal));
                }

                if (page.Count > 2)
                    LooksRecord.Check($"{Folder}/{category}.txt", page);
            }
        });
        LooksRecord.FinishRewriting();
    }

    [Test]
    [Description("Which allowed markings a species can't show stays as recorded. Those are probably faults in the data, and it is fine when there are fewer.")]
    public async Task AllowedMarkingsThatNobodySees()
    {
        var samples = new List<(string Species, string Places, int Count, Worn Worn)>();
        await Server.WaitPost(() =>
        {
            foreach (var species in AllSpecies().Where(HasLooks))
            {
                samples.AddRange(MarkingMan.Markings.Values
                    .OrderBy(m => m.ID, StringComparer.Ordinal)
                    .Where(m => species.Sexes.Any(sex => Looks.CanChoose(m, species.ID, sex)))
                    .GroupBy(Looks.Places)
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => (species.ID, g.Key, g.Count(), new Worn(g.First(), species, SexFor(g.First().ID, species), true))));
            }
        });

        var seen = new Dictionary<(string, string), Drawn>();
        foreach (var group in samples.GroupBy(s => s.Species))
        {
            foreach (var (id, drawn) in await Wear(group.Select(s => s.Worn).ToList()))
                seen[(group.Key, id)] = drawn;
        }

        var page = new List<string>
        {
            $"Markings that a species may choose but that aren't drawn on it. {nameof(LooksRecord)} says how to renew this file.",
            "This is what happens today and probably not what anybody wants: the species has no such layer.",
            "The name is the marking that was tried, the number says how many go to the same places.",
        };
        foreach (var group in samples.GroupBy(s => s.Species))
        {
            var missing = group.Where(s => !seen[(s.Species, s.Worn.Marking.ID)].Complete)
                .Select(s => $"{s.Places}: {s.Count}, {s.Worn.Marking.ID}, "
                             + (seen[(s.Species, s.Worn.Marking.ID)].Seen == 0 ? "nothing is drawn" : "only partly drawn"))
                .ToList();
            if (missing.Count > 0)
                page.AddRange([string.Empty, $"== {group.Key}", .. missing]);
        }

        // It is fine when a fault is gone, so this doesn't fail then.
        if (LooksRecord.Rewriting)
            LooksRecord.Check(NotSeenFile, page);
        else
        {
            var known = Faults(LooksRecord.Read(NotSeenFile) ?? []);
            var more = Faults(page)
                .Where(f => f.Value > known.GetValueOrDefault(f.Key))
                .Select(f => $"{f.Key}: {f.Value} instead of {known.GetValueOrDefault(f.Key)}");
            Assert.That(more, Is.Empty, "Markings that a species may choose and could show before.");
        }

        LooksRecord.FinishRewriting();
    }

    /// <summary>
    /// The species and the places of its markings that aren't seen, and how many there are.
    /// </summary>
    private static Dictionary<string, int> Faults(IEnumerable<string> page)
    {
        var species = string.Empty;
        var faults = new Dictionary<string, int>();
        foreach (var line in page)
        {
            if (line.StartsWith("== ", StringComparison.Ordinal))
                species = line[3..];
            else if (species != string.Empty && line != string.Empty)
            {
                var (places, rest) = (line.Split(": ")[0], line.Split(": ")[1].Split(", "));
                faults[$"{species}, {places}, {rest[^1]}"] = int.Parse(rest[0], CultureInfo.InvariantCulture);
            }
        }

        return faults;
    }

    private static HashSet<string> FaultsIn(MarkingCategories category)
    {
        return (LooksRecord.Read($"{Folder}/{category}.txt") ?? [])
            .SkipWhile(line => line != $"== {NotDrawn}")
            .Skip(1)
            .TakeWhile(line => line != string.Empty)
            .Select(line => line.Split(": ")[0])
            .ToHashSet();
    }

    private sealed record Drawn(Worn Worn, int Seen, List<(int Index, string Place, string Color, string State)> Pictures)
    {
        public bool Complete => Seen == Pictures.Count;
    }

    private async Task<Dictionary<string, Drawn>> Wear(List<Worn> worn)
    {
        var batches = new List<(EntityUid Uid, Worn[] Worn)>();
        await Server.WaitPost(() =>
        {
            foreach (var group in worn.GroupBy(w => (w.Species.ID, w.Sex)))
            {
                foreach (var batch in group.Chunk(AtOnce))
                {
                    var uid = SpawnCharacter(BareProfile(batch[0].Species, batch[0].Sex));
                    foreach (var item in batch)
                        Humanoids.AddMarking(uid, item.Marking.ID, Colored(item.Marking.ID).MarkingColors, forced: true);
                    batches.Add((uid, batch));
                }
            }
        });

        await LetClientSee();
        var drawn = new Dictionary<string, Drawn>();
        await Client.WaitPost(() =>
        {
            foreach (var (uid, items) in batches)
            {
                var client = ToClientUid(uid);
                foreach (var item in items)
                    drawn[item.Marking.ID] = Look(client, item);
            }
        });
        await Server.WaitPost(() =>
        {
            foreach (var (uid, _) in batches)
                SEntMan.DeleteEntity(uid);
        });
        return drawn;
    }

    private Drawn Look(EntityUid client, Worn worn)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(client);
        var slots = Enum.GetValues<HumanoidVisualLayers>()
            .Select(slot => (Slot: slot, Found: Sprites.LayerMapTryGet((client, sprite), slot, out var index, false), Index: index))
            .Where(s => s.Found)
            .OrderBy(s => s.Index)
            .ToList();

        var seen = 0;
        var pictures = new List<(int Index, string Place, string Color, string State)>();
        foreach (var picture in Looks.Pictures(worn.Marking))
        {
            var file = picture.Path.Replace("/Textures/", string.Empty);
            if (!Sprites.LayerMapTryGet((client, sprite), $"{worn.Marking.ID}-{picture.State}", out var index, false))
            {
                pictures.Add((int.MaxValue, $"NOT DRAWN {file}", "-", picture.State));
                continue;
            }

            var layer = sprite.LayerData[index];
            var place = $"over {slots.Last(s => s.Index < index).Slot} {layer.ActualRsi?.Path.ToString().Replace("/Textures/", string.Empty)}";
            if (layer.ShaderPrototype is { } shader)
                place += $", shader {shader}";
            if (!layer.Visible)
                place = $"HIDDEN {place}";
            else if (layer.ActualState == null)
                place += ", MISSING PICTURE";
            else
                seen++;

            var color = Array.IndexOf(PictureColors, layer.Color);
            pictures.Add((index, place, color >= 0 ? $"{color + 1}" : Hex(layer.Color), layer.State.Name!));
        }

        pictures.Sort((a, b) => a.Index.CompareTo(b.Index));
        return new Drawn(worn, seen, pictures);
    }

    /// <summary>
    /// The heading holds what many markings have in common, so that most of them need only a short line.
    /// </summary>
    private static string Heading(Drawn drawn, string colors)
    {
        if (!drawn.Complete)
            return NotDrawn;

        var parts = new List<string>();
        foreach (var picture in drawn.Pictures)
        {
            // Pictures that follow each other are often in the same place.
            if (parts.Count > 0 && parts[^1].StartsWith($"{picture.Place}, colours ", StringComparison.Ordinal))
                parts[^1] += $" {picture.Color}";
            else
                parts.Add($"{picture.Place}, colours {picture.Color}");
        }

        var species = drawn.Worn.Species.ID;
        var wearer = drawn.Worn.Allowed ? $"on {species} {drawn.Worn.Sex}" : $"nobody may choose it, shown on {species}";
        return $"{wearer}, {colors}: {string.Join("; ", parts)}";
    }

    private string Line(Drawn drawn)
    {
        var id = drawn.Worn.Marking.ID;
        var line = $"{id}: {string.Join(", ", drawn.Pictures.Select(p => p.State))}";
        return Looks.WaggingVariant(id) is { } wagging ? $"{line} (wags as {wagging})" : line;
    }
}
