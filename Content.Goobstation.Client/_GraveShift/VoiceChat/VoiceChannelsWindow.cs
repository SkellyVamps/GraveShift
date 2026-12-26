// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Numerics;
using Content.Shared.Ghost.Components;
using Robust.Client.Player;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The Headset channels panel in its own window.
/// </summary>
public sealed partial class VoiceChannelsWindow : DefaultWindow
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;

    private bool? _ghost;

    public readonly VoiceChannelsControl Channels;

    public VoiceChannelsWindow()
    {
        IoCManager.InjectDependencies(this);
        UpdateTitle();
        MinSize = new Vector2(520, 360);
        SetSize = new Vector2(600, 520);
        Channels = new VoiceChannelsControl();
        Contents.AddChild(Channels);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateTitle();
    }

    // Ghosts have no headset.
    private void UpdateTitle()
    {
        var ghost = _entMan.HasComponent<GhostComponent>(_player.LocalEntity);
        if (_ghost == ghost)
            return;

        _ghost = ghost;
        Title = Loc.GetString(ghost ? "voice-channels-title-ghost" : "voice-channels-title");
    }
}
