// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Humanoid;

/// <summary>
///     Who a humanoid is, apart from colours and markings. This is a copy: changing it changes nothing.
/// </summary>
public readonly record struct HumanoidTraits(
    ProtoId<SpeciesPrototype> Species,
    Sex Sex,
    Gender Gender,
    int Age,
    ProtoId<EmoteSoundsPrototype>? EmoteVoice);

// The only way for other code to read and change the looks of somebody. Code outside the humanoid folders doesn't touch the
// fields of HumanoidAppearanceComponent, so that the looks can move to the organs later by changing only these functions.
public abstract partial class SharedHumanoidAppearanceSystem
{
    #region Reading

    /// <summary>
    ///     Gets the species. False if this isn't a humanoid.
    /// </summary>
    public bool TryGetSpecies([NotNullWhen(true)] EntityUid? uid, out ProtoId<SpeciesPrototype> species)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
        {
            species = default;
            return false;
        }

        species = humanoid.Species;
        return true;
    }

    /// <summary>
    ///     The species of looks that somebody stored as a component. Works after their owner is gone.
    /// </summary>
    public ProtoId<SpeciesPrototype> GetStoredSpecies(HumanoidAppearanceComponent stored)
    {
        return stored.Species;
    }

    /// <summary>
    ///     The sex, or <see cref="Sex.Unsexed"/> if this isn't a humanoid.
    /// </summary>
    public Sex GetSex(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ? humanoid.Sex : Sex.Unsexed;
    }

    /// <summary>
    ///     Gets species, sex, gender, age and voice together. False if this isn't a humanoid.
    /// </summary>
    public bool TryGetTraits(EntityUid uid, out HumanoidTraits traits)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
        {
            traits = default;
            return false;
        }

        traits = new HumanoidTraits(humanoid.Species, humanoid.Sex, humanoid.Gender, humanoid.Age, humanoid.EmoteVoice);
        return true;
    }

    /// <summary>
    ///     Gets the colours of skin and eyes. False if this isn't a humanoid.
    /// </summary>
    public bool TryGetColors(EntityUid uid, out Color skin, out Color eyes)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
        {
            skin = default;
            eyes = default;
            return false;
        }

        skin = humanoid.SkinColor;
        eyes = humanoid.EyeColor;
        return true;
    }

    /// <summary>
    ///     Makes a character profile of how somebody looks now: their name, traits, colours, hair and all markings, with hair
    ///     among them. False if this isn't a humanoid.
    /// </summary>
    public bool TryGetCurrentProfile(EntityUid uid, [NotNullWhen(true)] out HumanoidCharacterProfile? profile)
    {
        profile = null;
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return false;

        var (hairStyle, hairColor) = FirstMarking(humanoid, MarkingCategories.Hair)
            ?? (HairStyles.DefaultHairStyle, humanoid.CachedHairColor ?? Color.Black);
        var (facialHairStyle, facialHairColor) = FirstMarking(humanoid, MarkingCategories.FacialHair)
            ?? (HairStyles.DefaultFacialHairStyle, humanoid.CachedFacialHairColor ?? Color.Black);

        var appearance = new HumanoidCharacterAppearance(hairStyle,
            hairColor,
            facialHairStyle,
            facialHairColor,
            humanoid.EyeColor,
            humanoid.SkinColor,
            humanoid.MarkingSet.GetForwardEnumerator().ToList());

        profile = new HumanoidCharacterProfile().WithGender(humanoid.Gender)
            .WithSex(humanoid.Sex)
            .WithSpecies(humanoid.Species)
            .WithName(MetaData(uid).EntityName)
            .WithAge(humanoid.Age)
            .WithCharacterAppearance(appearance);
        return true;
    }

    private static (string Style, Color Color)? FirstMarking(HumanoidAppearanceComponent humanoid, MarkingCategories category)
    {
        if (!humanoid.MarkingSet.TryGetCategory(category, out var markings) || markings.Count == 0)
            return null;

        return (markings[0].MarkingId, markings[0].MarkingColors.FirstOrNull() ?? Color.Black);
    }

    /// <summary>
    ///     Gets the markings of one category, in order. The list may be empty. False if there never were any, or if this isn't
    ///     a humanoid. Only for reading: change markings with the functions of this system.
    /// </summary>
    public bool TryGetMarkings(EntityUid uid, MarkingCategories category, [NotNullWhen(true)] out IReadOnlyList<Marking>? markings)
    {
        markings = null;
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
            && humanoid.MarkingSet.TryGetCategory(category, out markings);
    }

    /// <summary>
    ///     How many more markings fit into a category, or -1 if it has no limit or if this isn't a humanoid.
    /// </summary>
    public int GetMarkingPointsLeft(EntityUid uid, MarkingCategories category)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ? humanoid.MarkingSet.PointsLeft(category) : -1;
    }

    /// <summary>
    ///     A copy of all markings, to be given back later with <see cref="SetMarkings"/>. Empty if this isn't a humanoid.
    /// </summary>
    public MarkingSet CopyMarkings(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ? new MarkingSet(humanoid.MarkingSet) : new MarkingSet();
    }

    /// <summary>
    ///     A copy of the special pictures and colours of body layers. Empty if this isn't a humanoid.
    /// </summary>
    public Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo> CopyCustomBaseLayers(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ? new(humanoid.CustomBaseLayers) : new();
    }

    /// <summary>
    ///     Whether clothes may hide this layer. False if this isn't a humanoid.
    /// </summary>
    public bool CanClothesHide(EntityUid uid, HumanoidVisualLayers layer)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) && humanoid.HideLayersOnEquip.Contains(layer);
    }

    #endregion

    #region Changing

    /// <summary>
    ///     Sets the colour of the eyes.
    /// </summary>
    /// <param name="uid">The humanoid mob's UID.</param>
    /// <param name="color">The new colour.</param>
    /// <param name="sync">Whether to immediately synchronize this to the humanoid mob, or not.</param>
    /// <param name="humanoid">Humanoid component of the entity</param>
    public void SetEyeColor(EntityUid uid, Color color, bool sync = true, HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid, false))
            return;

        humanoid.EyeColor = color;

        if (sync)
            Dirty(uid, humanoid);
    }

    /// <summary>
    ///     Writes age, gender and sex as they are, and leaves out what is null. Unlike <see cref="SetSex"/> this doesn't adapt
    ///     the markings and the voice to the sex and raises no event. Grammar and identity are left to the caller.
    /// </summary>
    /// <returns>False if this isn't a humanoid.</returns>
    public bool SetAgeGenderSex(EntityUid uid, int? age = null, Gender? gender = null, Sex? sex = null)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return false;

        humanoid.Age = age ?? humanoid.Age;
        humanoid.Gender = gender ?? humanoid.Gender;
        humanoid.Sex = sex ?? humanoid.Sex;
        Dirty(uid, humanoid);
        return true;
    }

    /// <summary>
    ///     Gives a body layer a special picture, colour and shader, or takes them away with null.
    /// </summary>
    /// <param name="uid">The humanoid mob's UID.</param>
    /// <param name="layer">The layer to change.</param>
    /// <param name="info">What to draw on the layer, or null for the usual look.</param>
    /// <param name="sync">Whether to immediately synchronize this to the humanoid mob, or not.</param>
    /// <param name="humanoid">Humanoid component of the entity</param>
    public void SetCustomBaseLayer(EntityUid uid,
        HumanoidVisualLayers layer,
        CustomBaseLayerInfo? info,
        bool sync = true,
        HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid, false))
            return;

        if (info is { } value)
            humanoid.CustomBaseLayers[layer] = value;
        else
            humanoid.CustomBaseLayers.Remove(layer);

        if (sync)
            Dirty(uid, humanoid);
    }

    /// <summary>
    ///     Replaces all markings with a copy of these. Doesn't check them, doesn't synchronize them and raises no event, so it's
    ///     only for a body that was just made.
    /// </summary>
    public void SetMarkings(EntityUid uid, MarkingSet markings)
    {
        if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            humanoid.MarkingSet = new MarkingSet(markings);
    }

    /// <summary>
    ///     Gives all markings one colour, except those of some categories.
    /// </summary>
    public void SetMarkingsColor(EntityUid uid, Color color, params MarkingCategories[] except)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return;

        foreach (var (category, markings) in humanoid.MarkingSet.Markings)
        {
            if (except.Contains(category))
                continue;

            foreach (var marking in markings)
                marking.SetColor(color);
        }

        Dirty(uid, humanoid);
    }

    /// <summary>
    ///     Sets the marking ID of the humanoid in a category at an index in the category's list. It keeps its colours.
    /// </summary>
    /// <param name="uid">Humanoid mob's UID</param>
    /// <param name="category">Category of the marking</param>
    /// <param name="index">Index of the marking</param>
    /// <param name="markingId">The marking ID to use</param>
    /// <param name="humanoid">Humanoid component of the entity</param>
    public void SetMarkingId(EntityUid uid, MarkingCategories category, int index, string markingId, HumanoidAppearanceComponent? humanoid = null)
    {
        if (index < 0
            || !_markingManager.MarkingsByCategory(category).TryGetValue(markingId, out var markingPrototype)
            || !Resolve(uid, ref humanoid)
            || !humanoid.MarkingSet.TryGetCategory(category, out var markings)
            || index >= markings.Count)
        {
            return;
        }

        var marking = markingPrototype.AsMarking();
        for (var i = 0; i < marking.MarkingColors.Count && i < markings[index].MarkingColors.Count; i++)
        {
            marking.SetColor(i, markings[index].MarkingColors[i]);
        }

        humanoid.MarkingSet.Replace(category, index, marking);
        Dirty(uid, humanoid);
        RaiseMarkingsChanged(uid);
    }

    /// <summary>
    ///     Gives somebody the eyes, skin, hair and markings of a profile. Unlike <see cref="LoadProfile"/> it allows every colour
    ///     of skin and hair, and doesn't touch the traits and the size. The caller synchronizes it.
    /// </summary>
    public void LoadLooksInAnyColor(EntityUid uid, HumanoidCharacterProfile profile, HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid))
            return;

        var looks = profile.Appearance;
        humanoid.EyeColor = looks.EyeColor;
        SetSkinColor(uid, looks.SkinColor, false, false);
        humanoid.MarkingSet.Clear();

        // Markings with a forced colour can depend on the others, so they come last.
        var forced = new Dictionary<Marking, MarkingPrototype>();
        foreach (var marking in looks.Markings)
        {
            if (!_markingManager.TryGetMarking(marking, out var prototype))
                continue;

            if (!prototype.ForcedColoring)
                AddMarking(uid, marking.MarkingId, marking.MarkingColors, false);
            else
                forced.Add(marking, prototype);
        }

        AddHair(looks.HairStyleId, looks.HairColor);
        AddHair(looks.FacialHairStyleId, looks.FacialHairColor);

        foreach (var (marking, prototype) in forced)
        {
            var colors = MarkingColoring.GetMarkingLayerColors(prototype, looks.SkinColor, looks.EyeColor, humanoid.MarkingSet);
            AddMarking(uid, marking.MarkingId, colors, false);
        }

        humanoid.MarkingSet.EnsureSpecies(profile.Species, looks.SkinColor, _markingManager, _proto);
        humanoid.MarkingSet.EnsureDefault(humanoid.SkinColor, humanoid.EyeColor, _markingManager);
        return;

        void AddHair(string style, Color color)
        {
            if (_markingManager.Markings.TryGetValue(style, out var prototype)
                && _markingManager.CanBeApplied(profile.Species, profile.Sex, prototype, _proto))
                AddMarking(uid, style, color, false);
        }
    }

    /// <summary>
    ///     Notes that the character's own looks were loaded, so that limbs may copy them from now on.
    /// </summary>
    public void MarkProfileLoaded(EntityUid uid)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) || humanoid.ProfileLoaded)
            return;

        humanoid.ProfileLoaded = true;
        Dirty(uid, humanoid);
    }

    #endregion
}
