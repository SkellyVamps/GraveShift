// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Changing standing points: who may, for whom, how much, and what the round end undoes.
/// </summary>
[TestOf(typeof(MeritSystem))]
public sealed class MeritIssueTest : MeritGameTest
{
    private static readonly EntProtoId BorgChassis = "BorgChassisGeneric";

    /// <summary>
    /// Takes the round pools and the pair limit out of the way of a test about another limit.
    /// </summary>
    private async Task WidePools()
    {
        await OverrideCVar(Side.Server, MeritCVars.HeadPoolPlusPerX, 100);
        await OverrideCVar(Side.Server, MeritCVars.HeadPoolMinusPerX, 100);
        await OverrideCVar(Side.Server, MeritCVars.StationPoolPlusPerX, 100);
        await OverrideCVar(Side.Server, MeritCVars.StationPoolMinusPerX, 100);
    }

    private async Task WidePair()
    {
        await OverrideCVar(Side.Server, MeritCVars.PairPlus, 1000);
        await OverrideCVar(Side.Server, MeritCVars.PairMinus, 1000);
    }

    [Test]
    [Description("A department head changes the points of a member of their department; the change counts at once, in the first minute of a round with two crew.")]
    public async Task HeadChangesOwnDepartment()
    {
        await OpenIssuing();
        await ListenForNotices();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var (success, message, result) = await Change(chief, engineer.Mind, Engineering, 3);
        Assert.That(success, Is.True, message);

        var row = (await Rows(engineer.User)).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Applied, Is.EqualTo(3));
            Assert.That(result.Points, Is.EqualTo(3));
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(3), "The change must count at once.");
            Assert.That(await StoredStanding(engineer.User, Engineering), Is.EqualTo(3));
            Assert.That(row.Status, Is.EqualTo((int) StandingChangeStatus.Applied));
            Assert.That(row.Kind, Is.EqualTo((int) StandingChangeKind.Award));
            Assert.That((row.Amount, row.Applied), Is.EqualTo((3, 3)));
            Assert.That(row.AuthorUserId, Is.EqualTo(PlayerUser.UserId));
            Assert.That(row.AuthorJob, Is.EqualTo(ChiefEngineer));
            Assert.That(row.Reason, Is.EqualTo(Reason));
            Assert.That(row.RoundId, Is.EqualTo(Ticker.RoundId));
            Assert.That(NoticesOf(engineer.Session), Has.Count.EqualTo(1), "The receiver is told.");
        }

        (success, message, result) = await Change(chief, engineer.Mind, Engineering, -2);
        Assert.That(success, Is.True, message);
        Assert.That(result.Points, Is.EqualTo(1));
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(1));
        Assert.That((await Rows(engineer.User)).First().Kind, Is.EqualTo((int) StandingChangeKind.Deduction));
    }

    [Test]
    [Description("A department head reaches only the members of the own department who hold no rank job, and only that department's counter.")]
    public async Task HeadScope()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var doctor = await MakeCrew(MedicalDoctor);
        var security = await MakeCrew(HeadOfSecurity);
        var captain = await MakeCrew(Captain);

        var (success, message, _) = await Change(chief, doctor.Mind, Medical, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        (success, message, _) = await Change(chief, security.Mind, Security, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        (success, message, _) = await Change(chief, captain.Mind, Command, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        (success, message, _) = await Change(chief, engineer.Mind, Medical, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-department")));

        (success, message, _) = await Change(chief, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.True, message);

        Assert.That(await Rows(doctor.User), Is.Empty);
        Assert.That(await Rows(security.User), Is.Empty);
        Assert.That(await Rows(captain.User), Is.Empty);
    }

    [Test]
    [Description("The Captain and the station AI reach everyone, each other included; the Head of Personnel reaches everyone except those two.")]
    public async Task StationRanksScope()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var ai = await MakeCrew(StationAi);
        var personnel = await MakeCrew(HeadOfPersonnel);

        Assert.That(await DepartmentsOf(chief.Mind), Is.EquivalentTo(new[] { Command, Engineering }));

        var (success, message, _) = await Change(captain, chief.Mind, Engineering, 1);
        Assert.That(success, Is.True, message);

        (success, message, _) = await Change(captain, chief.Mind, Command, 1);
        Assert.That(success, Is.True, message);

        (success, message, _) = await Change(captain, ai.Mind, Silicon, 1);
        Assert.That(success, Is.True, message);

        (success, message, _) = await Change(ai.Mind, captain, Command, 1);
        Assert.That(success, Is.True, message);

        (success, message, _) = await Change(personnel.Mind, captain, Command, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        (success, message, _) = await Change(personnel.Mind, ai.Mind, Silicon, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        (success, message, _) = await Change(personnel.Mind, chief.Mind, Engineering, 1);
        Assert.That(success, Is.True, message);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(chief.User, Engineering), Is.EqualTo(2));
            Assert.That(await Standing(chief.User, Command), Is.EqualTo(1));
            Assert.That(await Standing(ai.User, Silicon), Is.EqualTo(1));
            Assert.That(await Standing(PlayerUser, Command), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("Nobody without a rank changes points, nobody changes their own, and a Passenger earns nothing.")]
    public async Task NoRankNoSelfNoPassenger()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var other = await MakeCrew(StationEngineer);
        var passenger = await MakeCrew(Passenger);

        var (success, message, _) = await Change(engineer.Mind, other.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        (success, message, _) = await Change(captain, captain, Command, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));

        (success, message, _) = await Change(captain, passenger.Mind, Service, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));
        Assert.That(await DepartmentsOf(passenger.Mind), Is.Empty, "A Passenger belongs to no department that counts.");

        var loose = EntityUid.Invalid;
        await Server.WaitPost(() => loose = MakeLooseMind("Nobody"));
        (success, message, _) = await Change(captain, loose, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));

        Assert.That(await Rows(other.User), Is.Empty);
        Assert.That(await Rows(passenger.User), Is.Empty);
        Assert.That(await Rows(PlayerUser), Is.Empty);
    }

    [Test]
    [Description("A department head may give one employee 10 and take 8 in a round; the Captain 12 and 10. Each employee has their own allowance.")]
    public async Task PerEmployeeLimits()
    {
        await OpenIssuing();
        await WidePools();
        await WidePair();
        var captain = await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);

        await SetPoints(first.User, Engineering, 100);

        // The head.
        var (success, message, _) = await Change(chief.Mind, first.Mind, Engineering, 11);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-employee", 10, true)));

        Assert.That((await Change(chief.Mind, first.Mind, Engineering, 6)).Success, Is.True);
        Assert.That((await Change(chief.Mind, first.Mind, Engineering, 4)).Success, Is.True);

        (success, message, _) = await Change(chief.Mind, first.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-employee", 0, true)));

        // Taking is counted apart from giving.
        Assert.That((await Change(chief.Mind, first.Mind, Engineering, -8)).Success, Is.True);
        (success, message, _) = await Change(chief.Mind, first.Mind, Engineering, -1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-employee", 0, false)));

        // Another employee, another allowance.
        Assert.That((await Change(chief.Mind, second.Mind, Engineering, 10)).Success, Is.True);

        // The Captain: another seat, other numbers.
        Assert.That((await Change(captain, first.Mind, Engineering, 12)).Success, Is.True);
        (success, message, _) = await Change(captain, first.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-employee", 0, true)));

        Assert.That((await Change(captain, first.Mind, Engineering, -10)).Success, Is.True);
        (success, message, _) = await Change(captain, first.Mind, Engineering, -1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-employee", 0, false)));

        Assert.That(await Standing(first.User, Engineering), Is.EqualTo(100 + 10 - 8 + 12 - 10));
        Assert.That(await Standing(second.User, Engineering), Is.EqualTo(10));
    }

    [Test]
    [Description("The limit follows the receiver's account: a second character of the same player gets no second allowance.")]
    public async Task LimitIsPerAccountNotPerCharacter()
    {
        await OpenIssuing();
        await WidePools();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        Assert.That((await Change(chief, engineer.Mind, Engineering, 10)).Success, Is.True);

        var second = EntityUid.Invalid;
        await Server.WaitPost(() => second = MakeSecondCharacter(engineer.User, "Second Character", StationEngineer));

        var (success, message, _) = await Change(chief, second, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-employee", 0, true)));
    }

    [Test]
    [Description("A round pool is a multiple of X, the players who were there when the round started; X is never below 1, and giving and taking are counted apart.")]
    public async Task PoolsAndX()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var late = await MakeCrew(StationEngineer, lateJoin: true);

        await SetPoints(first.User, Engineering, 50);

        // X was fixed before any of them existed: it is the floor, 1. A head's pool is then +7 and -2.
        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(chief, out var rank), Is.True);
            Assert.That(Merits.XOf(rank), Is.EqualTo(1));
            Assert.That(Merits.PoolLimit(rank), Is.EqualTo(new StandingAllowance(7, 2)));
            Assert.That(Merits.PoolLimit(new MeritRank(MeritRankKind.Top, Captain, null)), Is.EqualTo(new StandingAllowance(4, 1)));
        });

        Assert.That((await Change(chief, first.Mind, Engineering, 5)).Success, Is.True);

        var (success, message, _) = await Change(chief, second.Mind, Engineering, 3);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pool", 2, true)));

        Assert.That((await Change(chief, second.Mind, Engineering, 2)).Success, Is.True);

        // Taking has its own pool.
        Assert.That((await Change(chief, first.Mind, Engineering, -2)).Success, Is.True);
        (success, message, _) = await Change(chief, first.Mind, Engineering, -1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pool", 0, false)));

        // X as the round start fixes it: the two engineers who were there; not the head, not the late joiner.
        await FixX();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(chief, out var rank), Is.True);
            Assert.That(Merits.XOf(rank), Is.EqualTo(2));
            Assert.That(Merits.PoolLimit(rank), Is.EqualTo(new StandingAllowance(14, 4)));

            // The station counts everyone who was there, the head included.
            var top = new MeritRank(MeritRankKind.Top, Captain, null);
            Assert.That(Merits.XOf(top), Is.EqualTo(3));
            Assert.That(Merits.PoolLimit(top), Is.EqualTo(new StandingAllowance(12, 3)));
        });

        // What was used stays used: 7 of 14.
        (success, message, _) = await Change(chief, late.Mind, Engineering, 8);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pool", 7, true)));
        Assert.That((await Change(chief, late.Mind, Engineering, 7)).Success, Is.True);
    }

    [Test]
    [Description("One author may give one player 15 and take 10 in 48 hours, across rounds; what is older does not count.")]
    public async Task PairLimitAcrossRounds()
    {
        await OpenIssuing();
        await WidePools();
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);

        await Seed(engineer.User, PlayerUser, 5, ageHours: 49, authorJob: Captain);
        await Seed(engineer.User, PlayerUser, 10, ageHours: 24, authorJob: Captain);
        await Seed(engineer.User, PlayerUser, -4, ageHours: 23, authorJob: Captain);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(11));

        var (success, message, _) = await Change(captain, engineer.Mind, Engineering, 6);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 5, true)));

        Assert.That((await Change(captain, engineer.Mind, Engineering, 5)).Success, Is.True);

        (success, message, _) = await Change(captain, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 0, true)));

        (success, message, _) = await Change(captain, engineer.Mind, Engineering, -7);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 6, false)));

        Assert.That((await Change(captain, engineer.Mind, Engineering, -6)).Success, Is.True);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(10));
    }

    [Test]
    [Description("Owner answer S18: a change an admin voided and one that was undone still count against their author's 48 hour limit for that person, for the amount asked.")]
    public async Task VoidedAndUndoneChangesStillCountForThePair()
    {
        await OpenIssuing();
        await WidePools();
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);

        var voided = await Seed(engineer.User, PlayerUser, 10, ageHours: 24, authorJob: Captain);
        var undone = await Seed(engineer.User, PlayerUser, -8, ageHours: 23, authorJob: Captain);

        Assert.That(await RunOnServer(() => Merits.AdminToggleVoided(voided.Id)), Is.True);
        var result = await RunOnServer(() => Manager.SetStatus(engineer.User, new[] { undone.Id }, StandingChangeStatus.Undone, StandingChangeStatus.Applied));
        Assert.That(result?.Changed, Has.Count.EqualTo(1));
        await RunTicksSync(2);

        Assert.That((await Rows(engineer.User)).Select(row => row.Status), Is.EquivalentTo(new[]
        {
            (int) StandingChangeStatus.Voided,
            (int) StandingChangeStatus.Undone,
        }));

        await Server.WaitAssertion(() =>
            Assert.That(Merits.PairUsed(PlayerUser, engineer.User), Is.EqualTo(new StandingAllowance(10, 8))));

        var (success, message, _) = await Change(captain, engineer.Mind, Engineering, 6);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 5, true)));

        (success, message, _) = await Change(captain, engineer.Mind, Engineering, -3);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 2, false)));
    }

    [Test]
    [Description("A counter stops at 230 and at 0. A change that is cut uses only what it moved; one that would move nothing is refused and stores nothing.")]
    public async Task CounterLimits()
    {
        await OpenIssuing();
        await WidePools();
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var empty = await MakeCrew(StationEngineer);

        await SetPoints(engineer.User, Engineering, 227);

        var (success, message, result) = await Change(captain, engineer.Mind, Engineering, 10);
        Assert.That(success, Is.True, message);

        var row = (await Rows(engineer.User)).First();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Applied, Is.EqualTo(3));
            Assert.That(result.Points, Is.EqualTo(230));
            Assert.That((row.Amount, row.Applied), Is.EqualTo((10, 3)));
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(230));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.EmployeeUsed(Captain, engineer.User), Is.EqualTo(new StandingAllowance(3, 0)), "Only what moved is used.");
            Assert.That(Merits.PoolUsed(Captain), Is.EqualTo(new StandingAllowance(3, 0)));
            Assert.That(Merits.PairUsed(PlayerUser, engineer.User), Is.EqualTo(new StandingAllowance(10, 0)),
                "The limit per author and player counts what was asked.");
        });

        var before = (await Rows(engineer.User)).Count;
        (success, message, _) = await Change(captain, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-at-max", ("department", DepartmentText(Engineering)), ("max", 230))));
        Assert.That(await Rows(engineer.User), Has.Count.EqualTo(before));

        (success, message, _) = await Change(captain, empty.Mind, Engineering, -1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-at-zero", ("department", DepartmentText(Engineering)), ("max", 230))));
        Assert.That(await Rows(empty.User), Is.Empty);

        await Server.WaitAssertion(() =>
            Assert.That(Merits.PoolUsed(Captain), Is.EqualTo(new StandingAllowance(3, 0)), "A refused change uses nothing."));
    }

    [Test]
    [Description("An amount of 0, an absurd amount and a reason that is too short are refused and write nothing.")]
    public async Task AmountAndReason()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var (success, message, _) = await Change(chief, engineer.Mind, Engineering, 0);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-amount")));

        (success, message, _) = await Change(chief, engineer.Mind, Engineering, MeritSystem.MaxRequestAmount + 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-amount")));

        (success, message, _) = await Change(chief, engineer.Mind, Engineering, int.MinValue);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-amount")));

        (success, message, _) = await Change(chief, engineer.Mind, Engineering, 1, " a \n ");
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-reason", ("min", MeritMath.MinReasonLength))));

        Assert.That(await Rows(engineer.User), Is.Empty);
    }

    [Test]
    [Description("The rank belongs to whoever held the job when the round started; of the late joiners only to the first into a seat that was empty.")]
    public async Task RankOfLateJoiners()
    {
        await OpenIssuing();
        var security = await PlayerAs(HeadOfSecurity);
        var lateSecurity = await MakeCrew(HeadOfSecurity, lateJoin: true);
        var firstChief = await MakeCrew(ChiefEngineer, lateJoin: true);
        var secondChief = await MakeCrew(ChiefEngineer, lateJoin: true);
        var engineer = await MakeCrew(StationEngineer);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(security, out _), Is.True);
            Assert.That(Merits.TryGetRank(lateSecurity.Mind, out _), Is.False, "The seat was taken at round start.");
            Assert.That(Merits.TryGetRank(firstChief.Mind, out var rank), Is.True, "The first late joiner into an empty seat holds the rank.");
            Assert.That(rank.Department?.Id, Is.EqualTo(Engineering));
            Assert.That(Merits.TryGetRank(secondChief.Mind, out _), Is.False);
        });

        Assert.That((await Change(firstChief.Mind, engineer.Mind, Engineering, 1)).Success, Is.True);

        var (success, message, _) = await Change(secondChief.Mind, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        // The other side of the setting: only those who were there at round start.
        await OverrideCVar(Side.Server, MeritCVars.RankLateJoin, "round_start");
        var lateQuartermaster = await MakeCrew(Quartermaster, lateJoin: true);
        await Server.WaitAssertion(() => Assert.That(Merits.TryGetRank(lateQuartermaster.Mind, out _), Is.False));
    }

    [Test]
    [Description("A change cut by 0 or the maximum uses the whole asked amount of the limit per author and player.")]
    public async Task PairLimitCountsAClampedChangeInFull()
    {
        await OpenIssuing();
        await WidePools();
        var captain = await PlayerAs(Captain);
        var high = await MakeCrew(StationEngineer);
        var low = await MakeCrew(StationEngineer);

        await SetPoints(high.User, Engineering, 227);
        await SetPoints(low.User, Engineering, 2);

        var (success, message, result) = await Change(captain, high.Mind, Engineering, 10);
        Assert.That(success, Is.True, message);
        Assert.That(result.Applied, Is.EqualTo(3));

        (success, message, result) = await Change(captain, low.Mind, Engineering, -8);
        Assert.That(success, Is.True, message);
        Assert.That(result.Applied, Is.EqualTo(-2));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.PairUsed(PlayerUser, high.User), Is.EqualTo(new StandingAllowance(10, 0)));
            Assert.That(Merits.PairUsed(PlayerUser, low.User), Is.EqualTo(new StandingAllowance(0, 8)));
        });

        // The limit per employee counts what moved (9 and 8 are left), so only the pair refuses these.
        (success, message, _) = await Change(captain, high.Mind, Engineering, 6);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 5, true)));

        (success, message, _) = await Change(captain, low.Mind, Engineering, -3);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 2, false)));
    }

    [Test]
    [Description("The limit per author and player keeps what was asked when a reversal recounts a later change to less.")]
    public async Task ReversalGivesNoneOfThePairLimitBack()
    {
        await OpenIssuing();
        await WidePools();
        await OverrideCVar(Side.Server, MeritCVars.StationEmployeeMinus, 100);
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);

        var earlier = await Seed(engineer.User, new NetUserId(Guid.NewGuid()), 5);
        var (success, message, _) = await Change(captain, engineer.Mind, Engineering, -5);
        Assert.That(success, Is.True, message);

        Assert.That(await RunOnServer(() => Merits.AdminToggleVoided(earlier.Id)), Is.True);
        await RunTicksSync(2);

        var later = (await Rows(engineer.User)).Single(row => row.AuthorUserId == PlayerUser.UserId);
        Assert.That((later.Amount, later.Applied), Is.EqualTo((-5, 0)), "The reversal recounts the later change.");
        await Server.WaitAssertion(() =>
            Assert.That(Merits.PairUsed(PlayerUser, engineer.User), Is.EqualTo(new StandingAllowance(0, 5))));

        (success, message, _) = await Change(captain, engineer.Mind, Engineering, -6);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pair", 5, false)));
    }

    [Test]
    [Description("Owner answers 5 and 6: at round end a change received while the character was an antagonist is undone, and so is a deduction an antagonist made; the awards an antagonist gave stand. The summary lists the awards.")]
    public async Task AntagonistUndoAtRoundEnd()
    {
        await OpenIssuing();
        await WidePools();
        var captain = await PlayerAs(Captain);
        var traitor = await MakeCrew(StationEngineer);
        var clean = await MakeCrew(StationEngineer);
        var traitorChief = await MakeCrew(ChiefEngineer);

        await SetPoints(clean.User, Engineering, 20);

        // Before the role: this one stays.
        Assert.That((await Change(captain, traitor.Mind, Engineering, 2)).Success, Is.True);

        await MakeAntagonist(traitor.Mind);
        await MakeAntagonist(traitorChief.Mind);

        Assert.That((await Change(captain, traitor.Mind, Engineering, 3)).Success, Is.True);
        Assert.That((await Change(captain, traitor.Mind, Engineering, -1)).Success, Is.True);
        Assert.That((await Change(captain, clean.Mind, Engineering, 1)).Success, Is.True);
        Assert.That((await Change(traitorChief.Mind, clean.Mind, Engineering, -2)).Success, Is.True);
        Assert.That((await Change(traitorChief.Mind, clean.Mind, Engineering, 4)).Success, Is.True);

        // Until the round ends everything counts.
        Assert.That(await Standing(traitor.User, Engineering), Is.EqualTo(4));
        Assert.That(await Standing(clean.User, Engineering), Is.EqualTo(23));

        var roundId = Ticker.RoundId;
        await EndRound();

        var text = string.Empty;
        await Server.WaitPost(() =>
        {
            var ev = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            text = ev.Text;
        });
        await RunTicksSync(2);

        var traitorRows = (await Rows(traitor.User)).OrderBy(row => row.Id).ToList();
        var cleanRows = (await Rows(clean.User)).Where(row => row.Kind != (int) StandingChangeKind.Admin).OrderBy(row => row.Id).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Merits.UndoneRound, Is.EqualTo(roundId));

            Assert.That(traitorRows.Select(row => row.Status), Is.EqualTo(new[]
            {
                (int) StandingChangeStatus.Applied,
                (int) StandingChangeStatus.Undone,
                (int) StandingChangeStatus.Undone,
            }));
            Assert.That(await Standing(traitor.User, Engineering), Is.EqualTo(2));
            Assert.That(await StoredStanding(traitor.User, Engineering), Is.EqualTo(2));

            Assert.That(cleanRows.Select(row => row.Status), Is.EqualTo(new[]
            {
                (int) StandingChangeStatus.Applied,
                (int) StandingChangeStatus.Undone,
                (int) StandingChangeStatus.Applied,
            }));
            Assert.That(await Standing(clean.User, Engineering), Is.EqualTo(25));

            Assert.That(text, Does.Contain("Points awarded this shift"));
            Assert.That(text, Does.Contain("Crew Member 1"));
            Assert.That(text, Does.Contain("(undone)"));
            Assert.That(text, Does.Not.Contain("-1"), "Deductions are never listed publicly.");
        }

        // What was undone still counts against its author's limit for that person.
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Merits.PairUsed(PlayerUser, traitor.User), Is.EqualTo(new StandingAllowance(5, 1)));
                Assert.That(Merits.PairUsed(traitorChief.User, clean.User), Is.EqualTo(new StandingAllowance(4, 2)));
            }
        });
    }

    [Test]
    [Description("The other sides of the two antagonist settings: 'whole_round' also undoes what was received before the role; 'off' and 'stand' undo nothing.")]
    public async Task AntagonistSettings()
    {
        await OpenIssuing();
        await WidePools();
        await OverrideCVar(Side.Server, MeritCVars.AntagUndo, "whole_round");
        await OverrideCVar(Side.Server, MeritCVars.AntagGiven, "all");

        var captain = await PlayerAs(Captain);
        var traitor = await MakeCrew(StationEngineer);
        var clean = await MakeCrew(StationEngineer);
        var traitorChief = await MakeCrew(ChiefEngineer);

        Assert.That((await Change(captain, traitor.Mind, Engineering, 2)).Success, Is.True);
        await MakeAntagonist(traitor.Mind);
        await MakeAntagonist(traitorChief.Mind);
        Assert.That((await Change(traitorChief.Mind, clean.Mind, Engineering, 4)).Success, Is.True);

        await Server.WaitPost(() => Merits.UndoForAntagonists());
        await RunTicksSync(2);

        Assert.That(await Standing(traitor.User, Engineering), Is.Zero, "Received before the role, undone under 'whole_round'.");
        Assert.That(await Standing(clean.User, Engineering), Is.Zero, "An antagonist's award, undone under 'all'.");
    }

    [TestCase("deductions", 13, StandingChangeStatus.Applied)]
    [TestCase("all", 11, StandingChangeStatus.Applied)]
    [TestCase("stand", 10, StandingChangeStatus.Overturned)]
    [Description("What an antagonist officer overturned is taken back at round end as their deductions are: an overturned award under 'deductions', an overturned deduction only under 'all'.")]
    public async Task AntagonistOverturnIsTakenBack(string setting, int expected, StandingChangeStatus awardStatus)
    {
        await OpenIssuing();
        await WidePools();
        await OverrideCVar(Side.Server, MeritCVars.AntagGiven, setting);

        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var ai = await MakeCrew(StationAi);
        var engineer = await MakeCrew(StationEngineer);

        await SetPoints(engineer.User, Engineering, 10);
        var (_, _, award) = await Change(captain, engineer.Mind, Engineering, 3);
        var (_, _, deduction) = await Change(captain, engineer.Mind, Engineering, -2);

        await MakeAntagonist(personnel.Mind);
        await MakeAntagonist(ai.Mind);
        Assert.That((await Overturn(personnel.Mind, award.Id, investigated: true)).Success, Is.True);
        Assert.That((await Overturn(ai.Mind, deduction.Id, investigated: true)).Success, Is.True);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(10));

        await EndRound();
        await Server.WaitPost(() =>
        {
            var ev = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        });
        await RunTicksSync(5);

        var rows = await Rows(engineer.User);
        var overturns = rows.Where(row => row.Kind == (int) StandingChangeKind.Overturn).ToList();
        var ofAward = overturns.Single(row => row.RelatedId == award.Id);
        var ofDeduction = overturns.Single(row => row.RelatedId == deduction.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(expected));
            Assert.That(await StoredStanding(engineer.User, Engineering), Is.EqualTo(expected));
            Assert.That(rows.Single(row => row.Id == award.Id).Status, Is.EqualTo((int) awardStatus));
            Assert.That(ofAward.Status, Is.EqualTo((int) (setting == "stand"
                ? StandingChangeStatus.Applied
                : StandingChangeStatus.Undone)));
            Assert.That(ofDeduction.Status, Is.EqualTo((int) (setting == "all"
                ? StandingChangeStatus.Undone
                : StandingChangeStatus.Applied)));
            Assert.That(overturns.Select(row => row.AuthorAntag && row.Status == (int) StandingChangeStatus.Applied),
                Is.All.False, "A judged overturn keeps no mark.");
        }
    }

    [Test]
    [Description("A restore that could not be stored at round end keeps its mark through the clean-up, and the next round start takes the overturn back.")]
    public async Task FailedRestoreIsTriedAgain()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AntagGiven, "deductions");

        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);

        var (_, _, award) = await Change(captain, engineer.Mind, Engineering, 3);
        await MakeAntagonist(personnel.Mind);
        Assert.That((await Overturn(personnel.Mind, award.Id, investigated: true)).Success, Is.True);

        // The refused writes are logged as errors, which is expected here and nowhere else.
        bool Refused(string sawmill, Serilog.Events.LogEvent log) =>
            log.RenderMessage().Contains("test: the database is away");

        Pair.ServerLogHandler.JudgeLog += Refused;
        try
        {
            await Server.WaitPost(() => Manager.BeforeStatusForTest = _ => throw new InvalidOperationException("test: the database is away"));

            // The round end, then the clean-up, which goes over the same overturns again.
            await Server.WaitPost(() => Merits.UndoForAntagonists());
            await RunTicksSync(5);
            await Server.WaitPost(() => Merits.UndoForAntagonists());
            await RunTicksSync(5);
        }
        finally
        {
            await Server.WaitPost(() => Manager.BeforeStatusForTest = null);
            Pair.ServerLogHandler.JudgeLog -= Refused;
        }

        var overturn = (await Rows(engineer.User)).Single(row => row.Kind == (int) StandingChangeKind.Overturn);
        Assert.That((overturn.AuthorAntag, overturn.Status), Is.EqualTo((true, (int) StandingChangeStatus.Applied)),
            "The restore is still owed.");

        await RunOnServer(() => Merits.RoundStartHousekeeping(overturn.RoundId + 1));
        await RunTicksSync(5);

        var rows = (await Rows(engineer.User)).ToDictionary(row => row.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows[award.Id].Status, Is.EqualTo((int) StandingChangeStatus.Applied));
            Assert.That(rows[overturn.Id].Status, Is.EqualTo((int) StandingChangeStatus.Undone));
            Assert.That(await StoredStanding(engineer.User, Engineering), Is.EqualTo(3));
        }
    }

    [Test]
    [Description("With both antagonist settings off nothing is undone.")]
    public async Task AntagonistUndoSwitchedOff()
    {
        await OpenIssuing();
        await WidePools();
        await OverrideCVar(Side.Server, MeritCVars.AntagUndo, "off");
        await OverrideCVar(Side.Server, MeritCVars.AntagGiven, "stand");

        var captain = await PlayerAs(Captain);
        var traitor = await MakeCrew(StationEngineer);
        var clean = await MakeCrew(StationEngineer);
        var traitorChief = await MakeCrew(ChiefEngineer);

        await SetPoints(clean.User, Engineering, 10);
        await MakeAntagonist(traitor.Mind);
        await MakeAntagonist(traitorChief.Mind);

        Assert.That((await Change(captain, traitor.Mind, Engineering, 2)).Success, Is.True);
        Assert.That((await Change(traitorChief.Mind, clean.Mind, Engineering, -2)).Success, Is.True);

        await Server.WaitPost(() => Merits.UndoForAntagonists());
        await RunTicksSync(2);

        Assert.That(await Standing(traitor.User, Engineering), Is.EqualTo(2));
        Assert.That(await Standing(clean.User, Engineering), Is.EqualTo(8));
    }

    [Test]
    [Description("A station AI whose laws were changed is not treated as an antagonist.")]
    public async Task LawChangedAiIsNotUndone()
    {
        await OpenIssuing();
        await WidePools();
        var captain = await PlayerAs(Captain);
        var ai = await MakeCrew(StationAi);
        var engineer = await MakeCrew(StationEngineer);

        await SetPoints(engineer.User, Engineering, 10);

        await Server.WaitPost(() =>
        {
            // The call the law system makes when laws are changed.
            Roles.MindAddRole(ai.Mind, SubvertedRole, silent: true);
        });
        await RunTicksSync(2);

        Assert.That((await Change(captain, ai.Mind, Silicon, 3)).Success, Is.True);
        Assert.That((await Change(ai.Mind, engineer.Mind, Engineering, -1)).Success, Is.True);

        await Server.WaitPost(() => Merits.UndoForAntagonists());
        await RunTicksSync(2);

        Assert.That(await Standing(ai.User, Silicon), Is.EqualTo(3));
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(9));
    }

    [Test]
    [Description("What a crashed round left to undo is undone at the next round start of the same server.")]
    public async Task CrashLeftoversAreUndone()
    {
        await OpenIssuing();
        var crashedRound = Ticker.RoundId;

        // As a crash would leave them: rows that still count although they carry a mark.
        var received = await Seed(PlayerUser, null, 5, Engineering, roundId: crashedRound, antag: true);
        var unmarked = await Seed(PlayerUser, null, 3, Medical, roundId: crashedRound);
        await Seed(PlayerUser, null, 4, Security, ageHours: 30, roundId: crashedRound);
        var taken = await Seed(PlayerUser, null, -2, Security, roundId: crashedRound, authorAntag: true);
        var given = await Seed(PlayerUser, null, 1, Cargo, roundId: crashedRound, authorAntag: true);
        var later = await Seed(PlayerUser, null, 6, Science, roundId: crashedRound + 100000, antag: true);

        Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(5));
        Assert.That(await Standing(PlayerUser, Security), Is.EqualTo(2));

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(30);

        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(Ticker.RoundId, Is.GreaterThan(crashedRound));

        var rows = (await Rows(PlayerUser)).ToDictionary(row => row.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows[received.Id].Status, Is.EqualTo((int) StandingChangeStatus.Undone));
            Assert.That(rows[unmarked.Id].Status, Is.EqualTo((int) StandingChangeStatus.Applied));
            Assert.That(rows[taken.Id].Status, Is.EqualTo((int) StandingChangeStatus.Undone));
            Assert.That(rows[given.Id].Status, Is.EqualTo((int) StandingChangeStatus.Applied), "An antagonist's award stands.");
            Assert.That(rows[later.Id].Status, Is.EqualTo((int) StandingChangeStatus.Applied),
                "A row of a round this server never had must be left alone.");
            Assert.That(await Standing(PlayerUser, Engineering), Is.Zero);
            Assert.That(await Standing(PlayerUser, Medical), Is.EqualTo(3));
            Assert.That(await Standing(PlayerUser, Security), Is.EqualTo(4));
            Assert.That(await Standing(PlayerUser, Cargo), Is.EqualTo(1));
            Assert.That(await Standing(PlayerUser, Science), Is.EqualTo(6));

            // A row that was judged and left standing loses its mark: the mark means "an undo is still
            // owed", so no later round start reads the row again or judges it by other settings.
            Assert.That(rows[given.Id].AuthorAntag, Is.False);
            Assert.That(rows[later.Id].Antag, Is.True, "A row that was not judged keeps its mark.");
        }

        // The other side of the setting, switched on afterwards: the award that stood is not judged again.
        await OverrideCVar(Side.Server, MeritCVars.AntagGiven, "all");
        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(30);
        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

        rows = (await Rows(PlayerUser)).ToDictionary(row => row.Id);
        Assert.That(rows[given.Id].Status, Is.EqualTo((int) StandingChangeStatus.Applied),
            "A changed setting undid an award of a round that was settled long ago.");
        Assert.That(await Standing(PlayerUser, Cargo), Is.EqualTo(1));
    }

    [Test]
    [Description("A change that is still being written when the round is cleaned up counts for nothing in the next round: not against the seat's pool, not against the employee's limit, and not in the next round's summary.")]
    public async Task ChangeInFlightAtCleanupDoesNotReachTheNextRound()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var gate = new TaskCompletionSource();
        var reached = new TaskCompletionSource();
        MeritChangeAttempt attempt = null!;

        try
        {
            await Server.WaitPost(() =>
            {
                Manager.BeforeStoreForTest = _ =>
                {
                    reached.TrySetResult();
                    return gate.Task;
                };
                attempt = Merits.TryChange(chief, engineer.Mind, Engineering, 3, Reason);
            });

            Assert.That(attempt.Accepted, Is.True, attempt.Message);
            for (var i = 0; i < 100 && !reached.Task.IsCompleted; i++)
            {
                await RunTicksSync(2);
            }

            Assert.That(reached.Task.IsCompleted, Is.True, "The change never reached the database.");

            // The clean-up of a round restart, while the write is waiting on the database. The lobby that
            // follows still carries the old round's number.
            var seat = default(ProtoId<JobPrototype>);
            await Server.WaitPost(() =>
            {
                Assert.That(Merits.TryGetRank(chief, out var rank), Is.True);
                seat = rank.Seat;
                SEntMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
            });

            // The write goes on on the server's own thread, so the server has to keep running for it.
            await Server.WaitPost(() =>
            {
                Manager.BeforeStoreForTest = null;
                gate.TrySetResult();
            });

            for (var i = 0; i < 200 && !attempt.Done.IsCompleted; i++)
            {
                await RunTicksSync(2);
            }

            Assert.That(attempt.Done.IsCompleted, Is.True, "The change was never finished.");
            var result = await attempt.Done;
            await RunTicksSync(5);

            Assert.That(result.Stored, Is.True, "The change itself is kept: it was accepted and written.");
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(3));

            await Server.WaitAssertion(() =>
            {
                Assert.That(Merits.PoolUsed(seat), Is.EqualTo(new StandingAllowance(0, 0)),
                    "A change of the round that was cleaned up used the pool of the next one.");
                Assert.That(Merits.EmployeeUsed(seat, engineer.User), Is.EqualTo(new StandingAllowance(0, 0)));
                Assert.That(Merits.RoundRowCount, Is.Zero, "The row is listed among the changes of the next round.");
            });
        }
        finally
        {
            gate.TrySetResult();
            await Server.WaitPost(() => Manager.BeforeStoreForTest = null);
        }
    }

    [Test]
    [Description("Owner answer 15: nothing caps what one account gains in a round, but the admins are told once when it reaches 25.")]
    public async Task GainAlertAtTwentyFive()
    {
        await OpenIssuing();
        await WidePools();
        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        Assert.That((await Change(captain, engineer.Mind, Engineering, 12)).Success, Is.True);
        Assert.That((await Change(personnel.Mind, engineer.Mind, Engineering, 12)).Success, Is.True);

        await Server.WaitAssertion(() =>
            Assert.That(Merits.AlertsThisRound.Count(alert => alert.Contains("has gained")), Is.Zero, "24 is below the threshold."));

        Assert.That((await Change(chief.Mind, engineer.Mind, Engineering, 1)).Success, Is.True);
        Assert.That((await Change(chief.Mind, engineer.Mind, Engineering, 5)).Success, Is.True, "Nothing is refused.");

        await Server.WaitAssertion(() =>
        {
            var alerts = Merits.AlertsThisRound.Where(alert => alert.Contains("has gained")).ToList();
            Assert.That(alerts, Has.Count.EqualTo(1), "The alert is raised once.");
            Assert.That(alerts[0], Does.Contain("25"));
        });

        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(30));
    }

    [Test]
    [Description("An author whose record is not in memory has no history for the limit per pair, so their change is refused.")]
    public async Task AuthorWithoutRecordCannotChange()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Server.WaitPost(() => Manager.UnloadForTest(PlayerUser));

        var (success, message, _) = await Change(chief, engineer.Mind, Engineering, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-storage")));
            Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
        }
    }

    [Test]
    [Description("The old safeguards are off as shipped and still work when a server switches them on.")]
    public async Task SafeguardsBehindSettings()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        Assert.That((await Change(chief, engineer.Mind, Engineering, 1)).Success, Is.True, "As shipped nothing waits.");

        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);

        var (success, message, _) = await Change(chief, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-round", ("minutes", 10))));

        await AgeRound(TimeSpan.FromMinutes(11));
        Assert.That((await Change(chief, engineer.Mind, Engineering, 1)).Success, Is.True);

        await OverrideCVar(Side.Server, MeritCVars.MinCrew, 50);
        (success, message, _) = await Change(chief, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-crew")));
    }

    [Test]
    [Description("A dead crew member who entered a ghost role can still be given points for their crew character.")]
    public async Task GhostRoleReceiver()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Server.WaitAssertion(() =>
        {
            // The player moves on to a new mind; the game detaches the account from the crew mind.
            Minds.CreateMind(engineer.User, "Ghost Role");
            Assert.That(SEntMan.GetComponent<MindComponent>(engineer.Mind).UserId, Is.Null);

            var roster = Merits.BuildRoster(chief);
            Assert.That(roster, Has.Count.EqualTo(1), "The crew mind must stay in the roster.");
        });

        var (success, message, _) = await Change(chief, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(engineer.User)).Single().ReceiverUserId, Is.EqualTo(engineer.User.UserId));
    }

    [Test]
    [Description("A head who was turned into a cyborg neither changes points nor receives them; the station AI is not affected.")]
    public async Task BorgedHeadHasNoRank()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var borged = await MakeCrew(StationEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var ai = await MakeCrew(StationAi);

        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates;

            foreach (var mind in new[] { chief.Mind, borged.Mind, ai.Mind })
            {
                var chassis = SSpawnAtPosition(BorgChassis, coordinates);
                Assert.That(SEntMan.HasComponent<BorgChassisComponent>(chassis));
                Minds.TransferTo(mind, chassis);
                Assert.That(SEntMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(chassis));
            }

            var roster = Merits.BuildRoster(captain);
            Assert.That(roster.Select(entry => entry.JobId), Is.EquivalentTo(new[] { StationEngineer, StationAi }),
                "Of the crew jobs only the engineer who still has their own body may be offered.");
        });

        var (success, message, _) = await Change(chief.Mind, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-giver")));

        (success, message, _) = await Change(captain, borged.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));

        // The AI job spawns as its own entity, so the body rule does not apply to it.
        (success, message, _) = await Change(ai.Mind, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("A receiver who has disconnected can still be given points; they are stored against the account.")]
    public async Task OfflineReceiver()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Server.RemoveDummySession(engineer.Session);
        await RunTicksSync(5);

        var (success, message, result) = await Change(chief, engineer.Mind, Engineering, 2);
        Assert.That(success, Is.True, message);
        Assert.That(result.Points, Is.EqualTo(2));

        var row = (await Rows(engineer.User)).Single();
        Assert.That(row.ReceiverUserId, Is.EqualTo(engineer.User.UserId));
        Assert.That(await StoredStanding(engineer.User, Engineering), Is.EqualTo(2));

        // At 0 a deduction for an account whose points are not in memory is refused by the database.
        var other = await MakeCrew(StationEngineer);
        await Server.RemoveDummySession(other.Session);
        await RunTicksSync(5);
        await Server.WaitPost(() => Manager.ForgetOffline());

        (success, message, _) = await Change(chief, other.Mind, Engineering, -1);
        Assert.That(success, Is.False);
        Assert.That(await Rows(other.User), Is.Empty);
        await Server.WaitAssertion(() =>
            Assert.That(Merits.PoolUsed(ChiefEngineer), Is.EqualTo(new StandingAllowance(2, 0)), "A refused change uses nothing."));
    }

    [Test]
    [Description("A change for an account without a player row is not stored and uses nothing.")]
    public async Task NoPlayerRow()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);

        // Every session of the test server gets a player row, so the account without one is made by hand:
        // a crew mind whose first owner is an account the database has never seen.
        var stranger = new NetUserId(Guid.NewGuid());
        var guest = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            guest = MakeLooseMind("Stranger", StationEngineer);
            var mind = SEntMan.GetComponent<MindComponent>(guest);
            typeof(MindComponent).GetProperty(nameof(MindComponent.OriginalOwnerUserId))!.SetValue(mind, stranger);

            Assert.That(Merits.TryGetReceiver(guest, out var account, out _), Is.True);
            Assert.That(account, Is.EqualTo(stranger));
        });

        // Accepted by the rules, refused by storage.
        var (success, message, result) = await Change(chief, guest, Engineering, 7);
        Assert.That(success, Is.False);
        Assert.That(result.Stored, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-storage")));
        Assert.That(await Rows(stranger), Is.Empty);

        // Nothing of it is left in the round's numbers.
        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.PoolUsed(ChiefEngineer), Is.EqualTo(new StandingAllowance(0, 0)));
            Assert.That(Merits.EmployeeUsed(ChiefEngineer, stranger), Is.EqualTo(new StandingAllowance(0, 0)));

            var stats = Merits.GetRoundStats();
            Assert.That((stats.Entries, stats.Given, stats.Taken), Is.EqualTo((0, 0, 0)));
        });

        // The storage itself says no without logging a fault.
        var stored = await RunOnServer(() => Manager.Apply(new StandingChange
        {
            ReceiverUserId = Guid.NewGuid(),
            Department = Engineering,
            Amount = 1,
            Kind = (int) StandingChangeKind.Admin,
            Status = (int) StandingChangeStatus.Applied,
            Reason = "test",
            IssuedAt = DateTime.UtcNow,
        }));
        Assert.That(stored, Is.Null);
    }

    [Test]
    [Description("A change that could not be stored uses up nothing: the allowance is there for the next one.")]
    public async Task FailedStoreReleasesTheAllowance()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        try
        {
            await Server.WaitPost(() => Manager.BeforeStoreForTest = _ => throw new InvalidOperationException("test: the database is away"));

            var (success, message, result) = await Change(chief, engineer.Mind, Engineering, 7);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(success, Is.False);
                Assert.That(result.Stored, Is.False);
                Assert.That(message, Is.EqualTo(Text("merits-issue-fail-storage")));
                Assert.That(await Rows(engineer.User), Is.Empty);
                Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
            }
        }
        finally
        {
            await Server.WaitPost(() => Manager.BeforeStoreForTest = null);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(chief, out var rank), Is.True);
            Assert.That(Merits.PoolUsed(rank.Seat), Is.EqualTo(new StandingAllowance(0, 0)));
            Assert.That(Merits.EmployeeUsed(rank.Seat, engineer.User), Is.EqualTo(new StandingAllowance(0, 0)));
        });

        // The whole pool of the round is still there.
        var again = await Change(chief, engineer.Mind, Engineering, 7);
        Assert.That(again.Success, Is.True, again.Message);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(7));
    }

    [Test]
    [Description("The round's pool belongs to the seat: two people who hold the same job from round start share one pool.")]
    public async Task TwoHoldersOfOneSeatShareItsPool()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var other = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(chief, out var mine), Is.True);
            Assert.That(Merits.TryGetRank(other.Mind, out var theirs), Is.True);
            Assert.That(theirs.Seat, Is.EqualTo(mine.Seat));
        });

        Assert.That((await Change(chief, engineer.Mind, Engineering, 5)).Success, Is.True);

        // Two of the seat's seven are left, whoever of the two asks, and for whomever.
        var (success, message, _) = await Change(other.Mind, second.Mind, Engineering, 3);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pool", 2, true)));

        Assert.That((await Change(other.Mind, second.Mind, Engineering, 2)).Success, Is.True);

        (success, message, _) = await Change(chief, second.Mind, Engineering, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-pool", 0, true)));
    }

    [Test]
    [Description("Who can receive follows the departments a job belongs to: a Blueshield Officer earns Command points, a Radio Host belongs to no department that has points and earns nothing.")]
    public async Task ReceiversFollowTheDepartments()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var blueshield = await MakeCrew("BlueshieldOfficer");
        var host = await MakeCrew("RadioHost");

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetReceiver(blueshield.Mind, out _, out var departments), Is.True);
            Assert.That(departments.Select(department => department.Id), Is.EqualTo(new[] { Command }));
            Assert.That(Merits.TryGetReceiver(host.Mind, out _, out _), Is.False);
        });

        var given = await Change(captain, blueshield.Mind, Command, 2);
        Assert.That(given.Success, Is.True, given.Message);
        Assert.That(await Standing(blueshield.User, Command), Is.EqualTo(2));

        var (success, message, _) = await Change(captain, host.Mind, Service, 1);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));
        Assert.That(await Rows(host.User), Is.Empty);
    }
}
