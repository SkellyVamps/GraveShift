// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// What a character looks like, without saying how the game keeps it. The tests of saved characters go through this file alone, so
/// only it had to change when official's looks replaced the old ones.
/// </summary>
public sealed record CharacterLook(string Hair, Color HairColor, string Beard, Color BeardColor, Color Eyes, Color Skin, List<CharacterMarking> Markings)
{
    /// <summary>
    /// In the terms of the version before. Somebody without hair or beard has no colour for it any more, so it is black here.
    /// Must run on the server's thread.
    /// </summary>
    public static CharacterLook Of(HumanoidCharacterProfile profile)
    {
        var look = Converter.ConvertBack(profile.Appearance);
        return new CharacterLook(look.Hair,
            look.HairColor,
            look.Beard,
            look.BeardColor,
            look.Eyes,
            look.Skin,
            look.Markings.Select(marking => new CharacterMarking(marking.MarkingId, marking.MarkingColors.ToArray())).ToList());
    }

    private static LooksConverter Converter => IoCManager.Resolve<MarkingManager>().Looks;

    public OldLooks ToOld()
    {
        return new OldLooks(Hair,
            HairColor,
            Beard,
            BeardColor,
            Eyes,
            Skin,
            Markings.Select(marking => new Marking(marking.Id, marking.Colors.ToList())).ToList());
    }

    /// <summary>
    /// What is unknown doesn't come along. Set the species before.
    /// </summary>
    public HumanoidCharacterProfile ApplyTo(HumanoidCharacterProfile profile)
    {
        return profile.WithCharacterAppearance(Converter.Convert(ToOld(), profile.Species, []));
    }

    /// <summary>
    /// What the game makes of a look before it is worn: unknown, forbidden and surplus markings go.
    /// </summary>
    public static HumanoidCharacterProfile Validate(HumanoidCharacterProfile profile, SpeciesPrototype species, Sex sex)
    {
        return profile.WithCharacterAppearance(HumanoidCharacterAppearance.EnsureValid(profile.Appearance, species.ID, sex));
    }
}

public sealed record CharacterMarking(string Id, Color[] Colors);

/// <summary>
/// The markings of the game and who may wear them. Must run on the server's thread.
/// </summary>
public sealed class MarkingCatalog(MarkingManager manager)
{
    /// <summary>
    /// Markings that count towards the same limit, and the limit, in a fixed order. Without hair and beards.
    /// </summary>
    public sealed record Group(string Name, int Limit, List<string> Markings);

    public List<Group> GetGroups(SpeciesPrototype species, Sex sex)
    {
        return Enum.GetValues<MarkingCategories>()
            .Where(category => category is not (MarkingCategories.Hair or MarkingCategories.FacialHair))
            .Select(category => GetGroup(category, species, sex))
            .Where(group => group.Limit > 0 && group.Markings.Count > 0)
            .ToList();
    }

    public List<string> GetHair(SpeciesPrototype species, Sex sex) => GetStyles(MarkingCategories.Hair, species, sex);

    public List<string> GetBeards(SpeciesPrototype species, Sex sex) => GetStyles(MarkingCategories.FacialHair, species, sex);

    private List<string> GetStyles(MarkingCategories category, SpeciesPrototype species, Sex sex)
    {
        var group = GetGroup(category, species, sex);
        return group.Limit > 0 ? group.Markings : [];
    }

    private Group GetGroup(MarkingCategories category, SpeciesPrototype species, Sex sex)
    {
        var limits = manager.Looks.GetOldLimits(species.ID).Limits;
        var markings = manager.Markings.Values
            .Where(marking => marking.MarkingCategory == category && manager.CanBeApplied(species.MarkingsGroup, sex, marking))
            .Select(marking => marking.ID)
            .Order(StringComparer.Ordinal)
            .ToList();
        return new Group(category.ToString(), limits.TryGetValue(category, out var limit) ? limit : int.MaxValue, markings);
    }

    /// <summary>How many colours a marking has, or null if there is no such marking.</summary>
    public int? GetColorCount(string marking)
    {
        return manager.Markings.TryGetValue(marking, out var prototype) ? prototype.Sprites.Count : null;
    }

