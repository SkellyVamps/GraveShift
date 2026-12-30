// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Client._GraveShift.Network;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._GraveShift.Network;

/// <summary>
/// The client ships its own default for the delay before the second address of a host name is tried, as a
/// workaround for an engine fault (see <see cref="ClientNetworkDefaults"/>).
/// </summary>
[TestOf(typeof(ClientNetworkDefaults))]
public sealed class ClientNetworkDefaultsTest : GameTest
{
    [SidedDependency(Side.Client)] private IConfigurationManager _clientCfg = default!;
    [SidedDependency(Side.Server)] private IConfigurationManager _serverCfg = default!;

    [Test]
    [Description("A started client has the raised delay, a value the player sets wins, and the server has no such setting.")]
    public async Task ClientDefaultIsRaised()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ClientNetworkDefaults.HappyEyeballsDelay, Is.EqualTo(5f));
            Assert.That(CVars.NetHappyEyeballsDelay.DefaultValue, Is.EqualTo(0.025f),
                "The engine's own default changed: check whether the workaround is still needed.");
        }

        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientCfg.GetCVar(CVars.NetHappyEyeballsDelay), Is.EqualTo(ClientNetworkDefaults.HappyEyeballsDelay));

            // A value set by the player (config file, command line or console) is not a default and wins,
            // also over a default applied afterwards.
            var before = _clientCfg.GetCVar(CVars.NetHappyEyeballsDelay);
            try
            {
                _clientCfg.SetCVar(CVars.NetHappyEyeballsDelay, 0.5f);
                ClientNetworkDefaults.Apply(_clientCfg);
                Assert.That(_clientCfg.GetCVar(CVars.NetHappyEyeballsDelay), Is.EqualTo(0.5f));
            }
            finally
            {
                _clientCfg.SetCVar(CVars.NetHappyEyeballsDelay, before);
            }
        });

        // The setting only exists for clients: the server does not even register it.
        await Server.WaitAssertion(() =>
        {
            Assert.That(_serverCfg.IsCVarRegistered(CVars.NetHappyEyeballsDelay.Name), Is.False);
        });
    }
}
