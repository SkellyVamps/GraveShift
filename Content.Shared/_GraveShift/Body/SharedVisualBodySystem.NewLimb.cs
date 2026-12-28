// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    /// <summary>
    /// Gives a limb the picture that this limb has in a species. Its sex and colours stay.
    /// </summary>
    public void AdaptLimb(Entity<VisualOrganComponent?> limb, ProtoId<SpeciesPrototype> species)
    {
        if (!Resolve(limb, ref limb.Comp, false)
            || CompOrNull<OrganComponent>(limb)?.Category is not { } category
            || !_marking.GetOrgans(species).TryGetValue(category, out var usualId)
            || Prototype(limb)?.ID == usualId.Id
            || !ProtoMan.TryIndex(usualId, out var usual)
            || !usual.TryComp<VisualOrganComponent>(out var picture, Factory)
            || !picture.Layer.Equals(limb.Comp.Layer))
            return;

        var data = CopyPicture(picture.Data);
        data.Color = limb.Comp.Data.Color;
        if (picture.SexStateOverrides?.TryGetValue(limb.Comp.Profile.Sex, out var state) == true)
            data.State = state;

        limb.Comp.SexStateOverrides = picture.SexStateOverrides;
        SetOrganAppearance((limb, limb.Comp), data, picture.Displacement);
    }
}
