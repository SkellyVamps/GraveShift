// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Goobstation.UIKit.UserInterface.Lobby;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._GraveShift.Lobby;

/// <summary>
/// The part of the character editor for the character's voice in voice chat: ready-made voices, two sliders, the touch of
/// the species, and listening to it. Hidden while the server has no such voices.
/// </summary>
public sealed partial class CharacterVoiceControl : BoxContainer
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private const float CaptionWidth = 130;

    /// <summary>
    /// Enough for the longest value, so that a slider keeps its length while it moves.
    /// </summary>
    private const float ValueWidth = 115;

    private const float DisabledOpacity = 0.4f;
    private const int EffectOff = 0;
    private const int EffectOn = 1;

    /// <summary>
    /// Smaller changes cannot be heard, so with a limit below this a slider has nothing to offer.
    /// </summary>
    private const float SmallestLimit = 0.1f;

    /// <summary>
    /// How long nothing may be heard from the microphone at the start before the player is told.
    /// </summary>
    private static readonly TimeSpan SilenceHint = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The same after they were heard: the microphone works, so it may just be a pause to move a slider.
    /// </summary>
    private static readonly TimeSpan PauseHint = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan AddressInterval = TimeSpan.FromSeconds(5);

    private readonly ICharacterVoicePage? _page;
    private readonly List<(VoicePresetPrototype? Preset, Button Button)> _choices = new();
    private readonly SliderRow _pitch;
    private readonly SliderRow _size;
    private readonly BoxContainer _speciesRow;

    private VoiceProfile _voice;
    private ProtoId<SpeciesPrototype>? _species;
    private bool _speciesEffect;
    private int? _slot;
    private float _maxPitch;
    private float _maxFormant;
    private TimeSpan _listeningSince;
    private TimeSpan _hintAt;
    private TimeSpan _nextAddress;

    public readonly TileFlowContainer Voices;

    /// <summary>
    /// Marked in place of a ready-made voice once the numbers are the player's own. Always there, so that nothing moves away
    /// from the mouse at the first step of a slider.
    /// </summary>
    public readonly Button Custom;

    /// <summary>
    /// For species whose own voice nobody can change.
    /// </summary>
    public readonly RichTextLabel BuiltInNote;

    public readonly SegmentedOptions SpeciesEffect;
    public readonly RichTextLabel SpeciesNote;
    public readonly Button Listen;
    public readonly Button OpenPage;
    public readonly RichTextLabel Status;

    public Slider Pitch => _pitch.Slider;

    /// <summary>
    /// Runs from small to large, the other way round than <see cref="VoiceProfile.Formant"/>.
    /// </summary>
    public Slider VoiceSize => _size.Slider;

    public Label PitchValue => _pitch.Value;
    public Label SizeValue => _size.Value;
    public Button PitchReset => _pitch.Reset;
    public Button SizeReset => _size.Reset;

    /// <summary>
    /// The ready-made voices in their order. The first one has none and is the player's own voice.
    /// </summary>
    public IReadOnlyList<(VoicePresetPrototype? Preset, Button Button)> Choices => _choices;

    public event Action<VoiceProfile>? VoiceChanged;
    public event Action<bool>? SpeciesEffectChanged;

    public CharacterVoiceControl()
    {
        IoCManager.InjectDependencies(this);
        if (IoCManager.Instance is { } ioc && ioc.TryResolveType<ICharacterVoicePage>(out var page))
            _page = page;

        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        Margin = new Thickness(0, 8, 0, 0);

        Voices = new TileFlowContainer { Separation = 2, CrossSeparation = 2, HorizontalExpand = true };
        AddChoice(null, Loc.GetString("character-voice-own"));
        foreach (var preset in _prototypes.EnumeratePrototypes<VoicePresetPrototype>().OrderBy(preset => preset.Order))
        {
            AddChoice(preset, Loc.GetString(preset.Name));
        }

        Custom = CreateChoice(string.Empty);
        Custom.ToolTip = Loc.GetString("character-voice-custom-tooltip");
        Custom.OnPressed += _ => Custom.Pressed = true;
        Voices.AddChild(Custom);

        _pitch = new SliderRow("character-voice-pitch");
        _pitch.Slider.OnValueChanged += _ => SetVoice(_voice with { Pitch = Pitch.Value });
        PitchReset.OnPressed += _ => SetVoice(_voice with { Pitch = GetBase()?.Pitch ?? 0f });

        _size = new SliderRow("character-voice-size");
        _size.Slider.OnValueChanged += _ => SetVoice(_voice with { Formant = -VoiceSize.Value });
        SizeReset.OnPressed += _ => SetVoice(_voice with { Formant = GetBase()?.Formant ?? 0f });

        SpeciesEffect = new SegmentedOptions { VerticalAlignment = VAlignment.Center };
        SpeciesEffect.AddItem(Loc.GetString("character-voice-species-on"), EffectOn);
        SpeciesEffect.AddItem(Loc.GetString("character-voice-species-off"), EffectOff);
        SpeciesEffect.OnItemSelected += args =>
        {
            _speciesEffect = args.Id == EffectOn;
            SpeciesEffect.SelectId(args.Id);
            SpeciesEffectChanged?.Invoke(_speciesEffect);
            SendPreview();
        };

        BuiltInNote = CreateNote();
        SpeciesNote = CreateNote();
        Status = CreateNote();

        Listen = new Button { StyleClasses = { HullStyleClasses.Plate }, MinWidth = 120, VerticalAlignment = VAlignment.Center };
        Listen.OnPressed += _ => OnListenPressed();
        OpenPage = new Button
        {
            Text = Loc.GetString("character-voice-open-page"),
            StyleClasses = { HullStyleClasses.Plate },
            VerticalAlignment = VAlignment.Center,
            Visible = false,
        };
        OpenPage.OnPressed += _ => _page?.Open();

        AddChild(new Label { Text = Loc.GetString("character-voice-title"), StyleClasses = { HullStyleClasses.Section } });
        AddChild(new Label { Text = Loc.GetString("character-voice-explanation"), StyleClasses = { HullStyleClasses.FieldLabel } });
        AddChild(BuiltInNote);
        AddChild(CreateRow("character-voice-choice", VAlignment.Top, Voices));
        AddChild(_pitch);
        AddChild(_size);
        _speciesRow = CreateRow("character-voice-species", VAlignment.Center, SpeciesEffect, SpeciesNote);
        AddChild(_speciesRow);
        AddChild(CreateRow("character-voice-try", VAlignment.Center, Listen, OpenPage, Status));
    }

    private CharacterVoicePreviewSystem? Preview => _systems.GetEntitySystemOrNull<CharacterVoicePreviewSystem>();

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(GoobCVars.VoiceChatEnabled, OnSwitched);
        _cfg.OnValueChanged(CharacterVoiceCVars.Enabled, OnSwitched);
        _cfg.OnValueChanged(CharacterVoiceCVars.MaxPitch, OnLimitChanged);
        _cfg.OnValueChanged(CharacterVoiceCVars.MaxFormant, OnLimitChanged);
        UpdateLimits();
        UpdateVisible();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(GoobCVars.VoiceChatEnabled, OnSwitched);
        _cfg.UnsubValueChanged(CharacterVoiceCVars.Enabled, OnSwitched);
        _cfg.UnsubValueChanged(CharacterVoiceCVars.MaxPitch, OnLimitChanged);
        _cfg.UnsubValueChanged(CharacterVoiceCVars.MaxFormant, OnLimitChanged);
        Preview?.Stop();
    }

    /// <summary>
    /// Nobody else hears the player during a preview, so it must not go on where they cannot see it.
    /// </summary>
    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!newVisible)
            Preview?.Stop();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateListening();
    }

    /// <summary>
    /// Shows this character. A preview goes on only while it is the same one.
    /// </summary>
    public void SetCharacter(HumanoidCharacterProfile? profile, int? slot)
    {
        if (profile == null || slot != _slot)
            Preview?.Stop();

        _slot = slot;
        if (profile == null)
            return;

        _voice = profile.CharacterVoice;
        _species = profile.Species;
        _speciesEffect = profile.SpeciesVoiceEffect;
        UpdateLimits();
        SendPreview();
    }

    #region Voice

    private void AddChoice(VoicePresetPrototype? preset, string name)
    {
        var button = CreateChoice(name);
        button.OnPressed += _ => SetVoice(preset?.Profile ?? VoiceProfile.Neutral);
        _choices.Add((preset, button));
        Voices.AddChild(button);
    }

    private void SetVoice(VoiceProfile voice)
    {
        voice = Clamp(voice);
        if (voice != _voice)
        {
            _voice = voice;
            VoiceChanged?.Invoke(voice);
            SendPreview();
        }

        UpdateVoice();
    }

    private VoiceProfile Clamp(VoiceProfile voice)
    {
        return voice.Clamped(_maxPitch, _maxFormant);
    }

    /// <summary>
    /// The ready-made voice, or the player's own, that the sliders started from. They leave the other five numbers alone,
    /// so those tell. Null if none or more than one fits.
    /// </summary>
    private VoiceProfile? GetBase()
    {
        return FindBase() is { } choice ? Clamp(choice.Preset?.Profile ?? VoiceProfile.Neutral) : null;
    }

    private (VoicePresetPrototype? Preset, Button Button)? FindBase()
    {
        (VoicePresetPrototype?, Button)? found = null;
        foreach (var choice in _choices)
        {
            var voice = Clamp(choice.Preset?.Profile ?? VoiceProfile.Neutral);
            if (voice == Clamp(_voice))
                return choice;

            if (voice with { Pitch = 0f, Formant = 0f } != Clamp(_voice) with { Pitch = 0f, Formant = 0f })
                continue;

            if (found != null)
                return null;

            found = choice;
        }

        return found;
    }

    private void UpdateVoice()
    {
        var shown = Clamp(_voice);
        var choice = FindBase();
        var from = GetBase();
        var exact = from == shown;
        foreach (var (_, button) in _choices)
        {
            button.Pressed = exact && button == choice?.Button;
        }

        Custom.Pressed = !exact;
        Custom.Text = choice?.Preset is { } preset
            ? Loc.GetString("character-voice-custom-from", ("voice", Loc.GetString(preset.Name)))
            : Loc.GetString("character-voice-custom");

        Pitch.SetValueWithoutEvent(shown.Pitch);
        PitchValue.Text = Describe("character-voice-pitch", shown.Pitch);
        VoiceSize.SetValueWithoutEvent(-shown.Formant);
        SizeValue.Text = Describe("character-voice-size", -shown.Formant);

        var builtIn = GetBuiltInVoice() != VoiceEffect.None;
        foreach (var (_, button) in _choices)
        {
            button.Disabled = builtIn;
        }

        Custom.Disabled = builtIn || exact;
        _pitch.SetDisabled(builtIn, shown.Pitch == (from?.Pitch ?? 0f));
        _size.SetDisabled(builtIn, shown.Formant == (from?.Formant ?? 0f));
    }

    private static string Describe(string key, float value)
    {
        return value == 0f
            ? Loc.GetString("character-voice-unchanged")
            : Loc.GetString(value < 0f ? $"{key}-less" : $"{key}-more", ("amount", MathF.Abs(value).ToString("0.0")));
    }

    #endregion

    #region Species

    private void UpdateSpecies()
    {
        var species = _prototypes.TryIndex(_species, out var prototype) ? Loc.GetString(prototype.Name) : string.Empty;
        var builtIn = GetBuiltInVoice();
        BuiltInNote.Visible = builtIn != VoiceEffect.None;
        _speciesRow.Visible = !BuiltInNote.Visible;
        if (BuiltInNote.Visible)
        {
            var voice = Loc.GetString($"voice-disguise-voice-{builtIn.ToString().ToLowerInvariant()}");
            BuiltInNote.SetMessage(Loc.GetString("character-voice-built-in", ("species", species), ("voice", voice)));
        }

        var colour = builtIn == VoiceEffect.None && _species is { } id && _prototypes.TryIndex<SpeciesVoicePrototype>(id.Id, out var touch)
            ? touch.Colour
            : VoiceSpeciesColour.None;
        SpeciesEffect.Visible = colour != VoiceSpeciesColour.None;
        SpeciesEffect.SelectId(_speciesEffect ? EffectOn : EffectOff);
        SpeciesNote.SetMessage(Loc.GetString($"character-voice-species-{colour.ToString().ToLowerInvariant()}"));
    }

    /// <summary>
    /// A voice that a species is built with. It wins over everything that is chosen here.
    /// </summary>
    private VoiceEffect GetBuiltInVoice()
    {
        return _prototypes.TryIndex(_species, out var species) &&
               _prototypes.TryIndex(species.Prototype, out var body) &&
               body.TryComp<VoiceChatEffectComponent>(out var builtIn, _factory)
            ? builtIn.Effect
            : VoiceEffect.None;
    }

    #endregion

    #region Listening

    private void OnListenPressed()
    {
        if (Preview is not { } preview || _species is not { } species)
            return;

        if (preview.State == CharacterVoicePreviewState.Listening)
            preview.Stop();
        else
            preview.Start(new CharacterVoicePreview(_voice, species, _speciesEffect));

        UpdateListening();
    }

    private void SendPreview()
    {
        if (_species is { } species)
            Preview?.Change(new CharacterVoicePreview(_voice, species, _speciesEffect));
    }

    private void UpdateListening()
    {
        if (Preview is not { } preview || _page == null)
            return;

        var connected = _page.Connected;
        if (!connected)
        {
            preview.Stop();
            if (!_page.CanOpen && _timing.RealTime >= _nextAddress)
            {
                _nextAddress = _timing.RealTime + AddressInterval;
                _page.RequestAddress();
            }
        }

        var listening = preview.State == CharacterVoicePreviewState.Listening;
        if (!listening)
        {
            _listeningSince = _timing.RealTime;
            _hintAt = _listeningSince + SilenceHint;
        }
        else if (_page.LastHeard is { } heard && heard >= _listeningSince)
        {
            _hintAt = heard + PauseHint;
        }

        SetText(Listen, listening
            ? Loc.GetString("character-voice-stop", ("seconds", (int) Math.Ceiling(preview.TimeLeft.TotalSeconds)))
            : Loc.GetString("character-voice-listen"));
        Listen.Disabled = !listening && (!connected || !preview.InLobby || preview.State != CharacterVoicePreviewState.Off);
        OpenPage.Visible = !connected && preview.InLobby;
        OpenPage.Disabled = !_page.CanOpen;
        SetText(Status, Loc.GetString(GetStatus(preview, _page, listening)));
    }

    private string GetStatus(CharacterVoicePreviewSystem preview, ICharacterVoicePage page, bool listening)
    {
        if (!preview.InLobby)
            return "character-voice-status-lobby";

        if (!page.Connected)
            return "character-voice-status-page";

        if (page.HearsNothing)
            return "character-voice-status-deaf";

        if (page.MicMuted)
            return "character-voice-status-muted";

        if (listening)
        {
            return _timing.RealTime > _hintAt
                ? "character-voice-status-silent"
                : "character-voice-status-listening";
        }

        return preview.LastEnd switch
        {
            CharacterVoicePreviewEnd.TimeUp => "character-voice-status-time-up",
            CharacterVoicePreviewEnd.Refused => "character-voice-status-refused",
            _ => "character-voice-status-ready",
        };
    }

    #endregion

    #region Settings of the server

    private void OnSwitched(bool enabled)
    {
        UpdateVisible();
    }

    private void OnLimitChanged(float limit)
    {
        UpdateLimits();
    }

    private void UpdateVisible()
    {
        Visible = _page != null && _cfg.GetCVar(GoobCVars.VoiceChatEnabled) && _cfg.GetCVar(CharacterVoiceCVars.Enabled);
    }

    // The voice itself stays as it is until the player changes it or the character is saved.
    private void UpdateLimits()
    {
        _maxPitch = SetLimit(_pitch, _cfg.GetCVar(CharacterVoiceCVars.MaxPitch), VoiceProfile.MaxPitch);
        _maxFormant = SetLimit(_size, _cfg.GetCVar(CharacterVoiceCVars.MaxFormant), VoiceProfile.MaxFormant);
        UpdateVoice();
        UpdateSpecies();
    }

    private static float SetLimit(SliderRow row, float limit, float highest)
    {
        limit = float.IsFinite(limit) ? Math.Clamp(limit, 0f, highest) : 0f;
        row.Visible = limit >= SmallestLimit;
        if (!row.Visible)
            return limit;

        // A slider that is moved by its new ends must not change the voice.
        row.Slider.SetValueWithoutEvent(0f);
        row.Slider.MinValue = -limit;
        row.Slider.MaxValue = limit;
        return limit;
    }

    #endregion

    private static BoxContainer CreateRow(string caption, VAlignment alignment, params Control[] controls)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        FillRow(row, caption, alignment, controls);
        return row;
    }

    private static void FillRow(BoxContainer row, string caption, VAlignment alignment, params Control[] controls)
    {
        row.AddChild(new Label
        {
            Text = Loc.GetString(caption),
            StyleClasses = { HullStyleClasses.FieldLabel },
            MinWidth = CaptionWidth,
            VerticalAlignment = alignment,
            Margin = alignment == VAlignment.Top ? new Thickness(0, 4, 0, 0) : default,
        });
        foreach (var control in controls)
        {
            row.AddChild(control);
        }
    }

    private static Button CreateChoice(string text)
    {
        return new Button { Text = text, ToggleMode = true, StyleClasses = { HullStyleClasses.Tab } };
    }

    private static RichTextLabel CreateNote()
    {
        return new RichTextLabel
        {
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { HullStyleClasses.FieldLabel },
        };
    }

    // Only when it is another one: this runs every frame.
    private static void SetText(Button button, string text)
    {
        if (button.Text != text)
            button.Text = text;
    }

    private static void SetText(RichTextLabel label, string text)
    {
        if (label.Text != text)
            label.Text = text;
    }

    private sealed class SliderRow : BoxContainer
    {
        public readonly Slider Slider;
        public readonly Label Value;
        public readonly Button Reset;

        public SliderRow(string key)
        {
            Orientation = LayoutOrientation.Horizontal;
            SeparationOverride = 6;
            var tooltip = Loc.GetString($"{key}-tooltip");
            Slider = new Slider
            {
                StyleClasses = { HullStyleClasses.Slider },
                Rounded = true,
                RoundingDecimals = 1,
                HorizontalExpand = true,
                VerticalAlignment = VAlignment.Center,
                ToolTip = tooltip,
            };
            Value = new Label
            {
                StyleClasses = { HullStyleClasses.FieldLabel },
                MinWidth = ValueWidth,
                VerticalAlignment = VAlignment.Center,
                ToolTip = tooltip,
            };
            Reset = new Button
            {
                Text = Loc.GetString("ui-options-bind-reset"),
                ToolTip = Loc.GetString("character-voice-reset-tooltip"),
                StyleClasses = { HullStyleClasses.Plate },
            };
            FillRow(this, key, VAlignment.Center, Slider, Value, Reset);
        }

        public void SetDisabled(bool disabled, bool atStart)
        {
            Slider.Disabled = disabled;
            Slider.Modulate = disabled ? Color.White.WithAlpha(DisabledOpacity) : Color.White;
            Reset.Disabled = disabled || atStart;
        }
    }
}
