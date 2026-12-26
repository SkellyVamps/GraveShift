// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.Fragments;
using Robust.Client.UserInterface;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The service record as a PDA program. The program carries no state of its own: the control shows the record
/// of whoever is looking, which the server sends to that player only.
/// </summary>
public sealed partial class MeritRecordUi : UIFragment
{
    private StandingRecordControl? _control;

    public override Control GetUIFragmentRoot()
    {
        return _control!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _control = new StandingRecordControl();
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
    }
}
