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

    private static readonly RoleplayWeekTime Start = new(DayOfWeek.Friday, 18, 0);
    private static readonly RoleplayWeekTime End = new(DayOfWeek.Monday, 0, 0);

    // Winter: Eastern is 5 hours behind UTC.
    [TestCase("2026-12-25T22:59:59", RoleplayLevel.Light, TestName = "Friday 17:59 in winter")]
    [TestCase("2026-12-25T23:00:00", RoleplayLevel.Medium, TestName = "Friday 18:00 in winter")]
    [TestCase("2026-12-28T04:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 in winter")]
    [TestCase("2026-12-28T05:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 in winter")]
    // Summer: 4 hours behind.
    [TestCase("2026-07-10T21:59:59", RoleplayLevel.Light, TestName = "Friday 17:59 in summer")]
    [TestCase("2026-07-10T22:00:00", RoleplayLevel.Medium, TestName = "Friday 18:00 in summer")]
    [TestCase("2026-07-11T16:00:00", RoleplayLevel.Medium, TestName = "Saturday noon in summer")]
    [TestCase("2026-07-13T03:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 in summer")]
    [TestCase("2026-07-13T04:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 in summer")]
    // The clocks go forward on Sunday 8 March and back on Sunday 1 November, so these start and end with different clocks.
    [TestCase("2026-03-06T23:00:00", RoleplayLevel.Medium, TestName = "Friday 18:00 before the clocks go forward")]
    [TestCase("2026-03-09T03:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 after the clocks go forward")]
    [TestCase("2026-03-09T04:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 after the clocks go forward")]
    [TestCase("2026-10-30T22:00:00", RoleplayLevel.Medium, TestName = "Friday 18:00 before the clocks go back")]
    [TestCase("2026-11-02T04:59:59", RoleplayLevel.Medium, TestName = "Sunday 23:59 after the clocks go back")]
    [TestCase("2026-11-02T05:00:00", RoleplayLevel.Light, TestName = "Monday 00:00 after the clocks go back")]
    public void WeekendFollowsEasternTime(string utc, RoleplayLevel expected)
    {
        var schedule = new RoleplaySchedule(RoleplayLevelMode.Schedule, Start, End, Eastern);
        Assert.That(schedule.At(Utc(utc)), Is.EqualTo(new RoleplayLevelInfo(expected, new RoleplayPeriod(Start, End, Eastern.Id))));
    }

    [TestCase("2026-12-23T12:00:00", "2026-12-25T23:00:00", TestName = "Next change on a Wednesday")]
    [TestCase("2026-12-25T23:00:00", "2026-12-28T05:00:00", TestName = "Next change when medium starts")]
    [TestCase("2026-12-28T05:00:00", "2027-01-01T23:00:00", TestName = "Next change when medium ends")]
    [TestCase("2026-12-25T06:00:00", "2026-12-25T23:00:00", TestName = "Next change later the same day")]
    [TestCase("2026-03-07T12:00:00", "2026-03-09T04:00:00", TestName = "Next change after the clocks go forward")]
    public void NextChange(string utc, string expected)
    {
        var schedule = new RoleplaySchedule(RoleplayLevelMode.Schedule, Start, End, Eastern);
        Assert.That(schedule.NextChange(Utc(utc)), Is.EqualTo(Utc(expected)));
        Assert.That((schedule with { Mode = RoleplayLevelMode.Light }).NextChange(Utc(utc)), Is.Null);
    }

    [Test]
    public void FixedModesIgnoreTheTime()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var time in new[] { Utc("2026-07-10T12:00:00"), Utc("2026-07-11T12:00:00") })
            {
                var light = new RoleplaySchedule(RoleplayLevelMode.Light, Start, End, Eastern);
                var medium = new RoleplaySchedule(RoleplayLevelMode.Medium, Start, End, Eastern);
                Assert.That(light.At(time), Is.EqualTo(new RoleplayLevelInfo(RoleplayLevel.Light, null)));
                Assert.That(medium.At(time), Is.EqualTo(new RoleplayLevelInfo(RoleplayLevel.Medium, null)));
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

            foreach (var text in new[] { "Friday 18:00", " friday  18:00 ", "FRIDAY 6:00 PM", "Friday 6pm" })
            {
                Assert.That(RoleplaySchedule.TryParseWeekTime(text, out var time), Is.True, text);
                Assert.That(time, Is.EqualTo(Start), text);
            }

            foreach (var text in new[] { "", "Friday", "18:00", "Caturday 18:00", "5 18:00", "Friday 25:00", "Friday 24:00" })
            {
                Assert.That(RoleplaySchedule.TryParseWeekTime(text, out _), Is.False, text);
            }

            Assert.That(RoleplaySchedule.TryParseWeekTime("Monday 0:00", out var midnight), Is.True);
            Assert.That(midnight, Is.EqualTo(End));
        }
    }
}
