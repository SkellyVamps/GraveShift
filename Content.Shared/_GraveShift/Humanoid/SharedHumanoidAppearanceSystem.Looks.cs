// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Body;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid;

/// <summary>
///     Who a humanoid is, apart from colours and markings. This is a copy: changing it changes nothing.
/// </summary>
public readonly record struct HumanoidTraits(
    ProtoId<SpeciesPrototype> Species,
    Sex Sex,
    Gender Gender,
    int Age,
    ProtoId<EmoteSoundsPrototype> EmoteVoice);

// The only way for other code to read and change the looks of somebody. Species, sex, gender, age and voice are in
// HumanoidProfileComponent, colours and markings on the organs, and size and special pictures in HumanoidAppearanceComponent.
// Whatever is on the organs is sent at once. The parameter "sync" only counts for HumanoidAppearanceComponent.
public abstract partial class SharedHumanoidAppearanceSystem
{
    #region Reading

    /// <summary>
    ///     Gets the species. False if this isn't a humanoid.
    /// </summary>
    public bool TryGetSpecies([NotNullWhen(true)] EntityUid? uid, out ProtoId<SpeciesPrototype> species)
    {
        if (!TryComp<HumanoidProfileComponent>(uid, out var profile))
        {
            species = default;
            return false;
        }

        species = profile.Species;
        return true;
    }

    /// <summary>
    ///     The sex, or <see cref="Sex.Unsexed"/> if this isn't a humanoid.
    /// </summary>
    public Sex GetSex(EntityUid uid)
    {
        return TryComp<HumanoidProfileComponent>(uid, out var profile) ? profile.Sex : Sex.Unsexed;
    }

    /// <summary>
    ///     Gets species, sex, gender, age and voice together. False if this isn't a humanoid.
    /// </summary>
    public bool TryGetTraits(EntityUid uid, out HumanoidTraits traits)
    {
        if (!TryComp<HumanoidProfileComponent>(uid, out var profile))
        {
            traits = default;
            return false;
        }

        traits = new HumanoidTraits(profile.Species, profile.Sex, profile.Gender, profile.Age, profile.Voice);
        return true;
    }

    /// <summary>
    ///     Gets the colours of skin and eyes. The skin is that of the torso. False if this isn't a humanoid or has no limb left
    ///     that shows a colour.
    /// </summary>
    public bool TryGetColors(EntityUid uid, out Color skin, out Color eyes)
    {
        if (!HasComp<HumanoidAppearanceComponent>(uid) || _visual.GetMainProfile(uid) is not { } profile)
        {
            skin = default;
            eyes = default;
            return false;
        }

        skin = profile.SkinColor;
        eyes = profile.EyeColor;
        return true;
    }

    /// <summary>
    ///     Makes a character profile of how somebody looks now: their name, traits, colours and all markings, also
    ///     the default ones that are never saved. False if this isn't a humanoid.
    /// </summary>
    public bool TryGetCurrentProfile(EntityUid uid, [NotNullWhen(true)] out HumanoidCharacterProfile? profile)
    {
        profile = null;
        if (!HasComp<HumanoidAppearanceComponent>(uid) || !TryGetTraits(uid, out var traits))
            return false;

        TryGetColors(uid, out var skin, out var eyes);
        var appearance = new HumanoidCharacterAppearance(eyes, skin, _layout.GetMarkings(uid));
        profile = new HumanoidCharacterProfile().WithGender(traits.Gender)
            .WithSex(traits.Sex)
            .WithSpecies(traits.Species)
            .WithName(MetaData(uid).EntityName)
            .WithAge(traits.Age)
            .WithCharacterAppearance(appearance);
        return true;
    }

    /// <summary>
    ///     A copy of all markings, to be given back later with <see cref="SetMarkings"/>. Empty if this isn't a humanoid.
    /// </summary>
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> CopyMarkings(EntityUid uid)
    {
        return HasComp<HumanoidAppearanceComponent>(uid) ? _layout.GetMarkings(uid) : new();
    }

