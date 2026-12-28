// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Body.Components; // GraveShift
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Robust.Shared.Network;

namespace Content.Shared.Body.Systems;
public partial class SharedBodySystem
{
    [Dependency] private readonly SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private readonly INetManager _net = default!;

    // GraveShift start - a limb keeps its looks in official's VisualOrgan and VisualOrganMarkings, on and off the body
    [Dependency] private readonly SharedVisualBodySystem _visualBody = default!;

    private void InitializePartAppearances()
    {
        base.Initialize();

        SubscribeLocalEvent<SurgicalBodyComponent, BodyPartAddedEvent>(OnPartAttachedToBody);
        SubscribeLocalEvent<SurgicalBodyComponent, BodyPartRemovedEvent>(OnPartDroppedFromBody);
    }

    private void OnPartAttachedToBody(Entity<SurgicalBodyComponent> ent, ref BodyPartAddedEvent args)
    {
        if (_net.IsClient)
            return;

        LeaveTailWithTorso(args.Part);

        // A new limb, for example a bio-synthetic one, becomes one of the species. One of somebody else stays as it is.
        if (TryComp(ent, out HumanoidAppearanceComponent? looks) && looks.ProfileLoaded && TryNoteOwner(ent, args.Part))
            _visualBody.AdaptLimb(args.Part.Owner, args.Part.Comp.Species);
    }

    private void OnPartDroppedFromBody(Entity<SurgicalBodyComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (_net.IsClient || TerminatingOrDeleted(ent) || TerminatingOrDeleted(args.Part))
            return;

        ShowTailOnGroin(ent, args.Part);
    }
    // GraveShift end
}
