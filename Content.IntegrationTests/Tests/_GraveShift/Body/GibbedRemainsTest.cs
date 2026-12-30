// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Gibbing.Events;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The exact list of what lies around after different bodies were gibbed. <see cref="GibbingTest"/> has the ways to
/// gib someone.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed partial class GibbedRemainsTest : BodyFeatureTest
{
    private const string Diona = "MobDiona";

    // A chassis without a brain, cell or modules leaves nothing.
    private static readonly string[] Bodies =
    [
        Human,
        "MobMouse",
        "MobSlimePerson",
        "MobIPC",
        Diona,
        "MobXenomorphDrone",
        "BorgChassisGeneric",
        "MobSkeletonPerson",
    ];

    // A chest is never left.
    private const string Expected = """
        MobHuman gibbed:
            Butt OrganHumanAppendix OrganHumanBrain OrganHumanEars OrganHumanEyes OrganHumanHeart OrganHumanKidneys
            OrganHumanLiver OrganHumanLungs OrganHumanStomach OrganHumanTongue Puddle
        MobHuman without organs:
            Puddle
        MobHuman in pieces:
            Butt GroinHuman HeadHuman LeftArmHuman LeftFootHuman LeftHandHuman LeftLegHuman OrganHumanAppendix
            OrganHumanBrain OrganHumanEars OrganHumanEyes OrganHumanHeart OrganHumanKidneys OrganHumanLiver OrganHumanLungs OrganHumanStomach
            OrganHumanTongue Puddle RightArmHuman RightFootHuman RightHandHuman RightLegHuman
        MobMouse gibbed:
            OrganAnimalHeart OrganAnimalKidneys OrganAnimalLiver OrganAnimalLungs OrganMouseEggSack
            OrganMouseStomach Puddle
        MobMouse without organs:
            Puddle
        MobMouse in pieces:
            FeetAnimal GroinAnimal LegsAnimal OrganAnimalHeart OrganAnimalKidneys OrganAnimalLiver
            OrganAnimalLungs OrganMouseEggSack OrganMouseStomach Puddle
        MobSlimePerson gibbed:
            OrganSlimeLungs Puddle SentientSlimeCore
        MobSlimePerson without organs:
            Puddle
        MobSlimePerson in pieces:
            GroinSlime HeadSlime LeftArmSlime LeftFootSlime LeftHandSlime LeftLegSlime OrganSlimeLungs Puddle
            RightArmSlime RightFootSlime RightHandSlime RightLegSlime SentientSlimeCore
        MobIPC gibbed:
            OrganIPCEars OrganIPCEyes OrganIPCPump OrganIPCTongue PositronicBrain
        MobIPC without organs:
        MobIPC in pieces:
            GroinIPC HeadIPC LeftArmIPC LeftFootIPC LeftHandIPC LeftLegIPC OrganIPCEars OrganIPCEyes OrganIPCPump
            OrganIPCTongue PositronicBrain RightArmIPC RightFootIPC RightHandIPC RightLegIPC
        MobDiona gibbed:
            OrganDionaNymphBrain OrganDionaNymphLungs OrganDionaNymphStomach Puddle
        MobDiona in pieces:
            GroinDiona HeadDiona LeftArmDiona LeftFootDiona LeftHandDiona LeftLegDiona OrganDionaNymphBrain
            OrganDionaNymphLungs OrganDionaNymphStomach Puddle RightArmDiona RightFootDiona RightHandDiona
            RightLegDiona
        MobXenomorphDrone gibbed:
            OrganXenomorphAcidGland OrganXenomorphBrain OrganXenomorphEyes OrganXenomorphHiveNode
            OrganXenomorphLiver OrganXenomorphPlasmaVesselLarge OrganXenomorphResinSpinner OrganXenomorphStomach
            Puddle
        MobXenomorphDrone without organs:
            Puddle
        MobXenomorphDrone in pieces:
            GroinXenomorph HeadXenomorph LeftArmXenomorph LeftFootXenomorph LeftHandXenomorph LeftLegXenomorph
            OrganXenomorphAcidGland OrganXenomorphBrain OrganXenomorphEyes OrganXenomorphHiveNode
            OrganXenomorphLiver OrganXenomorphPlasmaVesselLarge OrganXenomorphResinSpinner OrganXenomorphStomach
            Puddle RightArmXenomorph RightFootXenomorph RightHandXenomorph RightLegXenomorph
        BorgChassisGeneric gibbed:
        BorgChassisGeneric without organs:
        BorgChassisGeneric in pieces:
        MobSkeletonPerson gibbed:
        MobSkeletonPerson without organs:
        MobSkeletonPerson in pieces:
            GroinSkeleton HeadSkeleton LeftArmSkeleton LeftFootSkeleton LeftHandSkeleton
            LeftLegSkeleton RightArmSkeleton RightFootSkeleton RightHandSkeleton RightLegSkeleton
        """;

    [Test]
    [Description("""
        A Diona who is gibbed without organs is not here: today two of its three nymphs are left all the same.
        """)]
    public async Task Remains()
    {
        var results = new List<string>();
        foreach (var prototype in Bodies)
        {
            foreach (var (name, gib, contents) in new[]
                     {
                         ("gibbed", GibType.Gib, GibContentsOption.Drop),
                         ("without organs", GibType.Gib, GibContentsOption.Skip),
                         ("in pieces", GibType.Drop, GibContentsOption.Drop),
                     })
            {
                if (prototype == Diona && contents == GibContentsOption.Skip)
                    continue;

                await Server.WaitPost(() =>
                {
                    var body = SpawnHere(prototype);
                    Body.GibBody(body, gib: gib, contents: contents);
                });
                await RunTicksSync(3);
                await Server.WaitPost(() =>
                {
                    // What was thrown may have left the grid.
                    var map = SEntMan.GetComponent<TransformComponent>(Coords.EntityId).ParentUid;
                    var left = OnMap<TransformComponent>()
                        .Where(e => e != Coords.EntityId && !SEntMan.HasComponent<AudioComponent>(e))
                        .Where(e => SEntMan.GetComponent<TransformComponent>(e).ParentUid is var parent
                            && (parent == map || parent == Coords.EntityId))
                        .ToArray();
                    results.Add($"{prototype} {name}: {string.Join(' ', left.Select(Prototype).Order(StringComparer.Ordinal))}".Trim());
                    foreach (var uid in left)
                    {
                        SEntMan.DeleteEntity(uid);
                    }
                });
            }
        }

        var expected = Entry().Split(Expected).Where(e => e != "").Select(e => Space().Replace(e.Trim(), " ")).ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(expected, Has.Length.EqualTo(results.Count));
            foreach (var (left, wanted) in results.Zip(expected))
            {
                Assert.That(left, Is.EqualTo(wanted));
            }
        }
    }

    /// <summary>
    /// What was put into someone comes out when they are gibbed, once. The same goes for the organs in a severed head.
    /// </summary>
    [Test]
    public async Task AddedThingsComeOut()
    {
        var inside = new Dictionary<EntityUid, string?>();
        var organs = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var chest = Limb(body, BodyPartType.Chest);
            var item = SpawnHere("Pen");
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(chest, BodyLayoutAccess.Cavity(SEntMan, chest), item, null));
            inside.Add(item, "The item in the chest");
            foreach (var (prototype, limb) in new[]
                     {
                         ("AugmentStrength", Limb(body, BodyPartType.Arm)),
                         ("XenomorphInfection", chest),
                     })
            {
                var organ = SpawnHere(prototype);
                var slot = BodyLayoutAccess.OwnSlot(SEntMan, organ);
                Assert.That(Body.TryCreateOrganSlot(limb, slot, out _) && Body.InsertOrgan(limb, organ, slot), prototype);
            }

            organs.AddRange(Body.GetBodyOrgans(body).Select(o => o.Id));
            foreach (var organ in organs)
            {
                inside.Add(organ, Prototype(organ));
            }

            var head = Limb(body, BodyPartType.Head);
            Sever(head);
            Body.GibBody(body);
            Body.GibPart(head);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (uid, name) in inside)
                {
                    if (!SEntMan.EntityExists(uid))
                    {
                        Assert.Fail($"{name} is gone.");
                        continue;
                    }

                    var parent = SEntMan.GetComponent<TransformComponent>(uid).ParentUid;
                    Assert.That(SEntMan.HasComponent<MapGridComponent>(parent) || SEntMan.HasComponent<MapComponent>(parent),
                        $"{name} is inside {Prototype(parent)}.");
                }

                Assert.That(OnMap<SurgicalOrganComponent>(), Is.EquivalentTo(organs));
                Assert.That(OnMap<BodyPartComponent>(), Is.Empty);
            }
        });
    }

    // An entry starts on a line that isn't indented.
    [GeneratedRegex(@"^(?=\S)", RegexOptions.Multiline)]
    private static partial Regex Entry();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();
}
