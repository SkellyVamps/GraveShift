// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Goobstation.Client.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Speech;
using Content.Shared.StatusIcon;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The Voice section of the Headset channels panel, for people with a voice disguiser or an old voice mask: the voice, the
/// name others see, and a test. It looks the same whether the disguise is on or off; only the action button shows that.
/// </summary>
/// <remarks>
/// Every setting shows what the server last said, so a change appears once the server has made it.
/// </remarks>
public sealed partial class VoiceDisguiseControl : PanelContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VoiceChatManager _voice = default!;

    private static readonly ProtoId<JobIconPrototype> NoIdIcon = "JobIconNoId";

    private readonly VoiceChannelsControl _owner;
    private readonly Label _ownVoice;
    private readonly BoxContainer _nameRow;
    private readonly BoxContainer _style;
    private readonly TextureRect _iconPreview;

    // The first entry of each is null, which is the default.
    private readonly List<ProtoId<SpeechVerbPrototype>?> _verbs = new() { null };
    private readonly List<ProtoId<JobIconPrototype>?> _icons = new() { null };

    private IReadOnlyList<VoiceEffect>? _shownVoices;
    private VoiceDisguiseComponent? _shownDisguise;
    private string? _shownName;
    private ProtoId<JobIconPrototype>? _shownIcon;

    public readonly OptionButton Voices;
    public readonly Button Test;
    public readonly LineEdit NameEdit;
    public readonly Button SetName;
    public readonly Button More;
    public readonly CheckBox HideAccent;
    public readonly OptionButton SpeechVerb;
    public readonly OptionButton JobIcon;

    /// <summary>
    /// The voices that can be picked now.
    /// </summary>
    public IReadOnlyList<VoiceEffect> OfferedVoices => _shownVoices ?? [];

    /// <summary>
    /// The player's body keeps its own voice, so there is none to pick.
    /// </summary>
    public bool OwnVoice => _ownVoice.Visible;

    public VoiceDisguiseControl(VoiceChannelsControl owner)
    {
        IoCManager.InjectDependencies(this);
        _owner = owner;
        HorizontalExpand = true;
        Visible = false;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = VoiceChannelsControl.PanelColor,
            ContentMarginLeftOverride = 6,
            ContentMarginRightOverride = 6,
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
        };

        Voices = new OptionButton { MinWidth = 130 };
        Voices.OnItemSelected += args => Requests?.SetVoice((VoiceEffect) args.Id);

        _ownVoice = new Label
        {
            Text = Loc.GetString("voice-disguise-own-voice"),
            StyleClasses = { StyleClass.LabelSubText },
            VerticalAlignment = VAlignment.Center,
            Visible = false,
        };

        Test = new Button { MinWidth = 90 };
        Test.OnPressed += _ => OnTestPressed();

        NameEdit = new LineEdit
        {
            HorizontalExpand = true,
            ToolTip = Loc.GetString("voice-disguise-name-tooltip"),
            IsValid = text => text.Length <= _cfg.GetCVar(CCVars.MaxNameLength),
        };
        NameEdit.OnTextEntered += _ => SendName();

        SetName = new Button { Text = Loc.GetString("voice-disguise-name-set") };
        SetName.OnPressed += _ => SendName();

        More = new Button { Text = Loc.GetString("voice-disguise-more"), ToggleMode = true };

        HideAccent = new CheckBox
        {
            Text = Loc.GetString("voice-disguise-hide-accent"),
            ToolTip = Loc.GetString("voice-disguise-hide-accent-tooltip"),
        };
        HideAccent.OnToggled += args =>
        {
            if (_shownDisguise is { } disguise)
                Requests?.SetStyle(args.Pressed, disguise.SpeechVerb, disguise.JobIcon);
        };

        SpeechVerb = new OptionButton
        {
            HorizontalExpand = true,
            ToolTip = Loc.GetString("voice-disguise-verb-tooltip"),
        };
        SpeechVerb.OnItemSelected += args =>
        {
            if (_shownDisguise is { } disguise)
                Requests?.SetStyle(disguise.HideAccent, _verbs[args.Id], disguise.JobIcon);
        };

        _iconPreview = new TextureRect
        {
            MinSize = new Vector2(20, 20),
            TextureScale = new Vector2(2, 2),
            Stretch = TextureRect.StretchMode.KeepCentered,
            VerticalAlignment = VAlignment.Center,
        };
        JobIcon = new OptionButton
        {
            HorizontalExpand = true,
            ToolTip = Loc.GetString("voice-disguise-icon-tooltip"),
        };
        JobIcon.OnItemSelected += args =>
        {
            if (_shownDisguise is { } disguise)
                Requests?.SetStyle(disguise.HideAccent, disguise.SpeechVerb, _icons[args.Id]);
        };

        AddStyles();

        _nameRow = Row(Caption("voice-disguise-name"), NameEdit, SetName, More);
        _style = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children =
            {
                Row(HideAccent, Caption("voice-disguise-verb"), SpeechVerb),
                Row(Caption("voice-disguise-icon"), _iconPreview, JobIcon),
            },
        };
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children =
            {
                Row(Caption("voice-disguise-voice"), Voices, _ownVoice, new Control { HorizontalExpand = true }, Test),
                _nameRow,
                _style,
            },
        });
    }

    private VoiceDisguiseSystem? Requests => _systems.GetEntitySystemOrNull<VoiceDisguiseSystem>();

    /// <summary>
    /// The name of a voice in the player's language.
    /// </summary>
    public static string GetVoiceName(VoiceEffect voice)
    {
        return Loc.GetString($"voice-disguise-voice-{voice.ToString().ToLowerInvariant()}");
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        // Nobody else can hear the player during a test, so it must not outlast the panel.
        Requests?.StopTest();
    }

    /// <summary>
    /// Called every frame by the panel, also while this is hidden.
    /// </summary>
    internal void UpdateState()
    {
        var system = Requests;
        var disguise = system?.GetDisguise();
        if (system == null || disguise is not ({ Available: true } or { MaskUnlocked: true }))
        {
            Visible = false;
            _shownDisguise = null;
            return;
        }

        // Another body has another name; do not keep what was typed for the last one.
        if (_shownDisguise != disguise)
        {
            _shownDisguise = disguise;
            _shownName = disguise.FakeName;
            NameEdit.Text = disguise.FakeName ?? string.Empty;
        }

        Visible = true;
        UpdateVoices(system, disguise);
        UpdateTest(system, disguise);

        _nameRow.Visible = disguise.Available;
        _style.Visible = disguise.Available && More.Pressed;
        if (!disguise.Available)
            return;

        UpdateName(disguise);
        UpdateStyle(disguise);
    }

    private void UpdateVoices(VoiceDisguiseSystem system, VoiceDisguiseComponent disguise)
    {
        var ownVoice = system.HasOwnVoice();
        _ownVoice.Visible = ownVoice;
        Voices.Visible = !ownVoice;

        var offered = VoiceDisguiseVoices.For(disguise);
        if (_shownVoices != offered)
        {
            _shownVoices = offered;
            Voices.Clear();
            foreach (var voice in offered)
            {
                Voices.AddItem(GetVoiceName(voice), (int) voice);
            }
        }

        var picked = (int) VoiceDisguiseVoices.Picked(disguise);
        if (Voices.SelectedId != picked)
            Voices.TrySelectId(picked);
    }

    private void UpdateTest(VoiceDisguiseSystem system, VoiceDisguiseComponent disguise)
    {
        Test.Visible = disguise.Available;
        Test.Disabled = !system.Testing && !_voice.WebConnected;
        VoiceChannelsControl.SetText(Test, Loc.GetString(system.Testing ? "voice-disguise-test-stop" : "voice-disguise-test"));
        VoiceChannelsControl.SetToolTip(Test, Loc.GetString(Test.Disabled ? "voice-disguise-test-no-mic" : "voice-disguise-test-tooltip"));
    }

    private void UpdateName(VoiceDisguiseComponent disguise)
    {
        if (_shownName != disguise.FakeName)
        {
            _shownName = disguise.FakeName;
            NameEdit.Text = disguise.FakeName ?? string.Empty;
        }

        if (NameEdit.PlaceHolder != disguise.RolledName)
            NameEdit.PlaceHolder = disguise.RolledName;

        SetName.Disabled = NameEdit.Text.Trim() == (disguise.FakeName ?? string.Empty);
    }

    private void UpdateStyle(VoiceDisguiseComponent disguise)
    {
        HideAccent.Pressed = disguise.HideAccent;
        Select(SpeechVerb, _verbs.IndexOf(disguise.SpeechVerb));
        Select(JobIcon, _icons.IndexOf(disguise.JobIcon));

        var icon = disguise.JobIcon ?? NoIdIcon;
        if (_shownIcon == icon && _iconPreview.Texture != null)
            return;

        _shownIcon = icon;
        _iconPreview.Texture = _proto.TryIndex(icon, out var prototype) ? _owner.GetIcon(prototype.Icon) : null;
    }

    private static void Select(OptionButton button, int id)
    {
        if (id >= 0 && button.SelectedId != id)
            button.TrySelectId(id);
    }

    private void SendName()
    {
        Requests?.SetName(NameEdit.Text);
    }

    private void OnTestPressed()
    {
        if (Requests is not { } system)
            return;

        if (system.Testing)
            system.StopTest();
        else
            system.StartTest();
    }

    private void AddStyles()
    {
        SpeechVerb.AddItem(Loc.GetString("voice-disguise-verb-default"));
        foreach (var verb in _proto.EnumeratePrototypes<SpeechVerbPrototype>()
                     .Where(verb => verb.ID != SharedChatSystem.DefaultSpeechVerb.Id)
                     .OrderBy(verb => Loc.GetString(verb.Name), StringComparer.CurrentCulture))
        {
            _verbs.Add(verb.ID);
            SpeechVerb.AddItem(Loc.GetString(verb.Name));
        }

        // The same icons as on an agent ID card.
        var selectable = _proto.EnumeratePrototypes<JobIconGroupPrototype>()
            .SelectMany(group => group.Icons)
            .ToHashSet();
        JobIcon.AddItem(Loc.GetString("voice-disguise-icon-default"));
        foreach (var icon in _proto.EnumeratePrototypes<JobIconPrototype>()
                     .Where(icon => icon.ID != NoIdIcon.Id && selectable.Contains(icon.ID))
                     .OrderBy(icon => icon.LocalizedJobName, StringComparer.CurrentCulture))
        {
            _icons.Add(icon.ID);
            JobIcon.AddItem(icon.LocalizedJobName);
        }
    }

    private static Label Caption(string text)
    {
        return new Label { Text = Loc.GetString(text), VerticalAlignment = VAlignment.Center };
    }

    private static BoxContainer Row(params Control[] controls)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }
}
