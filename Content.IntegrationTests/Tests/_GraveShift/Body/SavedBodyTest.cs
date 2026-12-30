// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// A body on a saved map comes back as it was.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed class SavedBodyTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    // The game never saves living mobs with a map, so the bodies here are allowed to.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: GraveShiftSavedHuman
  save: true

- type: entity
  parent: MobVox
  id: GraveShiftSavedVox
  save: true

- type: entity
  parent: MobSlimePerson
  id: GraveShiftSavedSlimePerson
  save: true

- type: entity
  parent: MobIPC
  id: GraveShiftSavedIpc
  save: true
";

    // Not EntProtoId: the YAML linter does not know prototypes that only this test has.
    private static readonly string[] Bodies = ["GraveShiftSavedHuman", "GraveShiftSavedVox", "GraveShiftSavedSlimePerson", "GraveShiftSavedIpc"];
    // An organ that no species has by itself.
    private static readonly EntProtoId Heart = "BasicCyberneticHeart";

    [SidedDependency(Side.Server)] private readonly SharedBodySystem _body = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly MapLoaderSystem _loader = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _maps = default!;
    [SidedDependency(Side.Server)] private readonly WoundSystem _wounds = default!;

    private string NameOf(EntityUid uid)
    {
        return SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "nothing";
    }

    private string DescribeParts(EntityUid body)
    {
        var parts = _body.GetBodyChildren(body).Select(part =>
            $"{part.Component.PartType} {part.Component.Symmetry} {NameOf(part.Id)} on {(_body.GetParentPartOrNull(part.Id) is { } parent ? NameOf(parent) : "nothing")}: "
            + string.Join(' ', _body.GetPartOrgans(part.Id).Select(organ => NameOf(organ.Id)).Order(StringComparer.Ordinal)));
        return string.Join('\n', parts.Order(StringComparer.Ordinal));
    }

    private string DescribeWounds(EntityUid body)
    {
        var wounds = _body.GetBodyChildren(body).SelectMany(part => _wounds.GetWoundableWounds(part.Id).Select(wound => $"{NameOf(part.Id)}: {NameOf(wound)}"));
        return string.Join('\n', wounds.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The limbs of a body or of a severed limb whose wounds have wrong links to those of other limbs.
    /// </summary>
    private List<string> WrongLinks(EntityUid root)
    {
        var limbs = _body.GetBodyPartChildren(root).Select(limb => limb.Id).ToList();
        return limbs.Where(limb =>
                LimbTestAccess.WoundRoot(SEntMan, limb) != root
                || LimbTestAccess.WoundParent(SEntMan, limb) != (limb == root ? null : _body.GetParentPartOrNull(limb))
                || !LimbTestAccess.WoundChildren(SEntMan, limb).ToHashSet().SetEquals(limbs.Where(child => child != root && _body.GetParentPartOrNull(child) == limb)))
            .Select(NameOf)
            .ToList();
    }

    /// <summary>
    /// The limbs that lie around, with what is still attached to them.
    /// </summary>
    private List<string> DescribeLooseLimbs(EntityUid map)
    {
        var result = new List<string>();
        var query = SEntMan.AllEntityQueryEnumerator<BodyPartComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var part, out var transform))
        {
            if (transform.ParentUid == map)
                result.Add(string.Join(' ', _body.GetBodyPartChildren(uid, part).Select(child => NameOf(child.Id)).Order(StringComparer.Ordinal)));
        }

        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private Dictionary<string, EntityUid> GetBodies(EntityUid map)
    {
        var result = new Dictionary<string, EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<BodyComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var transform))
        {
            if (transform.ParentUid == map)
                result.Add(NameOf(uid), uid);
        }

        return result;
    }

    private EntityUid GetLooseLimb(EntityUid map, string name)
    {
        var query = SEntMan.AllEntityQueryEnumerator<BodyPartComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var transform))
        {
            if (transform.ParentUid == map && NameOf(uid) == name)
                return uid;
        }

        return default;
    }

    private string DescribeLimbs(EntityUid body)
    {
        return string.Join(' ', _body.GetBodyChildren(body).Select(part => NameOf(part.Id)).Order(StringComparer.Ordinal));
    }

    [Test]
    [Description("A missing arm and leg stay missing and lie next to the body, the leg with its foot, a transplanted heart stays, and every wound is still on its part. "
                 + "The arm can be put back on. "
                 + "The wounds see the same tree of limbs as the body. "
                 + "Not covered, because it is lost today: the damage, the blood and how bad a wound is.")]
    public async Task HurtBodiesComeBack()
    {
        var before = new Dictionary<string, (string Parts, string Wounds)>();
        var after = new Dictionary<string, (string Parts, string Wounds)>();
        var arms = new Dictionary<string, (string Name, string Slot)>();
        var mended = new Dictionary<string, string>();
        var deeper = new Dictionary<string, FixedPoint2>();
        List<string> limbs = [];
        List<string> loadedLimbs = [];
        List<string> wrongLinks = [];
        List<string> legs = [];
        // The asserts are on the thread of the test: on the server's, NUnit writes them down for the test that started the server.
        await Server.WaitPost(() =>
        {
            var map = _maps.CreateMap(out var mapId);
            foreach (var prototype in Bodies)
            {
                var place = new EntityCoordinates(map, before.Count * 10, 0);
                var body = SEntMan.SpawnAtPosition(prototype, place);
                var arm = _body.GetBodyChildrenOfType(body, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
                var (parent, slot) = _body.GetParentPartAndSlotOrNull(arm)!.Value;
                arms.Add(prototype, (NameOf(arm), slot));
                _wounds.AmputateWoundableSafely(parent, arm);

                // With its foot.
                var leg = _body.GetBodyChildrenOfType(body, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).Single().Id;
                legs.Add(NameOf(leg));
                _body.TryDetachPart(leg);

                var chest = _body.GetBodyChildrenOfType(body, BodyPartType.Chest).Single().Id;
                foreach (var heart in _body.GetBodyOrganEntityComps<HeartComponent>(body))
                {
                    _body.RemoveOrgan(heart);
                    SEntMan.DeleteEntity(heart);
                }

                // Slimes have no place for a heart, so there it is only loose on the floor.
                _body.AddOrganToFirstValidSlot(chest, SEntMan.SpawnAtPosition(Heart, place));
                _damageable.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Slash"] = 12, ["Heat"] = 7 } }, true, targetPart: TargetBodyPart.RightLeg, canMiss: false);
                before.Add(prototype, (DescribeParts(body), DescribeWounds(body)));
            }

            limbs = DescribeLooseLimbs(map);
            var path = new ResPath($"/{nameof(SavedBodyTest)}.yml");
            if (!_loader.TrySaveMap(mapId, path))
                return;

            _maps.DeleteMap(mapId);
            if (!_loader.TryLoadMap(path, out var loaded, out _))
                return;

            var loadedMap = loaded.Value.Owner;
            loadedLimbs = DescribeLooseLimbs(loadedMap);
            wrongLinks.AddRange(legs.SelectMany(leg => WrongLinks(GetLooseLimb(loadedMap, leg))));
            foreach (var (prototype, body) in GetBodies(loadedMap))
            {
                after.Add(prototype, (DescribeParts(body), DescribeWounds(body)));

                var chest = _body.GetBodyChildrenOfType(body, BodyPartType.Chest).Single().Id;
                wrongLinks.AddRange(WrongLinks(chest));
                _body.AttachPart(chest, arms[prototype].Slot, GetLooseLimb(loadedMap, arms[prototype].Name));
                mended.Add(prototype, DescribeLimbs(body));

                // A wound must know its limb again, or this logs an error.
                var slash = SlashOf(body);
                _damageable.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Slash"] = 5 } }, true, targetPart: TargetBodyPart.RightLeg, canMiss: false);
                deeper.Add(prototype, SlashOf(body) - slash);
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(before[Bodies[0]].Parts, Does.Contain(Heart.Id));
            Assert.That(limbs, Has.Count.GreaterThanOrEqualTo(Bodies.Length));
            Assert.That(limbs.Count(limb => limb.Contains("Foot") && limb.Contains("Leg")), Is.EqualTo(Bodies.Length));
            Assert.That(loadedLimbs, Is.EqualTo(limbs));
            Assert.That(wrongLinks, Is.Empty);
            Assert.That(after.Keys, Is.EquivalentTo(before.Keys));
            foreach (var (prototype, (parts, wounds)) in after)
            {
                Assert.That(parts.Split('\n').Count(part => part.StartsWith(nameof(BodyPartType.Arm))), Is.EqualTo(1), prototype);
                Assert.That(wounds.Split('\n'), Has.Length.EqualTo(2), prototype);
                Assert.That(parts, Is.EqualTo(before[prototype].Parts), prototype);
                Assert.That(wounds, Is.EqualTo(before[prototype].Wounds), prototype);
            }

            Assert.That(deeper.Values, Has.Count.EqualTo(Bodies.Length).And.All.GreaterThan(FixedPoint2.Zero));
            foreach (var (prototype, (arm, _)) in arms)
            {
                Assert.That(mended.GetValueOrDefault(prototype), Does.Contain(arm), $"{prototype} with its arm put back on");
            }
        });
    }

    private FixedPoint2 SlashOf(EntityUid body)
    {
        var leg = _body.GetBodyChildrenOfType(body, BodyPartType.Leg, symmetry: BodyPartSymmetry.Right).Single().Id;
        return FixedPoint2.New(_wounds.GetWoundableWounds(leg).Where(wound => wound.Comp.DamageType == "Slash").Sum(wound => wound.Comp.WoundSeverityPoint.Double()));
    }
}
