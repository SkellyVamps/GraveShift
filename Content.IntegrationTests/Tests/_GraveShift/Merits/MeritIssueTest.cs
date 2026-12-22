// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Shared setup of the service record tests: a running round on the test station with the test client
/// spawned in it, and helpers to make more crew.
/// </summary>
public abstract class MeritGameTest : GameTest
{
    // Fresh: a returned pair keeps its database, and these tests count rows and qualifying accounts.
    // Destructive: a fresh pair that went back to the pool would stay alive for the rest of the test run
    // (memory), and its database with service record rows would reach other tests.
    public override PoolSettings PoolSettings => new()
    {
        Fresh = true,
        Destructive = true,
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        Map = PoolManager.TestStation,
    };

    /// <summary>
    /// A killed pair is only garbage, and the runtime is in no hurry to collect it: measured, the test host
    /// grew by about 0.3 GB per test until the machine ran short. Collecting after each return keeps it flat.
    /// </summary>
    public override async Task DoTeardown()
    {
        await base.DoTeardown();
        GC.Collect();
    }

    protected const string Engineering = "Engineering";
    protected const string Medical = "Medical";
    protected const string Security = "Security";
    protected const string Cargo = "Cargo";
    protected const string Science = "Science";

    protected const string Captain = "Captain";
    protected const string HeadOfPersonnel = "HeadOfPersonnel";
    protected const string ChiefEngineer = "ChiefEngineer";
    protected const string HeadOfSecurity = "HeadOfSecurity";
    protected const string StationEngineer = "StationEngineer";
    protected const string MedicalDoctor = "MedicalDoctor";
    protected const string Passenger = "Passenger";
    protected const string Warden = "Warden";
    protected const string StationAi = "StationAi";

    protected const string Teamwork = "Teamwork";
    protected const string Negligence = "Negligence";

    protected static readonly EntProtoId Human = "MobHuman";
    protected static readonly EntProtoId TraitorRole = "MindRoleTraitor";
    protected static readonly EntProtoId SubvertedRole = "MindRoleSubvertedSilicon";

    [SidedDependency(Side.Server)] protected MeritSystem Merits = default!;
    [SidedDependency(Side.Server)] protected MeritGateSystem Gate = default!;
    [SidedDependency(Side.Server)] protected MeritManager Manager = default!;
    [SidedDependency(Side.Server)] protected ServerGameTicker Ticker = default!;
    [SidedDependency(Side.Server)] protected SharedMindSystem Minds = default!;
    [SidedDependency(Side.Server)] protected SharedRoleSystem Roles = default!;
    [SidedDependency(Side.Server)] protected IServerDbManager Db = default!;
    [SidedDependency(Side.Server)] protected ILocalizationManager SLoc = default!;

    private int _crewMade;

    /// <summary>
    /// The account of the test client.
    /// </summary>
    protected NetUserId PlayerUser => ServerSession!.UserId;

    /// <summary>
    /// Runs an asynchronous server call on the server thread. The test database is synchronous, so the call
    /// has finished when this returns.
    /// </summary>
    protected async Task RunOnServer(Func<Task> call)
    {
        Task task = null!;
        await Server.WaitPost(() => task = call());
        await task;
    }

    protected async Task<T> RunOnServer<T>(Func<Task<T>> call)
    {
        Task<T> task = null!;
        await Server.WaitPost(() => task = call());
        return await task;
    }

