// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.Fragments;
using Robust.Client.UserInterface;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The crew ledger as a PDA program: the crew records of a rank holder, on the PDA that was issued to them.
/// The program carries no state of its own. On any other PDA, and for anyone but the officer the PDA was
/// issued to, it shows one line and nothing else; the server refuses such a PDA whatever the client shows.
/// </summary>
public sealed partial class MeritLedgerUi : UIFragment
{
    private StandingLedgerControl? _control;

    public override Control GetUIFragmentRoot()
    {
        return _control!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        _control = new StandingLedgerControl(entities.GetNetEntity(userInterface.Owner));
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
    }
}
