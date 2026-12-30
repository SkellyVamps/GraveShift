// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Text.Json.Nodes;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Goobstation.Server._GraveShift.Roleplay;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Moq;
using Robust.Server.ServerStatus;

namespace Content.IntegrationTests.Tests._GraveShift.Roleplay;

/// <summary>
/// The roleplay tag that the public server list shows.
/// </summary>
[TestOf(typeof(RoleplayLevelSystem))]
public sealed class RoleplayServerListTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        InLobby = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly IStatusHost _status = default!;

    [Test]
    [TestCase("lang:en, rp:none,RP:high,region:am_e", "lang:en,region:am_e,rp:med")]
    [TestCase(null, "rp:med")]
    public void OwnTagsStay(string? own, string expected)
    {
        var status = new JsonObject();
        if (own != null)
            status["tags"] = new JsonArray(own.Split(',').Select(tag => (JsonNode?) JsonValue.Create(tag)).ToArray());

        RoleplayLevelSystem.SetRoleplayTag(status, "rp:med");
        Assert.That(Tags(status), Is.EqualTo(expected));
    }

    [Test]
    public async Task TheTagFollowsTheLevel()
    {
        foreach (var (level, tag) in new[] { ("medium", "rp:med"), ("light", "rp:low") })
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, level);
                _ticker.RestartRound();
            });
            await RunTicksSync(5);

            // Tests have no real status page. This asks as it does.
            var status = new JsonObject();
            Mock.Get(_status).Raise(host => host.OnStatusRequest += null, status);
            Assert.That(Tags(status), Is.EqualTo(tag));
        }
    }

    private static string Tags(JsonNode status)
    {
        return string.Join(',', status["tags"]!.AsArray().Select(tag => tag!.GetValue<string>()));
    }
}
