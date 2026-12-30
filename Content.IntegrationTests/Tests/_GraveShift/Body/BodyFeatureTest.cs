// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// What the tests of organs and of features that use limbs share.
/// </summary>
public abstract class BodyFeatureTest : GameTest
{
    protected const string Human = "MobHuman";

    [SidedDependency(Side.Server)] protected readonly SharedBodySystem Body = default!;
    [SidedDependency(Side.Server)] protected readonly WoundSystem Wounds = default!;

    protected EntityCoordinates Coords;
    protected MapId Map;

    [SetUp]
    public async Task PrepareMap()
    {
        var map = await Pair.CreateTestMap();
        Coords = map.GridCoords;
        Map = map.MapId;
    }

    protected EntityUid SpawnHere(string prototype)
    {
        return SEntMan.SpawnAtPosition(prototype, Coords);
    }

    protected string? Prototype(EntityUid uid)
    {
        return SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }

    /// <summary>
    /// The prototypes of all organs of a body or, for a limb, of the organs in it, sorted.
    /// </summary>
    protected string?[] OrganNames(EntityUid uid)
    {
        var organs = SEntMan.HasComponent<BodyPartComponent>(uid) ? Body.GetPartOrgans(uid) : Body.GetBodyOrgans(uid);
        return organs.Select(o => Prototype(o.Id)).Order().ToArray();
    }

    /// <summary>
    /// The one organ of a body with a component.
    /// </summary>
    protected EntityUid Organ<T>(EntityUid body) where T : IComponent
    {
        return Body.GetBodyOrgans(body).Single(o => SEntMan.HasComponent<T>(o.Id)).Id;
    }

    protected EntityUid Limb(EntityUid body, BodyPartType type, BodyPartSymmetry? symmetry = null)
    {
        return Body.GetBodyChildrenOfType(body, type, symmetry: symmetry).First().Id;
    }

    protected int Count(EntityUid body, BodyPartType type)
    {
        return Body.GetBodyChildrenOfType(body, type).Count();
    }

    protected IEnumerable<EntityUid> OnMap<T>() where T : IComponent
    {
        var query = SEntMan.AllEntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == Map)
                yield return uid;
        }
    }

    protected void Sever(EntityUid limb)
    {
        Assert.That(Body.TryGetParentBodyPart(limb, out var parent, out _));
        Wounds.AmputateWoundable(parent!.Value, limb, SEntMan.GetComponent<WoundableComponent>(limb));
    }

    /// <summary>
    /// Ends an action that takes time, without the wait.
    /// </summary>
    protected void RaiseDoAfter<T>(EntityUid on, EntityUid user, EntityUid? target, T ev) where T : SimpleDoAfterEvent
    {
        var args = new DoAfterArgs(SEntMan, user, TimeSpan.Zero, ev, on, target: target);
        ev.DoAfter = new Content.Shared.DoAfter.DoAfter(0, args, TimeSpan.Zero);
        SEntMan.EventBus.RaiseLocalEvent(on, ev);
    }
}
