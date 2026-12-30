// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Linq;
using Content.Client.Stylesheets;
using Robust.Client.Input;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// Shows the key bound to a function. Click it and press a key to bind that instead; Escape cancels. It is saved as
/// the Controls menu does.
/// </summary>
public sealed class VoiceKeyRebindButton : Button
{
    private readonly IInputManager _input;
    private readonly BoundKeyFunction _function;
    private readonly HashSet<Keyboard.Key> _pressed = new();

    public bool Listening { get; private set; }

    public VoiceKeyRebindButton(IInputManager input, BoundKeyFunction function)
    {
        _input = input;
        _function = function;
        StyleClasses.Add(StyleClass.ButtonSmall);
        ToolTip = Loc.GetString("voice-channels-key-tooltip");
        OnPressed += _ => StartListening();
        UpdateText();
    }

    /// <summary>
    /// The name of the key a function is bound to.
    /// </summary>
    public static string GetKeyName(IInputManager input, BoundKeyFunction function)
    {
        return input.TryGetKeyBinding(function, out var binding)
            ? binding.GetKeyString()
            : Loc.GetString("voice-channels-key-unbound");
    }

    public void UpdateText()
    {
        VoiceChannelsControl.SetText(this,
            Listening ? Loc.GetString("voice-channels-key-press") : GetKeyName(_input, _function));
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        StopListening();
    }

    private void StartListening()
    {
        if (Listening)
            return;

        Listening = true;
        _pressed.Clear();
        _input.FirstChanceOnKeyEvent += OnKey;
        UpdateText();
    }

    private void StopListening()
    {
        if (!Listening)
            return;

        Listening = false;
        _input.FirstChanceOnKeyEvent -= OnKey;
        UpdateText();
    }

    private void OnKey(KeyEventArgs args, KeyEventType type)
    {
        // A click does what it always does and is never bound. It ends the wait for a key, so that two of these
        // buttons cannot wait at once.
        if (args.Key is Keyboard.Key.MouseLeft or Keyboard.Key.MouseRight)
        {
            if (type == KeyEventType.Down)
                StopListening();
            return;
        }

        args.Handle();
        if (type == KeyEventType.Down)
            _pressed.Add(args.Key);

        // A key that was already held, for walking or talking, is only let go of.
        if (type != KeyEventType.Up || !_pressed.Remove(args.Key))
            return;

        if (args.Key != Keyboard.Key.Escape)
            Bind(args);

        StopListening();
    }

    private void Bind(KeyEventArgs args)
    {
        var key = args.Key;
        var mods = new Keyboard.Key[3];
        var count = 0;
        if (args.Control && key != Keyboard.Key.Control)
            mods[count++] = Keyboard.Key.Control;
        if (args.Shift && key != Keyboard.Key.Shift)
            mods[count++] = Keyboard.Key.Shift;
        if (args.Alt && key != Keyboard.Key.Alt)
            mods[count] = Keyboard.Key.Alt;

        // A binding that is removed while it is held is never let go of, and the player would keep talking.
        if (_input.DownKeyFunctions.Contains(_function))
            _input.ReleaseAllKeys();

        // Only the first binding, which is the one shown here, is replaced. The Controls menu has room for a second one,
        // which goes back behind the new one.
        var bindings = _input.GetKeyBindings(_function).ToArray();
        foreach (var existing in bindings)
        {
            _input.RemoveBinding(existing);
        }

        var added = _input.RegisterBinding(new KeyBindingRegistration
        {
            Function = _function,
            BaseKey = key,
            Mod1 = mods[0],
            Mod2 = mods[1],
            Mod3 = mods[2],
            Type = KeyBindingType.State,
            CanFocus = key == Keyboard.Key.MouseMiddle,
        });

        foreach (var other in bindings.Skip(1))
        {
            if (IsSameCombination(other, added))
                continue;

            _input.RegisterBinding(new KeyBindingRegistration
            {
                Function = _function,
                BaseKey = other.BaseKey,
                Mod1 = other.Mod1,
                Mod2 = other.Mod2,
                Mod3 = other.Mod3,
                Type = other.BindingType,
                Priority = other.Priority,
                CanFocus = other.CanFocus,
                CanRepeat = other.CanRepeat,
                AllowSubCombs = other.AllowSubCombs,
                CommandWhenUIFocused = other.CommandWhenUIFocused,
            });
        }

        _input.SaveToUserData();
    }

    private static bool IsSameCombination(IKeyBinding a, IKeyBinding b)
    {
        return a.BaseKey == b.BaseKey && a.Mod1 == b.Mod1 && a.Mod2 == b.Mod2 && a.Mod3 == b.Mod3;
    }
}
