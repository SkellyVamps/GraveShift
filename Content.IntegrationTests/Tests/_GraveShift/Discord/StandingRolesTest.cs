// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.Discord.Standing;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Which roles somebody has earned.
/// </summary>
[TestOf(typeof(StandingRoles))]
public sealed class StandingRolesTest
{
    [TestCase(-1, 0)]
    [TestCase(0, 0)]
    [TestCase(29, 0)]
    [TestCase(30, 1)]
    [TestCase(99, 1)]
    [TestCase(100, 2)]
    [TestCase(199, 2)]
    [TestCase(200, 3)]
    [TestCase(230, 3)]
    public void Ranks(int points, int rank)
    {
        Assert.That(StandingRoles.RankFor(points), Is.EqualTo(rank));
        var wanted = StandingRoles.Wanted(new Dictionary<string, int> { ["Engineering"] = points, ["Medical"] = 0 }, []);
        Assert.That(wanted, Is.EqualTo(rank == 0 ? [] : new[] { $"standing.Engineering.{rank}" }), "Only the highest rank.");
        Assert.That(wanted.Any(StandingRoles.IsNews), Is.EqualTo(rank == 3));
    }

    [Test]
    public void CommandJobs()
    {
        var wanted = StandingRoles.Wanted(new Dictionary<string, int> { ["Cargo"] = 100, ["Service"] = 30 }, ["Quartermaster", "StationAi", "Warden"]);
        Assert.That(wanted, Is.EquivalentTo(new[] { "standing.Cargo.2", "standing.Service.1", "command.Quartermaster" }));
        Assert.That(wanted.Where(StandingRoles.IsNews), Is.EqualTo(new[] { "command.Quartermaster" }));
    }

    [TestCase("standing.Engineering.3", true, true)]
    [TestCase("standing.Engineering.2", true, false)]
    [TestCase("command.Captain", true, true)]
    [TestCase("linked", false, false)]
    [TestCase("lobby", false, false)]
    public void Keys(string key, bool standing, bool news)
    {
        Assert.That(StandingRoles.IsStanding(key), Is.EqualTo(standing), "Only these may be taken away.");
        Assert.That(StandingRoles.IsNews(key), Is.EqualTo(news));
    }
}
