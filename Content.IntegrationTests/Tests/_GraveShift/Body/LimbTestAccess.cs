// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._Shitmed.Medical.Surgery.Pain.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared.Body.Part;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The answers for which no system has a public function. If the inside of the body changes, only this class has to follow.
/// </summary>
internal static class LimbTestAccess
{
    /// <summary>The body a limb belongs to, none for a loose limb.</summary>
    public static EntityUid? BodyOf(IEntityManager entMan, EntityUid limb)
    {
        return entMan.GetComponent<BodyPartComponent>(limb).Body;
    }

    /// <summary>The bone inside a limb.</summary>
    public static Entity<BoneComponent> BoneOf(IEntityManager entMan, EntityUid limb)
    {
        var bone = entMan.GetComponent<WoundableComponent>(limb).Bone.ContainedEntities.Single();
        return (bone, entMan.GetComponent<BoneComponent>(bone));
    }

    /// <summary>The limb that the wounds of this limb think it hangs on.</summary>
    public static EntityUid? WoundParent(IEntityManager entMan, EntityUid limb)
    {
        return entMan.GetComponent<WoundableComponent>(limb).ParentWoundable;
    }

    /// <summary>The limb that the wounds of this limb think is the middle of the body.</summary>
    public static EntityUid WoundRoot(IEntityManager entMan, EntityUid limb)
    {
        return entMan.GetComponent<WoundableComponent>(limb).RootWoundable;
    }

    /// <summary>The limbs that the wounds of this limb think hang on it.</summary>
    public static IReadOnlyCollection<EntityUid> WoundChildren(IEntityManager entMan, EntityUid limb)
    {
        return entMan.GetComponent<WoundableComponent>(limb).ChildWoundables;
    }

    /// <summary>The limbs that a nerve system feels.</summary>
    public static IEnumerable<EntityUid> NervesOf(Entity<NerveSystemComponent> system)
    {
        return system.Comp.Nerves;
    }

    /// <summary>The nerve system that a limb reports its pain to.</summary>
    public static EntityUid NerveSystemOf(IEntityManager entMan, EntityUid limb)
    {
        return entMan.GetComponent<NerveComponent>(limb).ParentedNerveSystem;
    }

    /// <summary>Walking and running speed that the legs give, without clothes, damage or other effects.</summary>
    public static (float Walk, float Sprint) SpeedOf(IEntityManager entMan, EntityUid body)
    {
        var speed = entMan.GetComponent<MovementSpeedModifierComponent>(body);
        return (speed.BaseWalkSpeed, speed.BaseSprintSpeed);
    }
}
