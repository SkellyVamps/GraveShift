// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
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

    [Test]
    public void ReasonLengthsAreSane()
    {
        Assert.That(MeritMath.MinReasonLength, Is.GreaterThan(0));
        Assert.That(MeritMath.MaxReasonLength, Is.GreaterThan(MeritMath.MinReasonLength));
    }
}
