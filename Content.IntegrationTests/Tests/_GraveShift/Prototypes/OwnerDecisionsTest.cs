// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Radiation.Components;
using Content.Shared._GraveShift.StatusIcon;
using Content.Shared.Actions;
using Content.Shared.Inventory;
using Content.Shared.Radiation.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Prototypes;

/// <summary>
/// Small settings that the owner decided on 2026-12-27.
/// </summary>
[TestFixture]
public sealed class OwnerDecisionsTest : GameTest
{
    private static readonly EntProtoId Module = "XenoborgModuleHeavyRadioactive";

    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = default!;

    [Test]
    public async Task WornFlowerPinCanSpray()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wearer = SSpawnAtPosition("MobHuman", map.GridCoords);
            var pin = SSpawnAtPosition("SprayFlowerPin", map.GridCoords);
            Assert.That(_inventory.TryEquip(wearer, pin, "neck", force: true), Is.True);
            Assert.That(Actions(wearer), Does.Contain("ActionShootWater"));

            Assert.That(_inventory.TryUnequip(wearer, "neck", force: true), Is.True);
            Assert.That(Actions(wearer), Does.Not.Contain("ActionShootWater"));
        });
    }

    [Test]
    public async Task RadioactiveXenoborgModuleStopsAtFourTiles()
    {
        var map = await Pair.CreateTestMap();
        EntityUid near = default, far = default;
        await Server.WaitPost(() =>
        {
            var module = SProtoMan.Index(Module);
            Assert.That(module.TryComp<ComponentBorgModuleComponent>(out var granted, SEntMan.ComponentFactory), Is.True);

            var borg = SSpawnAtPosition(null, map.GridCoords);
            // Only the radiation: the rest needs a borg to draw on.
            SEntMan.AddComponents(borg, new ComponentRegistry { { "RadiationSource", granted!.Components["RadiationSource"] } });
            Assert.That(SEntMan.HasComponent<RadiationSourceComponent>(borg), Is.True);

            near = SSpawnAtPosition(null, map.GridCoords.Offset(new Vector2(3, 0)));
            far = SSpawnAtPosition(null, map.GridCoords.Offset(new Vector2(4.1f, 0)));
            SEntMan.AddComponent<RadiationReceiverComponent>(near);
            SEntMan.AddComponent<RadiationReceiverComponent>(far);
        });

        await Pair.RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<RadiationReceiverComponent>(near).CurrentRadiation, Is.EqualTo(0.83f).Within(0.05f));
            Assert.That(SEntMan.GetComponent<RadiationReceiverComponent>(far).CurrentRadiation, Is.Zero);
        });
    }

    [Test]
    public async Task VoiceMasksDoNotOfferSeniorIcons()
    {
        await Server.WaitAssertion(() =>
        {
            var offered = SelectableJobIcons.GetAll(SProtoMan);
            Assert.That(offered.Select(icon => icon.Id), Does.Contain("JobIconCaptain"));

            foreach (var blocked in new[] { "Admin", "SeniorEngineer", "SeniorOfficer", "SeniorPhysician", "SeniorResearcher" })
            {
                Assert.That(offered.Select(icon => icon.Id), Does.Not.Contain("JobIcon" + blocked));
                Assert.That(SelectableJobIcons.IsSelectable(SProtoMan, "JobIcon" + blocked), Is.False);
            }
        });
    }

    private string?[] Actions(EntityUid user)
    {
        return _actions.GetActions(user)
            .Select(action => SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID)
            .ToArray();
    }
}