    /// <summary>
    /// What somebody in the game really looks like, as text: only what is worn, with everything that the game adds by itself.
    /// </summary>
    public string DescribeWorn(IEntityManager entMan, EntityUid uid, IReadOnlySet<string> anyColor)
    {
        var look = entMan.GetComponent<HumanoidAppearanceComponent>(uid);
        var humanoids = entMan.System<SharedHumanoidAppearanceSystem>();
        humanoids.TryGetTraits(uid, out var traits);
        humanoids.TryGetColors(uid, out var skin, out var eyes);
        var markings = LooksConverter.Flatten(humanoids.CopyMarkings(uid)).Select(marking => new CharacterMarking(marking.MarkingId, marking.MarkingColors.ToArray())).ToList();
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"species: {traits.Species}\nsex: {traits.Sex}\nsize: {look.Height:R} {look.Width:R}\nemote voice: {traits.EmoteVoice}\nbark: {look.BarkVoice}\n");
        text.Append(CultureInfo.InvariantCulture, $"eyes: {eyes.ToHex()}\nskin: {skin.ToHex()}\n");
        AppendMarkings(text, markings, anyColor);
        return text.ToString();
    }

    private void AppendMarkings(StringBuilder text, List<CharacterMarking> markings, IReadOnlySet<string>? anyColor)
    {
        foreach (var layer in markings
                     .GroupBy(marking => manager.Markings.TryGetValue(marking.Id, out var prototype) ? prototype.BodyPart.ToString() : "unknown")
                     .OrderBy(layer => layer.Key, StringComparer.Ordinal))
        {
            var texts = layer.Select(marking =>
                $"{marking.Id} {(anyColor?.Contains(marking.Id) == true ? "*" : string.Join(' ', marking.Colors.Select(color => color.ToHex())))}");
            text.Append("  ").Append(layer.Key).Append(": ").Append(string.Join("; ", texts)).Append('\n');
        }
    }

    /// <summary>
    /// A character as text. The markings are listed for each layer of the picture: their order matters within a layer only.
    /// </summary>
    /// <param name="profile">The character.</param>
    /// <param name="everything">Whether to add what has nothing to do with the body: jobs, clothes and so on.</param>
    /// <param name="anyColor">Markings whose colours are written as "*".</param>
    public string Describe(HumanoidCharacterProfile profile, bool everything, IReadOnlySet<string>? anyColor = null)
    {
        var look = CharacterLook.Of(profile);
        var text = new StringBuilder();

        void Line(string name, object? value)
        {
            text.Append(name).Append(": ").Append(Convert.ToString(value, CultureInfo.InvariantCulture)).Append('\n');
        }

        Line("species", profile.Species);
        Line("sex", profile.Sex);
        Line("size", Numbers(profile.Height, profile.Width));
        Line("emote voice", profile.Voice);
        Line("bark", profile.BarkVoice);
        var voice = profile.CharacterVoice;
        Line("character voice", Numbers(voice.Pitch, voice.Formant, voice.Brightness, voice.Roughness, voice.Breathiness, voice.Nasality, voice.Tremble));
        Line("species voice effect", profile.SpeciesVoiceEffect);
        if (everything)
        {
            Line("name", profile.Name);
            Line("description", profile.FlavorText.Replace("\n", "\\n"));
            Line("age", profile.Age);
            Line("gender", profile.Gender);
            Line("spawn", profile.SpawnPriority);
            Line("no job", profile.PreferenceUnavailable);
            Line("jobs", Sorted(profile.JobPriorities.Select(job => $"{job.Key} {job.Value}")));
            Line("antagonists", Sorted(profile.AntagPreferences.Select(antag => antag.Id)));
            Line("traits", Sorted(profile.TraitPreferences.Select(trait => trait.Id)));
            Line("loadouts",
                Sorted(profile.Loadouts.Select(role =>
                    $"{role.Key} '{role.Value.EntityName}' ({Sorted(role.Value.SelectedLoadouts.Select(group => $"{group.Key} [{Sorted(group.Value.Select(item => item.Prototype.Id))}]"))})")));
        }

        Line("hair", $"{look.Hair} {look.HairColor.ToHex()}");
        Line("beard", $"{look.Beard} {look.BeardColor.ToHex()}");
        Line("eyes", look.Eyes.ToHex());
        Line("skin", look.Skin.ToHex());
        AppendMarkings(text, look.Markings, anyColor);
        return text.ToString();

        string Numbers(params float[] numbers) => string.Join(' ', numbers.Select(number => number.ToString("R", CultureInfo.InvariantCulture)));
        string Sorted(IEnumerable<string> parts) => string.Join(", ", parts.Order(StringComparer.Ordinal));
    }
}