    /// <summary>
    ///     A copy of the special pictures and colours of body layers. Empty if this isn't a humanoid.
    /// </summary>
    public Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo> CopyCustomBaseLayers(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ? new(humanoid.CustomBaseLayers) : new();
    }

    /// <summary>
    ///     Whether clothes may hide this layer: whether an organ says so. False if this isn't a humanoid.
    /// </summary>
    public bool CanClothesHide(EntityUid uid, HumanoidVisualLayers layer)
    {
        return _visual.CanClothesHide(uid, layer);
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

        ChangeOrgans(uid, profile => profile with { EyeColor = color });

        if (sync)
            Dirty(uid, humanoid);
    }

    /// <summary>
    ///     Gives every limb the colour of the main skin, also one of somebody else that has another, and layers with a colour of their
    ///     own. Prosthetics keep their colour.
    /// </summary>
    public void EvenOutSkin(EntityUid uid)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) || !TryGetColors(uid, out var skin, out _))
            return;

        ChangeOrgans(uid, profile => profile with { SkinColor = skin });
        foreach (var (layer, info) in new Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo>(humanoid.CustomBaseLayers))
        {
            if (info.Color != null)
                SetCustomBaseLayer(uid, layer, info with { Color = null }, false, humanoid);
        }

        Dirty(uid, humanoid);
    }

    /// <summary>
    ///     Writes age, gender and sex as they are, and leaves out what is null. Unlike <see cref="SetSex"/> this doesn't adapt
    ///     the markings and the voice to the sex and raises no event. Grammar and identity are left to the caller.
    /// </summary>
    /// <returns>False if this isn't a humanoid.</returns>
    public bool SetAgeGenderSex(EntityUid uid, int? age = null, Gender? gender = null, Sex? sex = null)
    {
        if (!HasComp<HumanoidAppearanceComponent>(uid))
            return false;

        if (age is { } newAge)
            _profile.SetAge(uid, newAge);

        if (gender is { } newGender)
            _profile.SetGender(uid, newGender);

        if (sex is { } newSex)
        {
            _profile.SetSex(uid, newSex);
            ChangeOrgans(uid, profile => profile with { Sex = newSex });
        }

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
    ///     Replaces all markings with these. Doesn't check them. Markings for a limb that is missing are lost.
    /// </summary>
    public void SetMarkings(EntityUid uid, Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        if (!HasComp<HumanoidAppearanceComponent>(uid))
            return;

        _layout.ToOrgans(uid, markings);
        RaiseMarkingsChanged(uid);
    }

    /// <summary>
    ///     Puts a marking on a limb that somebody gets, for example ears or a tail in a surgery. Its colours fit the body. It
    ///     doesn't count towards the limits, and its layer is shown again if something other than clothes hid it.
    /// </summary>
    public void AddMarkingToPart(EntityUid uid, HumanoidVisualLayers layer, string markingId)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) || !_markingManager.Markings.TryGetValue(markingId, out var prototype))
            return;

        TryGetColors(uid, out var skin, out var eyes);
        var colors = MarkingColoring.GetMarkingLayerColors(prototype, skin, eyes, LooksConverter.Flatten(CopyMarkings(uid)));
        SetLayerVisibility((uid, humanoid), layer, true);
        AddMarking(uid, markingId, colors, true, true, humanoid);
    }

    /// <summary>
    ///     Gives somebody the eyes, skin, hair and markings of a profile. Unlike <see cref="LoadProfile"/> it allows every colour
    ///     of skin and hair, and doesn't touch the traits and the size.
    /// </summary>
    public void LoadLooksInAnyColor(EntityUid uid, HumanoidCharacterProfile profile, HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid))
            return;

        LoadOrganLooks(uid, profile, profile.Appearance.SkinColor, false);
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

    #region Parts of the functions above

    /// <summary>
    ///     Changes sex and colours of every organ. Sends only what changed.
    /// </summary>
    private void ChangeOrgans(EntityUid uid, Func<OrganProfileData, OrganProfileData> change)
    {
        foreach (var (_, organ) in _visual.GetOrgans<VisualOrganComponent>(uid))
            _visual.SetOrganProfile(organ, change(organ.Comp.Profile));
    }

    /// <summary>
    ///     Changes the colour of the skin. A limb with a colour of its own, such as one of somebody else, keeps it.
    /// </summary>
    private void ChangeSkin(EntityUid uid, Color skin)
    {
        if (_visual.GetMainProfile(uid) is { } old)
            ChangeOrgans(uid, profile => profile.SkinColor == old.SkinColor ? profile with { SkinColor = skin } : profile);
    }

    /// <summary>
    ///     Everything about a new sex apart from the markings. The voice becomes the usual one.
    /// </summary>
    private void ChangeSex(EntityUid uid, Sex oldSex, Sex sex)
    {
        ChangeOrgans(uid, profile => profile with { Sex = sex });
        if (oldSex == sex || !TryGetSpecies(uid, out var species))
            return;

        _profile.SetSex(uid, sex);
        if (GetValidEmoteVoice(species, sex, null) is { } voice)
            _profile.SetVoice(uid, voice);

        var ev = new SexChangedEvent(oldSex, sex);
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>
    ///     Species, sex, voice, gender and age of a profile.
    /// </summary>
    private void LoadTraits(EntityUid uid, HumanoidCharacterProfile profile)
    {
        _profile.SetSpecies(uid, profile.Species);
        ChangeSex(uid, GetSex(uid), profile.Sex);
        SetEmoteVoice(uid, profile.Voice, false);
        _profile.SetAge(uid, profile.Age);
        _profile.SetGender(uid, profile.Gender);
        if (TryComp<GrammarComponent>(uid, out var grammar))
            _grammarSystem.SetGender((uid, grammar), profile.Gender);
    }

    /// <summary>
    ///     Colours, hair and markings of a profile. The order is the one that the windows with pictures of characters always had.
    /// </summary>
    /// <param name="uid">The body.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="skin">The colour of the skin, which can be another than that of the profile if that isn't allowed.</param>
    /// <param name="checkSex">Whether markings that the sex can't have are left out.</param>
    private void LoadOrganLooks(EntityUid uid, HumanoidCharacterProfile profile, Color skin, bool checkSex)
    {
        var looks = profile.Appearance;
        ChangeOrgans(uid, organ => organ with { Sex = GetSex(uid), EyeColor = looks.EyeColor });
        ChangeSkin(uid, skin);

        looks = new HumanoidCharacterAppearance(looks.EyeColor,
            skin,
            _markingManager.Looks.EnsureValidMarkings(looks.Markings, profile.Species, checkSex ? profile.Sex : null, new()));
        _layout.ToOrgans(uid, _markingManager.Looks.Dress(looks, profile.Species).Markings);
        RaiseMarkingsChanged(uid);
    }

    /// <summary>
    ///     Puts a marking under the others of its kind on the same layer. A full layer only takes a forced one.
    /// </summary>
    private void AddMarking(EntityUid uid, MarkingPrototype prototype, Marking marking)
    {
        var layer = prototype.BodyPart;
        var markings = _layout.GetLayer(uid, layer) ?? new();
        if (!marking.Forced
            && TryGetSpecies(uid, out var species)
            && _markingManager.Looks.GetLimit(species, layer) is { } limit
            && markings.Count(other => !other.Forced) >= limit)
            return;

        var last = markings.FindLastIndex(other => _markingManager.TryGetMarking(other, out var worn) && worn.MarkingCategory == prototype.MarkingCategory);
        markings.Insert(last < 0 ? markings.Count : last + 1, marking);
        _layout.SetLayer(uid, layer, markings);
    }

    #endregion
}
