// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Hands.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Consciousness.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Atmos;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// What the tests of limbs and wounds share. They ask only public functions and <see cref="LimbTestAccess"/>.
/// </summary>
public abstract class LimbGameTest : GameTest
{
    // Only the server decides about limbs and wounds.
    public override PoolSettings PoolSettings => new() { Connected = false };

    protected static readonly EntProtoId Human = "MobHuman";
    protected static readonly EntProtoId Item = "Crowbar";

    /// <summary>Every single limb that can be aimed at.</summary>
    protected static readonly TargetBodyPart[] AllTargets =
    [
        TargetBodyPart.Head, TargetBodyPart.Chest, TargetBodyPart.Groin,
        TargetBodyPart.LeftArm, TargetBodyPart.LeftHand, TargetBodyPart.RightArm, TargetBodyPart.RightHand,
        TargetBodyPart.LeftLeg, TargetBodyPart.LeftFoot, TargetBodyPart.RightLeg, TargetBodyPart.RightFoot,
    ];

    [SidedDependency(Side.Server)] protected readonly ConsciousnessSystem Consciousness = default!;
    [SidedDependency(Side.Server)] protected readonly DamageableSystem Damageable = default!;
    [SidedDependency(Side.Server)] protected readonly HandsSystem Hands = default!;
    [SidedDependency(Side.Server)] protected readonly MobStateSystem MobStates = default!;
    [SidedDependency(Side.Server)] protected readonly SharedBodySystem Bodies = default!;
    [SidedDependency(Side.Server)] protected readonly StandingStateSystem Standing = default!;
    [SidedDependency(Side.Server)] protected readonly TraumaSystem Traumas = default!;
    [SidedDependency(Side.Server)] protected readonly WoundSystem Wounds = default!;

    [SidedDependency(Side.Server)] private readonly AtmosphereSystem _atmosphere = default!;

    protected EntityCoordinates Coords;

