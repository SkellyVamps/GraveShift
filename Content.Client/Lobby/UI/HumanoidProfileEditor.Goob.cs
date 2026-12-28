using Content.Shared.Preferences;
using System.Linq;
using System.Numerics;
using Content.Client.Humanoid;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.UIKit.UserInterface.Lobby;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private static readonly Color[] EyePresets =
    {
        Color.FromHex("#3b2a1f"), Color.FromHex("#6b4a2b"), Color.FromHex("#4a6b3f"), Color.FromHex("#3f5f8a"),
        Color.FromHex("#6f8aa8"), Color.FromHex("#7a7a7a"), Color.FromHex("#a83a3a"), Color.FromHex("#d8b030"),
    };

    private static readonly float[] SkinTonePresets = { 0, 15, 30, 45, 60, 75, 90, 100 };

    private bool _syncingAge;

    private void InitializeAgeGoob()
    {
        AgeSlider.OnValueChanged += _ =>
        {
            if (_syncingAge)
                return;

            var age = (int) AgeSlider.Value;
            AgeEdit.Text = age.ToString();
            UpdateAgeBracket(age);

            if (!AgeSlider.Grabbed)
                SetAge(age);
        };

        AgeSlider.OnReleased += _ => SetAge((int) AgeSlider.Value);

        AgeEdit.OnTextChanged += args =>
        {
            if (int.TryParse(args.Text, out var age))
                SyncAgeSlider(age);
        };
    }

    private void UpdateAgeSlider()
    {
        if (Profile == null || !_prototypeManager.TryIndex<SpeciesPrototype>(Profile.Species, out var species))
            return;

        _syncingAge = true;
        AgeSlider.MinValue = species.MinAge;
        AgeSlider.MaxValue = species.MaxAge;
        _syncingAge = false;

        SyncAgeSlider(Profile.Age);
    }

    private void SyncAgeSlider(int age)
    {
        _syncingAge = true;
        AgeSlider.Value = age;
        _syncingAge = false;
        UpdateAgeBracket(age);
    }

    private void UpdateAgeBracket(int age)
    {
        if (Profile == null || !_prototypeManager.TryIndex<SpeciesPrototype>(Profile.Species, out var species))
        {
            AgeBracketLabel.Text = string.Empty;
            return;
        }

        var bracket = age < species.YoungAge ? "young" : age >= species.OldAge ? "old" : "adult";
        AgeBracketLabel.Text = Loc.GetString($"humanoid-profile-editor-age-{bracket}");
    }

    private static readonly Dictionary<int, Color> JobPriorityColors = new()
    {
        [(int) JobPriority.Never] = HullPalette.Green,
        [(int) JobPriority.Low] = HullPalette.Yellow,
        [(int) JobPriority.Medium] = HullPalette.Orange,
        [(int) JobPriority.High] = HullPalette.Red,
    };

    private void EnsureAppearanceForSpecies()
    {
        if (Profile == null)
            return;

        // GraveShift
        Profile = Profile.WithCharacterAppearance(_markingManager.Looks.WithNewSpecies(Profile.Appearance, Profile.Species, Profile.Sex));
    }

    private void InitializeHairGoob()
    {
        HideLockedJobsCheck.OnToggled += _ => ApplyJobFilter();
    }

    private void InitializeColorsGoob()
    {
        foreach (var color in EyePresets)
        {
            var swatch = new ColorSwatch(color);
            swatch.OnPressed += _ => SetEyeColorGoob(color);
            EyeSwatches.AddChild(swatch);
        }

        EyeCustomButton.OnToggled += args => EyeColorPicker.Visible = args.Pressed;
    }

    private void SetEyeColorGoob(Color color)
    {
        if (Profile is null)
            return;

        EyeColorPicker.SetData(color);
        Profile = Profile.WithCharacterAppearance(Profile.Appearance.WithEyeColor(color));
        _markingsModel.SetOrganEyeColor(color); // GraveShift
        ReloadProfilePreview();
    }

    private void UpdateSkinTrack()
    {
        SkinSwatches.RemoveAllChildren();

        if (Profile == null
            || !_prototypeManager.TryIndex<SpeciesPrototype>(Profile.Species, out var species)
            || !_prototypeManager.TryIndex(species.SkinColoration, out var coloration))
        {
            return;
        }

        var strategy = coloration.Strategy;
        if (strategy.InputType == SkinColorationStrategyInput.Unary)
        {
            Skin.ColorAt = value => strategy.FromUnary(value);
            foreach (var tone in SkinTonePresets)
            {
                var swatch = new ColorSwatch(strategy.FromUnary(tone));
                swatch.OnPressed += _ => Skin.Value = tone;
                SkinSwatches.AddChild(swatch);
            }
        }
        else
        {
            Skin.ColorAt = null;
            var seen = new HashSet<string>();
            AddSkinSwatch(strategy.EnsureVerified(species.DefaultSkinTone));
            for (var i = 0; i < 10; i++)
            {
                AddSkinSwatch(strategy.ClosestSkinColor(Color.FromHsv(new Vector4(i / 10f, 0.55f, 0.75f, 1f))));
            }

            void AddSkinSwatch(Color color)
            {
                if (!seen.Add(color.ToHex()))
                    return;

                var swatch = new ColorSwatch(color);
                swatch.OnPressed += _ =>
                {
                    _rgbSkinColorSelector.Color = color;
                    OnSkinColorOnValueChanged();
                };
                SkinSwatches.AddChild(swatch);
            }
        }

        UpdateColorSwatches();
    }

    private void UpdateColorSwatches()
    {
        if (Profile == null)
            return;

        foreach (var child in SkinSwatches.Children)
        {
            if (child is ColorSwatch swatch)
                swatch.Pressed = swatch.Matches(Profile.Appearance.SkinColor);
        }

        foreach (var child in EyeSwatches.Children)
        {
            if (child is ColorSwatch swatch)
                swatch.Pressed = swatch.Matches(Profile.Appearance.EyeColor);
        }
    }

    private void ApplyJobFilter()
    {
        var hide = HideLockedJobsCheck.Pressed;

        foreach (var (_, selector) in _jobPriorities)
        {
            if (selector.Parent is { } row)
                row.Visible = !hide || !selector.Locked;
        }

        foreach (var category in _jobCategories.Values)
        {
            var anyVisible = false;
            var rowVisible = true; // GraveShift
            foreach (var child in category.Children)
            {
                // GraveShift - the notes under a job are hidden with its row
                if (child is Content.Client._GraveShift.Lobby.JobPointNoteLabel or Content.Client._GraveShift.Lobby.JobMapNoteLabel)
                    child.Visible = rowVisible;
                else
                    rowVisible = child.Visible;

                if (child is BoxContainer row && row.Visible && row.ChildCount > 0 && row.GetChild(0) is Roles.RequirementsSelector)
                    anyVisible = true;
            }

            category.Visible = !hide || anyVisible;
        }
    }

    private Control CreateTraitBudget(int used, int max)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Margin = new Thickness(0, 2, 0, 6),
        };

        var meter = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SetSize = new Vector2(140, 8),
            VerticalAlignment = VAlignment.Center,
        };

        var filled = Math.Clamp(used, 0, max);
        if (filled > 0)
        {
            meter.AddChild(new PanelContainer
            {
                HorizontalExpand = true,
                SizeFlagsStretchRatio = filled,
                PanelOverride = new StyleBoxFlat { BackgroundColor = HazardStripe.StripeColor },
            });
        }

        if (max - filled > 0)
        {
            meter.AddChild(new PanelContainer
            {
                HorizontalExpand = true,
                SizeFlagsStretchRatio = max - filled,
                PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#1b1e21"), BorderColor = HullPanel.EdgeColor, BorderThickness = new Thickness(1) },
            });
        }

        row.AddChild(meter);
        row.AddChild(new Label
        {
            Text = Loc.GetString("humanoid-profile-editor-trait-count-hint", ("current", used), ("max", max)),
            StyleClasses = { HullStyleClasses.FieldLabel },
        });

        return row;
    }
}
