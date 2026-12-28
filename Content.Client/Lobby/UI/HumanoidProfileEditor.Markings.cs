// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

// GraveShift - connects official's marking window with the character
public sealed partial class HumanoidProfileEditor
{
    private readonly MarkingsViewModel _markingsModel = new();
    private (ProtoId<SpeciesPrototype> Species, Sex Sex, int? Slot)? _markingsFor;

    private bool _showingSkinColor;
    private bool _opened;

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        _opened |= newVisible;
    }

    /// <summary>
    /// Moves the skin sliders without taking over the colour from them. They can't show every colour exactly, so opening a character
    /// would change it.
    /// </summary>
    private void ShowSkinColor()
    {
        _showingSkinColor = true;
        try
        {
            UpdateSkinColor();
        }
        finally
        {
            _showingSkinColor = false;
        }
    }

    private void InitializeMarkings()
    {
        Markings.SetModel(_markingsModel);

        // Not MarkingsReset: only UpdateMarkings raises it, with the markings that the character has already.
        _markingsModel.MarkingsChanged += (_, _) => OnMarkingChange();
    }

    /// <summary>
    /// Shows the markings of the character. The tabs are only built anew if there is something else to choose.
    /// </summary>
    /// <param name="loaded">A character was put into the window, by opening, saving, import, reset or the random button.</param>
    private void UpdateMarkings(bool loaded = false)
    {
        if (Profile == null)
            return;

        var appearance = Profile.Appearance;
        var before = _markingsFor;
        // Saving loads the same character again. Then a bald one still remembers the colour of its hair.
        var forget = loaded && (before?.Slot != CharacterSlot ||
            !HumanoidCharacterAppearance.EnsureValid(appearance.WithMarkings(_markingsModel.Markings), Profile.Species, Profile.Sex).Equals(appearance));
        _markingsFor = (Profile.Species, Profile.Sex, CharacterSlot);
        if (before != _markingsFor)
        {
            _markingsModel.OrganProfileData = _markingManager.GetProfileData(Profile.Species, Profile.Sex, appearance.SkinColor, appearance.EyeColor);
            _markingsModel.OrganData = _markingManager.GetMarkingData(Profile.Species);
        }
        else
        {
            _markingsModel.SetOrganSkinColor(appearance.SkinColor);
            _markingsModel.SetOrganEyeColor(appearance.EyeColor);
        }

        _markingsModel.Markings = appearance.Markings;
        if (forget)
            _markingsModel.ForgetStyleColors();

        // A mere save leaves the lists as they are.
        if (forget || loaded && _opened)
            _markingsModel.PutWornFirst();
        if (loaded)
            _opened = false;
    }

    /// <summary>
    /// Takes off what the new sex can't have, by the same rule as saving does.
    /// </summary>
    private void UpdateMarkingsForSex()
    {
        if (Profile == null)
            return;

        Profile = Profile.WithCharacterAppearance(HumanoidCharacterAppearance.EnsureValid(Profile.Appearance, Profile.Species, Profile.Sex));
        UpdateMarkings();
    }

    private void OnMarkingChange()
    {
        if (Profile == null)
            return;

        // A copy, because the window goes on changing its own lists.
        Profile = Profile.WithCharacterAppearance(Profile.Appearance.WithMarkings(HumanoidCharacterAppearance.CopyMarkings(_markingsModel.Markings)));
        ReloadProfilePreview();
        SetDirty();
    }
}