    /// <summary>
    /// Lets entries be recorded in a round that has just started on a nearly empty station.
    /// </summary>
    protected async Task OpenIssuing()
    {
        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 0);
        await OverrideCVar(Side.Server, MeritCVars.MinCrew, 0);

        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound), "The service record tests need a running round.");
    }

    /// <summary>
    /// The mind of the test client. Must run on the server thread.
    /// </summary>
    protected EntityUid PlayerMind()
    {
        var mind = ServerSession!.GetMind();
        Assert.That(mind, Is.Not.Null, "The test client has no mind.");
        return mind!.Value;
    }

    /// <summary>
    /// Gives a mind a job, replacing the one it has. The mind must already own a body.
    /// Must run on the server thread.
    /// </summary>
    protected void SetJob(EntityUid mindId, string job)
    {
        Roles.MindAddJobRole(mindId, jobPrototype: job);
    }

    /// <summary>
    /// Turns the test client into a member of the crew with this job and returns its mind.
    /// </summary>
    protected async Task<EntityUid> PlayerAs(string job)
    {
        var mind = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            mind = PlayerMind();
            SetJob(mind, job);
        });

        return mind;
    }

    /// <summary>
    /// Adds a connected player and gives the character the game spawns for them this job.
    /// </summary>
    /// <remarks>
    /// With the lobby switched off the game spawns a dummy session into the running round by itself, with a
    /// body, a PDA and a mind. The guest login of a test session gets a player row like a real account.
    /// </remarks>
    protected async Task<(ICommonSession Session, EntityUid Mind, NetUserId User)> MakeCrew(string job)
    {
        var session = await Server.AddDummySession();
        await RunTicksSync(5);

        var mindId = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var spawned = session.GetMind();
            Assert.That(spawned, Is.Not.Null, "The game did not spawn the new player.");
            mindId = spawned!.Value;

            var mind = SEntMan.GetComponent<MindComponent>(mindId);
            Assert.That(mind.UserId, Is.EqualTo(session.UserId));
            Assert.That(mind.OwnedEntity, Is.Not.Null, "The new player has no body.");

            mind.CharacterName = $"Crew Member {++_crewMade}";
            SetJob(mindId, job);
        });

        await RunTicksSync(2);
        return (session, mindId, session.UserId);
    }

    /// <summary>
    /// Adds a mind with a body and no account behind it that the game knows, optionally with a job.
    /// Must run on the server thread.
    /// </summary>
    protected EntityUid MakeLooseMind(string name, string job = null)
    {
        var coordinates = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates;
        var mob = SSpawnAtPosition(Human, coordinates);
        var mind = Minds.CreateMind(null, name);
        Minds.TransferTo(mind, mob, mind: mind.Comp);

        if (job != null)
            SetJob(mind, job);

        return mind.Owner;
    }

    /// <summary>
    /// Tries to record an entry and returns whether it was accepted and the answer for the giver.
    /// </summary>
    protected async Task<(bool Success, string Message)> Issue(
        EntityUid giver,
        EntityUid receiver,
        bool demerit = false,
        string reason = null,
        string note = null)
    {
        reason ??= demerit ? Negligence : Teamwork;

        var success = false;
        var message = string.Empty;
        await Server.WaitPost(() => success = Merits.TryIssue(giver, receiver, demerit, reason, note, out message));
        await RunTicksSync(2);
        return (success, message);
    }

    /// <summary>
    /// The rows an account has in the database, newest first.
    /// </summary>
    protected Task<List<MeritEntry>> Rows(NetUserId user)
    {
        return RunOnServer(() => Db.GetMeritEntriesAsync(user));
    }

    protected async Task<int> Standing(NetUserId user, string department)
    {
        var standing = 0;
        await Server.WaitPost(() => standing = Manager.GetStanding(user).GetValueOrDefault(department));
        return standing;
    }

    protected async Task Settle()
    {
        await Server.WaitPost(() => Merits.Settle());
        await RunTicksSync(2);
    }

    protected Task<bool> Grant(NetUserId user, string department, int amount)
    {
        return RunOnServer(() => Merits.AdminGrant(user, department, amount, "Test Admin", "test"));
    }

    /// <summary>
    /// Stores a row dated in the past, as if recorded in an earlier round, through the manager so that the
    /// loaded caches see it.
    /// </summary>
    protected async Task<MeritEntry> Seed(
        NetUserId receiver,
        NetUserId? giver,
        int amount,
        string department = Engineering,
        MeritEntryStatus status = MeritEntryStatus.Filed,
        double ageDays = 1,
        int roundId = 0)
    {
        var row = new MeritEntry
        {
            ReceiverUserId = receiver.UserId,
            GiverUserId = giver?.UserId,
            Department = department,
            Amount = amount,
            Kind = (int) MeritEntryKind.Award,
            Status = (int) status,
            ReasonId = amount < 0 ? Negligence : Teamwork,
            RoundId = roundId,
            IssuedAt = DateTime.UtcNow - TimeSpan.FromDays(ageDays),
        };

        var id = await RunOnServer(() => Manager.AddEntry(row));
        Assert.That(id, Is.Not.Null, "The seeded row was not stored.");
        return row;
    }

    protected string Text(string key)
    {
        return SLoc.GetString(key);
    }
}

[TestOf(typeof(MeritSystem))]
public sealed class MeritIssueTest : MeritGameTest
{
    private static readonly EntProtoId BorgChassis = "BorgChassisGeneric";

