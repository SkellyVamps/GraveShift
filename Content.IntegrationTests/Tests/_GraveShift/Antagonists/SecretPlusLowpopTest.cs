// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server.StationEvents.SecretPlus;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

[TestOf(typeof(SecretPlusSystem))]
public sealed class SecretPlusLowpopTest : GameTest
{
    private const string Mode = "SecretPlusLowpop";

    // Many, because the draw is random: with the tables of the other modes this would pass about once in a billion runs.
    private const int Rounds = 60;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, DummyTicker = false, InLobby = true };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;

    [Test]
    [Description("Secret+ Lowpop starts with traitors and thieves and with nothing else, also with enough players for a big threat.")]
    public async Task OnlyTraitorsAndThieves()
    {
        await Server.AddDummySessions(34);
        await RunTicksSync(5);

        var drawn = new HashSet<string>();
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < Rounds; i++)
            {
                _ticker.ClearGameRules();
                _ticker.AddGameRule(Mode);
                var rules = _ticker.GetAddedGameRules()
                    .Select(rule => SEntMan.GetComponent<MetaDataComponent>(rule).EntityPrototype!.ID)
                    .ToHashSet();
                Assert.That(rules, Has.Member(Mode));
                Assert.That(rules, Has.Count.GreaterThan(1), "Nobody was picked.");
                drawn.UnionWith(rules);
            }

            _ticker.ClearGameRules();
        });

        Assert.That(drawn, Is.EquivalentTo(new[] { Mode, "Traitor", "Thief" }));
    }
}
