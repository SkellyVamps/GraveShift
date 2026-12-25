// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Goobstation.Server._GraveShift.Roleplay;

namespace Content.IntegrationTests.Tests._GraveShift.Roleplay;

/// <summary>
/// Which roleplay level a moment has, without a running game.
/// </summary>
[TestFixture, TestOf(typeof(RoleplaySchedule))]
public sealed class RoleplayScheduleTest
{
    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static DateTimeOffset Utc(string time) => DateTimeOffset.Parse(time + "Z", System.Globalization.CultureInfo.InvariantCulture);

    // Winter: Eastern is 5 hours behind UTC.
    [TestCase("2026-12-26T04:59:59", RoleplayLevel.Light, TestName = "Friday 23:59 in winter")]
    [TestCase("2026-12-26T05:00:00", RoleplayLevel.Medium, TestName = "Saturday 00:00 in winter")]
    [TestCase("2026-12-28T04:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 in winter")]
    [TestCase("2026-12-28T05:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 in winter")]
    // Summer: 4 hours behind.
    [TestCase("2026-07-11T03:59:59", RoleplayLevel.Light, TestName = "Friday 23:59 in summer")]
    [TestCase("2026-07-11T04:00:00", RoleplayLevel.Medium, TestName = "Saturday 00:00 in summer")]
    [TestCase("2026-07-13T03:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 in summer")]
    [TestCase("2026-07-13T04:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 in summer")]
    // The clocks change on Sunday 8 March, so this weekend starts in winter time and ends in summer time.
    [TestCase("2026-03-07T04:59:59", RoleplayLevel.Light, TestName = "Friday 23:59 before the clocks go forward")]
    [TestCase("2026-03-07T05:00:00", RoleplayLevel.Medium, TestName = "Saturday 00:00 before the clocks go forward")]
    [TestCase("2026-03-09T03:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 after the clocks go forward")]
    [TestCase("2026-03-09T04:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 after the clocks go forward")]
    // And back on Sunday 1 November.
    [TestCase("2026-10-31T03:59:59", RoleplayLevel.Light, TestName = "Friday 23:59 before the clocks go back")]
    [TestCase("2026-10-31T04:00:00", RoleplayLevel.Medium, TestName = "Saturday 00:00 before the clocks go back")]
    [TestCase("2026-11-02T04:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 after the clocks go back")]
    [TestCase("2026-11-02T05:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 after the clocks go back")]
    public void WeekendFollowsEasternTime(string utc, RoleplayLevel expected)
    {
        var schedule = new RoleplaySchedule(RoleplayLevelMode.Schedule, RoleplayDays.Weekend, Eastern);
        Assert.That(schedule.At(Utc(utc)), Is.EqualTo(new RoleplayLevelInfo(expected, RoleplayDays.Weekend)));
    }

    [Test]
    public void FixedModesIgnoreTheDay()
    {
        var friday = Utc("2026-07-10T12:00:00");
        var saturday = Utc("2026-07-11T12:00:00");
        var light = new RoleplaySchedule(RoleplayLevelMode.Light, RoleplayDays.Weekend, Eastern);
        var medium = new RoleplaySchedule(RoleplayLevelMode.Medium, RoleplayDays.Weekend, Eastern);
        var always = new RoleplaySchedule(RoleplayLevelMode.Schedule, RoleplayDays.All, Eastern);
        var never = new RoleplaySchedule(RoleplayLevelMode.Schedule, RoleplayDays.None, Eastern);

        using (Assert.EnterMultipleScope())
        {
            foreach (var time in new[] { friday, saturday })
            {
                Assert.That(light.At(time), Is.EqualTo(new RoleplayLevelInfo(RoleplayLevel.Light, RoleplayDays.None)));
                Assert.That(medium.At(time), Is.EqualTo(new RoleplayLevelInfo(RoleplayLevel.Medium, RoleplayDays.None)));
                Assert.That(always.At(time), Is.EqualTo(new RoleplayLevelInfo(RoleplayLevel.Medium, RoleplayDays.None)));
                Assert.That(never.At(time), Is.EqualTo(new RoleplayLevelInfo(RoleplayLevel.Light, RoleplayDays.None)));
            }
        }
    }

    [Test]
    public void SettingsAreReadForgivingly()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RoleplaySchedule.TryParseMode(" Medium ", out var mode), Is.True);
            Assert.That(mode, Is.EqualTo(RoleplayLevelMode.Medium));
            Assert.That(RoleplaySchedule.TryParseMode("1", out _), Is.False);
            Assert.That(RoleplaySchedule.TryParseMode("heavy", out _), Is.False);

            Assert.That(RoleplaySchedule.ParseDays("saturday, SUNDAY,", out var unknown), Is.EqualTo(RoleplayDays.Weekend));
            Assert.That(unknown, Is.Empty);
            Assert.That(RoleplaySchedule.ParseDays("Friday,Caturday,6", out unknown), Is.EqualTo(RoleplayDays.Friday));
            Assert.That(unknown, Is.EqualTo(new[] { "Caturday", "6" }));
            Assert.That(RoleplaySchedule.ParseDays("", out unknown), Is.EqualTo(RoleplayDays.None));
            Assert.That(unknown, Is.Empty);
        }
    }
}
