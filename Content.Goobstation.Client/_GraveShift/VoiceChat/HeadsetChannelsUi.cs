// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using Content.Client.UserInterface.Fragments;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The Headset channels PDA program. It shows the channels of whoever is looking, so the PDA sends it no state.
/// </summary>
public sealed partial class HeadsetChannelsUi : UIFragment
{
    private Control? _root;

    public override Control GetUIFragmentRoot()
    {
        return _root!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _root = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(4),
            Children = { new VoiceChannelsControl() },
        };
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
    }
}
