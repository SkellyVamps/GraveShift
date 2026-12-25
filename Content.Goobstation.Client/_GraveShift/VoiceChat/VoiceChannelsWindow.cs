// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Numerics;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The Headset channels panel in its own window.
/// </summary>
public sealed class VoiceChannelsWindow : DefaultWindow
{
    public readonly VoiceChannelsControl Channels;

    public VoiceChannelsWindow()
    {
        Title = Loc.GetString("voice-channels-title");
        MinSize = new Vector2(520, 360);
        SetSize = new Vector2(600, 520);
        Channels = new VoiceChannelsControl();
        Contents.AddChild(Channels);
    }
}