    protected async Task Prepare()
    {
        var map = await Pair.CreateTestMap();
        Coords = map.GridCoords;
        await Server.WaitPost(() =>
        {
            // Nobody may suffocate, freeze or burst.
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, 21.824779f);
            air.AdjustMoles(Gas.Nitrogen, 82.10312f);
            _atmosphere.SetMapAtmosphere(map.MapUid, false, air);
        });
    }

    protected EntityUid SpawnMob(EntProtoId prototype)
    {
        return SEntMan.SpawnAtPosition(prototype, Coords);
    }

    protected EntityUid? FindLimb(EntityUid body, TargetBodyPart target)
    {
        var (type, symmetry) = Bodies.ConvertTargetBodyPart(target);
        foreach (var limb in Bodies.GetBodyChildrenOfType(body, type, symmetry: symmetry))
        {
            return limb.Id;
        }

        return null;
    }

    protected EntityUid Limb(EntityUid body, TargetBodyPart target)
    {
        var limb = FindLimb(body, target);
        Assert.That(limb, Is.Not.Null, $"{SEntMan.ToPrettyString(body)} has no {target}");
        return limb!.Value;
    }

    protected HashSet<EntityUid> LimbsOf(EntityUid body)
    {
        return Bodies.GetBodyChildren(body).Select(limb => limb.Id).ToHashSet();
    }

    /// <summary>
    /// The limb itself and everything that hangs on it.
    /// </summary>
    protected List<EntityUid> Branch(EntityUid limb)
    {
        return Bodies.GetBodyPartChildren(limb).Select(child => child.Id).ToList();
    }

    protected WoundableComponent Woundable(EntityUid limb)
    {
        return SEntMan.GetComponent<WoundableComponent>(limb);
    }

    /// <summary>
    /// The side of the hand that hangs on this arm or is this hand.
    /// </summary>
    protected static HandLocation? HandSide(TargetBodyPart target)
    {
        return target switch
        {
            TargetBodyPart.LeftArm or TargetBodyPart.LeftHand => HandLocation.Left,
            TargetBodyPart.RightArm or TargetBodyPart.RightHand => HandLocation.Right,
            _ => null,
        };
    }

    protected string? FindHand(EntityUid body, HandLocation side)
    {
        foreach (var id in Hands.EnumerateHands(body))
        {
            if (Hands.TryGetHand(body, id, out var hand) && hand.Value.Location == side)
                return id;
        }

        return null;
    }

    /// <summary>
    /// Puts a new item into the hand on that side.
    /// </summary>
    protected EntityUid Hold(EntityUid body, HandLocation side)
    {
        var item = SEntMan.SpawnAtPosition(Item, Coords);
        var hand = FindHand(body, side);
        Assert.That(hand, Is.Not.Null, $"{SEntMan.ToPrettyString(body)} has no hand on the {side}");
        Assert.That(Hands.TryPickup(body, item, hand, animate: false), Is.True, $"{SEntMan.ToPrettyString(body)} could not use the hand on the {side}");
        Assert.That(Hands.GetHeldItem(body, hand), Is.EqualTo(item));
        return item;
    }

    protected bool IsLyingOnTheFloor(EntityUid uid)
    {
        return SEntMan.EntityExists(uid) && SEntMan.GetComponent<TransformComponent>(uid).ParentUid == Coords.EntityId;
    }

    protected static DamageSpecifier Damage(string type, float amount)
    {
        return new DamageSpecifier { DamageDict = { [type] = FixedPoint2.New(amount) } };
    }

    /// <summary>
    /// Hits exactly the aimed limb, past every resistance.
    /// </summary>
    protected void Hit(EntityUid body, TargetBodyPart target, string type, float amount)
    {
        Damageable.TryChangeDamage(body, Damage(type, amount), ignoreResistances: true, targetPart: target, canMiss: false);
    }

    /// <summary>
    /// Cuts until the limb is off, which is certain with a broken bone.
    /// </summary>
    protected void Cut(EntityUid body, TargetBodyPart target)
    {
        var limb = Limb(body, target);
        Traumas.SetBoneIntegrity(LimbTestAccess.BoneOf(SEntMan, limb), 0);
        var hits = 0;
        while (FindLimb(body, target) == limb && hits < 30)
        {
            Hit(body, target, "Slash", 20);
            hits++;
        }

        // A limb takes its wounds along. Losing the head hurts the rest of the body.
        if (target != TargetBodyPart.Head)
            Assert.That(Damageable.GetTotalDamage(body), Is.EqualTo(FixedPoint2.Zero), $"{target}: damage left on the body after {hits} hits");
    }

    /// <summary>
    /// The wounds must see the same tree of limbs as the body. When they don't, nothing complains, but healing,
    /// bleeding and severing work on the wrong limbs.
    /// </summary>
    /// <param name="deleted">Whether a limb was deleted before. It stays in the list of the limb it hung on, which is an old fault.</param>
    protected void AssertWoundLinks(EntityUid body, string context, bool deleted = false)
    {
        Assert.That(Bodies.TryGetRootPart(body, out var root), Is.True, context);
        var limbs = LimbsOf(body);
        AssertBranchLinks(root!.Value.Owner, limbs, context, deleted);
        foreach (var limb in limbs)
        {
            Assert.That(LimbTestAccess.BodyOf(SEntMan, limb), Is.EqualTo(body), $"{context}: body of {SEntMan.ToPrettyString(limb)}");
            Assert.That(Wounds.IsWoundableRoot(limb), Is.EqualTo(limb == root.Value.Owner), $"{context}: {SEntMan.ToPrettyString(limb)}");
        }
    }

    /// <summary>
    /// The same for a limb that is off, together with what still hangs on it.
    /// </summary>
    protected void AssertLooseLinks(EntityUid limb, IEnumerable<EntityUid> branch, string context, bool deleted = false)
    {
        AssertBranchLinks(limb, branch.ToHashSet(), $"{context}, off", deleted);
    }

    private void AssertBranchLinks(EntityUid root, HashSet<EntityUid> limbs, string context, bool deleted)
    {
        Assert.That(Wounds.GetAllWoundableChildren(root).Select(child => child.Owner), Is.EquivalentTo(limbs), $"{context}: all limbs seen from the middle");
        foreach (var limb in limbs)
        {
            var name = $"{context}: {SEntMan.ToPrettyString(limb)}";
            var parent = limb == root ? null : Bodies.GetParentPartOrNull(limb);
            Assert.That(limb == root || parent != null, Is.True, $"{name}: hangs on nothing");
            Assert.That(LimbTestAccess.WoundParent(SEntMan, limb), Is.EqualTo(parent), $"{name}: parent");
            Assert.That(LimbTestAccess.WoundRoot(SEntMan, limb), Is.EqualTo(root), $"{name}: root");

            var children = limbs.Where(other => other != limb && other != root && Bodies.GetParentPartOrNull(other) == limb);
            var linked = LimbTestAccess.WoundChildren(SEntMan, limb).Where(child => !deleted || !SEntMan.Deleted(child));
            Assert.That(linked, Is.EquivalentTo(children), $"{name}: children");
        }
    }

    /// <summary>
    /// Everyone who feels pain feels it in every limb and in no other.
    /// </summary>
    protected void AssertNerves(EntityUid body, string context)
    {
        Assert.That(Consciousness.TryGetNerveSystem(body, out var system), Is.True, $"{context}: no nerve system");
        var limbs = LimbsOf(body);
        Assert.That(LimbTestAccess.NervesOf(system!.Value), Is.EquivalentTo(limbs), $"{context}: nerves");
        foreach (var limb in limbs)
        {
            Assert.That(LimbTestAccess.NerveSystemOf(SEntMan, limb), Is.EqualTo(system.Value.Owner), $"{context}: nerve of {SEntMan.ToPrettyString(limb)}");
        }
    }
}
