// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._GraveShift.Body;
using Content.Shared._GraveShift.Body.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body.Systems;

public partial class SharedBodySystem
{
    private static readonly ProtoId<OrganCategoryPrototype> GroinCategory = "Groin";

    /// <summary>
    /// False only if this body should have a groin and has lost it. Then its tail isn't shown either. A body that never had
    /// a groin, such as a rat, counts as if it had one.
    /// </summary>
    public bool HasGroin(EntityUid body)
    {
        return !TryComp(body, out SurgicalBodyComponent? surgical)
            || surgical.Layout is not { } layout
            || !Prototypes.TryIndex(layout, out var prototype)
            || !prototype.Organs.ContainsKey(GroinCategory)
            || BodyHasPartType(body, BodyPartType.Groin);
    }

    /// <summary>
    /// Whether what lies on this layer belongs to the tail. The torso has its markings, but they go with the groin.
    /// </summary>
    public static bool IsTail(HumanoidVisualLayers layer)
    {
        return layer is HumanoidVisualLayers.Tail or HumanoidVisualLayers.TailBehind
            or HumanoidVisualLayers.TailBehindBackpack or HumanoidVisualLayers.TailOversuit;
    }

    /// <summary>
    /// Copies the tail to a groin that came off, so that it is seen on it.
    /// </summary>
    private void ShowTailOnGroin(EntityUid body, Entity<BodyPartComponent> groin)
    {
        if (groin.Comp.PartType != BodyPartType.Groin || !TryComp(groin, out VisualOrganMarkingsComponent? own)
            || !TryComp(body, out BodyComponent? bodyComp) || bodyComp.Organs is not { } organs)
            return;

        var markings = SharedVisualBodySystem.CopyMarkings(own.Markings);
        foreach (var uid in organs.ContainedEntities)
        {
            if (uid == groin.Owner || !TryComp(uid, out VisualOrganMarkingsComponent? others))
                continue;

            foreach (var (layer, tails) in others.Markings)
            {
                if (IsTail(layer) && tails.Count > 0)
                    markings.TryAdd(layer, tails.ToList());
            }
        }

        if (markings.Count != own.Markings.Count)
            _visualBody.SetFinishedMarkings((groin, own), markings);
    }

    /// <summary>
    /// Takes the copy of the tail away again. The torso still has the real one.
    /// </summary>
    private void LeaveTailWithTorso(Entity<BodyPartComponent> groin)
    {
        if (groin.Comp.PartType != BodyPartType.Groin || !TryComp(groin, out VisualOrganMarkingsComponent? own))
            return;

        var markings = own.Markings.Where(layer => !IsTail(layer.Key)).ToDictionary();
        if (markings.Count != own.Markings.Count)
            _visualBody.SetFinishedMarkings((groin, own), markings);
    }

    /// <summary>
    /// Notes whose limb it was first. Others tell by this whether somebody has a limb of another species. A prosthetic is of none.
    /// </summary>
    /// <returns>False if it belonged to somebody before.</returns>
    private bool TryNoteOwner(EntityUid body, Entity<BodyPartComponent> limb)
    {
        if (limb.Comp.HadOwner || limb.Comp.ToHumanoidLayers() == null || HasComp<OwnColorComponent>(limb)
            || !_humanoid.TryGetSpecies(body, out var species))
            return false;

        limb.Comp.HadOwner = true;
        limb.Comp.Species = species;
        Dirty(limb);
        return true;
    }
}
