// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._GraveShift.Body;
using Content.Shared.Body;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid;

// Looks as one record, and the first looks of a new body.
public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    ///     Copies everything about the looks of somebody. Null if this isn't a humanoid.
    /// </summary>
    public HumanoidLooks? TakeLooks(EntityUid uid)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) || !TryGetTraits(uid, out var traits))
            return null;

        var looks = new HumanoidLooks
        {
            Species = traits.Species,
            Sex = traits.Sex,
            Gender = traits.Gender,
            Age = traits.Age,
            Voice = traits.EmoteVoice,
            BarkVoice = humanoid.BarkVoice,
            Height = humanoid.Height,
            Width = humanoid.Width,
            CustomBaseLayers = new(humanoid.CustomBaseLayers),
        };

        _visual.TakeOrgans(uid, looks);
        return looks;
    }

    /// <summary>
    ///     Gives somebody the looks that were taken from somebody else, like <see cref="CloneAppearance"/>. The bark stays as it
    ///     is, as there. The voice in the voice chat isn't part of the looks, the caller copies it. Does nothing if this isn't a
    ///     humanoid.
    /// </summary>
    public void LoadLooks(EntityUid uid, HumanoidLooks looks, HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid, false))
            return;

        _profile.SetSpecies(uid, looks.Species);
        ChangeSex(uid, GetSex(uid), looks.Sex);
        SetEmoteVoice(uid, looks.Voice, false, humanoid);
        _profile.SetAge(uid, looks.Age);
        _profile.SetGender(uid, looks.Gender);
        _visual.LoadOrgans(uid, looks);
        humanoid.Height = looks.Height;
        humanoid.Width = looks.Width;
        humanoid.CustomBaseLayers = new(looks.CustomBaseLayers);

        if (TryComp<GrammarComponent>(uid, out var grammar))
            _grammarSystem.SetGender((uid, grammar), looks.Gender);

        _identity.QueueIdentityUpdate(uid);
        Dirty(uid, humanoid);
        RaiseMarkingsChanged(uid);
    }

    /// <summary>
    ///     Gives somebody's looks to a body that was just made for them. The limbs of the new body are natural: where the
    ///     person had a prosthetic or no limb, it has the usual one of the species.
    /// </summary>
    /// <remarks>
    ///     Colours are up to the caller, so all limbs are free for them. So is what depends on the size, such as the hitbox.
    /// </remarks>
    public void LoadLooksOnNewBody(EntityUid uid, HumanoidLooks person)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) || !TryGetSpecies(uid, out var species))
            return;

        var looks = person.WithoutProsthetics();
        var usual = CopyOrgans(uid).Markings;
        LoadLooks(uid, looks, humanoid);

        foreach (var (category, organ) in _visual.GetOrgans<VisualOrganComponent>(uid))
        {
            if (looks.Pictures.ContainsKey(category))
                continue;

            if (species != looks.Species)
                _visual.AdaptLimb(organ.AsNullable(), looks.Species);
            else if (usual.TryGetValue(category, out var markings))
                _visual.SetFinishedMarkings(organ.Owner, markings);
        }

        RaiseMarkingsChanged(uid);
    }

    private bool _sizeIsLoaded;

    // The size comes before the limbs, as always: what other systems add at map start, like the hitbox for fire, isn't scaled by it.
    private void OnInit(EntityUid uid, HumanoidAppearanceComponent humanoid, ComponentInit args)
    {
        if (_netManager.IsClient || !TryGetSpecies(uid, out var species))
            return;

        var profile = _proto.Resolve(humanoid.Initial, out var start) ? start.Profile : HumanoidCharacterProfile.DefaultWithSpecies(species);
        LoadSize(uid, profile, humanoid);
    }

    /// <summary>
    ///     Gives somebody the height and width of a profile. The hitbox is multiplied each time, so call this only once for each profile.
    /// </summary>
    private void LoadSize(EntityUid uid, HumanoidCharacterProfile profile, HumanoidAppearanceComponent humanoid)
    {
        if (!_proto.Resolve<SpeciesPrototype>(profile.Species, out var species))
            return;

        if (profile.Height <= 0 || profile.Width <= 0)
            SetScale(uid, new Vector2(species.DefaultWidth, species.DefaultHeight), true, humanoid);
        else
            SetScale(uid, new Vector2(profile.Width, profile.Height), true, humanoid);

        _heightAdjust.SetScale(uid, new Vector2(humanoid.Width, humanoid.Height));
    }

    /// <summary>
    ///     Gives a body that was just put on the map its first looks, after it got its limbs.
    /// </summary>
    /// <remarks>
    ///     Does nothing for somebody who has their own looks already.
    /// </remarks>
    public void LoadInitialLooks(EntityUid uid)
    {
        if (!TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) || humanoid.ProfileLoaded || !TryGetSpecies(uid, out var species))
            return;

        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);
        if (_proto.Resolve(humanoid.Initial, out var start))
        {
            profile = start.Profile;
            // Profiles have no special pictures.
            foreach (var (layer, info) in start.CustomBaseLayers)
                humanoid.CustomBaseLayers[layer] = info;
        }

        // See OnInit.
        _sizeIsLoaded = true;
        try
        {
            LoadProfile(uid, profile, humanoid);
        }
        finally
        {
            _sizeIsLoaded = false;
        }
    }

    /// <summary>
    ///     Sex and colours of each organ, and their markings.
    /// </summary>
    private (Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData> Profiles,
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> Markings) CopyOrgans(EntityUid uid)
    {
        var looks = new HumanoidLooks();
        _visual.TakeOrgans(uid, looks);
        return (looks.Profiles, looks.Markings);
    }

    /// <summary>
    ///     Whether something other than clothes hides this layer. False if this isn't a humanoid.
    /// </summary>
    public bool IsPermanentlyHidden(EntityUid uid, HumanoidVisualLayers layer)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) && humanoid.PermanentlyHidden.Contains(layer);
    }
}
