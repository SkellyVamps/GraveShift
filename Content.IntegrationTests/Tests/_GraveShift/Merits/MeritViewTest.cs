// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.Ghost;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Opening another crew member's record: who may, what they are shown, and that the server decides all of it.
/// </summary>
[TestOf(typeof(MeritSystem))]
public sealed class MeritViewTest : MeritGameTest
{
    private static readonly EntProtoId BorgChassis = "BorgChassisGeneric";

    [SidedDependency(Side.Client)] private MeritClientSystem _clientMerits = default!;

    private static readonly string[] AllDepartments =
    {
        Command, Security, Engineering, Medical, Science, Silicon, Cargo, Service,
    };

    private static void AssertRefused(MeritViewResultEvent answer, string what)
    {
        Assert.That(answer, Is.Not.Null, what);
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Refused), what);
        Assert.That(answer.Data, Is.Null, what);
    }

    [Test]
    [Description("A department head opens a record of their department and is shown that department's part of it only.")]
    public async Task HeadSeesOwnDepartmentOnly()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Seed(engineer.User, null, 2, Engineering, ageHours: 24 * (3));
        await Seed(engineer.User, null, 1, Medical, ageHours: 24 * (2));

        var token = await Token(engineer.Mind);
        var answer = await View(ServerSession!, token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(answer.Token, Is.EqualTo(token));
            Assert.That(answer.Data, Is.Not.Null);

            var data = answer.Data!;
            Assert.That(data.Name, Is.EqualTo("Crew Member 1"));
            Assert.That(data.JobId, Is.EqualTo(StationEngineer));
            Assert.That(data.Departments, Is.EqualTo(new[] { Engineering }));
            Assert.That(data.Changeable, Is.EqualTo(new[] { Engineering }));
            Assert.That(data.MovedFrom, Is.Null);
            Assert.That(data.Full, Is.False);
            Assert.That(data.Standing.Keys, Is.EquivalentTo(new[] { Engineering }));
            Assert.That(data.Standing[Engineering], Is.EqualTo(2));
            Assert.That(data.History, Has.Count.EqualTo(1));
            Assert.That(data.History[0].Department, Is.EqualTo(Engineering));
            Assert.That(data.History[0].Amount, Is.EqualTo(2));
            Assert.That(data.ExamsPassed, Is.Empty);
            Assert.That((data.PlusLeft, data.MinusLeft), Is.EqualTo((7, 2)), "What the head may still give and take: the pool at X = 1.");
        }
    }

    [Test]
    [Description("A change in another department, made this round, is not shown to a department head.")]
    public async Task HeadDoesNotSeeChangesOfOtherDepartments()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);

        await Seed(engineer.User, null, 1, Medical, ageHours: 0, roundId: Ticker.RoundId);
        Assert.That((await Issue(chief, engineer.Mind, count: 2)).Success, Is.True);

        var token = await Token(engineer.Mind);
        var answer = await View(ServerSession!, token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(answer.Data!.History.Select(row => (row.Department, row.Amount, row.Status)),
                Is.EqualTo(new[] { (Engineering, 2, StandingChangeStatus.Applied) }));
            Assert.That(answer.Data.Standing.Keys, Is.EquivalentTo(new[] { Engineering }));
            Assert.That(answer.Data.PlusLeft, Is.EqualTo(5), "Two of the seven points of the pool are used.");
        }

        // The Captain is shown both.
        var all = await View(captain.Session, token);
        Assert.That(all.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(all.Data!.History.Select(row => row.Department), Is.EquivalentTo(new[] { Engineering, Medical }));
        Assert.That(all.Data.PlusLeft, Is.EqualTo(4), "The Captain gave nothing; the chief's points are not the Captain's.");
    }

    [Test]
    [Description("The department filter comes before the cut to the newest rows: a head is not shown an empty history because newer rows are another department's.")]
    public async Task FilterComesBeforeTheCap()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);

        await Seed(engineer.User, null, 1, Engineering, ageHours: 24 * (20));
        for (var i = 0; i < 60; i++)
        {
            await Seed(engineer.User, null, 1, Medical, ageHours: 24 * (1 + i / 100.0));
        }

        var token = await Token(engineer.Mind);
        var answer = await View(ServerSession!, token);

        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(answer.Data!.History.Select(row => row.Department), Is.EqualTo(new[] { Engineering }));

        var all = await View(captain.Session, token);
        Assert.That(all.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(all.Data!.History, Has.Count.EqualTo(MeritSystem.HistoryLength));
        Assert.That(all.Data.History.Select(row => row.Department), Is.All.EqualTo(Medical));
        Assert.That(all.Data.Standing[Medical], Is.EqualTo(60), "The standing counts every row, not only the ones shown.");
    }

    [Test]
    [Description("A head cannot open a record outside their department. Every refusal looks the same.")]
    public async Task HeadCannotOpenOutsideDepartment()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var doctor = await MakeCrew(MedicalDoctor);
        var otherHead = await MakeCrew(ChiefMedicalOfficer);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);

        await Seed(doctor.User, null, 2, Medical);
        await Seed(doctor.User, null, 2, Engineering);

        AssertRefused(await View(ServerSession!, await Token(doctor.Mind)), "a doctor");
        AssertRefused(await View(ServerSession!, await Token(otherHead.Mind)), "another head");
        AssertRefused(await View(ServerSession!, await Token(captain.Mind)), "the Captain");
        AssertRefused(await View(ServerSession!, await Token(chief)), "their own record");

        var known = await Token(engineer.Mind);
        foreach (var unknown in new[] { 0, -1, known + 1000, int.MaxValue, int.MinValue })
        {
            AssertRefused(await View(ServerSession!, unknown), $"token {unknown}");
        }

        // The one they may open.
        Assert.That((await View(ServerSession!, known)).Status, Is.EqualTo(MeritViewStatus.Ok));

        await Server.WaitAssertion(() =>
        {
            var stats = Merits.GetRoundStats();
            Assert.That((stats.Views, stats.Viewers), Is.EqualTo((1, 1)), "Only a record that was opened counts as a view.");
        });
    }

    [Test]
    [Description("The Captain and the Head of Personnel open any crew record and are shown all of it.")]
    public async Task StationWideSeesEverything()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var hop = await MakeCrew(HeadOfPersonnel);

        await Seed(engineer.User, null, 2, Engineering, ageHours: 24 * (3));
        await Seed(engineer.User, null, 1, Medical, ageHours: 24 * (2));

        var token = await Token(engineer.Mind);

        foreach (var viewer in new[] { ServerSession!, hop.Session })
        {
            var answer = await View(viewer, token);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
                Assert.That(answer.Data!.Full, Is.True);
                Assert.That(answer.Data.Standing.Keys, Is.EquivalentTo(AllDepartments));
                Assert.That(answer.Data.Standing[Engineering], Is.EqualTo(2));
                Assert.That(answer.Data.Standing[Medical], Is.EqualTo(1));
                Assert.That(answer.Data.History.Select(row => (row.Department, row.Amount)),
                    Is.EqualTo(new[] { (Medical, 1), (Engineering, 2) }));
            }
        }

        // A head is crew like anyone else to the Captain.
        var head = await View(ServerSession!, await Token(chief.Mind));
        Assert.That(head.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(head.Data!.JobId, Is.EqualTo(ChiefEngineer));
    }

    [Test]
    [Description("Nobody but an authority opens anyone's record.")]
    public async Task NobodyElseCanView()
    {
        await OpenIssuing();
        await PlayerAs(Passenger);
        var engineer = await MakeCrew(StationEngineer);
        var colleague = await MakeCrew(StationEngineer);

        await Seed(engineer.User, null, 2, Engineering);
        var token = await Token(engineer.Mind);

        AssertRefused(await View(ServerSession!, token), "a passenger");
        AssertRefused(await View(colleague.Session, token), "a station engineer");
        AssertRefused(await View(engineer.Session, token), "the owner, who has their own window for it");

        await Server.WaitAssertion(() => Assert.That(Merits.GetRoundStats().Views, Is.Zero));
    }

    [Test]
    [Description("An authority who could not record an entry cannot open a record either: dead, a ghost, or in a cyborg chassis.")]
    public async Task UnfitAuthorityCannotView()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var dead = await MakeCrew(ChiefEngineer);
        var borged = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var token = await Token(engineer.Mind);

        // All three may, while they are fit.
        foreach (var viewer in new[] { ServerSession!, dead.Session, borged.Session })
        {
            Assert.That((await View(viewer, token)).Status, Is.EqualTo(MeritViewStatus.Ok));
        }

        await KillCrew(dead.Mind);
        AssertRefused(await View(dead.Session, token), "a dead head");

        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates;
            var chassis = SSpawnAtPosition(BorgChassis, coordinates);
            Assert.That(SEntMan.HasComponent<BorgChassisComponent>(chassis));
            Minds.TransferTo(borged.Mind, chassis);
            Assert.That(SEntMan.GetComponent<MindComponent>(borged.Mind).OwnedEntity, Is.EqualTo(chassis));
        });
        await RunTicksSync(2);
        AssertRefused(await View(borged.Session, token), "a head in a cyborg chassis");

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<GhostSystem>().OnGhostAttempt(PlayerMind(), false, forced: true), Is.True);
        });
        await RunTicksSync(5);
        AssertRefused(await View(ServerSession!, token), "a ghost");

        await Server.WaitAssertion(() =>
        {
            var stats = Merits.GetRoundStats();
            Assert.That((stats.Views, stats.Viewers), Is.EqualTo((3, 3)));
        });
    }

    [Test]
    [Description("Others see voided entries and entries undone at a round end, each with its status. The exam is a flag, not an entry. The owner still sees their own entries.")]
    public async Task ShowsVoidedAndUndone()
    {
        await OpenIssuing();

        // The test client is the one looked at, so that its own window can be compared.
        var target = await PlayerAs(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);

        await Seed(PlayerUser, null, 2, Engineering, ageHours: 24 * 5);
        var voided = await Seed(PlayerUser, null, 1, Engineering, ageHours: 24 * 4);
        var undone = await Seed(PlayerUser, null, 1, Engineering, ageHours: 24 * 3);

        Assert.That(await RunOnServer(() => Merits.AdminToggleVoided(voided.Id)), Is.True);
        var result = await RunOnServer(() => Manager.SetStatus(PlayerUser, new[] { undone.Id }, StandingChangeStatus.Undone, StandingChangeStatus.Applied));
        Assert.That(result?.Changed, Has.Count.EqualTo(1));

        Assert.That(await RunOnServer(() => SEntMan.System<MeritExamSystem>().AdminPass(PlayerUser, MeritMath.ExamId, "Test Admin")), Is.True);

        var answer = await View(chief.Session, await Token(target));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(answer.Data!.History.Select(row => (row.Amount, row.Kind, row.Status)),
                Is.EquivalentTo(new[]
                {
                    (2, StandingChangeKind.Award, StandingChangeStatus.Applied),
                    (1, StandingChangeKind.Award, StandingChangeStatus.Voided),
                    (1, StandingChangeKind.Award, StandingChangeStatus.Undone),
                }));
            Assert.That(answer.Data.ExamsPassed, Is.EqualTo(new[] { MeritMath.ExamId }));
            Assert.That(answer.Data.Standing[Engineering], Is.EqualTo(2), "What counts among the shown adds up to the points.");
        }

        // The owner's own record lists all of them.
        await Client.WaitPost(() => _clientMerits.RequestState());
        await RunTicksSync(5);

        var own = _clientMerits.State;
        Assert.That(own, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(own!.History, Has.Count.EqualTo(3));
            Assert.That(own.History.Count(row => row.Status == StandingChangeStatus.Voided), Is.EqualTo(1));
            Assert.That(own.History.Count(row => row.Status == StandingChangeStatus.Undone), Is.EqualTo(1));
            Assert.That(own.Exams.Where(exam => exam.Passed).Select(exam => exam.Exam), Is.EqualTo(new[] { MeritMath.ExamId }));
            Assert.That(own.Standing[Engineering], Is.EqualTo(2));
        }
    }

    [Test]
    [Description("A department head is told of the command exam and the exams of their own department only; the Captain of all of them.")]
    public async Task PassedExamsShownByRank()
    {
        await OpenIssuing();

        var target = await PlayerAs(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var captain = await MakeCrew(Captain);

        foreach (var exam in new[] { MeritMath.ExamId, "Engineering", "Security" })
        {
            Assert.That(await RunOnServer(() => SEntMan.System<MeritExamSystem>().AdminPass(PlayerUser, exam, "Test Admin")), Is.True);
        }

        var forChief = await View(chief.Session, await Token(target));
        var forCaptain = await View(captain.Session, await Token(target));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forChief.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(forChief.Data!.ExamsPassed, Is.EqualTo(new[] { MeritMath.ExamId, "Engineering" }));
            Assert.That(forCaptain.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(forCaptain.Data!.ExamsPassed, Is.EqualTo(new[] { MeritMath.ExamId, "Engineering", "Security" }));
        }
    }

    [Test]
    [Description("An administrative entry is shown with its amount and without the admin's name.")]
    public async Task AdminRowsCarryNoName()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        Assert.That(await Grant(engineer.User, Engineering, 4), Is.True);

        var stored = (await Rows(engineer.User)).Single();
        Assert.That(stored.AuthorName, Is.EqualTo("Test Admin"), "The stored row must hold a name, or this test proves nothing.");

        var answer = await View(ServerSession!, await Token(engineer.Mind));
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));

        var row = answer.Data!.History.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Kind, Is.EqualTo(StandingChangeKind.Admin));
            Assert.That(row.Amount, Is.EqualTo(4));
            Assert.That(row.Department, Is.EqualTo(Engineering));
            Assert.That(row.AuthorName, Is.Null);
            Assert.That(answer.Data.Standing[Engineering], Is.EqualTo(4));
        }

        // Nor is the name sent to the person the entry is about.
        Assert.That(await Grant(PlayerUser, Engineering, 2), Is.True);
        await Client.WaitPost(() => _clientMerits.RequestState());
        await RunTicksSync(5);
        Assert.That(_clientMerits.State!.History.Single().AuthorName, Is.Null);
    }

    [Test]
    [Description("What a viewer is sent holds no row id and no account id.")]
    public async Task ViewCarriesNoIds()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);

        var (success, message, _) = await Change(captain.Mind, engineer.Mind, Engineering, 2, "kept the engine running");
        Assert.That(success, Is.True, message);
        await Seed(engineer.User, captain.User, 1, Engineering, ageHours: 24 * (2));

        var stored = await Rows(engineer.User);
        Assert.That(stored.Select(row => row.Id), Is.All.Positive);
        Assert.That(stored.Select(row => row.AuthorUserId), Is.All.EqualTo(captain.User.UserId));

        var answer = await View(ServerSession!, await Token(engineer.Mind));
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));

        var data = answer.Data!;
        Assert.That(data.History, Has.Count.EqualTo(2));
        Assert.That(data.History.Select(row => row.Id), Is.All.Zero);
        var noted = data.History.Single(row => row.Amount == 2);
        Assert.That(noted.Reason, Is.EqualTo("kept the engine running"));
        Assert.That(noted.AuthorName, Is.Not.Null.And.Not.Empty, "The author's character name is part of an entry.");

        var text = JsonSerializer.Serialize(data, new JsonSerializerOptions { IncludeFields = true })
                   + data
                   + string.Join(' ', data.History.Select(row => row.ToString()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("kept the engine running"), "The serialised text must hold the data, or this test proves nothing.");
            Assert.That(text, Does.Not.Contain(engineer.User.UserId.ToString()).IgnoreCase);
            Assert.That(text, Does.Not.Contain(captain.User.UserId.ToString()).IgnoreCase);
            Assert.That(text, Does.Not.Contain(PlayerUser.UserId.ToString()).IgnoreCase);
            Assert.That(text, Does.Not.Contain(engineer.Session.Name), "Nor an account name.");
            Assert.That(text, Does.Not.Contain(captain.Session.Name));
        }
    }

    [Test]
    [Description("A change that carries an antagonist mark reads like any other until the round ends: the mark never leaves the server.")]
    public async Task MarkedRowsReadLikeAnyOther()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Seed(engineer.User, null, 5, Engineering, ageHours: 0, roundId: Ticker.RoundId, antag: true);
        Assert.That((await Issue(chief, engineer.Mind, demerit: true, count: 2)).Success, Is.True);

        var answer = await View(ServerSession!, await Token(engineer.Mind));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(answer.Data!.History.Select(row => row.Amount), Is.EquivalentTo(new[] { -2, 5 }));
            Assert.That(answer.Data.History.Select(row => row.Status), Is.All.EqualTo(StandingChangeStatus.Applied));
            Assert.That(answer.Data.Standing[Engineering], Is.EqualTo(3), "A change counts at once.");
            Assert.That((answer.Data.PlusLeft, answer.Data.MinusLeft), Is.EqualTo((7, 0)));

            var text = JsonSerializer.Serialize(answer.Data, new JsonSerializerOptions { IncludeFields = true });
            Assert.That(text, Does.Not.Contain("ntag"), "Nothing about antagonists is part of what a viewer is sent.");
        }
    }

    [Test]
    [Description("The record of someone who has disconnected is read from the database, entries recorded after they left included.")]
    public async Task OfflineReceiverIsReadFromDatabase()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Seed(engineer.User, null, 2, Engineering, ageHours: 24 * (3));
        await Seed(engineer.User, null, 1, Medical, ageHours: 24 * (2));

        await Server.RemoveDummySession(engineer.Session);
        await RunTicksSync(5);
        Assert.That(Manager.IsLoaded(engineer.User), Is.False, "The rows are still in memory, so this test proves nothing.");

        var (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.True, message);

        var answer = await View(ServerSession!, await Token(engineer.Mind));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(answer.Data!.History.Select(row => (row.Amount, row.Status)),
                Is.EqualTo(new[] { (1, StandingChangeStatus.Applied), (2, StandingChangeStatus.Applied) }));
            Assert.That(answer.Data.Standing.Keys, Is.EquivalentTo(new[] { Engineering }));
            Assert.That(answer.Data.Standing[Engineering], Is.EqualTo(3));
            Assert.That(answer.Data.PlusLeft, Is.EqualTo(6));
        }

        // Nothing of it was kept.
        Assert.That(Manager.IsLoaded(engineer.User), Is.False);
    }

    /// <summary>
    /// A head, an engineer of theirs who has disconnected, and a view of that engineer's record whose
    /// database read is held open.
    /// </summary>
    private async Task<(
        (ICommonSession Session, EntityUid Mind, NetUserId User) Viewer,
        (ICommonSession Session, EntityUid Mind, NetUserId User) Target,
        (Task<MeritViewResultEvent> Answer, TaskCompletionSource Gate) Held)> HoldOfflineView()
    {
        await OpenIssuing();
        await PlayerAs(Passenger);
        var viewer = await MakeCrew(ChiefEngineer);
        var target = await MakeCrew(StationEngineer);

        await Seed(target.User, null, 2, Engineering);
        var token = await Token(target.Mind);

        // Open to the viewer while the engineer is connected.
        Assert.That((await View(viewer.Session, token)).Status, Is.EqualTo(MeritViewStatus.Ok));

        await Server.RemoveDummySession(target.Session);
        await RunTicksSync(5);
        Assert.That(Manager.IsLoaded(target.User), Is.False);

        return (viewer, target, await HoldView(viewer.Session, token));
    }

    [Test]
    [Description("Everything is checked again when the database has answered. Nothing changed: the record is sent.")]
    public async Task ViewIsRecheckedAfterTheDatabase()
    {
        var (_, _, held) = await HoldOfflineView();

        var answer = await ReleaseView(held);
        Assert.That(answer, Is.Not.Null);
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(answer.Data!.History, Has.Count.EqualTo(1));
    }

    [Test]
    [Description("The round ended while the database answered: refused.")]
    public async Task ViewIsRecheckedAfterTheDatabaseRoundEnd()
    {
        var (_, _, held) = await HoldOfflineView();

        await Server.WaitPost(() => Ticker.EndRound());
        await RunTicksSync(5);
        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));

        AssertRefused(await ReleaseView(held), "after the round ended");
    }

    [Test]
    [Description("A new round began while the database answered: refused, and nothing of the old round is sent under a token of the new one.")]
    public async Task ViewIsRecheckedAfterTheDatabaseNewRound()
    {
        var (viewer, target, held) = await HoldOfflineView();
        var roundId = Ticker.RoundId;

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(30);
        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(Ticker.RoundId, Is.GreaterThan(roundId));

        // Someone new, whom a reused token could point at.
        var newcomer = await MakeCrew(StationEngineer);
        await Seed(newcomer.User, null, 3, Engineering);

        var answer = await ReleaseView(held);
        AssertRefused(answer, "in the next round");

        // And the old token opens nothing now, also for a head of the new round.
        await Server.WaitPost(() => SetJob(viewer.Session.GetMind()!.Value, ChiefEngineer));
        AssertRefused(await View(viewer.Session, answer.Token), "the old token");
        Assert.That(await Token(newcomer.Mind), Is.Not.EqualTo(answer.Token));
        Assert.That(target.User, Is.Not.EqualTo(newcomer.User));
    }

    [Test]
    [Description("The viewer died while the database answered: refused.")]
    public async Task ViewIsRecheckedAfterTheDatabaseViewerDied()
    {
        var (viewer, _, held) = await HoldOfflineView();

        await KillCrew(viewer.Mind);

        AssertRefused(await ReleaseView(held), "a viewer who died");
    }

    [Test]
    [Description("The person was moved out of the viewer's department while the database answered: refused.")]
    public async Task ViewIsRecheckedAfterTheDatabaseTargetMoved()
    {
        var (_, target, held) = await HoldOfflineView();

        var card = EntityUid.Invalid;
        await Server.WaitAssertion(() => card = SpawnCard(target.Mind));
        await WriteJob(card, StationEngineer, MedicalDoctor);
        Assert.That(await DepartmentOf(target.Mind), Is.EqualTo(Medical), "The engineer was not moved, so this test proves nothing.");

        AssertRefused(await ReleaseView(held), "someone moved to another department");
    }

    [Test]
    [Description("The viewer left while the database answered: nothing is sent and nothing fails.")]
    public async Task ViewIsRecheckedAfterTheDatabaseViewerLeft()
    {
        var (viewer, _, held) = await HoldOfflineView();

        await Server.RemoveDummySession(viewer.Session);
        await RunTicksSync(5);

        var answer = await ReleaseView(held);
        Assert.That(answer, Is.Null, "Nothing may be sent to a player who has left.");
        Assert.That(held.Answer.IsCompletedSuccessfully, Is.True);
    }

    [Test]
    [Description("A roster token belongs to one round: in the next it stands for nobody.")]
    public async Task TokensAreNotReusedAcrossRounds()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);

        var old = await Token(engineer.Mind);
        Assert.That((await View(ServerSession!, old)).Status, Is.EqualTo(MeritViewStatus.Ok));

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(30);
        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

        await PlayerAs(Captain);
        var newcomer = await MakeCrew(MedicalDoctor);

        AssertRefused(await View(ServerSession!, old), "a token of the last round");

        var fresh = await Token(newcomer.Mind);
        Assert.That(fresh, Is.GreaterThan(old), "Tokens run on across rounds; none is handed out twice.");

        var answer = await View(ServerSession!, fresh);
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(answer.Data!.JobId, Is.EqualTo(MedicalDoctor));

        await Server.WaitAssertion(() =>
            Assert.That(Merits.GetRoundStats().Views, Is.EqualTo(1), "The count of views starts anew with the round."));
    }

    [Test]
    [Description("One request per half second and one database read at a time, per player. A request is always answered.")]
    public async Task ViewRateLimit()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var online = await MakeCrew(StationEngineer);
        var offline = await MakeCrew(StationEngineer);
        var other = await MakeCrew(ChiefEngineer);

        var onlineToken = await Token(online.Mind);
        var offlineToken = await Token(offline.Mind);

        await Server.RemoveDummySession(offline.Session);
        await RunTicksSync(5);

        // Two requests in one tick.
        await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));
        Task<MeritViewResultEvent> first = null!;
        Task<MeritViewResultEvent> second = null!;
        await Server.WaitPost(() =>
        {
            first = Merits.HandleView(ServerSession!, onlineToken);
            second = Merits.HandleView(ServerSession!, onlineToken);
        });

        Assert.That((await first).Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That((await second).Status, Is.EqualTo(MeritViewStatus.Busy));
        Assert.That((await second).Data, Is.Null);
        Assert.That((await second).Token, Is.EqualTo(onlineToken));

        // The limit is per player.
        Assert.That((await View(other.Session, onlineToken, wait: false)).Status, Is.EqualTo(MeritViewStatus.Ok));

        // While a read is in flight, also after the interval has passed.
        var held = await HoldView(ServerSession!, offlineToken);
        var during = await View(ServerSession!, onlineToken);
        Assert.That(during.Status, Is.EqualTo(MeritViewStatus.Busy));
        Assert.That(during.Data, Is.Null);

        Assert.That((await View(other.Session, onlineToken)).Status, Is.EqualTo(MeritViewStatus.Ok), "Another player is not held up.");

        var answer = await ReleaseView(held);
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));

        // The mark is gone.
        Assert.That((await View(ServerSession!, onlineToken)).Status, Is.EqualTo(MeritViewStatus.Ok));

        // Also when the read failed.
        await Server.WaitPost(() => Manager.BeforeOfflineReadForTest = _ => throw new InvalidOperationException("The database is away."));
        try
        {
            var failed = await View(ServerSession!, offlineToken);
            Assert.That(failed.Status, Is.EqualTo(MeritViewStatus.Unavailable));
            Assert.That(failed.Data, Is.Null);
        }
        finally
        {
            await Server.WaitPost(() => Manager.BeforeOfflineReadForTest = null);
        }

        Assert.That((await View(ServerSession!, offlineToken)).Status, Is.EqualTo(MeritViewStatus.Ok));

        await Server.WaitAssertion(() =>
        {
            var stats = Merits.GetRoundStats();
            Assert.That((stats.Views, stats.Viewers), Is.EqualTo((6, 2)), "A busy or failed request is no view.");
        });
    }

    [Test]
    [Description("The auditor's reward line is shown to the account that earned it and to no other rank holder, as the report lines are; a verdict's line is shown as before.")]
    public async Task AuditorRewardLineIsNotShownToOfficers()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AuditReportsPerPoint, 1);
        var mind = await PlayerAs(StationEngineer);
        var captain = await MakeCrew(Captain);

        await RunOnServer(async () =>
        {
            await Merits.RecordAuditReport(PlayerUser, "Auditor", "accepted report", "reward line");
            await Merits.ApplyAuditVerdict(new[] { (mind, PlayerUser) }, Engineering, 2, "Auditor", "verdict line");
            return true;
        });

        var answer = await View(captain.Session, await Token(mind));
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(answer.Data!.History.Select(row => row.Reason), Is.EqualTo(new[] { "verdict line" }));

        await Client.WaitPost(() => _clientMerits.RequestState());
        await RunTicksSync(5);
        Assert.That(_clientMerits.State!.History.Select(row => row.Reason),
            Is.EquivalentTo(new[] { "accepted report", "reward line", "verdict line" }));
    }

    [Test]
    [Description("Two characters of one account must not open the same history or stand in the roster with the same points: only the newest is listed and can be opened.")]
    public async Task OnlyTheNewestCharacterOfAnAccountIsOpenable()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);

        var oldToken = await Token(engineer.Mind);
        Assert.That((await View(ServerSession!, oldToken)).Status, Is.EqualTo(MeritViewStatus.Ok));

        var second = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            second = MakeSecondCharacter(engineer.User, "Second Character", MedicalDoctor);
            Assert.That(Merits.TryGetReceiver(engineer.Mind, out var account, out _), Is.True, "The first character is still crew.");
            Assert.That(account, Is.EqualTo(engineer.User));
        });
        await RunTicksSync(2);

        var newToken = await Token(second);
        await Server.WaitAssertion(() =>
        {
            var listed = Merits.GetAuthorityData(ServerSession!)!.Roster.Select(row => row.Token).ToList();
            Assert.That(listed, Does.Contain(newToken));
            Assert.That(listed, Does.Not.Contain(oldToken), "One roster line per account.");
        });

        var older = await View(ServerSession!, oldToken);
        Assert.That(older.Status, Is.EqualTo(MeritViewStatus.Unavailable));
        Assert.That(older.Data, Is.Null);

        var newer = await View(ServerSession!, await Token(second));
        Assert.That(newer.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(newer.Data!.Name, Is.EqualTo("Second Character"));
        Assert.That(newer.Data.History, Has.Count.EqualTo(1));
    }

    [Test]
    [Description("A head who had a record open loses it when the person is moved to another department; the new head gains it.")]
    public async Task OldHeadLosesTheRecordAfterAMove()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);

        await Seed(engineer.User, null, 2, Engineering);
        await Seed(engineer.User, null, 1, Medical);
        var token = await Token(engineer.Mind);

        Assert.That((await View(ServerSession!, token)).Status, Is.EqualTo(MeritViewStatus.Ok));
        AssertRefused(await View(cmo.Session, token), "the head of another department");

        var card = EntityUid.Invalid;
        await Server.WaitAssertion(() => card = SpawnCard(engineer.Mind));
        await WriteJob(card, StationEngineer, MedicalDoctor);

        AssertRefused(await View(ServerSession!, token), "the head they left");

        var answer = await View(cmo.Session, token);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(MeritMath.HeaderDepartment(answer.Data!.Departments), Is.EqualTo(Medical));
            Assert.That(answer.Data.MovedFrom, Is.EqualTo(StationEngineer), "The record names the job they joined as.");
            Assert.That(answer.Data.JobId, Is.EqualTo(MedicalDoctor), "The record names the job they hold now.");
            // The award in the new department and the line of the job change; nothing of Engineering.
            Assert.That(answer.Data.History.Select(row => row.Department), Is.EqualTo(new[] { Medical, Medical }));
            Assert.That(answer.Data.History.Count(row => row.Kind == StandingChangeKind.JobChange), Is.EqualTo(1));
        }

        // The old head's roster no longer offers them: that is what empties the window.
        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.GetAuthorityData(ServerSession!)!.Roster.Select(row => row.Token), Does.Not.Contain(token));
            Assert.That(Merits.GetAuthorityData(cmo.Session)!.Roster.Select(row => row.Token), Does.Contain(token));
        });

        await RunTicksSync(5);
        Assert.That(_clientMerits.State?.Authority, Is.Not.Null);
        Assert.That(_clientMerits.State!.Authority!.Roster.Select(row => row.Token), Does.Not.Contain(token),
            "The old head's client was not told.");
    }

    [Test]
    [Description("A station AI that joined the way players do changes points, opens records and changes jobs, without a PDA, and the Captain reaches the AI.")]
    public async Task StationAiViewsAndMoves()
    {
        await OpenIssuing();
        await PlayerAs(Passenger);
        var ai = await MakeRealAi();
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(ai.Mind, out var rank), Is.True);
            Assert.That(rank.Kind, Is.EqualTo(MeritRankKind.Top));

            var authority = Merits.GetAuthorityData(ai.Session);
            Assert.That(authority, Is.Not.Null, "A real station AI is not offered the crew.");
            Assert.That(authority!.MovesLeft, Is.EqualTo(10));
            Assert.That(authority.NeedsPda, Is.False, "The station AI has no PDA to be bound to.");
            Assert.That(authority.Pda, Is.Null);
            Assert.That(authority.Roster.Select(row => row.Token), Does.Contain(Merits.GetToken(engineer.Mind)));
        });

        var (success, message) = await Issue(ai.Mind, engineer.Mind, count: 3);
        Assert.That(success, Is.True, message);

        var token = await Token(engineer.Mind);
        var answer = await View(ai.Session, token);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
            Assert.That(answer.Data!.Full, Is.True);
            Assert.That(answer.Data.History, Has.Count.EqualTo(2));
            Assert.That(answer.Data.PlusLeft, Is.EqualTo(1), "Three of the four points of the pool are used.");
        }

        var moved = await Move(ai.Session, token, MedicalDoctor, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));

        // The Captain reaches the AI: it has points of its own, in Silicon.
        await Server.WaitPost(() => SetJob(PlayerMind(), Captain));
        var aiRecord = await View(ServerSession!, await Token(ai.Mind));
        Assert.That(aiRecord.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(aiRecord.Data!.Departments, Does.Contain(Silicon));
    }
}
