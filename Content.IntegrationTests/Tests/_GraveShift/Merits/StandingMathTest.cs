// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Content.Goobstation.Shared._GraveShift.Merits;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestFixture]
[TestOf(typeof(StandingMath))]
public sealed class StandingMathTest
{
    private const int Max = 230;

    private const string Command = "Command";
    private const string Security = "Security";
    private const string Engineering = "Engineering";
    private const string Medical = "Medical";
    private const string Service = "Service";

    private static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    private static StandingRow Row(int amount, StandingChangeStatus status = StandingChangeStatus.Applied)
    {
        return new StandingRow(amount, null, status);
    }

    private static StandingRow Set(int value, StandingChangeStatus status = StandingChangeStatus.Applied)
    {
        return new StandingRow(0, value, status);
    }

    #region Counter

    [Test]
    public void ClampKeepsACounterBetweenZeroAndTheMaximum()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Clamp(-1, Max), Is.Zero);
            Assert.That(StandingMath.Clamp(0, Max), Is.Zero);
            Assert.That(StandingMath.Clamp(115, Max), Is.EqualTo(115));
            Assert.That(StandingMath.Clamp(230, Max), Is.EqualTo(230));
            Assert.That(StandingMath.Clamp(231, Max), Is.EqualTo(230));
            Assert.That(StandingMath.Clamp(long.MaxValue, Max), Is.EqualTo(230));
            Assert.That(StandingMath.Clamp(long.MinValue, Max), Is.Zero);
            Assert.That(StandingMath.Clamp(5, -10), Is.Zero, "A maximum below 0 reads as 0.");
        }
    }

    [Test]
    public void AwardsPastTheMaximumAreLost()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Applied(227, 10, Max), Is.EqualTo(3), "227 and +10 moves 3.");
            Assert.That(StandingMath.Applied(230, 10, Max), Is.Zero);
            Assert.That(StandingMath.Applied(0, 230, Max), Is.EqualTo(230));
            Assert.That(StandingMath.Applied(0, 1000, Max), Is.EqualTo(230));
            Assert.That(StandingMath.Applied(100, int.MaxValue, Max), Is.EqualTo(130), "No overflow.");
        }
    }

    [Test]
    public void ACounterNeverGoesBelowZero()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Applied(3, -10, Max), Is.EqualTo(-3));
            Assert.That(StandingMath.Applied(0, -10, Max), Is.Zero);
            Assert.That(StandingMath.Applied(230, -230, Max), Is.EqualTo(-230));
            Assert.That(StandingMath.Applied(100, int.MinValue, Max), Is.EqualTo(-100), "No overflow.");
        }
    }

    [Test]
    public void ChangesInsideTheLimitsApplyInFull()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Applied(100, 12, Max), Is.EqualTo(12));
            Assert.That(StandingMath.Applied(100, -10, Max), Is.EqualTo(-10));
            Assert.That(StandingMath.Applied(100, 0, Max), Is.Zero);
        }
    }

    [Test]
    public void SetRowsMoveTheCounterToTheirValue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.AppliedSet(40, 100, Max), Is.EqualTo(60));
            Assert.That(StandingMath.AppliedSet(100, 40, Max), Is.EqualTo(-60));
            Assert.That(StandingMath.AppliedSet(40, 500, Max), Is.EqualTo(190), "A set past the maximum stops there.");
            Assert.That(StandingMath.AppliedSet(40, -5, Max), Is.EqualTo(-40), "A set below 0 stops at 0.");
            Assert.That(StandingMath.Applied(40, Set(100), Max), Is.EqualTo(60));
            Assert.That(StandingMath.Applied(40, Row(7), Max), Is.EqualTo(7));
        }
    }

    [Test]
    public void KindFollowsTheSign()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.KindOf(5), Is.EqualTo(StandingChangeKind.Award));
            Assert.That(StandingMath.KindOf(-5), Is.EqualTo(StandingChangeKind.Deduction));
        }
    }

    #endregion

    #region Replay

    [Test]
    public void ReplayWalksAppliedRowsInOrder()
    {
        var rows = new[] { Row(10), Row(-4), Row(20) };
        var applied = new List<int?>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Replay(rows, Max, applied), Is.EqualTo(26));
            Assert.That(applied, Is.EqualTo(new int?[] { 10, -4, 20 }));
            Assert.That(StandingMath.Replay(Array.Empty<StandingRow>(), Max), Is.Zero);
        }
    }

    [Test]
    public void ReplayLimitsAfterEveryRow()
    {
        var applied = new List<int?>();

        using (Assert.EnterMultipleScope())
        {
            // The deduction comes first and finds nothing to take; it does not eat into the later award.
            Assert.That(StandingMath.Replay(new[] { Row(-8), Row(10) }, Max, applied), Is.EqualTo(10));
            Assert.That(applied, Is.EqualTo(new int?[] { 0, 10 }));

            // The other way round the deduction bites.
            Assert.That(StandingMath.Replay(new[] { Row(10), Row(-8) }, Max, applied), Is.EqualTo(2));
            Assert.That(applied, Is.EqualTo(new int?[] { 10, -8 }));

            // Points past the maximum are lost for good: the deduction afterwards starts from the maximum.
            Assert.That(StandingMath.Replay(new[] { Row(225), Row(10), Row(-3) }, Max, applied), Is.EqualTo(227));
            Assert.That(applied, Is.EqualTo(new int?[] { 225, 5, -3 }));
        }
    }

    [Test]
    public void ReplaySkipsRowsThatNoLongerCount()
    {
        var rows = new[]
        {
            Row(10),
            Row(50, StandingChangeStatus.Overturned),
            Row(50, StandingChangeStatus.Undone),
            Row(50, StandingChangeStatus.Voided),
            Set(200, StandingChangeStatus.Voided),
            Row(5),
        };
        var applied = new List<int?>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Replay(rows, Max, applied), Is.EqualTo(15));
            Assert.That(applied, Is.EqualTo(new int?[] { 10, null, null, null, null, 5 }),
                "A row that takes no part gets no value: what it moved when it was made stays stored.");
        }
    }

    [Test]
    public void ReplayHonoursSetRows()
    {
        var rows = new[] { Row(30), Set(100), Row(-10), Set(999), Row(-1) };
        var applied = new List<int?>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Replay(rows, Max, applied), Is.EqualTo(229));
            Assert.That(applied, Is.EqualTo(new int?[] { 30, 70, -10, 140, -1 }));
        }
    }

    [Test]
    [Description("Counter 0; award +10; deduction -8; reverse the award, then the deduction. The result is 0, not 8.")]
    public void ReversingAnAwardThenADeductionEndsAtZero()
    {
        var applied = new List<int?>();

        var rows = new[] { Row(10), Row(-8) };
        Assert.That(StandingMath.Replay(rows, Max, applied), Is.EqualTo(2));

        // The award is overturned: the deduction now finds an empty counter.
        rows[0] = Row(10, StandingChangeStatus.Overturned);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Replay(rows, Max, applied), Is.Zero);
            Assert.That(applied, Is.EqualTo(new int?[] { null, 0 }), "The deduction is rewritten: it moves nothing now.");
        }

        // Then the deduction. "Counter minus applied" with the old value of -8 would give 8.
        rows[1] = Row(-8, StandingChangeStatus.Overturned);
        Assert.That(StandingMath.Replay(rows, Max, applied), Is.Zero);
    }

    [Test]
    [Description("The same two reversals in the other order end at the same value.")]
    public void ReversingADeductionThenAnAwardEndsAtZero()
    {
        var rows = new[] { Row(10), Row(-8) };

        rows[1] = Row(-8, StandingChangeStatus.Overturned);
        Assert.That(StandingMath.Replay(rows, Max), Is.EqualTo(10));

        rows[0] = Row(10, StandingChangeStatus.Overturned);
        Assert.That(StandingMath.Replay(rows, Max), Is.Zero);
    }

    [Test]
    [Description("Counter 230; deduction -10; award +10; reverse the deduction, then the award. The result is 230, not 220.")]
    public void ReversingADeductionThenAnAwardAtTheMaximumEndsAtTheMaximum()
    {
        var applied = new List<int?>();

        var rows = new[] { Set(230), Row(-10), Row(10) };
        Assert.That(StandingMath.Replay(rows, Max, applied), Is.EqualTo(230));
        Assert.That(applied, Is.EqualTo(new int?[] { 230, -10, 10 }));

        // The deduction is overturned: the award now finds a full counter and moves nothing.
        rows[1] = Row(-10, StandingChangeStatus.Overturned);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Replay(rows, Max, applied), Is.EqualTo(230));
            Assert.That(applied, Is.EqualTo(new int?[] { 230, null, 0 }));
        }

        // Then the award. "Counter minus applied" with the old value of 10 would give 220.
        rows[2] = Row(10, StandingChangeStatus.Overturned);
        Assert.That(StandingMath.Replay(rows, Max, applied), Is.EqualTo(230));
    }

    [Test]
    [Description("The same two reversals at the maximum in the other order end at the same value.")]
    public void ReversingAnAwardThenADeductionAtTheMaximumEndsAtTheMaximum()
    {
        var rows = new[] { Set(230), Row(-10), Row(10) };

        rows[2] = Row(10, StandingChangeStatus.Overturned);
        Assert.That(StandingMath.Replay(rows, Max), Is.EqualTo(220));

        rows[1] = Row(-10, StandingChangeStatus.Overturned);
        Assert.That(StandingMath.Replay(rows, Max), Is.EqualTo(230));
    }

    [Test]
    public void RestoringARowBringsItsPointsBack()
    {
        var rows = new[] { Row(20), Row(15), Row(-30) };
        Assert.That(StandingMath.Replay(rows, Max), Is.EqualTo(5));

        rows[1] = Row(15, StandingChangeStatus.Voided);
        Assert.That(StandingMath.Replay(rows, Max), Is.Zero, "Without the second award the deduction empties the counter.");

        rows[1] = Row(15);
        Assert.That(StandingMath.Replay(rows, Max), Is.EqualTo(5), "Voiding and restoring creates and destroys nothing.");
    }

    [Test]
    public void ReplayFollowsTheMaximumItIsGiven()
    {
        Assert.That(StandingMath.Replay(new[] { Row(80), Row(80) }, 100), Is.EqualTo(100));
    }

    #endregion

    #region Limits

    [Test]
    public void XIsNeverBelowItsFloor()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.EffectiveX(0, 1), Is.EqualTo(1), "A head alone in the department.");
            Assert.That(StandingMath.EffectiveX(1, 1), Is.EqualTo(1));
            Assert.That(StandingMath.EffectiveX(7, 1), Is.EqualTo(7));
            Assert.That(StandingMath.EffectiveX(-3, 0), Is.Zero);
        }
    }

    [Test]
    public void PoolsAreMultiplesOfX()
    {
        using (Assert.EnterMultipleScope())
        {
            // A department head: +7X and -2X.
            Assert.That(StandingMath.Pool(7, 2, 5), Is.EqualTo(new StandingAllowance(35, 10)));
            Assert.That(StandingMath.Pool(7, 2, StandingMath.EffectiveX(0, 1)), Is.EqualTo(new StandingAllowance(7, 2)),
                "A head alone in the department has +7 and -2, less than the +10 per employee.");

            // A station rank: +4X and -X.
            Assert.That(StandingMath.Pool(4, 1, 40), Is.EqualTo(new StandingAllowance(160, 40)));
            Assert.That(StandingMath.Pool(4, 1, StandingMath.EffectiveX(1, 1)), Is.EqualTo(new StandingAllowance(4, 1)),
                "A station rank alone on the station has +4 and -1.");
            Assert.That(StandingMath.Pool(4, 1, 3), Is.EqualTo(new StandingAllowance(12, 3)));

            Assert.That(StandingMath.Pool(4, 1, 0), Is.EqualTo(StandingAllowance.None));
            Assert.That(StandingMath.Pool(int.MaxValue, 1, 2).Plus, Is.EqualTo(int.MaxValue), "No overflow.");
        }
    }

    [Test]
    public void AwardsAndDeductionsAreCountedApart()
    {
        var used = StandingAllowance.None;
        used = StandingMath.Use(used, 6);
        used = StandingMath.Use(used, -4);
        used = StandingMath.Use(used, 3);
        used = StandingMath.Use(used, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(used, Is.EqualTo(new StandingAllowance(9, 4)), "A deduction does not give award room back.");
            Assert.That(StandingMath.Remaining(new StandingAllowance(10, 8), used), Is.EqualTo(new StandingAllowance(1, 4)));
            Assert.That(StandingMath.Remaining(new StandingAllowance(5, 2), used), Is.EqualTo(StandingAllowance.None),
                "What is left is never below 0.");
        }
    }

    [Test]
    public void AnAskedAmountMustFitWhatIsLeft()
    {
        var left = new StandingAllowance(10, 8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Fits(10, left), Is.True);
            Assert.That(StandingMath.Fits(11, left), Is.False);
            Assert.That(StandingMath.Fits(-8, left), Is.True);
            Assert.That(StandingMath.Fits(-9, left), Is.False);
            Assert.That(StandingMath.Fits(0, left), Is.True);
            Assert.That(StandingMath.Fits(1, StandingAllowance.None), Is.False);
            Assert.That(StandingMath.Fits(-1, StandingAllowance.None), Is.False);
            Assert.That(StandingMath.Fits(int.MinValue, left), Is.False, "No overflow.");
        }
    }

    [Test]
    public void TheSmallestAllowanceIsWhatADialogOffers()
    {
        var perEmployee = new StandingAllowance(10, 8);
        var pool = new StandingAllowance(7, 20);
        var pair = new StandingAllowance(15, 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Smallest(perEmployee, pool), Is.EqualTo(new StandingAllowance(7, 8)));
            Assert.That(StandingMath.Smallest(perEmployee, pool, pair), Is.EqualTo(new StandingAllowance(7, 3)));
        }
    }

    [Test]
    [Description("Counter 227, ask +10, every allowance has room for 10: accepted, 3 applied, 3 used from each.")]
    public void AChangeCutByTheMaximumUsesOnlyWhatItMoved()
    {
        var perEmployee = new StandingAllowance(10, 8);
        var pool = new StandingAllowance(35, 10);
        var pair = new StandingAllowance(15, 10);

        Assert.That(StandingMath.Fits(10, StandingMath.Smallest(perEmployee, pool, pair)), Is.True);

        var applied = StandingMath.Applied(227, 10, Max);
        Assert.That(applied, Is.EqualTo(3));

        var used = StandingMath.Use(StandingAllowance.None, applied);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Remaining(perEmployee, used), Is.EqualTo(new StandingAllowance(7, 8)));
            Assert.That(StandingMath.Remaining(pool, used), Is.EqualTo(new StandingAllowance(32, 10)));
            Assert.That(StandingMath.Remaining(pair, used), Is.EqualTo(new StandingAllowance(12, 10)));
        }
    }

    [Test]
    public void PerEmployeeLimitsOfBothRanks()
    {
        // A department head may give one employee +10 and -8 a round, a station rank +12 and -10.
        var head = new StandingAllowance(10, 8);
        var station = new StandingAllowance(12, 10);

        var used = StandingMath.Use(StandingMath.Use(StandingAllowance.None, 10), -8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.Remaining(head, used), Is.EqualTo(StandingAllowance.None));
            Assert.That(StandingMath.Fits(1, StandingMath.Remaining(head, used)), Is.False);
            Assert.That(StandingMath.Fits(-1, StandingMath.Remaining(head, used)), Is.False);
            Assert.That(StandingMath.Remaining(station, used), Is.EqualTo(new StandingAllowance(2, 2)));
            Assert.That(StandingMath.Fits(2, StandingMath.Remaining(station, used)), Is.True);
            Assert.That(StandingMath.Fits(3, StandingMath.Remaining(station, used)), Is.False);
        }
    }

    #endregion

    #region The 48 hours to the same player

    private static (StandingChangeKind Kind, StandingChangeStatus Status, int Amount, DateTime IssuedAt) Given(
        int asked,
        double hoursAgo = 1,
        StandingChangeStatus status = StandingChangeStatus.Applied,
        StandingChangeKind? kind = null)
    {
        return (kind ?? StandingMath.KindOf(asked), status, asked, Now - TimeSpan.FromHours(hoursAgo));
    }

    [Test]
    public void PairCapSumsAwardsAndDeductionsApart()
    {
        var since = Now - TimeSpan.FromHours(48);
        var pair = new StandingAllowance(15, 10);

        var rows = new[] { Given(10, 40), Given(5, 2), Given(-6, 30), Given(-4, 1) };
        var used = StandingMath.PairUsed(rows, since);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(used, Is.EqualTo(new StandingAllowance(15, 10)));
            Assert.That(StandingMath.Remaining(pair, used), Is.EqualTo(StandingAllowance.None));
            Assert.That(StandingMath.Fits(1, StandingMath.Remaining(pair, used)), Is.False, "+15 in 48 hours is the cap.");
            Assert.That(StandingMath.Fits(-1, StandingMath.Remaining(pair, used)), Is.False, "-10 in 48 hours is the cap.");
        }
    }

    [Test]
    public void PairCapForgetsRowsOlderThanTheWindow()
    {
        var since = Now - TimeSpan.FromHours(48);
        var pair = new StandingAllowance(15, 10);

        var rows = new[] { Given(10, 49), Given(-10, 48.5), Given(4, 47) };
        var used = StandingMath.PairUsed(rows, since);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(used, Is.EqualTo(new StandingAllowance(4, 0)));
            Assert.That(StandingMath.Remaining(pair, used), Is.EqualTo(new StandingAllowance(11, 10)));

            // A row exactly on the edge of the window still counts.
            Assert.That(StandingMath.PairUsed(new[] { Given(10, 48) }, since), Is.EqualTo(new StandingAllowance(10, 0)));
        }
    }

    [Test]
    public void PairCapCountsWhatWasAsked()
    {
        // An award of +10 at 227 moved 3, a deduction of -8 at 2 moved 2: both count in full.
        var used = StandingMath.PairUsed(new[] { Given(10), Given(-8) }, Now - TimeSpan.FromHours(48));
        Assert.That(used, Is.EqualTo(new StandingAllowance(10, 8)));
    }

    [Test]
    public void PairCapKeepsOverturnedRowsAndDropsUndoneAndVoidedOnes()
    {
        var since = Now - TimeSpan.FromHours(48);

        var rows = new[]
        {
            Given(5),
            Given(4, status: StandingChangeStatus.Overturned),
            Given(3, status: StandingChangeStatus.Undone),
            Given(2, status: StandingChangeStatus.Voided),
            Given(-5, status: StandingChangeStatus.Overturned),
            Given(-3, status: StandingChangeStatus.Undone),
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.PairUsed(rows, since), Is.EqualTo(new StandingAllowance(9, 5)),
                "An overturned decision still counts, or its author could repeat it at once.");

            Assert.That(StandingMath.CountsForPair(StandingChangeKind.Award, StandingChangeStatus.Applied), Is.True);
            Assert.That(StandingMath.CountsForPair(StandingChangeKind.Deduction, StandingChangeStatus.Overturned), Is.True);
            Assert.That(StandingMath.CountsForPair(StandingChangeKind.Award, StandingChangeStatus.Undone), Is.False);
            Assert.That(StandingMath.CountsForPair(StandingChangeKind.Deduction, StandingChangeStatus.Voided), Is.False);
        }
    }

    [Test]
    public void PairCapCountsOnlyOrdinaryAwardsAndDeductions()
    {
        var since = Now - TimeSpan.FromHours(48);

        var rows = new[]
        {
            Given(2, kind: StandingChangeKind.Audit),
            Given(-4, kind: StandingChangeKind.Audit),
            Given(50, kind: StandingChangeKind.Admin),
            Given(0, kind: StandingChangeKind.JobChange),
            Given(0, kind: StandingChangeKind.Overturn),
            Given(0, kind: StandingChangeKind.AuditReport),
        };

        Assert.That(StandingMath.PairUsed(rows, since), Is.EqualTo(StandingAllowance.None));
    }

    #endregion

    #region Job gates

    private static readonly Dictionary<string, int> CaptainGate = new()
    {
        [Command] = 200,
        [Security] = 100,
        [Medical] = 30,
        ["Science"] = 30,
        [Engineering] = 30,
        ["Cargo"] = 30,
    };

    [Test]
    public void AGateNeedsEveryListedCounter()
    {
        var counters = new Dictionary<string, int>
        {
            [Command] = 200,
            [Security] = 100,
            [Medical] = 30,
            ["Science"] = 30,
            [Engineering] = 30,
            ["Cargo"] = 30,
        };

        Assert.That(StandingMath.MeetsGate(CaptainGate, counters), Is.True);
        Assert.That(StandingMath.Unmet(CaptainGate, counters), Is.Empty);

        counters[Security] = 99;
        counters.Remove(Medical);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.MeetsGate(CaptainGate, counters), Is.False);
            Assert.That(StandingMath.Unmet(CaptainGate, counters),
                Is.EqualTo(new[] { (Security, 99, 100), (Medical, 0, 30) }),
                "A counter that is missing reads 0.");
        }
    }

    [Test]
    public void AGateWithOneDepartmentAndAnEmptyGate()
    {
        var warden = new Dictionary<string, int> { [Security] = 150 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.MeetsGate(warden, new Dictionary<string, int> { [Security] = 150 }), Is.True);
            Assert.That(StandingMath.MeetsGate(warden, new Dictionary<string, int> { [Security] = 149, [Command] = 230 }), Is.False,
                "Points of another department do not help.");
            Assert.That(StandingMath.MeetsGate(new Dictionary<string, int>(), new Dictionary<string, int>()), Is.True);
        }
    }

    [Test]
    public void NextUnlockNamesTheLowestGateStillAbove()
    {
        var gates = new (string Job, IReadOnlyDictionary<string, int> Required)[]
        {
            ("Captain", CaptainGate),
            ("HeadOfSecurity", new Dictionary<string, int> { [Security] = 200 }),
            ("Warden", new Dictionary<string, int> { [Security] = 150 }),
            ("HeadOfPersonnel", new Dictionary<string, int> { [Command] = 150, [Security] = 30 }),
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.NextUnlock(gates, Security, 0, Max),
                Is.EqualTo(new StandingHint(StandingHintKind.NextJob, "HeadOfPersonnel", 30)));
            Assert.That(StandingMath.NextUnlock(gates, Security, 30, Max),
                Is.EqualTo(new StandingHint(StandingHintKind.NextJob, "Captain", 100)));
            Assert.That(StandingMath.NextUnlock(gates, Security, 149, Max),
                Is.EqualTo(new StandingHint(StandingHintKind.NextJob, "Warden", 150)));
            Assert.That(StandingMath.NextUnlock(gates, Security, 150, Max),
                Is.EqualTo(new StandingHint(StandingHintKind.NextJob, "HeadOfSecurity", 200)));
            Assert.That(StandingMath.NextUnlock(gates, Security, 200, Max).Kind, Is.EqualTo(StandingHintKind.NothingFurther));
            Assert.That(StandingMath.NextUnlock(gates, Security, 230, Max).Kind, Is.EqualTo(StandingHintKind.MaximumReached));
            Assert.That(StandingMath.NextUnlock(gates, Service, 12, Max).Kind, Is.EqualTo(StandingHintKind.NoGatedJob));
            Assert.That(StandingMath.NextUnlock(gates, Command, 150, Max),
                Is.EqualTo(new StandingHint(StandingHintKind.NextJob, "Captain", 200)));
        }
    }

    #endregion

    #region Audit

    [Test]
    public void TheVerdictWaitGrowsToItsCeiling()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.VerdictSeconds(0, 120, 120, 600), Is.EqualTo(120));
            Assert.That(StandingMath.VerdictSeconds(1, 120, 120, 600), Is.EqualTo(240));
            Assert.That(StandingMath.VerdictSeconds(4, 120, 120, 600), Is.EqualTo(600));
            Assert.That(StandingMath.VerdictSeconds(5, 120, 120, 600), Is.EqualTo(600));
            Assert.That(StandingMath.VerdictSeconds(int.MaxValue, 120, 120, 600), Is.EqualTo(600), "No overflow.");
        }
    }

    [Test]
    public void TheAuditorIsOwedOnePointPerThreeReports()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.RewardDue(2, 0, 3), Is.False);
            Assert.That(StandingMath.RewardDue(3, 0, 3), Is.True);
            Assert.That(StandingMath.RewardDue(3, 1, 3), Is.False);
            Assert.That(StandingMath.RewardDue(5, 1, 3), Is.False);
            Assert.That(StandingMath.RewardDue(6, 1, 3), Is.True);

            // One of three reports was voided after the reward: two reports left, one reward given, and the
            // next report does not pay a second time for the same three.
            Assert.That(StandingMath.RewardDue(2, 1, 3), Is.False);
            Assert.That(StandingMath.RewardDue(3, 1, 3), Is.False);

            Assert.That(StandingMath.RewardDue(9, 0, 0), Is.False, "Switched off.");
        }
    }

    #endregion

    #region Exam

    [Test]
    public void AFailedExamCanBeRetriedAfterTheWait()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(StandingMath.ExamRetryLeft(null, Now, 30), Is.EqualTo(TimeSpan.Zero), "Never failed.");
            Assert.That(StandingMath.ExamRetryLeft(Now - TimeSpan.FromMinutes(10), Now, 30), Is.EqualTo(TimeSpan.FromMinutes(20)));
            Assert.That(StandingMath.ExamRetryLeft(Now - TimeSpan.FromMinutes(30), Now, 30), Is.EqualTo(TimeSpan.Zero));
            Assert.That(StandingMath.ExamRetryLeft(Now - TimeSpan.FromMinutes(31), Now, 30), Is.EqualTo(TimeSpan.Zero));
            Assert.That(StandingMath.ExamRetryLeft(Now, Now, 0), Is.EqualTo(TimeSpan.Zero), "A wait of 0 means none.");
        }
    }

    #endregion
}
