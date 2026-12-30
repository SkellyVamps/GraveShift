// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Client.RoundEnd;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Goobstation.Common.CCVar;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Robust.Client.UserInterface;

namespace Content.IntegrationTests.Tests._GraveShift.Roleplay;

/// <summary>
/// The round-end pop-up about rule 15 comes up only in rounds where that rule applies.
/// </summary>
[TestOf(typeof(NoEorgPopupSystem))]
public sealed class RoleplayEorgPopupTest : GameTest
{
    // The pop-up cannot be closed right away, so the client is not used again.
    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Destructive = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _ui = default!;

    [Test]
    [TestCase("light", 0)]
    [TestCase("medium", 1)]
    public async Task OnlyAtMediumRoleplay(string level, int popups)
    {
        await Server.WaitPost(() =>
        {
            Assert.That(Server.CfgMan.GetCVar(GoobCVars.RoundEndNoEorgPopup), Is.True, "Off by default.");
            Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, level);
            _ticker.RestartRound();
        });
        await RunUntilSynced();
        await RunTicksSync(10);

        await Server.WaitPost(() => _ticker.StartRound());
        await RunTicksSync(10);
        await Server.WaitPost(() => _ticker.EndRound());
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
            Assert.That(_ui.WindowRoot.Children.OfType<NoEorgPopup>().Count(), Is.EqualTo(popups)));
    }
}
