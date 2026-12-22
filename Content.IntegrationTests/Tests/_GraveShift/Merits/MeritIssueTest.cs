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
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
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
    protected const string Service = "Service";
    protected const string Civilian = "Civilian";

    protected const string Captain = "Captain";
    protected const string HeadOfPersonnel = "HeadOfPersonnel";
    protected const string ChiefEngineer = "ChiefEngineer";
    protected const string HeadOfSecurity = "HeadOfSecurity";
    protected const string StationEngineer = "StationEngineer";
    protected const string MedicalDoctor = "MedicalDoctor";
    protected const string Passenger = "Passenger";
    protected const string Warden = "Warden";
    protected const string StationAi = "StationAi";
    protected const string ChiefMedicalOfficer = "ChiefMedicalOfficer";
    protected const string AtmosphericTechnician = "AtmosphericTechnician";
    protected const string Scientist = "Scientist";

    protected const string Teamwork = "Teamwork";
    protected const string Negligence = "Negligence";

    protected static readonly EntProtoId Human = "MobHuman";
    protected static readonly EntProtoId AiCore = "PlayerStationAi";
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
    [SidedDependency(Side.Server)] protected MobStateSystem MobStates = default!;
    [SidedDependency(Side.Server)] protected InventorySystem Inventories = default!;

    /// <summary>
    /// What the service record told players in chat, once <see cref="ListenForNotices"/> was called.
    /// </summary>
    protected readonly List<(ICommonSession Session, string Text)> Notices = new();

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
    /// Adds a second crew character for an account, as when its player comes back as someone else: the
    /// account leaves the earlier mind, which stays in the round. Must run on the server thread.
    /// </summary>
    protected EntityUid MakeSecondCharacter(NetUserId user, string name, string job)
    {
        var coordinates = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates;
        var mob = SSpawnAtPosition(Human, coordinates);
        var mind = Minds.CreateMind(user, name);
        Minds.TransferTo(mind, mob, mind: mind.Comp);
        SetJob(mind, job);
        return mind.Owner;
    }

    /// <summary>
    /// The body of a mind. Must run on the server thread.
    /// </summary>
    protected EntityUid Body(EntityUid mind)
    {
        return SEntMan.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
    }

    protected async Task KillBody(EntityUid body)
    {
        await Server.WaitAssertion(() =>
        {
            MobStates.ChangeMobState(body, MobState.Dead);
            Assert.That(MobStates.IsDead(body), Is.True);
        });
        await RunTicksSync(2);
    }

    /// <summary>
    /// Makes the running round older, as if that much time had passed: the round's start is moved back.
    /// Nothing else can make ten minutes pass in a test.
    /// </summary>
    protected async Task AgeRound(TimeSpan by)
    {
        await Server.WaitAssertion(() =>
        {
            var before = Ticker.RoundDuration();
            var start = Ticker.GetType().GetProperty(nameof(Ticker.RoundStartTimeSpan));
            Assert.That(start, Is.Not.Null);
            start!.SetValue(Ticker, Ticker.RoundStartTimeSpan - by);
            Assert.That(Ticker.RoundDuration() - before, Is.EqualTo(by).Within(TimeSpan.FromSeconds(1)));
        });
    }

    /// <summary>
    /// The ID card a character spawned with.
    /// </summary>
    protected async Task<EntityUid> Card(EntityUid mind)
    {
        var card = EntityUid.Invalid;
        await Server.WaitAssertion(() => card = SpawnCard(mind));
        return card;
    }

    /// <summary>
    /// The name of a department as players read it.
    /// </summary>
    protected string DepartmentText(string department)
    {
        return SLoc.GetString(SProtoMan.Index<DepartmentPrototype>(department).Name);
    }

    /// <summary>
    /// Kills the body of a mind.
    /// </summary>
    protected async Task KillCrew(EntityUid mind)
    {
        var body = EntityUid.Invalid;
        await Server.WaitPost(() => body = Body(mind));
        await KillBody(body);
    }

    /// <summary>
    /// Adds a connected player who joins the round as the station AI the way the game does it: an AI core is
    /// put on the station, and the game spawns the player's brain into it and gives the mind the job.
    /// </summary>
    protected async Task<(ICommonSession Session, EntityUid Mind, NetUserId User)> MakeRealAi()
    {
        var session = await Server.AddDummySession();
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var player = ServerSession!.AttachedEntity!.Value;
            var station = SEntMan.System<ServerStationSystem>().GetOwningStation(player);
            Assert.That(station, Is.Not.Null, "The test client is not on the station.");

            SSpawnAtPosition(AiCore, SEntMan.GetComponent<TransformComponent>(player).Coordinates);
            Ticker.MakeJoinGame(session, station!.Value, StationAi, silent: true);
        });
        await RunTicksSync(5);

        var mindId = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var spawned = session.GetMind();
            Assert.That(spawned, Is.Not.Null, "The game did not spawn the station AI.");
            mindId = spawned!.Value;

            Assert.That(SEntMan.System<SharedJobSystem>().MindTryGetJobId(mindId, out var job), Is.True);
            Assert.That(job?.Id, Is.EqualTo(StationAi), "The player did not join as the station AI.");

            var mind = SEntMan.GetComponent<MindComponent>(mindId);
            Assert.That(mind.OwnedEntity, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(mind.OwnedEntity!.Value).EntityPrototype?.ID,
                Is.EqualTo("StationAiBrain"),
                "The station AI is not in the brain the job spawns.");
        });

        return (session, mindId, session.UserId);
    }

    /// <summary>
    /// Has a player ask to open a record whose owner is not connected, and holds the database read open until
    /// <see cref="ReleaseView"/>. The test database answers within the call, so this is how a test gets to
    /// change the world while a real database would still be answering.
    /// </summary>
    protected async Task<(Task<MeritViewResultEvent> Answer, TaskCompletionSource Gate)> HoldView(ICommonSession session, int token)
    {
        await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));

        var gate = new TaskCompletionSource();
        Task<MeritViewResultEvent> answer = null!;
        await Server.WaitPost(() =>
        {
            Manager.BeforeOfflineReadForTest = _ => gate.Task;
            answer = Merits.HandleView(session, token);
        });

        Assert.That(answer.IsCompleted, Is.False, "The read was not held open, so this test proves nothing.");
        return (answer, gate);
    }

    /// <summary>
    /// Lets a read held by <see cref="HoldView"/> finish and returns the answer that was sent, null if none.
    /// </summary>
    protected async Task<MeritViewResultEvent> ReleaseView((Task<MeritViewResultEvent> Answer, TaskCompletionSource Gate) held)
    {
        try
        {
            await Server.WaitPost(() => held.Gate.TrySetResult());
            await RunTicksSync(5);
        }
        finally
        {
            held.Gate.TrySetResult();
            await Server.WaitPost(() => Manager.BeforeOfflineReadForTest = null);
        }

        return await held.Answer;
    }

    /// <summary>
    /// The ID card a character spawned with: the one in the PDA of its id slot. Must run on the server thread.
    /// </summary>
    protected EntityUid SpawnCard(EntityUid mind)
    {
        Assert.That(Inventories.TryGetSlotEntity(Body(mind), "id", out var item), Is.True, "The character has nothing in its id slot.");

        if (SEntMan.HasComponent<IdCardComponent>(item))
            return item!.Value;

        var card = SEntMan.GetComponent<PdaComponent>(item!.Value).ContainedId;
        Assert.That(card, Is.Not.Null, "The PDA holds no ID card.");
        return card!.Value;
    }

    /// <summary>
    /// Starts collecting what the service record tells players in chat.
    /// </summary>
    protected async Task ListenForNotices()
    {
        await Server.WaitPost(() => Merits.NoticeSentForTest += (session, text) => Notices.Add((session, text)));
    }

    protected List<string> NoticesOf(ICommonSession session)
    {
        return Notices.Where(notice => notice.Session == session).Select(notice => notice.Text).ToList();
    }

    /// <summary>
    /// The roster token that stands for a mind.
    /// </summary>
    protected async Task<int> Token(EntityUid mind)
    {
        var token = 0;
        await Server.WaitPost(() => token = Merits.GetToken(mind));
        return token;
    }

    /// <summary>
    /// Has a player ask to open the record behind a roster token, the way the network handler does, and
    /// returns the answer that was sent. Null when nothing was sent.
    /// </summary>
    /// <param name="wait">Whether to let the rate limit (real time) pass first.</param>
    protected async Task<MeritViewResultEvent> View(ICommonSession session, int token, bool wait = true)
    {
        if (wait)
            await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));

        var answer = await RunOnServer(() => Merits.HandleView(session, token));
        await RunTicksSync(1);
        return answer;
    }

    /// <summary>
    /// Has a player ask to assign the crew member behind a roster token to a department (null: back to
    /// their own), the way the network handler does, and returns the answer that was sent.
    /// </summary>
    /// <param name="wait">Whether to let the rate limit (real time) pass first.</param>
    protected async Task<MeritAssignResultEvent> Assign(ICommonSession session, int token, string department, bool wait = true)
    {
        if (wait)
            await Task.Delay(MeritSystem.AssignInterval + TimeSpan.FromMilliseconds(150));

        MeritAssignResultEvent answer = null!;
        await Server.WaitPost(() => answer = Merits.HandleAssign(session, token, department));
        await RunTicksSync(2);
        return answer;
    }

    /// <summary>
    /// Tells the service record that the ID card console wrote a job to a card, as the console does.
    /// </summary>
    protected async Task WriteJob(EntityUid card, string previous, string job, EntityUid actor = default)
    {
        await Server.WaitPost(() =>
        {
            var written = new IdCardJobWrittenEvent(card, previous == null ? (ProtoId<JobPrototype>?) null : new ProtoId<JobPrototype>(previous), job, actor);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref written);
        });
        await RunTicksSync(2);
    }

    /// <summary>
    /// The department a mind's entries are stored under now, null when it cannot receive.
    /// </summary>
    protected async Task<string> DepartmentOf(EntityUid mind)
    {
        string department = null;
        await Server.WaitPost(() =>
        {
            if (Merits.TryGetReceiver(mind, out _, out var current))
                department = current.Id;
        });
        return department;
    }

    /// <summary>
    /// Tries to record an entry and returns whether it was accepted and the answer for the giver.
    /// </summary>
    protected async Task<(bool Success, string Message)> Issue(
        EntityUid giver,
        EntityUid receiver,
        bool demerit = false,
        string reason = null,
        string note = null,
        int count = 1)
    {
        reason ??= demerit ? Negligence : Teamwork;

        var success = false;
        var message = string.Empty;
        await Server.WaitPost(() => success = Merits.TryIssue(giver, receiver, demerit, reason, note, out message, count));
        await RunTicksSync(2);
        return (success, message);
    }

    /// <summary>
    /// The answer a giver gets when the per-receiver limit refuses an entry.
    /// </summary>
    protected string LimitText(int given, int limit)
    {
        return SLoc.GetString("merits-issue-fail-limit", ("given", given), ("limit", limit), ("left", Math.Max(0, limit - given)));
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
    [Description("One giver may record three merit points and three demerit points for one person per round, in one entry or several.")]
    public async Task PerReceiverLimit()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);

        var engineers = new List<(ICommonSession Session, EntityUid Mind, NetUserId User)>();
        for (var i = 0; i < 5; i++)
        {
            engineers.Add(await MakeCrew(StationEngineer));
        }

        var first = engineers[0];

        var (success, message) = await Issue(giver, first.Mind);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(giver, first.Mind, reason: "ExemplaryWork", count: 2);
        Assert.That(success, Is.True, message);

        // Two entries, one row each.
        Assert.That((await Rows(first.User)).Select(row => row.Amount), Is.EqualTo(new[] { 2, 1 }));

        (success, message) = await Issue(giver, first.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 3)));

        // Demerits have their own limit, also for the same person.
        (success, message) = await Issue(giver, first.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(first.User)).Select(row => row.Amount), Is.EqualTo(new[] { -3, 2, 1 }));

        // The limit is per person: nothing the giver gave one engineer is missing for the next.
        for (var i = 1; i < 5; i++)
        {
            (success, message) = await Issue(giver, engineers[i].Mind, count: 3);
            Assert.That(success, Is.True, message);
            Assert.That((await Rows(engineers[i].User)).Single().Amount, Is.EqualTo(3));
        }
    }

    [Test]
    [Description("Each giver has their own limit for a person: there is no cap on what one person receives.")]
    public async Task GiversHaveSeparateLimits()
    {
        await OpenIssuing();

        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);
        var hop = await MakeCrew(HeadOfPersonnel);
        var chief = await MakeCrew(ChiefEngineer);

        foreach (var giver in new[] { captain.Mind, hop.Mind, chief.Mind })
        {
            var (success, message) = await Issue(giver, engineer.Mind, count: 3);
            Assert.That(success, Is.True, message);
        }

        var rows = await Rows(engineer.User);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows, Has.Count.EqualTo(3));
            Assert.That(rows.Sum(row => row.Amount), Is.EqualTo(9), "Nine points pending.");
            Assert.That(rows.Select(row => row.Status), Is.All.EqualTo((int) MeritEntryStatus.Pending));
        }
    }

    [Test]
    [Description("Nothing limits the same giver and receiver across rounds: the weekly limit is gone.")]
    public async Task NoWeeklyLimit()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Seed(engineer.User, PlayerUser, 3, ageDays: 2);
        await Seed(engineer.User, PlayerUser, 3, ageDays: 5);

        var (success, message) = await Issue(giver, engineer.Mind, count: 3);
        Assert.That(success, Is.True, message);

        (success, message) = await Issue(giver, engineer.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("Merits cannot be traded: a merit is refused if the receiver gave the giver one in the last 72 hours.")]
    public async Task ReciprocalRuleStillHolds()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var other = await MakeCrew(StationEngineer);
        var generous = await MakeCrew(StationEngineer);
        var longAgo = await MakeCrew(StationEngineer);

        // The other engineer commended the giver a day ago.
        await Seed(PlayerUser, other.User, 1, ageDays: 1);

        var (success, message) = await Issue(giver, other.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-reciprocal")));

        // Not a merit, so not a trade.
        (success, message) = await Issue(giver, other.Mind, demerit: true);
        Assert.That(success, Is.True, message);

        // A row worth three blocks like a row worth one.
        await Seed(PlayerUser, generous.User, 3, ageDays: 2);
        (success, message) = await Issue(giver, generous.Mind, count: 3);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-reciprocal")));

        // Outside the 72 hours.
        await Seed(PlayerUser, longAgo.User, 3, ageDays: 4);
        (success, message) = await Issue(giver, longAgo.Mind);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("One giver may record three demerit points for one person per round; earlier rounds do not count.")]
    public async Task DemeritLimitPerReceiver()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var recent = await MakeCrew(StationEngineer);

        var (success, message) = await Issue(giver, engineer.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);

        (success, message) = await Issue(giver, engineer.Mind, demerit: true);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 3)));

        // The refusal used nothing: a merit to the same receiver still passes.
        (success, message) = await Issue(giver, engineer.Mind, count: 3);
        Assert.That(success, Is.True, message);

        // A filed demerit of three days ago is no part of this round's limit.
        await Seed(recent.User, PlayerUser, -3, ageDays: 3);
        (success, message) = await Issue(giver, recent.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("An entry is worth one point up to the limit; anything else is refused and writes nothing.")]
    public async Task AmountOutOfRangeIsRefused()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        foreach (var count in new[] { 0, -1, 4, int.MaxValue, int.MinValue })
        {
            foreach (var demerit in new[] { false, true })
            {
                var (success, message) = await Issue(giver, engineer.Mind, demerit: demerit, count: count);
                Assert.That(success, Is.False, $"{count}");
                Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-amount", ("limit", 3))), $"{count}");
            }
        }

        Assert.That(await Rows(engineer.User), Is.Empty);

        // Nothing was used up by the refusals.
        var (ok, why) = await Issue(giver, engineer.Mind, count: 3);
        Assert.That(ok, Is.True, why);
    }

    [Test]
    [Description("The limit follows the receiver's account: a second character of the same player gets no second allowance.")]
    public async Task LimitIsPerAccountNotPerCharacter()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var (success, message) = await Issue(giver, engineer.Mind, count: 3);
        Assert.That(success, Is.True, message);

        var second = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            second = MakeSecondCharacter(engineer.User, "Second Character", StationEngineer);
            Assert.That(Merits.TryGetReceiver(second, out var account, out _), Is.True);
            Assert.That(account, Is.EqualTo(engineer.User));
        });

        (success, message) = await Issue(giver, second);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 3)));

        // Nor for the first character, which is still in the round.
        (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 3)));

        Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("The two limits are settings, read when an entry is recorded. Lowering one mid-round never shows a negative number.")]
    public async Task LimitFollowsCVar()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var third = await MakeCrew(StationEngineer);

        // Given under the shipped limit of three.
        var (success, message) = await Issue(giver, third.Mind, count: 3);
        Assert.That(success, Is.True, message);

        await OverrideCVar(Side.Server, MeritCVars.PerReceiverMerits, 1);

        (success, message) = await Issue(giver, first.Mind);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(giver, first.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(1, 1)));

        // More than the limit in one entry is no amount at all.
        (success, message) = await Issue(giver, second.Mind, count: 2);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-amount", ("limit", 1))));

        // The limit was lowered below what the third engineer already has from this giver.
        (success, message) = await Issue(giver, third.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 1)));
        Assert.That(message, Does.Not.Contain("-"));

        await Server.WaitAssertion(() =>
        {
            var authority = Merits.GetAuthorityData(ServerSession!);
            Assert.That(authority, Is.Not.Null);
            Assert.That(authority!.MeritLimit, Is.EqualTo(1));
            Assert.That(authority.DemeritLimit, Is.EqualTo(3));

            var entry = authority.Roster.Single(row => row.Token == Merits.GetToken(third.Mind));
            Assert.That(entry.MeritsGiven, Is.EqualTo(3));
            Assert.That(entry.DemeritsGiven, Is.Zero);
        });

        // Zero switches the kind off.
        await OverrideCVar(Side.Server, MeritCVars.PerReceiverMerits, 0);
        (success, message) = await Issue(giver, second.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-amount", ("limit", 0))));

        // The other kind is untouched.
        (success, message) = await Issue(giver, second.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);

        // A setting far above the range is read as the most the window can show.
        await OverrideCVar(Side.Server, MeritCVars.PerReceiverMerits, 500);
        await Server.WaitAssertion(() =>
            Assert.That(Merits.PerReceiverLimit(false), Is.EqualTo(MeritSystem.MaxPerReceiverLimit)));
    }

    [Test]
    [Description("The limit's answer carries numbers about a pair, so it comes after the scope check: a head learns nothing about someone outside the department.")]
    public async Task LimitRefusalComesAfterScope()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.PerReceiverMerits, 0);

        var giver = await PlayerAs(ChiefEngineer);
        var doctor = await MakeCrew(MedicalDoctor);

        foreach (var count in new[] { 1, 0, 4 })
        {
            var (success, message) = await Issue(giver, doctor.Mind, count: count);
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")), $"{count}");
        }
    }

    [Test]
    [Description("The owner's example: the best worker gets three, the rest of the team one each, and whoever sat at the bar two demerits.")]
    public async Task OwnerExample()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);

        var best = await MakeCrew(StationEngineer);
        var team = new List<(ICommonSession Session, EntityUid Mind, NetUserId User)>();
        for (var i = 0; i < 4; i++)
        {
            team.Add(await MakeCrew(StationEngineer));
        }

        var idle = await MakeCrew(StationEngineer);

        var (success, message) = await Issue(giver, best.Mind, count: 3);
        Assert.That(success, Is.True, message);

        foreach (var member in team)
        {
            (success, message) = await Issue(giver, member.Mind);
            Assert.That(success, Is.True, message);
        }

        (success, message) = await Issue(giver, idle.Mind, demerit: true, count: 2);
        Assert.That(success, Is.True, message);

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(best.User, Engineering), Is.EqualTo(3));
            foreach (var member in team)
            {
                Assert.That(await Standing(member.User, Engineering), Is.EqualTo(1));
            }

            Assert.That(await Standing(idle.User, Engineering), Is.EqualTo(-2));
            Assert.That(Merits.AlertsThisRound, Is.Empty, "An ordinary shift must not alert the admins.");
        }
    }

    [Test]
    [Description("The receiver is told what the entry is worth: one merit, or three.")]
    public async Task NoticeCarriesAmount()
    {
        await OpenIssuing();
        await ListenForNotices();

        var giver = await PlayerAs(ChiefEngineer);
        var one = await MakeCrew(StationEngineer);
        var three = await MakeCrew(StationEngineer);

        Assert.That((await Issue(giver, one.Mind)).Success, Is.True);
        Assert.That((await Issue(giver, three.Mind, count: 3)).Success, Is.True);
        Assert.That((await Issue(giver, one.Mind, demerit: true)).Success, Is.True);
        Assert.That((await Issue(giver, three.Mind, demerit: true, count: 3, note: "slept through the shift")).Success, Is.True);

        var forOne = NoticesOf(one.Session);
        var forThree = NoticesOf(three.Session);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forOne, Has.Count.EqualTo(2));
            Assert.That(forThree, Has.Count.EqualTo(2));

            Assert.That(forOne[0], Does.Contain("recorded a MERIT for you in"));
            Assert.That(forOne[1], Does.Contain("recorded a DEMERIT for you in"));
            Assert.That(forThree[0], Does.Contain("recorded 3 MERITS for you in"));
            Assert.That(forThree[1], Does.Contain("recorded 3 DEMERITS for you in"));
            Assert.That(forThree[1], Does.EndWith(SLoc.GetString("merits-notice-note", ("note", "slept through the shift"))));

            foreach (var notice in forOne.Concat(forThree))
            {
                Assert.That(notice, Does.Not.Contain("{"));
                Assert.That(notice, Does.Contain("It is filed at the end of the shift."));
            }
        }
    }

    [Test]
    [Description("Admins are alerted when a giver piles up demerits in a round or merits for one account in a week, once each.")]
    public async Task WatchAlertsFireOnce()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.WatchRoundDemerits, 3);

        var giver = await PlayerAs(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var third = await MakeCrew(StationEngineer);

        Assert.That((await Issue(giver, first.Mind, demerit: true, count: 2)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Is.Empty);

        // The giver's third demerit point of the round.
        Assert.That((await Issue(giver, second.Mind, demerit: true)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(1));
        Assert.That(Merits.AlertsThisRound[0], Does.Contain("3 demerit points"));

        // And the fourth: the alert is not repeated.
        Assert.That((await Issue(giver, second.Mind, demerit: true)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(1));

        // One merit three days ago and one now: two merit points for one account inside the week.
        await OverrideCVar(Side.Server, MeritCVars.WatchPairMerits, 2);
        await Seed(third.User, PlayerUser, 1, ageDays: 3);

        Assert.That((await Issue(giver, first.Mind)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(1), "One merit for someone else is no pair.");

        Assert.That((await Issue(giver, third.Mind)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(2));
        Assert.That(Merits.AlertsThisRound[1], Does.Contain("2 merit points"));

        Assert.That((await Issue(giver, third.Mind)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(2));

        // Each alert is also a line of the admin log.
        Assert.That(Merits.RecentLog.Count(line => line.Text.StartsWith("Service record: ")), Is.EqualTo(2));

        // One account's merit points from every giver.
        await OverrideCVar(Side.Server, MeritCVars.WatchPairMerits, 0);
        await OverrideCVar(Side.Server, MeritCVars.WatchReceiverMerits, 4);
        var captain = await MakeCrew(Captain);
        Assert.That((await Issue(captain.Mind, third.Mind, count: 2)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(3));
        Assert.That(Merits.AlertsThisRound[2], Does.Contain("received 4 merit points"));
    }

    [Test]
    [Description("An entry an admin voids still uses its points for that round.")]
    public async Task VoidedEntryKeepsItsPoints()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        Assert.That((await Issue(giver, engineer.Mind, count: 3)).Success, Is.True);

        var row = (await Rows(engineer.User)).Single();
        Assert.That(await RunOnServer(() => Merits.AdminSetVoided(row.Id, true)), Is.True);
        Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Voided));

        var (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 3)));
    }

    [Test]
    [Description("A voided entry of the running round that an admin restores is open again: it counts for nothing until the round is settled. After that a restored entry is filed at once.")]
    public async Task RestoredEntryWaitsForRoundEnd()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        Assert.That((await Issue(giver, engineer.Mind, count: 3)).Success, Is.True);
        var row = (await Rows(engineer.User)).Single();
        Assert.That(row.Status, Is.EqualTo((int) MeritEntryStatus.Pending));

        Assert.That(await RunOnServer(() => Merits.AdminSetVoided(row.Id, true)), Is.True);
        Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Voided));

        Assert.That(await RunOnServer(() => Merits.AdminSetVoided(row.Id, false)), Is.True);
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Pending),
                "A restored entry of the running round was filed before the round ended.");
            Assert.That(await Standing(engineer.User, Engineering), Is.Zero, "A pending entry must not count.");
            Assert.That(Merits.SettledRound, Is.Not.EqualTo(Ticker.RoundId));
        }

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(3));
        }

        // The round is settled: a restored entry has nothing left to wait for.
        Assert.That(await RunOnServer(() => Merits.AdminSetVoided(row.Id, true)), Is.True);
        Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
        Assert.That(await RunOnServer(() => Merits.AdminSetVoided(row.Id, false)), Is.True);
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(engineer.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(3));
        }
    }

    [Test]
    [Description("An entry that could not be stored gives everything back: the points, and the person in the giver's line of merits_stats.")]
    public async Task FailedStoreGivesThePersonBack()
    {
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        // A crew member whose account the database does not know (made as in NoPlayerRow): nothing can be
        // stored for them.
        var stranger = new NetUserId(Guid.NewGuid());
        var strangerMind = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            strangerMind = MakeLooseMind("Stranger", StationEngineer);
            var mind = SEntMan.GetComponent<MindComponent>(strangerMind);
            typeof(MindComponent).GetProperty(nameof(MindComponent.OriginalOwnerUserId))!.SetValue(mind, stranger);
            Assert.That(Merits.TryGetReceiver(strangerMind, out var account, out _), Is.True);
            Assert.That(account, Is.EqualTo(stranger));
        });

        Assert.That((await Issue(giver, engineer.Mind)).Success, Is.True);

        var (accepted, message) = await Issue(giver, strangerMind, count: 2);
        Assert.That(accepted, Is.True, message);

        // The store fails in the background.
        MeritGiverStats line = default;
        for (var i = 0; i < 100; i++)
        {
            await RunTicksSync(5);
            await Server.WaitPost(() => line = Merits.GetRoundStats().TopGivers.Single());
            if (line.Merits == 1)
                break;
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(line.Merits, Is.EqualTo(1), "The points of the entry that was not stored were not given back.");
            Assert.That(line.People, Is.EqualTo(1), "A person for whom nothing was stored still counts.");
            Assert.That(await Rows(stranger), Is.Empty);
        }

        // And the giver's full allowance for them is back.
        (accepted, message) = await Issue(giver, strangerMind, count: 3);
        Assert.That(accepted, Is.True, message);
    }

    [Test]
    [Description("The switch of question Q2, the side the owner did not choose: with the hard floor on, a demerit that would take the sum below the floor is refused.")]
    public async Task HardFloorSwitch()
    {
        await OpenIssuing();
        Assert.That(MeritCVars.HardFloor.DefaultValue, Is.False);

        var captain = await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var other = await MakeCrew(StationEngineer);

        // As shipped the sum goes below the floor.
        Assert.That((await Issue(captain, other.Mind, demerit: true, count: 3)).Success, Is.True);
        Assert.That((await Issue(chief.Mind, other.Mind, demerit: true, count: 3)).Success, Is.True);

        await OverrideCVar(Side.Server, MeritCVars.HardFloor, true);

        // Down to the floor of -3 is allowed.
        var (success, message) = await Issue(captain, engineer.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);

        (success, message) = await Issue(chief.Mind, engineer.Mind, demerit: true);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-floor",
            ("department", SLoc.GetString(SProtoMan.Index<DepartmentPrototype>(Engineering).Name)))));
        Assert.That(message, Does.Not.Contain("{"));
        Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1));

        // A merit is never held back by it.
        (success, message) = await Issue(chief.Mind, engineer.Mind);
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

        // One entry worth three, one worth minus two.
        Assert.That((await Issue(giver, first.Mind, count: 3)).Success, Is.True);
        Assert.That((await Issue(giver, second.Mind, demerit: true, count: 2)).Success, Is.True);

        Assert.That(Merits.SettledRound, Is.Not.EqualTo(Ticker.RoundId));
        Assert.That(await Standing(first.User, Engineering), Is.Zero, "A pending entry must not count.");

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(first.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That((await Rows(second.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(first.User, Engineering), Is.EqualTo(3));
            Assert.That(await Standing(second.User, Engineering), Is.EqualTo(-2));
            Assert.That(Merits.SettledRound, Is.EqualTo(Ticker.RoundId));
        }

        // Settling again changes nothing.
        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(first.User)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(first.User, Engineering), Is.EqualTo(3));
            Assert.That(await Standing(second.User, Engineering), Is.EqualTo(-2));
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

        Assert.That((await Issue(giver, first.Mind, count: 3)).Success, Is.True);
        Assert.That((await Issue(giver, second.Mind, demerit: true, count: 3)).Success, Is.True);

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
            Assert.That(text, Does.Contain(SLoc.GetString("merits-reason-Teamwork") + " +3"), "The line carries what the entry is worth.");
            Assert.That(text, Does.Not.Contain("Crew Member 2"), "Demerits are never listed publicly.");
            Assert.That(text, Does.Not.Contain("-3"));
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
    [Description("The station AI has the limits everyone has.")]
    public async Task StationAiHasSameLimits()
    {
        await OpenIssuing();
        var ai = await MakeCrew(StationAi);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(MedicalDoctor);

        var (success, message) = await Issue(ai.Mind, first.Mind, count: 3);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(ai.Mind, first.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(ai.Mind, second.Mind, count: 3);
        Assert.That(success, Is.True, message);

        (success, message) = await Issue(ai.Mind, first.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 3)));

        Assert.That((await Rows(first.User)).Select(row => row.Amount), Is.EqualTo(new[] { -3, 3 }));
        Assert.That((await Rows(second.User)).Single().Amount, Is.EqualTo(3));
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
    [Description("An entry for an account without a player row is not stored and its points come back to the pair.")]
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
        var (success, message) = await Issue(giver, guest, count: 3);
        Assert.That(success, Is.True, message);
        Assert.That(await Rows(stranger), Is.Empty);

        // The three points came back: the same entry passes the limit again and reaches the store again.
        // Had they stayed counted, this would be refused with the limit's answer.
        (success, message) = await Issue(giver, guest, count: 3);
        Assert.That(success, Is.True, message);
        Assert.That(await Rows(stranger), Is.Empty);

        (success, message) = await Issue(giver, guest, demerit: true, count: 3);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(giver, guest, demerit: true, count: 3);
        Assert.That(success, Is.True, message);
        Assert.That(await Rows(stranger), Is.Empty);

        // Nothing of it is left in the round's numbers either.
        await Server.WaitAssertion(() =>
        {
            var stats = Merits.GetRoundStats();
            Assert.That((stats.Entries, stats.Merits, stats.Demerits), Is.EqualTo((0, 0, 0)));
        });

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
