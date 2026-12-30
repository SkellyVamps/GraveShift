// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Which markings, hair and skin colours a character of every species and sex may have. What is allowed is found by
/// putting it on a character and checking the character, not by reading the rules.
/// </summary>
[TestOf(typeof(HumanoidCharacterAppearance))]
public sealed class AllowedMarkingsTest : LooksTest
{
    private const string Folder = "Allowed";
    private const int LineLength = 120;

    private static readonly string[] SampleColors =
        ["#000000", "#FFFFFF", "#808080", "#FF0000", "#00FF00", "#0000FF", "#7F55AA", "#F5C9A3", "#3B2A1D"];

    private static bool IsHair(MarkingPrototype marking)
    {
        return marking.MarkingCategory is MarkingCategories.Hair or MarkingCategories.FacialHair;
    }

    private List<Marking> Validated(IEnumerable<Marking> markings, Color skin, string species, Sex sex)
    {
        var looks = new HumanoidCharacterAppearance(Color.Black, skin, MarkingMan.Looks.ConvertMarkings(markings, species, []));
        return LooksConverter.Flatten(HumanoidCharacterAppearance.EnsureValid(looks, species, sex).Markings);
    }

    private Marking Dressed(Marking marking, Color skin, string species)
    {
        var looks = new HumanoidCharacterAppearance(Color.Black, skin, MarkingMan.Looks.ConvertMarkings([marking], species, []));
        return LooksConverter.Flatten(MarkingMan.Looks.Dress(looks, species).Markings).First(m => m.MarkingId == marking.MarkingId);
    }

    private static void AddWrapped(List<string> page, IEnumerable<string> words)
    {
        var line = new StringBuilder(" ");
        foreach (var word in words)
        {
            if (line.Length + word.Length >= LineLength)
            {
                page.Add(line.ToString());
                line.Clear().Append(' ');
            }

            line.Append(' ').Append(word);
        }

        if (line.Length > 1)
            page.Add(line.ToString());
    }

    [Test]
    [Description("Every species may wear the markings that were recorded, no fewer and no more, and they keep their colours.")]
    public async Task AllowedMarkingsAreAsRecorded()
    {
        var pages = new Dictionary<string, List<string>>();
        await Server.WaitAssertion(() =>
        {
            var all = MarkingMan.Markings.Values
                .OrderBy(m => m.ID, StringComparer.Ordinal)
                .GroupBy(m => m.MarkingCategory)
                .OrderBy(g => g.Key.ToString(), StringComparer.Ordinal)
                .ToList();

            foreach (var species in AllSpecies())
            {
                var page = pages[species.ID] = [];
                page.Add($"What a character of {species.ID} may look like. {nameof(LooksRecord)} says how to renew this file.");
                page.Add("* takes the colour of the skin. ^ is kept, but isn't offered in the character editor. ! is offered, but isn't kept (probably a fault).");
                DescribeSkin(page, species);

                List<string>? first = null;
                foreach (var sex in species.Sexes)
                {
                    var lines = DescribeMarkings(species, sex, all);
                    if (first != null && first.SequenceEqual(lines))
                        page.AddRange([string.Empty, $"== {sex}: the same as {species.Sexes[0]}"]);
                    else if (first != null)
                    {
                        page.AddRange([string.Empty, $"== {sex}: compared with {species.Sexes[0]}"]);
                        page.AddRange(CompareWords(first, lines));
                    }
                    else
                    {
                        page.AddRange([string.Empty, $"== {sex}"]);
                        first = lines;
                        foreach (var line in lines)
                        {
                            var words = line.Split(' ');
                            var heading = Array.IndexOf(words, "|");
                            page.Add(string.Join(' ', words[..heading]));
                            AddWrapped(page, words[(heading + 1)..]);
                        }
                    }
                }
            }
        });

        Assert.Multiple(() =>
        {
            foreach (var (species, page) in pages)
                LooksRecord.Check($"{Folder}/{species}.txt", page);
        });
        LooksRecord.FinishRewriting();
    }

    private static IEnumerable<string> CompareWords(List<string> first, List<string> second)
    {
        for (var i = 0; i < first.Count; i++)
        {
            if (first[i] == second[i])
                continue;
            var (old, now) = (first[i].Split(' '), second[i].Split(' '));
            yield return string.Join(' ', now[..Array.IndexOf(now, "|")]);
            foreach (var word in old.Except(now))
                yield return $"- {word}";
            foreach (var word in now.Except(old))
                yield return $"+ {word}";
        }
    }

    private void DescribeSkin(List<string> page, SpeciesPrototype species)
    {
        var skin = Looks.Skin(species);
        page.Add(string.Empty);
        page.Add("== skin");
        if (skin.InputType == SkinColorationStrategyInput.Unary)
            page.Add("tones 0 to 100: " + string.Join(", ", new[] { 0, 20, 40, 60, 80, 100 }.Select(t => Hex(skin.FromUnary(t)))));
        page.AddRange(SampleColors.Select(sample =>
        {
            var color = Color.FromHex(sample);
            return skin.VerifySkinColor(color, out _)
                ? $"{sample} is allowed"
                : $"{sample} becomes {Hex(skin.ClosestSkinColor(color))}";
        }));
    }

