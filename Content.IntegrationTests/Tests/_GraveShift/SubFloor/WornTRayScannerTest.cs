// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Client._Funkystation.Clothing.Systems;
using Content.Goobstation.Common._GraveShift.Goggles;
using Content.Client.SubFloor;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Funkystation.Clothing.Components;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Inventory;
using Content.Shared.SubFloor;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.SubFloor;

/// <summary>
/// Goob's meson goggles are a t-ray scanner that is worn on the eyes and switched with an action.
/// </summary>
[TestOf(typeof(SharedTRayScannerSystem))]
public sealed class WornTRayScannerTest : InteractionTest
{
    private const string Goggles = "ClothingEyesGlassesMeson";
    private const string Helmet = "ClothingHeadHatHardhatYellow";
    private const string FloorCable = "CableApcExtension";

    // The player needs an inventory and eyes.
    protected override string PlayerPrototype => "MobHuman";

    private InventorySystem Inventory => SEntMan.System<InventorySystem>();
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();

    private async Task PressAction(EntityUid goggles)
    {
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetComponent<TrayScannerToggleComponent>(goggles).ActionEntity;
            Assert.That(uid, Is.Not.Null, "The goggles have no action.");
            Assert.That(SEntMan.GetComponent<ActionComponent>(uid!.Value).AttachedEntity, Is.EqualTo(SPlayer),
                "The wearer was not given the action.");
            Actions.PerformAction(SPlayer, (uid.Value, SEntMan.GetComponent<ActionComponent>(uid.Value)));
        });
        await RunTicks(60);
    }

    private async Task AssertRevealed(NetEntity cable, bool revealed, string when)
    {
        await Client.WaitAssertion(() =>
        {
            var known = CEntMan.TryGetEntity(cable, out var uid);
            Assert.That(known && CEntMan.HasComponent<TrayRevealedComponent>(uid), Is.EqualTo(revealed), when);
        });
    }

    [Test]
    [Description("Worn meson goggles show the cable under the floor while they are switched on, and only then.")]
    public async Task WornGogglesScan()
    {
        await SetTile(Floor);
        var cable = await Spawn(FloorCable);
        var goggles = ToServer(await Spawn(Goggles));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SubFloorHideComponent>(ToServer(cable)).IsUnderCover, Is.True,
                "The cable is not under the floor.");
            Assert.That(Inventory.TryEquip(SPlayer, goggles, "eyes", silent: true, force: true), Is.True);
        });
        await RunTicks(60);

        await AssertRevealed(cable, false, "The goggles scan although they start switched off.");

        await PressAction(goggles);
        Assert.That(ItemToggleSys.IsActivated(goggles), Is.True, "The action did not switch the goggles on.");
        await AssertRevealed(cable, true, "Worn goggles that are switched on do not show the cable.");

        await PressAction(goggles);
        Assert.That(ItemToggleSys.IsActivated(goggles), Is.False, "The action did not switch the goggles off.");
        await AssertRevealed(cable, false, "Worn goggles that are switched off still show the cable.");
    }

    [Test]
    [Description("Switched on goggles tint the view, unless the player turned the tint off. They scan either way.")]
    public async Task TintIsAPlayerSetting()
    {
        var overlays = Client.ResolveDependency<IOverlayManager>();
        await SetTile(Floor);
        var cable = await Spawn(FloorCable);
        var goggles = ToServer(await Spawn(Goggles));

        await Server.WaitAssertion(() =>
            Assert.That(Inventory.TryEquip(SPlayer, goggles, "eyes", silent: true, force: true), Is.True));
        await RunTicks(60);
        await AssertTint(false, "The view is tinted although the goggles are off.");

        await PressAction(goggles);
        await AssertTint(true, "Goggles that are on do not tint the view.");

        try
        {
            await Client.WaitPost(() => Client.CfgMan.SetCVar(GoggleCVars.Tint, false));
            await RunTicks(5);
            await AssertTint(false, "The view is still tinted after the player turned that off.");
            await AssertRevealed(cable, true, "Goggles without the tint do not show the cable.");

            await PressAction(goggles);
            await PressAction(goggles);
            await AssertTint(false, "Switching the goggles off and on brought the tint back.");
        }
        finally
        {
            await Client.WaitPost(() => Client.CfgMan.SetCVar(GoggleCVars.Tint, true));
        }

        await RunTicks(5);
        await AssertTint(true, "Turning the tint on again does nothing while the goggles are worn.");

        async Task AssertTint(bool tinted, string when)
        {
            await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<GoggleShaderOverlay>(), Is.EqualTo(tinted), when));
        }
    }

    [Test]
    [Description("The modsuit's t-ray module puts a scanner on the worn helmet: a scanner worn on the head works.")]
    public async Task ScannerOnTheHeadScans()
    {
        await SetTile(Floor);
        var cable = await Spawn(FloorCable);
        var helmet = ToServer(await Spawn(Helmet));

        await Server.WaitAssertion(() =>
        {
            SEntMan.RemoveComponent<Content.Shared.Item.ItemToggle.Components.ItemToggleComponent>(helmet);
            SEntMan.EnsureComponent<TRayScannerComponent>(helmet);
            Assert.That(Inventory.TryEquip(SPlayer, helmet, "head", silent: true, force: true), Is.True);
        });
        await RunTicks(60);

        await AssertRevealed(cable, true, "A scanner on the worn helmet does not show the cable.");
    }
}
