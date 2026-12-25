// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.UserInterface.Systems.Chat;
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
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Robust.Client.UserInterface;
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
    // The server is shared with other tests: making a new one takes far longer than most of these tests run.
    // Dirty: the round is restarted and the service record emptied before the pair is used again
    // (TestPair.ClearStanding), so every test starts with no points on record. DoSetup checks that.
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        Map = PoolManager.TestStation,
    };

    /// <summary>
    /// For a test that changes prototypes, which no round restart puts back: a server of its own that is
    /// thrown away afterwards. Use it with <see cref="PairConfigAttribute"/>.
    /// </summary>
    protected static PoolSettings PsOwnServer => new()
    {
        Fresh = true,
        Destructive = true,
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        Map = PoolManager.TestStation,
    };

    public override async Task DoSetup()
    {
        await base.DoSetup();

        // The client keeps its chat lines across a reconnect, and tests look for lines in them.
        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>()
            .History
            .Clear());

        // A shared server must not carry anything over from the test before.
        var rows = await Rows(PlayerUser);
        var stored = await RunOnServer(() => Db.GetStandingAsync(PlayerUser));
        var exams = await RunOnServer(() => Db.GetStandingExamsAsync(PlayerUser));
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(rows, Is.Empty, "The test starts with changes on record.");
                Assert.That(stored.Values, Is.All.Zero, "The test starts with points on record.");
                Assert.That(exams, Is.Empty, "The test starts with exams on record.");
                Assert.That(Manager.IsLoaded(PlayerUser), Is.True, "The service record of the test client is not loaded.");
                Assert.That(Manager.GetStanding(PlayerUser).Values, Is.All.Zero, "The test starts with points in memory.");
            }
        });
    }

    /// <summary>
    /// A killed pair is only garbage, and the runtime is in no hurry to collect it: measured, the test host
    /// grew by about 0.3 GB per killed pair until the machine ran short. Collecting then keeps it flat.
    /// </summary>
    public override async Task DoTeardown()
    {
        if (_noticeListener != null)
        {
            await Server.WaitPost(() => Merits.NoticeSentForTest -= _noticeListener);
            _noticeListener = null;
        }

        await base.DoTeardown();

        if (Pair?.Settings.MustNotBeReused == true)
            GC.Collect();
    }

    protected const string Engineering = "Engineering";
    protected const string Medical = "Medical";
    protected const string Security = "Security";
    protected const string Cargo = "Cargo";
    protected const string Science = "Science";
    protected const string Service = "Service";
    protected const string Command = "Command";
    protected const string Silicon = "Silicon";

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
    protected const string ResearchDirector = "ResearchDirector";
    protected const string Quartermaster = "Quartermaster";
    protected const string SecurityOfficer = "SecurityOfficer";
    protected const string CargoTechnician = "CargoTechnician";
    protected const string Borg = "Borg";
    protected const string TechnicalAssistant = "TechnicalAssistant";
    protected const string MedicalIntern = "MedicalIntern";
    protected const string Brigmedic = "Brigmedic";
    protected const string NanotrasenRepresentative = "NanotrasenRepresentative";

    /// <summary>
    /// A reason long enough to be accepted.
    /// </summary>
    protected const string Reason = "Kept the engine running all shift";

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

    private Action<ICommonSession, string> _noticeListener;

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
    /// Checks that a round is running. As shipped nothing else is needed to change points in a round that
    /// has just started on a nearly empty station.
    /// </summary>
    protected Task OpenIssuing()
    {
        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound), "The service record tests need a running round.");
        return Task.CompletedTask;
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
    /// Gives a mind a job, replacing the one it has, as if its player had spawned with it: the job role and
    /// the spawn record the service record reads. The mind must already own a body.
    /// Must run on the server thread.
    /// </summary>
    /// <param name="lateJoin">False for someone who was in the round when it started.</param>
    protected void SetJob(EntityUid mindId, string job, bool lateJoin = false)
    {
        Roles.MindAddJobRole(mindId, jobPrototype: job);
        Merits.SetSpawnForTest(mindId, job, lateJoin);
    }

    /// <summary>
    /// Fixes X for the round again from the crew made so far, as the game does once the round's first jobs
    /// have been handed out.
    /// </summary>
    protected async Task FixX()
    {
        await Server.WaitPost(() => Merits.FixX());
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
    protected async Task<(ICommonSession Session, EntityUid Mind, NetUserId User)> MakeCrew(string job, bool lateJoin = false)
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
            SetJob(mindId, job, lateJoin);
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
        Assert.That(_noticeListener, Is.Null, "Already listening.");
        _noticeListener = (session, text) => Notices.Add((session, text));
        await Server.WaitPost(() => Merits.NoticeSentForTest += _noticeListener);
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
    /// Has a player ask to move the crew member behind a roster token to another job, past the check of
    /// where the request came from (the PDA), and returns whether it was done and the answer.
    /// </summary>
    /// <param name="wait">Whether to let the rate limit (real time) pass first.</param>
    protected async Task<(bool Success, string Message)> Move(
        ICommonSession session,
        int token,
        string job,
        bool wait = true,
        string reason = Reason)
    {
        if (wait)
            await Task.Delay(MeritSystem.AssignInterval + TimeSpan.FromMilliseconds(150));

        var success = false;
        var message = string.Empty;
        await Server.WaitPost(() => success = Merits.TryChangeJob(session, token, job, reason, out message));
        await RunTicksSync(2);
        return (success, message);
    }

    /// <summary>
    /// The job a mind holds in the service record now, null when it is not crew.
    /// </summary>
    protected async Task<string> JobOf(EntityUid mind)
    {
        string job = null;
        await Server.WaitPost(() => job = Merits.CurrentJob(mind)?.Id);
        return job;
    }

    /// <summary>
    /// The name of a job as players read it.
    /// </summary>
    protected async Task<string> JobText(string job)
    {
        var text = string.Empty;
        await Server.WaitPost(() => text = SProtoMan.Index<JobPrototype>(job).LocalizedName);
        return text;
    }

    /// <summary>
    /// The PDA that was issued to a mind when it spawned.
    /// </summary>
    protected async Task<EntityUid> IssuedPda(EntityUid mind)
    {
        EntityUid? pda = null;
        await Server.WaitPost(() => pda = Merits.IssuedPda(mind));
        Assert.That(pda, Is.Not.Null, "The character was issued no PDA.");
        return pda!.Value;
    }

    /// <summary>
    /// Opens a PDA for a player, as using it does.
    /// </summary>
    protected async Task OpenPda(ICommonSession session, EntityUid pda)
    {
        await Server.WaitAssertion(() =>
        {
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            ui.OpenUi(pda, PdaUiKey.Key, session);
            Assert.That(ui.IsUiOpen(pda, PdaUiKey.Key, session.AttachedEntity!.Value), Is.True, "The PDA did not open.");
        });
        await RunTicksSync(3);
    }

    protected async Task ClosePda(ICommonSession session, EntityUid pda)
    {
        await Server.WaitPost(() => SEntMan.System<SharedUserInterfaceSystem>().CloseUi(pda, PdaUiKey.Key, session.AttachedEntity));
        await RunTicksSync(3);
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
    /// The department a mind works in now (the first one that is not Command), null when it cannot receive.
    /// </summary>
    protected async Task<string> DepartmentOf(EntityUid mind)
    {
        string department = null;
        await Server.WaitPost(() =>
        {
            if (Merits.TryGetReceiver(mind, out _, out var current))
                department = MeritMath.HeaderDepartment(current.Select(d => d.Id).ToList());
        });
        return department;
    }

    /// <summary>
    /// Every department a mind can receive points in now. Empty when it cannot receive.
    /// </summary>
    protected async Task<List<string>> DepartmentsOf(EntityUid mind)
    {
        var departments = new List<string>();
        await Server.WaitPost(() =>
        {
            if (Merits.TryGetReceiver(mind, out _, out var current))
                departments = current.Select(d => d.Id).ToList();
        });
        return departments;
    }

    /// <summary>
    /// Tries to change points and returns whether every rule allowed it, the answer for the author and what
    /// became of it. "Success" is false too when it was accepted and then could not be stored.
    /// </summary>
    protected async Task<(bool Success, string Message, MeritChangeResult Result)> Change(
        EntityUid author,
        EntityUid receiver,
        string department,
        int amount,
        string reason = Reason)
    {
        MeritChangeAttempt attempt = null!;
        await Server.WaitPost(() => attempt = Merits.TryChange(author, receiver, department, amount, reason));
        var result = await attempt.Done;
        await RunTicksSync(2);
        return (attempt.Accepted && result.Stored, attempt.Accepted ? result.Message : attempt.Message, result);
    }

    /// <summary>
    /// Changes points by one in the department the author may change for that person: the short form for
    /// tests that only need "a change".
    /// </summary>
    protected async Task<(bool Success, string Message)> Issue(EntityUid giver, EntityUid receiver, bool demerit = false, int count = 1)
    {
        var department = Engineering;
        await Server.WaitPost(() =>
        {
            if (Merits.TryGetRank(giver, out var rank) && Merits.InScope(rank, receiver, out var changeable))
                department = MeritMath.HeaderDepartment(changeable.Select(d => d.Id).ToList()) ?? department;
        });

        var (success, message, _) = await Change(giver, receiver, department, demerit ? -count : count);
        return (success, message);
    }

    /// <summary>
    /// Tries to overturn a decision and returns whether it was overturned and the answer.
    /// </summary>
    protected async Task<(bool Success, string Message)> Overturn(EntityUid mind, int rowId, bool investigated = false, string reason = Reason)
    {
        MeritChangeAttempt attempt = null!;
        await Server.WaitPost(() => attempt = Merits.TryOverturn(mind, rowId, reason, investigated));
        var result = await attempt.Done;
        await RunTicksSync(2);
        return (attempt.Accepted && result.Stored, attempt.Accepted ? result.Message : attempt.Message);
    }

    /// <summary>
    /// The rows an account has in the database, newest first.
    /// </summary>
    protected Task<List<StandingChange>> Rows(NetUserId user)
    {
        return RunOnServer(() => Db.GetStandingChangesAsync(user));
    }

    /// <summary>
    /// The points of a connected account as the server has them in memory.
    /// </summary>
    protected async Task<int> Standing(NetUserId user, string department)
    {
        var standing = 0;
        await Server.WaitPost(() => standing = Manager.GetStanding(user).GetValueOrDefault(department));
        return standing;
    }

    /// <summary>
    /// The points of an account as the database has them.
    /// </summary>
    protected async Task<int> StoredStanding(NetUserId user, string department)
    {
        return (await RunOnServer(() => Db.GetStandingAsync(user))).GetValueOrDefault(department);
    }

    /// <summary>
    /// Adds a signed amount to a counter as an administrator does.
    /// </summary>
    protected async Task<bool> Grant(NetUserId user, string department, int amount)
    {
        return await RunOnServer(() => Merits.AdminGrant(user, department, amount, "Test Admin", "test")) != null;
    }

    /// <summary>
    /// Sets a counter to a value as an administrator does.
    /// </summary>
    protected async Task SetPoints(NetUserId user, string department, int value)
    {
        var result = await RunOnServer(() => Merits.AdminGrant(user, department, 0, "Test Admin", "test", value));
        Assert.That(result, Is.Not.Null, "The counter could not be set.");
        await RunTicksSync(1);
    }

    /// <summary>
    /// Gives an account the points of a gate.
    /// </summary>
    protected async Task GivePointsFor(NetUserId user, string job)
    {
        Assert.That(Gate.TryGetGate(job, out var gate), Is.True, $"{job} has no gate.");
        foreach (var (department, points) in gate.Points)
        {
            await SetPoints(user, department, points);
        }
    }

    /// <summary>
    /// Stores a change dated in the past, as if made in an earlier round, through the manager so that the
    /// loaded caches see it.
    /// </summary>
    protected async Task<StandingChange> Seed(
        NetUserId receiver,
        NetUserId? author,
        int amount,
        string department = Engineering,
        double ageHours = 24,
        int roundId = 0,
        bool antag = false,
        bool authorAntag = false,
        string authorJob = ChiefEngineer)
    {
        var row = new StandingChange
        {
            ReceiverUserId = receiver.UserId,
            AuthorUserId = author?.UserId,
            Department = department,
            Amount = amount,
            Kind = (int) StandingMath.KindOf(amount),
            Status = (int) StandingChangeStatus.Applied,
            Antag = antag,
            AuthorAntag = authorAntag,
            Reason = Reason,
            AuthorName = "Earlier Author",
            AuthorJob = authorJob,
            RoundId = roundId,
            IssuedAt = DateTime.UtcNow - TimeSpan.FromHours(ageHours),
        };

        var stored = await RunOnServer(() => Manager.Apply(row));
        Assert.That(stored?.Id, Is.Not.Null, "The seeded row was not stored.");
        return row;
    }

    /// <summary>
    /// Ends the round the way the game does and waits for what the service record does then.
    /// </summary>
    protected async Task EndRound()
    {
        await Server.WaitPost(() => Ticker.EndRound());
        await RunTicksSync(5);
    }

    /// <summary>
    /// Gives a mind an antagonist role.
    /// </summary>
    protected async Task MakeAntagonist(EntityUid mind)
    {
        await Server.WaitPost(() => Roles.MindAddRole(mind, TraitorRole, silent: true));
        await RunTicksSync(1);
    }

    /// <summary>
    /// Has the round decide again, as its start does, from these ready players and the jobs each has
    /// switched on in the character they readied with.
    /// </summary>
    protected async Task Decide(params (NetUserId User, string[] Jobs)[] ready)
    {
        await Server.WaitPost(() =>
        {
            var profiles = new Dictionary<NetUserId, HumanoidCharacterProfile>();
            foreach (var (user, jobs) in ready)
            {
                var profile = new HumanoidCharacterProfile();
                foreach (var job in jobs)
                {
                    profile = profile.WithJobPriority(job, JobPriority.High);
                }

                profiles[user] = profile;
            }

            Gate.Decide(ready.Select(player => player.User), profiles);
        });
        await RunTicksSync(2);
    }

    /// <summary>
    /// The refusal for a limit that leaves less than was asked.
    /// </summary>
    protected string LimitText(string key, int left, bool plus)
    {
        return SLoc.GetString(key, ("left", left), ("sign", plus ? "plus" : "minus"), ("hours", 48));
    }

    protected string Text(string key)
    {
        return SLoc.GetString(key);
    }
}
