// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Server.Afk;
using Robust.Shared.Network;
using Robust.Shared.Player;
using ClientBwoinkSystem = Content.Client.Administration.Systems.BwoinkSystem;

namespace Content.IntegrationTests.Tests._GraveShift.Administration;

/// <summary>
/// Whoever writes in admin help is not away from the keyboard.
/// </summary>
[TestFixture, TestOf(typeof(BwoinkSystem))]
public sealed class BwoinkActivityTest : GameTest
{
    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;
    [SidedDependency(Side.Server)] private IAfkManager _afk = default!;
    [SidedDependency(Side.Client)] private ClientBwoinkSystem _client = default!;

    private int _actions;

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
    };

    [Test]
    public async Task OnlyASentMessageCounts()
    {
        var session = ServerSession!;
        await Server.WaitPost(() =>
        {
            if (_admins.IsAdmin(session))
                _admins.DeAdmin(session);
        });
        await RunTicksSync(10);
        await Server.WaitPost(() => _afk.PlayerDidActionEvent += OnAction);

        try
        {
            await Send(new NetUserId(Guid.NewGuid()));
            Assert.That(_actions, Is.Zero, "Refused: only admins write in someone else's conversation.");

            await Send(session.UserId);
            Assert.That(_actions, Is.EqualTo(1));
        }
        finally
        {
            await Server.WaitPost(() => _afk.PlayerDidActionEvent -= OnAction);
        }
    }

    private async Task Send(NetUserId channel)
    {
        await Client.WaitPost(() => _client.Send(channel, "help", false, false));
        await RunTicksSync(10);
    }

    private void OnAction(ICommonSession session)
    {
        _actions++;
    }
}
