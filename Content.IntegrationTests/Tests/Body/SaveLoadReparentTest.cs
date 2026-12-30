// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body; // GraveShift
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._GraveShift.Body; // GraveShift
using Content.Shared.Body.Components;
using Content.Shared.Body.Part; // GraveShift
using Content.Shared.Body.Systems;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Body;

[TestFixture]
public sealed class SaveLoadReparentTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  name: HumanBodyDummy
  id: HumanBodyDummy
  parent: InitialBodyHuman # GraveShift
";

    [Test]
    public async Task Test()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var mapLoader = entities.System<MapLoaderSystem>();
        var bodySystem = entities.System<SharedBodySystem>();
        var containerSystem = entities.System<SharedContainerSystem>();
        var mapSys = entities.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            maps.CreateGridEntity(mapId);
            var human = entities.Spawn("HumanBodyDummy", new MapCoordinates(0, 0, mapId));

            Assert.That(entities.HasComponent<BodyComponent>(human), Is.True);

            var parts = bodySystem.GetBodyChildren(human).Skip(1).ToArray();
            var organs = bodySystem.GetBodyOrgans(human).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(parts, Is.Not.Empty);
                Assert.That(organs, Is.Not.Empty);
            });

            foreach (var (id, component) in parts)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(component.Body, Is.EqualTo(human));
                    Assert.That(component.Body, Is.Not.Null);
                    var parent = bodySystem.GetParentPartOrNull(id);
                    Assert.That(parent, Is.Not.EqualTo(default(EntityUid)));
                    if (!bodySystem.IsPartRoot(component.Body.Value, id, null, component))
                    {
                        Assert.That(parent, Is.Not.Null);
                    }
                    else
                    {
                        Assert.That(parent, Is.Null);
                    }
                });

                foreach (var (slotId, slot) in component.Children)
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(slot.Id, Is.EqualTo(slotId));
                        Assert.That(bodySystem.TryGetPartInSlot(id, slotId, out var child), Is.True); // GraveShift
                        Assert.That(containerSystem.TryGetContainingContainer((child!.Value, null, null), out var container) && container.Owner == human); // GraveShift
                    });
                }
            }

            foreach (var (id, component) in organs)
            {
                var parent = bodySystem.GetParentPartOrNull(id);

                Assert.Multiple(() =>
                {
                    Assert.That(component.Body, Is.EqualTo(human));
                    Assert.That(parent, Is.Not.Null);
                    Assert.That(parent.Value, Is.Not.EqualTo(default(EntityUid)));
                });
            }

            // GraveShift - every limb and organ with the limb it hangs on or is in, and its slot there.
            List<(string Name, string Parent, string Slot)> Places(EntityUid body)
            {
                var limbs = bodySystem.GetBodyChildren(body).Select(limb => limb.Id).ToList();
                return limbs.Concat(bodySystem.GetBodyOrgans(body).Select(organ => organ.Id))
                    .Select(uid => (uid, place: bodySystem.GetParentPartAndSlotOrNull(uid)))
                    .Select(e => (Name(e.uid), e.place is { } place ? Name(place.Parent) : null, e.place?.Slot))
                    .Concat(limbs.SelectMany(limb => OrganSlots(limb)))
                    .Concat(limbs.SelectMany(limb => WoundLinks(limb)))
                    .ToList();
            }

            IEnumerable<(string Name, string Parent, string Slot)> OrganSlots(EntityUid limb)
            {
                foreach (var slot in entities.GetComponent<BodyPartComponent>(limb).Organs.Keys)
                {
                    if (bodySystem.TryGetOrganSlotContent(limb, slot, out var organ) && organ is { } uid)
                        yield return (Name(uid), Name(limb), slot);
                }
            }

            // GraveShift - what the wounds of a limb are linked to
            IEnumerable<(string Name, string Parent, string Slot)> WoundLinks(EntityUid limb)
            {
                Assert.That(LimbTestAccess.WoundParent(entities, limb), Is.EqualTo(bodySystem.GetParentPartOrNull(limb)));
                yield return (Name(limb), Name(LimbTestAccess.WoundRoot(entities, limb)), "root of the wounds");
                foreach (var child in LimbTestAccess.WoundChildren(entities, limb))
                    yield return (Name(child), Name(limb), "linked wounds");
            }

            string Name(EntityUid uid)
            {
                return entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
            }

            // Converts an entity query enumerator to an enumerable.
            static IEnumerable<(EntityUid Uid, TComp Comp)> EnumerateQueryEnumerator<TComp>(EntityQueryEnumerator<TComp> query)
                where TComp : Component
            {
                while (query.MoveNext(out var uid, out var comp))
                    yield return (uid, comp);
            }

            Assert.That(
                EnumerateQueryEnumerator(
                    entities.EntityQueryEnumerator<BodyComponent>()
                ).Where((e) =>
                    entities.GetComponent<MetaDataComponent>(e.Uid).EntityPrototype!.Name == "HumanBodyDummy"
                ),
                Is.Not.Empty
            );

            var places = Places(human); // GraveShift
            var mapPath = new ResPath($"/{nameof(SaveLoadReparentTest)}{nameof(Test)}map.yml");

            Assert.That(mapLoader.TrySaveMap(mapId, mapPath));
            mapSys.DeleteMap(mapId);

            Assert.That(mapLoader.TryLoadMap(mapPath, out var map, out _), Is.True);

            var query = EnumerateQueryEnumerator(
                    entities.EntityQueryEnumerator<BodyComponent>()
                ).Where((e) =>
                    entities.GetComponent<MetaDataComponent>(e.Uid).EntityPrototype!.Name == "HumanBodyDummy"
                ).ToArray();

            Assert.That(query, Is.Not.Empty);
            foreach (var (uid, body) in query)
            {
                human = uid;
                Assert.That(Places(human), Is.EquivalentTo(places)); // GraveShift
                parts = bodySystem.GetBodyChildren(human).Skip(1).ToArray();
                organs = bodySystem.GetBodyOrgans(human).ToArray();

                Assert.Multiple(() =>
                {
                    Assert.That(parts, Is.Not.Empty);
                    Assert.That(organs, Is.Not.Empty);
                });

                foreach (var (id, component) in parts)
                {
                    var parent = bodySystem.GetParentPartOrNull(id);

                    Assert.Multiple(() =>
                    {
                        Assert.That(component.Body, Is.EqualTo(human));
                        Assert.That(parent, Is.Not.Null);
                        Assert.That(parent.Value, Is.Not.EqualTo(default(EntityUid)));
                    });

                    foreach (var (slotId, slot) in component.Children)
                    {
                        Assert.Multiple(() =>
                        {
                            Assert.That(slot.Id, Is.EqualTo(slotId));
                            Assert.That(bodySystem.TryGetPartInSlot(id, slotId, out var child), Is.True); // GraveShift
                            Assert.That(containerSystem.TryGetContainingContainer((child!.Value, null, null), out var container) && container.Owner == human); // GraveShift
                        });
                    }
                }

                foreach (var (id, component) in organs)
                {
                    var parent = bodySystem.GetParentPartOrNull(id);

                    Assert.Multiple(() =>
                    {
                        Assert.That(component.Body, Is.EqualTo(human));
                        Assert.That(parent, Is.Not.Null);
                        Assert.That(parent.Value, Is.Not.EqualTo(default(EntityUid)));
                    });
                }

                entities.DeleteEntity(map);
            }
        });

        await pair.CleanReturnAsync();
    }
}