    [Test]
    [Description("A department head records a merit for a member of their department; it is pending until the round ends.")]
    public async Task HeadIssuesInsideDepartment()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var (success, message) = await Issue(giver, engineer.Mind, note: "  kept the engine running  ");
        Assert.That(success, Is.True, message);

        var rows = await Rows(engineer.User);
        Assert.That(rows, Has.Count.EqualTo(1));
        var row = rows[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Department, Is.EqualTo(Engineering));
            Assert.That(row.Amount, Is.EqualTo(1));
            Assert.That(row.Kind, Is.EqualTo((int) MeritEntryKind.Award));
            Assert.That(row.Status, Is.EqualTo((int) MeritEntryStatus.Pending));
            Assert.That(row.RoundId, Is.EqualTo(Ticker.RoundId));
            Assert.That(row.GiverUserId, Is.EqualTo(PlayerUser.UserId));
            Assert.That(row.GiverJob, Is.EqualTo(ChiefEngineer));
            Assert.That(row.ReasonId, Is.EqualTo(Teamwork));
            Assert.That(row.Note, Is.EqualTo("kept the engine running"));
            Assert.That(row.ReceiverName, Does.StartWith("Crew Member"));
            Assert.That(await Standing(engineer.User, Engineering), Is.Zero, "A pending entry must not count.");
        }
    }

    [Test]
    public async Task HeadCannotIssueOutsideDepartment()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var doctor = await MakeCrew(MedicalDoctor);

        var (success, message) = await Issue(giver, doctor.Mind);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));
            Assert.That(await Rows(doctor.User), Is.Empty);
        }
    }

    [Test]
    public async Task StationWideIssuesAnywhere()
    {
        await OpenIssuing();
        var giver = await PlayerAs(Captain);
        var doctor = await MakeCrew(MedicalDoctor);

        var (success, message) = await Issue(giver, doctor.Mind);
        Assert.That(success, Is.True, message);

        var rows = await Rows(doctor.User);
        Assert.That(rows, Has.Count.EqualTo(1));
        Assert.That(rows[0].Department, Is.EqualTo(Medical));
    }

    [Test]
    [Description("A department head receives entries only from a station-wide authority.")]
    public async Task HeadOnlyFromStationWide()
    {
        await OpenIssuing();
        var receiver = await MakeCrew(HeadOfSecurity);
        var otherHead = await MakeCrew(HeadOfSecurity);
        var captain = await PlayerAs(Captain);

        var (success, message) = await Issue(otherHead.Mind, receiver.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        await Server.WaitAssertion(() =>
        {
            var roster = Merits.BuildRoster(otherHead.Mind);
            Assert.That(roster, Is.Empty, "A head must not be offered another head.");

            var captainRoster = Merits.BuildRoster(captain);
            Assert.That(captainRoster, Has.Count.EqualTo(2));
            Assert.That(captainRoster.Select(entry => entry.Department), Is.All.EqualTo(Security));
        });

        (success, message) = await Issue(captain, receiver.Mind);
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(receiver.User)).Single().Department, Is.EqualTo(Security));
    }

    [Test]
    public async Task NoAuthorityNoSelfNoJoblessTarget()
    {
        await OpenIssuing();
        var engineer = await MakeCrew(StationEngineer);

        // No authority.
        var giver = await PlayerAs(Passenger);
        var (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        // Not for yourself. The Head of Personnel is station-wide, so only the self rule can refuse this.
        giver = await PlayerAs(HeadOfPersonnel);
        (success, message) = await Issue(giver, giver);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));

        // A mind without a job.
        var jobless = EntityUid.Invalid;
        await Server.WaitPost(() => jobless = MakeLooseMind("Nobody"));

        (success, message) = await Issue(giver, jobless);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));

        // The Captain has no department and cannot receive.
        var captain = await MakeCrew(Captain);
        (success, message) = await Issue(giver, captain.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));

        Assert.That(await Rows(captain.User), Is.Empty);
        Assert.That(await Rows(PlayerUser), Is.Empty);
    }

    [Test]
    [Description("A head has three merits and two demerits per round and one entry per receiver.")]
    public async Task BudgetAndRepeat()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);

        var engineers = new List<(ICommonSession Session, EntityUid Mind, NetUserId User)>();
        for (var i = 0; i < 6; i++)
        {
            engineers.Add(await MakeCrew(StationEngineer));
        }

        for (var i = 0; i < 3; i++)
        {
            var (ok, why) = await Issue(giver, engineers[i].Mind);
            Assert.That(ok, Is.True, why);
        }

        var (success, message) = await Issue(giver, engineers[3].Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-budget")));

        // The demerit budget is separate, but one entry per receiver per round.
        (success, message) = await Issue(giver, engineers[0].Mind, demerit: true);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-repeat")));

        (success, message) = await Issue(giver, engineers[3].Mind, demerit: true);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(giver, engineers[4].Mind, demerit: true);
        Assert.That(success, Is.True, message);

        (success, message) = await Issue(giver, engineers[5].Mind, demerit: true);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-budget")));

        Assert.That((await Rows(engineers[3].User)).Single().Amount, Is.EqualTo(-1));
        Assert.That(await Rows(engineers[5].User), Is.Empty);
    }

    [Test]
    public async Task ReceiverCap()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.ReceiverRoundCap, 2);

        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);
        var hop = await MakeCrew(HeadOfPersonnel);
        var chief = await MakeCrew(ChiefEngineer);

        var (success, message) = await Issue(captain.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(hop.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-cap")));

        // Demerits have their own cap.
        (success, message) = await Issue(chief.Mind, engineer.Mind, demerit: true);
        Assert.That(success, Is.True, message);

        Assert.That(await Rows(engineer.User), Has.Count.EqualTo(3));
    }

    [Test]
    [Description("The same giver cannot commend the same account more than twice in a week, and merits cannot be traded.")]
    public async Task PairWindowAndReciprocal()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var other = await MakeCrew(StationEngineer);

        await Seed(engineer.User, PlayerUser, 1, ageDays: 2);
        await Seed(engineer.User, PlayerUser, 1, ageDays: 5);

        var (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-pair")));

        // The window is per kind: a demerit is still possible.
        (success, message) = await Issue(giver, engineer.Mind, demerit: true);
        Assert.That(success, Is.True, message);

        // The other engineer commended the giver a day ago.
        await Seed(PlayerUser, other.User, 1, ageDays: 1);

        (success, message) = await Issue(giver, other.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-reciprocal")));

        // Not a merit, so not a trade.
        (success, message) = await Issue(giver, other.Mind, demerit: true);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("One giver may record one demerit per account per week.")]
    public async Task DemeritPairWindow()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var recent = await MakeCrew(StationEngineer);
        var old = await MakeCrew(StationEngineer);
        var unlimited = await MakeCrew(StationEngineer);

        await Seed(recent.User, PlayerUser, -1, ageDays: 3);
        await Seed(old.User, PlayerUser, -1, ageDays: 8);
        await Seed(unlimited.User, PlayerUser, -1, ageDays: 3);

        var (success, message) = await Issue(giver, recent.Mind, demerit: true);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-pair-demerit")));

        // The refusal used no budget and no slot: a merit to the same receiver still passes.
        (success, message) = await Issue(giver, recent.Mind);
        Assert.That(success, Is.True, message);

        // Outside the window.
        (success, message) = await Issue(giver, old.Mind, demerit: true);
        Assert.That(success, Is.True, message);

        // The first refusal cost nothing: this is the second and last demerit of the budget.
        await OverrideCVar(Side.Server, MeritCVars.PairWindowDemerits, 0);
        (success, message) = await Issue(giver, unlimited.Mind, demerit: true);
        Assert.That(success, Is.True, message);
    }

    [Test]
    public async Task RoundAgeAndCrewFloor()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);
        var (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-round", ("minutes", 10))));

        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 0);
        await OverrideCVar(Side.Server, MeritCVars.MinCrew, 5);
        (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-crew")));

        await Server.WaitAssertion(() => Assert.That(Merits.CountLivingCrew(), Is.LessThan(5)));

        // Switched off, nothing is recorded at all.
        await OverrideCVar(Side.Server, MeritCVars.MinCrew, 0);
        await OverrideCVar(Side.Server, MeritCVars.Enabled, false);
        (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-disabled")));

        Assert.That(await Rows(engineer.User), Is.Empty);
    }

    [Test]
    public async Task NoteModes()
    {
        await OpenIssuing();
        var giver = await PlayerAs(Captain);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var third = await MakeCrew(StationEngineer);
        var fourth = await MakeCrew(StationEngineer);

        // Off: the note is dropped.
        await OverrideCVar(Side.Server, MeritCVars.NoteMode, "off");
        var (success, message) = await Issue(giver, first.Mind, note: "this is not kept");
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(first.User)).Single().Note, Is.Null);

        // Optional: trimmed, control characters removed.
        await OverrideCVar(Side.Server, MeritCVars.NoteMode, "optional");
        (success, message) = await Issue(giver, second.Mind, note: "  fixed\tthe\r\n pump\u0007  ");
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(second.User)).Single().Note, Is.EqualTo("fixedthe pump"));

        // A long note is cut.
        (success, message) = await Issue(giver, third.Mind, note: new string('x', 300));
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(third.User)).Single().Note, Has.Length.EqualTo(200));

        // Required: a short note is refused.
        await OverrideCVar(Side.Server, MeritCVars.NoteMode, "required");
        (success, message) = await Issue(giver, fourth.Mind, note: "too short");
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-note")));

        (success, message) = await Issue(giver, fourth.Mind);
        Assert.That(success, Is.False);

        (success, message) = await Issue(giver, fourth.Mind, note: "long enough to pass");
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(fourth.User)).Single().Note, Is.EqualTo("long enough to pass"));
    }

    [Test]
    [Description("Entries are filed when the round is settled and count from then on.")]
    public async Task FilingAtRoundEnd()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);

        Assert.That((await Issue(giver, first.Mind)).Success, Is.True);
        Assert.That((await Issue(giver, second.Mind, demerit: true)).Success, Is.True);

        Assert.That(Merits.SettledRound, Is.Not.EqualTo(Ticker.RoundId));

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(first.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That((await Rows(second.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(first.User, Engineering), Is.EqualTo(1));
            Assert.That(await Standing(second.User, Engineering), Is.EqualTo(-1));
            Assert.That(Merits.SettledRound, Is.EqualTo(Ticker.RoundId));
        }

        // Settling again changes nothing.
        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(first.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(first.User, Engineering), Is.EqualTo(1));
            Assert.That(await Standing(second.User, Engineering), Is.EqualTo(-1));
        }
    }

    [Test]
    [Description("Showing the scoreboard in the middle of a round files nothing and lists no commendations.")]
    public async Task ScoreboardMidRoundDoesNotSettle()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);

        Assert.That((await Issue(giver, first.Mind)).Success, Is.True);

        var text = string.Empty;
        await Server.WaitPost(() =>
        {
            // What ShowRoundEndScoreboard() raises; an admin command calls it without ending the round.
            var ev = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            text = ev.Text;
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That((await Rows(first.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending));
            Assert.That(Merits.SettledRound, Is.Not.EqualTo(Ticker.RoundId));
            Assert.That(text, Does.Not.Contain("Commendations"));
        }

        Assert.That((await Issue(giver, second.Mind)).Success, Is.True);
        Assert.That((await Rows(second.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending));

        await Settle();

        Assert.That((await Rows(first.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
        Assert.That((await Rows(second.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
    }

    [Test]
    [Description("The real round end files the entries and lists the merits, never the demerits.")]
    public async Task RoundEndListsCommendations()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);

        Assert.That((await Issue(giver, first.Mind)).Success, Is.True);
        Assert.That((await Issue(giver, second.Mind, demerit: true)).Success, Is.True);

        var roundId = Ticker.RoundId;
        await Server.WaitPost(() => Ticker.EndRound());
        await RunTicksSync(5);

        var text = string.Empty;
        await Server.WaitPost(() =>
        {
            var ev = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            text = ev.Text;
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Merits.SettledRound, Is.EqualTo(roundId));
            Assert.That((await Rows(first.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That((await Rows(second.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(text, Does.Contain("Commendations this shift"));
            Assert.That(text, Does.Contain("Crew Member 1"));
            Assert.That(text, Does.Not.Contain("Crew Member 2"), "Demerits are never listed publicly.");
        }
    }

    [Test]
    [Description("Owner decision: with the shipped settings an antagonist's entries count like anyone's.")]
    public async Task AntagonistEntriesCountByDefault()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var receiver = await MakeCrew(StationEngineer);
        var antagGiver = await MakeCrew(Captain);
        var other = await MakeCrew(StationEngineer);

        await Server.WaitPost(() =>
        {
            Roles.MindAddRole(receiver.Mind, TraitorRole, silent: true);
            Roles.MindRemoveRole(receiver.Mind, TraitorRole.Id);
            Roles.MindAddRole(antagGiver.Mind, TraitorRole, silent: true);
        });

        Assert.That((await Issue(giver, receiver.Mind)).Success, Is.True);
        Assert.That((await Issue(antagGiver.Mind, other.Mind)).Success, Is.True);

        Assert.That((await Rows(receiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending));
        Assert.That((await Rows(other.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending));

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(receiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That((await Rows(other.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(receiver.User, Engineering), Is.EqualTo(1));
            Assert.That(await Standing(other.User, Engineering), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("The antagonist rule behind the setting still works: entries are marked in secret and struck at round end.")]
    public async Task AntagRuleStrikesWhenSwitchedOn()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AntagRule, "both");

        var giver = await PlayerAs(ChiefEngineer);
        var receiver = await MakeCrew(StationEngineer);
        var later = await MakeCrew(StationEngineer);

        await Server.WaitPost(() =>
        {
            Roles.MindAddRole(receiver.Mind, TraitorRole, silent: true);
            Roles.MindRemoveRole(receiver.Mind, TraitorRole.Id);
        });

        Assert.That((await Issue(giver, receiver.Mind)).Success, Is.True);
        Assert.That((await Issue(giver, later.Mind)).Success, Is.True);
        Assert.That((await Rows(receiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Flagged));
        Assert.That((await Rows(later.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending));

        // Becoming an antagonist after the entry marks it too.
        await Server.WaitPost(() => Roles.MindAddRole(later.Mind, TraitorRole, silent: true));
        await RunTicksSync(2);
        Assert.That((await Rows(later.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Flagged));

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(receiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Struck));
            Assert.That((await Rows(later.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Struck));
            Assert.That(await Standing(receiver.User, Engineering), Is.Zero);
        }
    }

    [Test]
    [Description("With the rule set to 'receiver', an antagonist giver's entries are filed.")]
    public async Task AntagRuleReceiverIgnoresGiver()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AntagRule, "receiver");

        var giver = await PlayerAs(ChiefEngineer);
        var receiver = await MakeCrew(StationEngineer);

        await Server.WaitPost(() => Roles.MindAddRole(giver, TraitorRole, silent: true));

        Assert.That((await Issue(giver, receiver.Mind)).Success, Is.True);
        Assert.That((await Rows(receiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending));

        await Settle();

        Assert.That((await Rows(receiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
        Assert.That(await Standing(receiver.User, Engineering), Is.EqualTo(1));
    }

    [Test]
    [Description("A station AI whose laws were changed is not treated as an antagonist by the antagonist rule.")]
    public async Task LawChangedAiIsNotStruck()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AntagRule, "both");

        var ai = await MakeCrew(StationAi);
        var engineer = await MakeCrew(StationEngineer);
        var control = await MakeCrew(Captain);
        var controlReceiver = await MakeCrew(StationEngineer);

        Assert.That((await Issue(ai.Mind, engineer.Mind)).Success, Is.True);
        Assert.That((await Issue(control.Mind, controlReceiver.Mind)).Success, Is.True);

        await Server.WaitPost(() =>
        {
            // The call the law system makes when laws are changed.
            Roles.MindAddRole(ai.Mind, SubvertedRole, silent: true);
            Roles.MindAddRole(control.Mind, TraitorRole, silent: true);
        });
        await RunTicksSync(2);

        Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending));
        Assert.That((await Rows(controlReceiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Flagged));

        await Settle();

        Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
        Assert.That((await Rows(controlReceiver.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Struck));
    }

    [Test]
    [Description("The station AI may record one merit and one demerit per round.")]
    public async Task StationAiHasSmallBudget()
    {
        await OpenIssuing();
        var ai = await MakeCrew(StationAi);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(MedicalDoctor);
        var third = await MakeCrew(MedicalDoctor);

        Assert.That((await Issue(ai.Mind, first.Mind)).Success, Is.True);

        var (success, message) = await Issue(ai.Mind, second.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-budget")));

        Assert.That((await Issue(ai.Mind, second.Mind, demerit: true)).Success, Is.True);

        (success, message) = await Issue(ai.Mind, third.Mind, demerit: true);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-budget")));
    }

    [Test]
    [Description("A dead crew member who entered a ghost role can still be commended for their crew character.")]
    public async Task GhostRoleReceiver()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Server.WaitAssertion(() =>
        {
            // The player moves on to a new mind; the game detaches the account from the crew mind.
            Minds.CreateMind(engineer.User, "Ghost Role");
            Assert.That(SEntMan.GetComponent<MindComponent>(engineer.Mind).UserId, Is.Null);

            var roster = Merits.BuildRoster(giver);
            Assert.That(roster, Has.Count.EqualTo(1), "The crew mind must stay in the roster.");
        });

        var (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(engineer.User)).Single().ReceiverUserId, Is.EqualTo(engineer.User.UserId));
    }

    [Test]
    [Description("A head who was turned into a cyborg neither issues nor receives; the station AI is not affected.")]
    public async Task BorgedHeadHasNoAuthority()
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
            Assert.That(roster.Select(entry => entry.JobId), Is.EquivalentTo(new[] { StationEngineer }),
                "Only the engineer who still has their own body may be offered.");
        });

        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-giver")));

        (success, message) = await Issue(captain, borged.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-target")));

        // The AI job spawns as its own entity, so the body rule does not apply to it.
        (success, message) = await Issue(ai.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("A receiver who has disconnected can still be given an entry; it is stored against their account.")]
    public async Task OfflineReceiver()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Server.RemoveDummySession(engineer.Session);
        await RunTicksSync(5);

        var (success, message) = await Issue(giver, engineer.Mind, demerit: true, reason: "AbandonedPost");
        Assert.That(success, Is.True, message);

        var row = (await Rows(engineer.User)).Single();
        Assert.That(row.ReceiverUserId, Is.EqualTo(engineer.User.UserId));
        Assert.That(row.ReasonId, Is.EqualTo("AbandonedPost"));

        await Settle();
        Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
    }

    [Test]
    [Description("An entry for an account without a player row is not stored and the giver's budget comes back.")]
    public async Task NoPlayerRow()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);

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
        var (success, message) = await Issue(giver, guest);
        Assert.That(success, Is.True, message);
        Assert.That(await Rows(stranger), Is.Empty);

        // The budget of three is whole again.
        for (var i = 0; i < 3; i++)
        {
            var engineer = await MakeCrew(StationEngineer);
            (success, message) = await Issue(giver, engineer.Mind);
            Assert.That(success, Is.True, message);
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1));
        }

        // And the refused entry does not count as this round's entry for that receiver.
        (success, message) = await Issue(giver, guest, demerit: true);
        Assert.That(success, Is.True, message);
        Assert.That(await Rows(stranger), Is.Empty);

        // The storage itself says no without logging a fault.
        var id = await RunOnServer(() => Manager.AddEntry(new MeritEntry
        {
            ReceiverUserId = Guid.NewGuid(),
            Department = Engineering,
            Amount = 1,
            Kind = (int) MeritEntryKind.AdminGrant,
            Status = (int) MeritEntryStatus.Filed,
            ReasonId = MeritSystem.AdminGrantReason,
            IssuedAt = DateTime.UtcNow,
        }));
        Assert.That(id, Is.Null);
    }

    [Test]
    [Description("Entries a crashed round left open are resolved at the next round start of the same server.")]
    public async Task CrashLeftoversAreResolved()
    {
        await OpenIssuing();
        var crashedRound = Ticker.RoundId;

        // As a crash would leave them: open rows of a round that never settled.
        var pending = await Seed(PlayerUser, null, 1, Engineering, MeritEntryStatus.Pending, roundId: crashedRound);
        var flagged = await Seed(PlayerUser, null, 1, Medical, MeritEntryStatus.Flagged, roundId: crashedRound);
        var later = await Seed(PlayerUser, null, 1, Security, MeritEntryStatus.Pending, roundId: crashedRound + 100000);

        Assert.That(await Standing(PlayerUser, Engineering), Is.Zero, "A pending entry must not count.");
        Assert.That(await Standing(PlayerUser, Medical), Is.Zero);

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(30);

        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(Ticker.RoundId, Is.GreaterThan(crashedRound));

        var rows = (await Rows(PlayerUser)).ToDictionary(row => row.Id);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows[pending.Id].Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(rows[flagged.Id].Status, Is.EqualTo((int) MeritEntryStatus.Struck));
            Assert.That(rows[later.Id].Status, Is.EqualTo((int) MeritEntryStatus.Pending),
                "A row of a round this server never had must be left alone.");
            Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(1));
            Assert.That(await Standing(PlayerUser, Medical), Is.Zero);
            Assert.That(await Standing(PlayerUser, Security), Is.Zero);
        }
    }
}
