// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Inventory;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// Tells the server which handheld radio or intercom the player talks into, with the talk key or the button in an
/// intercom's window. The server decides whether they can.
/// </summary>
public sealed partial class VoiceRadioDeviceSystem : EntitySystem
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private EntityUid? _button;
    private EntityUid? _key;
    private EntityUid? _sent;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => LetGo());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => LetGo());
        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalkDevice,
            InputCmdHandler.FromDelegate(_ => HoldKey(true), _ => HoldKey(false)));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalkDevice, null);
    }

    /// <summary>
    /// The button of this intercom's window is held, or with null let go of.
    /// </summary>
    public void HoldButton(EntityUid? device)
    {
        _button = device;
        Send();
    }

    private void HoldKey(bool held)
    {
        _key = held ? FindDevice() : null;
        Send();
    }

    private void LetGo()
    {
        _button = null;
        _key = null;
        Send();
    }

    private void Send()
    {
        var device = _button ?? _key;
        if (device == _sent)
            return;

        _sent = device;
        RaiseNetworkEvent(new VoiceDeviceTalkEvent(GetNetEntity(device)));
    }

    /// <summary>
    /// What the key talks into: the intercom whose window is open, else the radio in the active hand, in another hand,
    /// or worn.
    /// </summary>
    public EntityUid? FindDevice()
    {
        if (_player.LocalEntity is not { } player)
            return null;

        foreach (var (entity, key) in _ui.GetActorUis(player))
        {
            if (key is IntercomUiKey && HasComp<VoiceRadioDeviceComponent>(entity))
                return entity;
        }

        if (_hands.GetActiveItem(player) is { } active && IsHandheld(active))
            return active;

        // Hands come first.
        foreach (var item in _inventory.GetHandOrInventoryEntities(player))
        {
            if (IsHandheld(item))
                return item;
        }

        return null;
    }

    private bool IsHandheld(EntityUid uid)
    {
        return HasComp<VoiceRadioDeviceComponent>(uid) && !HasComp<IntercomComponent>(uid);
    }
}
