// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Content.Goobstation.Shared._GraveShift.Merits;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestFixture]
[TestOf(typeof(MeritMath))]
public sealed class MeritMathTest
{
    private const string Engineering = "Engineering";
    private const string Medical = "Medical";
    private const int Lapse = 30;
    private const int Floor = -3;

    private static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    private static (string Department, int Amount, MeritEntryKind Kind, MeritEntryStatus Status, DateTime IssuedAt) Row(
        int amount,
        MeritEntryStatus status = MeritEntryStatus.Filed,
        MeritEntryKind kind = MeritEntryKind.Award,
        int ageDays = 0,
        string department = Engineering)
    {
        return (department, amount, kind, status, Now - TimeSpan.FromDays(ageDays));
    }

    [Test]
    public void FiledRowsSum()
    {
        var rows = new[]
        {
            Row(1),
            Row(1, kind: MeritEntryKind.AdminGrant),
            Row(1, kind: MeritEntryKind.Audit),
            Row(-1),
            Row(4, department: Medical),
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MeritMath.Standing(rows, Engineering, Now, Lapse, Floor), Is.EqualTo(2));
            Assert.That(MeritMath.Standing(rows, Medical, Now, Lapse, Floor), Is.EqualTo(4));
            Assert.That(MeritMath.Standing(rows, "Science", Now, Lapse, Floor), Is.Zero);
        }
    }

    [Test]
    public void OnlyFiledRowsCount()
    {
        var rows = new[]
        {
            Row(1, MeritEntryStatus.Pending),
            Row(1, MeritEntryStatus.Flagged),
            Row(1, MeritEntryStatus.Struck),
            Row(1, MeritEntryStatus.Voided),
            Row(1, MeritEntryStatus.Pending, ageDays: 400),
            Row(-1, MeritEntryStatus.Pending),
            Row(-1, MeritEntryStatus.Voided),
        };

        Assert.That(MeritMath.Standing(rows, Engineering, Now, Lapse, Floor), Is.Zero);
    }

    [Test]
    public void DemeritsLapseAndMeritsDoNot()
    {
        var rows = new[]
        {
            Row(1, ageDays: 400),
            Row(-1, ageDays: 31),
            Row(-1, ageDays: 29),
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MeritMath.Standing(rows, Engineering, Now, Lapse, Floor), Is.Zero,
                "One old merit and one fresh demerit should cancel out; the old demerit has lapsed.");
            Assert.That(MeritMath.Standing(rows, Engineering, Now, 0, Floor), Is.EqualTo(-1),
                "With a lapse of 0 demerits never lapse.");
            Assert.That(MeritMath.HasLapsed(-1, Now - TimeSpan.FromDays(31), Now, Lapse), Is.True);
            Assert.That(MeritMath.HasLapsed(1, Now - TimeSpan.FromDays(31), Now, Lapse), Is.False);
            Assert.That(MeritMath.HasLapsed(-1, Now - TimeSpan.FromDays(31), Now, 0), Is.False);
        }
    }

    [Test]
    public void ExamRowsAreIgnored()
    {
        var rows = new[]
        {
            Row(1),
            Row(5, kind: MeritEntryKind.Exam),
            Row(-5, kind: MeritEntryKind.Exam),
        };

        Assert.That(MeritMath.Standing(rows, Engineering, Now, Lapse, Floor), Is.EqualTo(1));
    }

    [Test]
    public void FloorAppliesToTheSum()
    {
        var demerits = new List<(string, int, MeritEntryKind, MeritEntryStatus, DateTime)>();
        for (var i = 0; i < 5; i++)
        {
            demerits.Add(Row(-1));
        }

        Assert.That(MeritMath.Standing(demerits, Engineering, Now, Lapse, Floor), Is.EqualTo(-3));

        demerits.Add(Row(1));
        Assert.That(MeritMath.Standing(demerits, Engineering, Now, Lapse, Floor), Is.EqualTo(-3),
            "The floor applies to the sum: one merit on five demerits is still below it.");
    }

    [Test]
    public void MeetsGate()
    {
        var departmentGate = new MeritJobGate { Job = "ChiefEngineer", Department = Engineering, Standing = 5 };
        var totalGate = new MeritJobGate { Job = "Captain", Standing = 12 };

        var standing = new Dictionary<string, int> { [Engineering] = 5, [Medical] = 6 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MeritMath.MeetsGate(departmentGate, standing, out var have), Is.True);
            Assert.That(have, Is.EqualTo(5));

            Assert.That(MeritMath.MeetsGate(totalGate, standing, out have), Is.False);
            Assert.That(have, Is.EqualTo(11));

            standing[Medical] = 7;
            Assert.That(MeritMath.MeetsGate(totalGate, standing, out have), Is.True);
            Assert.That(have, Is.EqualTo(12));

            // A department that is missing reads 0.
            var none = new Dictionary<string, int> { [Medical] = 9 };
            Assert.That(MeritMath.MeetsGate(departmentGate, none, out have), Is.False);
            Assert.That(have, Is.Zero);

            // Negative standings pull a total down.
            var negative = new Dictionary<string, int> { [Engineering] = 14, [Medical] = -3 };
            Assert.That(MeritMath.MeetsGate(totalGate, negative, out have), Is.False);
            Assert.That(have, Is.EqualTo(11));
            Assert.That(MeritMath.MeetsGate(departmentGate, negative, out have), Is.True);
        }
    }
}
