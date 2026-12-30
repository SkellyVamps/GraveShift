// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client.Popups;
using Content.Goobstation.Server.Penalties.Systems;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._GraveShift.Species;

/// <summary>
/// The message about squeezing into outer clothing belongs to the damage that it does.
/// </summary>
[TestOf(typeof(OuterSlotPenaltySystem))]
public sealed class OuterSlotPenaltyTest : InteractionTest
{
    protected override string PlayerPrototype => "MobYowie";

    [Test]
    [Description("The message shows if the clothing hurt, and not if it did not.")]
    [TestCase(false)]
    [TestCase(true)]
    public async Task MessageOnlyWithDamage(bool immune)
    {
        var text = string.Empty;

        await Server.WaitAssertion(() =>
        {
            if (immune)
                SEntMan.System<SharedGodmodeSystem>().EnableGodmode(SPlayer);

            var coat = SSpawnAtPosition("ClothingOuterVest", SEntMan.GetCoordinates(PlayerCoords));
            text = Loc.GetString("equipped-outer-slot-with-penalty-message",
                ("entity", SEntMan.GetComponent<MetaDataComponent>(coat).EntityName));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, coat, "outerClothing", silent: true, force: true), Is.True);
        });
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            var shown = CEntMan.System<PopupSystem>().WorldLabels.Select(label => label.Text);
            Assert.That(shown.Contains(text), Is.EqualTo(!immune));
        });
    }
}