    /// <summary>
    /// One line for each category: the limit, a bar, and the names.
    /// </summary>
    private List<string> DescribeMarkings(SpeciesPrototype species, Sex sex, List<IGrouping<MarkingCategories, MarkingPrototype>> all)
    {
        if (!HasLooks(species))
            return ["[none] this creature has no character's looks |"];

        var skin = SkinFor(species);
        var character = SpawnCharacter(BareProfile(species, sex));
        var given = Looks.Markings(character).Select(m => m.MarkingId).ToHashSet();
        SEntMan.DeleteEntity(character);

        var checkedOnes = 0;
        var lines = new List<string>();
        foreach (var category in all)
        {
            var offered = Looks.Offered(category.Key, species.ID, sex);
            var allowed = new List<Marking>();
            var words = new List<string>();
            var notOffered = 0;
            foreach (var marking in category)
            {
                var worn = Colored(marking.ID);
                if (Validate(marking, worn) is not { } kept)
                {
                    if (offered.Contains(marking.ID))
                        words.Add(marking.ID + "!");
                    continue;
                }

                // Most species get any hair that a profile names, though the editor offers them none.
                if (IsHair(marking) && !offered.Contains(marking.ID))
                {
                    notOffered++;
                    continue;
                }

                allowed.Add(worn);
                var sign = offered.Contains(marking.ID) ? string.Empty : "^";
                if (!IsHair(marking))
                {
                    // The chosen colour is saved. The skin's comes when the character is dressed.
                    var shown = marking.ForcedColoring && !MarkingMan.Looks.MustMatchSkin(species.ID, marking.BodyPart, out _) ? kept : Dressed(kept, skin, species.ID);
                    if (!shown.MarkingColors.SequenceEqual(worn.MarkingColors))
                    {
                        Assert.That(shown.MarkingColors.Select(c => c.WithAlpha(1f)), Is.All.EqualTo(skin.WithAlpha(1f)),
                            $"{species.ID}, {marking.ID}: other colours than those chosen or the skin's");
                        sign += "*";
                    }
                }

                words.Add(marking.ID + sign);
            }

            if (allowed.Count == 0)
            {
                if (words.Count > 0)
                    lines.Add($"[{category.Key}] none is kept | {string.Join(' ', words)}");
                if (notOffered > 0)
                    lines.Add($"[{category.Key}] {notOffered} would be worn, but none is offered |");
                continue;
            }

            string limit;
            if (IsHair(category.First()))
                limit = AreWorn(allowed) ? "1 is worn" : "NONE IS WORN (probably a fault)";
            else
            {
                var fits = Validated(allowed, skin, species.ID, sex);
                // Every layer has its own limit.
                foreach (var layer in allowed.GroupBy(m => MarkingMan.Markings[m.MarkingId].BodyPart))
                {
                    var kept = fits.Where(m => MarkingMan.Markings[m.MarkingId].BodyPart == layer.Key).Select(m => m.MarkingId).ToList();
                    Assert.That(kept, Is.Not.Empty.And.EqualTo(layer.Take(kept.Count).Select(m => m.MarkingId)),
                        $"{species.ID}, {category.Key}, {layer.Key}: the first ones stay when there are too many.");
                }

                limit = fits.Count < allowed.Count ? $"at most {fits.Count}" : "all fit at once";
            }

            var most = Looks.Limit(category.Key, species.ID);
            var details = $"[{category.Key}] {allowed.Count} allowed, {limit}, limit {most?.ToString() ?? "none"}";
            if (notOffered > 0)
                details += $", {notOffered} more would be worn but aren't offered";
            if (Looks.Required(category.Key, species.ID))
                details += ", required";
            var added = category.Select(m => m.ID).Where(id => given.Contains(id)).ToList();
            if (added.Count > 0)
                details += $", given if none is chosen: {string.Join(", ", added)}";
            lines.Add($"{details} | {string.Join(' ', words)}");
        }

        return lines;

        // Puts every hair style or beard on a character, with nothing else on the head. All are worn or none is.
        bool AreWorn(List<Marking> styles)
        {
            var bareProfile = BareProfile(species, sex);
            var wearer = SpawnCharacter(bareProfile);
            var worn = new List<string>();
            foreach (var style in styles)
            {
                var profile = WithMarkings(bareProfile, [style.MarkingId]);
                profile = profile.WithCharacterAppearance(HumanoidCharacterAppearance.EnsureValid(profile.Appearance, species.ID, sex));
                Humanoids.LoadProfile(wearer, profile);
                if (Looks.Markings(wearer).FirstOrNull(m => m.MarkingId == style.MarkingId) is not { } found)
                    continue;

                worn.Add(style.MarkingId);
                var color = MarkingMan.Markings[style.MarkingId].MarkingCategory == MarkingCategories.Hair ? HairColor : BeardColor;
                Assert.That(found.MarkingColors[0], Is.EqualTo(color).Or.EqualTo(skin.WithAlpha(found.MarkingColors[0].A)),
                    $"{species.ID}, {sex}, {style.MarkingId}: neither the chosen colour nor the skin's");
            }

            SEntMan.DeleteEntity(wearer);
            Assert.That(worn, Is.Empty.Or.EqualTo(styles.Select(s => s.MarkingId)), $"{species.ID}, {sex}: the hair styles or beards that are worn");
            return worn.Count > 0;
        }

        // The marking as the server leaves it on a character, or null if it is taken away.
        Marking? Validate(MarkingPrototype marking, Marking worn)
        {
            var can = Looks.CanWear(marking, species.ID, sex);
            if (IsHair(marking))
                return can ? worn : null;

            // Most markings belong to other species. Checking all of them would take minutes, so only some are tried.
            if (!can && checkedOnes++ % 25 != 0)
                return null;
            var kept = Validated([worn], skin, species.ID, sex).Cast<Marking?>().SingleOrDefault(m => m!.Value.MarkingId == marking.ID);
            if (!can)
                Assert.That(kept, Is.Null, $"{species.ID} keeps {marking.ID}, which is for others.");
            return kept;
        }
    }
}
