// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Server._GraveShift.Discord.Patrons;
using Content.Server.Database;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// When a patron level from Discord begins, drops and ends. A lower number is a better level.
/// </summary>
[TestFixture]
[TestOf(typeof(PatronGrace))]
public sealed class PatronGraceTest
{
    private static readonly DateTimeOffset Now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    private static DiscordPatronState? Next(DiscordPatronState? present, int? wanted, double days = 0)
    {
        return PatronGrace.Next(present, wanted, Now + TimeSpan.FromDays(days), Week);
    }

    [Test]
    public void BeginsAndRises()
    {
        Assert.That(Next(null, null), Is.Null);
        Assert.That(Next(null, 5), Is.EqualTo(new DiscordPatronState(5)));
        Assert.That(Next(new(5), 5), Is.EqualTo(new DiscordPatronState(5)));
        Assert.That(Next(new(5), 1), Is.EqualTo(new DiscordPatronState(1)));
        Assert.That(Next(new(5, Now), 1, 3), Is.EqualTo(new DiscordPatronState(1)), "The date goes.");
        Assert.That(Next(new(3, Now), 3, 6), Is.EqualTo(new DiscordPatronState(3)), "Back in time.");
    }

    [Test]
    public void Ends()
    {
        var lost = Next(new(3), null);
        Assert.That(lost, Is.EqualTo(new DiscordPatronState(3, Now)));
        Assert.That(Next(lost, null, 6.99), Is.EqualTo(lost));

        var ended = Next(lost, null, 7);
        Assert.That(ended, Is.EqualTo(new DiscordPatronState(3, Now, Now.AddDays(7))));
        Assert.That(Next(ended, null, 8), Is.EqualTo(ended));
        Assert.That(Next(ended, 5, 8), Is.EqualTo(new DiscordPatronState(5)));
    }

    [Test]
    public void Drops()
    {
        var lower = Next(new(1), 5);
        Assert.That(lower, Is.EqualTo(new DiscordPatronState(1, Now)));
        Assert.That(Next(lower, null, 4), Is.EqualTo(lower), "A second loss does not start the days anew.");
        Assert.That(Next(lower, 4, 6), Is.EqualTo(lower));
        Assert.That(Next(lower, 4, 7), Is.EqualTo(new DiscordPatronState(4)));
        Assert.That(Next(lower, null, 7)?.EndedAt, Is.EqualTo(Now.AddDays(7)));
    }

    [Test]
    public void OddTimes()
    {
        Assert.That(PatronGrace.Next(new(3), null, Now, TimeSpan.Zero), Is.EqualTo(new DiscordPatronState(3, Now, Now)));
        Assert.That(PatronGrace.Next(new(3), 5, Now, TimeSpan.Zero), Is.EqualTo(new DiscordPatronState(5)));
        Assert.That(Next(new(3, Now), null, -30), Is.EqualTo(new DiscordPatronState(3, Now)), "The clock was set back.");
    }
}
