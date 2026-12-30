// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Vehicles.Clowncar;
using Content.IntegrationTests.Tests.Interaction;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Vehicles;

/// <summary>
/// The clown car shows its cannon folding out and in.
/// </summary>
[TestOf(typeof(SharedClowncarSystem))]
public sealed class ClowncarFireModeTest : InteractionTest
{
    private const string Normal = "clowncar";
    private const string Fire = "clowncar_fire";
    private const string ToFire = "clowncar_tofire";
    private const string FromFire = "clowncar_fromfire";

    [Test]
    [Description("Each switch plays its animation and ends in the matching look.")]
    public async Task Animates()
    {
        var car = await Spawn("VehicleClowncarAntag");
        await RunTicks(5);
        await AssertState(Normal);

        await Toggle();
        await RunTicks(10);
        await AssertState(ToFire);
        await RunTicks(80);
        await AssertState(Fire);

        await Toggle();
        await RunTicks(10);
        await AssertState(FromFire);
        await RunTicks(80);
        await AssertState(Normal);
        return;

        Task Toggle()
        {
            return Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(ToServer(car), new ClowncarFireModeActionEvent { Performer = SPlayer }));
        }

        Task AssertState(string state)
        {
            return Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<SpriteSystem>().LayerGetRsiState(ToClient(car), 0).Name, Is.EqualTo(state)));
        }
    }

    [Test]
    [Description("A switch back in the middle of an animation is not forgotten.")]
    public async Task EndsInTheRightMode()
    {
        var car = await Spawn("VehicleClowncarAntag");
        await RunTicks(5);

        for (var i = 0; i < 2; i++)
        {
            await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(ToServer(car), new ClowncarFireModeActionEvent { Performer = SPlayer }));
            await RunTicks(10);
        }

        await RunTicks(150);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.System<SpriteSystem>().LayerGetRsiState(ToClient(car), 0).Name, Is.EqualTo(Normal)));
    }
}
