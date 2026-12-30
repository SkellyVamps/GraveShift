// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// The pure helpers of the service record that need no rules. The arithmetic of counters, allowances and
/// gates is tested in <see cref="StandingMathTest"/>; what needs the shipped rules in
/// <see cref="MeritRulesPrototypeTest"/> and <see cref="MeritGateTest"/>.
/// </summary>
[TestFixture]
[TestOf(typeof(MeritMath))]
public sealed class MeritMathTest
{
    [Test]
    [Description("A cut text never ends in half of a surrogate pair.")]
    public void TruncateKeepsSurrogatePairsWhole()
    {
        const string text = "ab\U0001F600cd";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MeritMath.Truncate(text, 3), Is.EqualTo("ab"));
            Assert.That(MeritMath.Truncate(text, 4), Is.EqualTo("ab\U0001F600"));
            Assert.That(MeritMath.Truncate(text, text.Length), Is.EqualTo(text));
            Assert.That(MeritMath.Truncate(text, 0), Is.Empty);
        }
    }

    [Test]
    public void HeaderDepartmentPrefersTheWorkDepartment()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MeritMath.HeaderDepartment(new List<string> { "Command", "Engineering" }), Is.EqualTo("Engineering"));
            Assert.That(MeritMath.HeaderDepartment(new List<string> { "Engineering", "Command" }), Is.EqualTo("Engineering"));
            Assert.That(MeritMath.HeaderDepartment(new List<string> { "Security", "Medical" }), Is.EqualTo("Security"));
            Assert.That(MeritMath.HeaderDepartment(new List<string> { "Command" }), Is.EqualTo("Command"),
                "The Captain has no other department.");
            Assert.That(MeritMath.HeaderDepartment(new List<string>()), Is.Null, "A Passenger is in no department that counts.");
        }
    }

    private static MeritJobGate Gate(string job, string exam, params (string Department, int Points)[] points) => new()
    {
        Job = job,
        Exam = exam,
        Points = Counters(points),
    };

    private static Dictionary<string, int> Counters(params (string Department, int Points)[] points)
    {
        return points.ToDictionary(pair => pair.Department, pair => pair.Points);
    }

    [Test]
    [Description("The closest job of an exam is the one with the fewest points missing over all its departments; of equals the first.")]
    public void ClosestExamJobHasTheFewestPointsMissing()
    {
        var gates = new[]
        {
            Gate("Captain", "Default", ("Command", 200), ("Security", 100)),
            Gate("HeadOfPersonnel", "Default", ("Command", 150), ("Security", 30)),
            Gate("StationAi", "Default", ("Silicon", 200)),
            Gate("ChiefEngineer", "Engineering", ("Engineering", 10)),
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MeritMath.ClosestExamJob(gates, "Default", Counters())?.Job.Id, Is.EqualTo("HeadOfPersonnel"));
            Assert.That(MeritMath.ClosestExamJob(gates, "Default", Counters(("Silicon", 190)))?.Job.Id, Is.EqualTo("StationAi"));
            Assert.That(MeritMath.ClosestExamJob(gates, "Default", Counters(("Command", 150), ("Silicon", 170)))?.Job.Id,
                Is.EqualTo("HeadOfPersonnel"),
                "30 and 30 missing: the first.");
            Assert.That(MeritMath.ClosestExamJob(gates, "Engineering", Counters())?.Job.Id, Is.EqualTo("ChiefEngineer"));
            Assert.That(MeritMath.ClosestExamJob(gates, "Medical", Counters()), Is.Null);
        }
    }

    [Test]
    public void ReasonLengthsAreSane()
    {
        Assert.That(MeritMath.MinReasonLength, Is.GreaterThan(0));
        Assert.That(MeritMath.MaxReasonLength, Is.GreaterThan(MeritMath.MinReasonLength));
    }
}
