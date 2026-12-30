// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Client.Administration.Managers;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.UserInterface.Systems.Bwoink;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Robust.Client.UserInterface;
using ClientBwoinkSystem = Content.Client.Administration.Systems.BwoinkSystem;

namespace Content.IntegrationTests.Tests._GraveShift.Administration;

/// <summary>
/// The admin help window of staff belongs to one connection.
/// </summary>
[TestFixture, TestOf(typeof(AHelpUIController))]
public sealed class BwoinkReconnectTest : GameTest
{
    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;
    [SidedDependency(Side.Client)] private IClientAdminManager _clientAdmins = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        Connected = true,
    };

    [Test]
    [Description("After a reconnect the player list is up to date, and the conversations are still there.")]
    public async Task TheWindowIsMadeAnew()
    {
        await BecomeStaff();
        var user = ServerSession!.UserId;
        var controller = _ui.GetUIController<AHelpUIController>();
        await Client.WaitPost(() =>
        {
            controller.Open(user);
            Client.System<ClientBwoinkSystem>().Send(user, "Hello", true, false);
        });
        await Pair.ReallyBeIdle(30);

        var helper = (AdminAHelpUIHandler) controller.UIHelper!;
        var old = helper.Window!;
        Assert.That(helper.IsOpen, Is.True);
        Assert.That(helper.TryGetChannel(user, out var conversation), Is.True);
        Assert.That(conversation!.LastMessage, Is.Not.EqualTo(DateTime.MinValue), "The message did not arrive.");

        await Client.ExecuteCommand("disconnect");
        await Pair.ReallyBeIdle();
        Assert.That(helper.IsOpen || old.IsOpen, Is.False, "The window of a connection that is over.");
        await Client.Connect(Server);
        await Pair.ReallyBeIdle();

        await BecomeStaff();
        var sameAccount = user == ServerSession!.UserId;
        user = ServerSession!.UserId;
        await Client.WaitPost(() => controller.Open(user));
        await Pair.ReallyBeIdle();

        helper = (AdminAHelpUIHandler) controller.UIHelper!;
        Assert.That(helper.Window, Is.Not.SameAs(old));
        var listed = helper.Control!.ChannelSelector.PlayerListContainer.Data.Cast<PlayerListData>().Select(d => d.Info.SessionId);
        Assert.That(listed, Does.Contain(user), "The list is the one of the connection before.");
        if (sameAccount)
            Assert.That(helper.EnsurePanel(user), Is.SameAs(conversation), "The conversation is lost.");
    }

    private async Task BecomeStaff()
    {
        await Server.WaitPost(() =>
        {
            if (_admins.GetAdminData(ServerSession!, includeDeAdmin: true) == null)
                _admins.PromoteHost(ServerSession!);
        });
        await Pair.ReallyBeIdle();
        Assert.That(_clientAdmins.HasFlag(AdminFlags.Adminhelp), Is.True);
    }
}
