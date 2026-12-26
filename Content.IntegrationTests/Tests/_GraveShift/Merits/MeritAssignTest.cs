// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.PDA;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Job changes: the job a character holds in the service record for the rest of the round, set with the crew
/// ledger of a rank holder or following a job written to the character's own card at the ID card console.
/// </summary>
[TestOf(typeof(MeritSystem))]
public sealed class MeritAssignTest : MeritGameTest
{
    private static readonly EntProtoId IdConsole = "ComputerId";
    private static readonly EntProtoId CaptainCard = "CaptainIDCard";
    private static readonly EntProtoId PassengerCard = "PassengerIDCard";

    private const string Chemist = "Chemist";
    private const string Janitor = "Janitor";

    /// <summary>
    /// The history lines of job changes an account has, newest first.
    /// </summary>
    private async Task<List<Content.Server.Database.StandingChange>> MoveRows(NetUserId user)
    {
        return (await Rows(user)).Where(row => row.Kind == (int) StandingChangeKind.JobChange).ToList();
    }

    /// <summary>
    /// The awards and deductions an account has, newest first, as department and amount.
    /// </summary>
    private async Task<List<(string Department, int Amount)>> PointRows(NetUserId user)
    {
        return (await Rows(user))
            .Where(row => row.Kind is (int) StandingChangeKind.Award or (int) StandingChangeKind.Deduction)
            .Select(row => (row.Department, row.Amount))
            .ToList();
    }

    private EntityUid PlayerMindNow()
    {
        return ServerSession!.GetMind()!.Value;
    }

    /// <summary>
    /// Deletes the station record of a card, as cryostorage, a clerical error or an admin does, and checks
    /// that the card then stands for no job at all. Must run on the server thread.
    /// </summary>
    private void RemoveRecordOf(EntityUid card)
    {
        var key = SEntMan.GetComponent<StationRecordKeyStorageComponent>(card).Key;
        Assert.That(key, Is.Not.Null);
        Assert.That(_records.RemoveRecord(key!.Value), Is.True);
        Assert.That(RecordJob(card), Is.Null);
    }

    private static void AssertNoView(MeritViewResultEvent answer)
    {
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Refused));
        Assert.That(answer.Data, Is.Null);
    }

    [SidedDependency(Side.Server)] private ItemSlotsSystem _slots = default!;
    [SidedDependency(Side.Server)] private StationRecordsSystem _records = default!;

    /// <summary>
    /// The roster line an authority is sent for a mind, null when they are not offered it.
    /// </summary>
    private async Task<MeritRosterEntry> RosterLine(ICommonSession authority, EntityUid mind)
    {
        MeritRosterEntry line = null;
        await Server.WaitPost(() =>
        {
            var token = Merits.GetToken(mind);
            line = Merits.GetAuthorityData(authority)?.Roster.FirstOrDefault(row => row.Token == token);
        });
        return line;
    }

    private async Task<bool> IsAuthority(EntityUid mind)
    {
        var authority = false;
        await Server.WaitPost(() => authority = Merits.TryGetRank(mind, out _));
        return authority;
    }

    private async Task<int> Moves()
    {
        var moves = 0;
        await Server.WaitPost(() => moves = Merits.GetRoundStats().Moves);
        return moves;
    }

    /// <summary>
    /// The admin log lines the service record has written about job changes.
    /// </summary>
    private List<(LogImpact Impact, string Text)> MoveLog()
    {
        return Merits.RecentLog.Where(line => line.Text.Contains("ID card console") || line.Text.Contains(" moved ")).ToList();
    }

    /// <summary>
    /// Puts an ID card console on the station and a character's own card into its target slot.
    /// Must run on the server thread.
    /// </summary>
    private (EntityUid Console, IdCardConsoleComponent Comp, EntityUid Card) ConsoleWithCardOf(EntityUid mind)
    {
        var coordinates = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates;
        var console = SSpawnAtPosition(IdConsole, coordinates);
        var comp = SEntMan.GetComponent<IdCardConsoleComponent>(console);

        var card = SpawnCard(mind);
        Assert.That(Inventories.TryGetSlotEntity(Body(mind), "id", out var item), Is.True);
        if (SEntMan.TryGetComponent<PdaComponent>(item, out var pda))
        {
            Assert.That(_slots.TryEject(item!.Value, pda.IdSlot, null, out var ejected), Is.True, "The card did not come out of the PDA.");
            Assert.That(ejected, Is.EqualTo(card));
        }

        Assert.That(_slots.TryInsert(console, comp.TargetIdSlot, card, null), Is.True, "The card did not go into the console.");
        Assert.That(comp.TargetIdSlot.Item, Is.EqualTo(card));
        return (console, comp, card);
    }

    /// <summary>
    /// Puts a new card into the privileged slot of a console. Must run on the server thread.
    /// </summary>
    private void Authorise(EntityUid console, IdCardConsoleComponent comp, EntProtoId cardProto)
    {
        var coordinates = SEntMan.GetComponent<TransformComponent>(console).Coordinates;
        var card = SSpawnAtPosition(cardProto, coordinates);
        Assert.That(_slots.TryInsert(console, comp.PrivilegedIdSlot, card, null), Is.True, "The privileged card did not go in.");
    }

    /// <summary>
    /// Presses Save at the console, as the window does. Must run on the server thread.
    /// </summary>
    private void Save(EntityUid console, string job, params string[] access)
    {
        SaveAs(ServerSession!.AttachedEntity!.Value, console, job, access);
    }

    private void SaveAs(EntityUid actor, EntityUid console, string job, params string[] access)
    {
        SaveTitled(actor, console, "Some Title", job, access);
    }

    /// <summary>
    /// The same with a job title of the test's choice.
    /// </summary>
    private void SaveTitled(EntityUid actor, EntityUid console, string title, string job, params string[] access)
    {
        var message = new IdCardConsoleComponent.WriteToTargetIdMessage(
            "Some Name",
            title,
            access.Select(tag => new ProtoId<AccessLevelPrototype>(tag)).ToList(),
            job == null ? (ProtoId<JobPrototype>?) null : new ProtoId<JobPrototype>(job))
        {
            Actor = actor,
        };

        SEntMan.EventBus.RaiseLocalEvent(console, message);
    }

    /// <summary>
    /// The job the console's window is told the card stands for. Must run on the server thread.
    /// </summary>
    private string ShownJob(EntityUid console)
    {
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        Assert.That(ui.TryGetUiState<IdCardConsoleComponent.IdCardConsoleBoundUserInterfaceState>(console,
            IdCardConsoleComponent.IdCardConsoleUiKey.Key,
            out var state), Is.True, "The console sent its window nothing.");
        return state!.TargetIdJobPrototype.Id;
    }

    /// <summary>
    /// The job the station record of a card names, null when the card has no record.
    /// Must run on the server thread.
    /// </summary>
    private string RecordJob(EntityUid card)
    {
        return SEntMan.TryGetComponent<StationRecordKeyStorageComponent>(card, out var storage)
               && storage.Key is { } key
               && _records.TryGetRecord<GeneralStationRecord>(key, out var record)
            ? record.JobPrototype
            : null;
    }

    /// <summary>
    /// The job title the station record of a card shows. Must run on the server thread.
    /// </summary>
    private string RecordTitle(EntityUid card)
    {
        return SEntMan.TryGetComponent<StationRecordKeyStorageComponent>(card, out var storage)
               && storage.Key is { } key
               && _records.TryGetRecord<GeneralStationRecord>(key, out var record)
            ? record.JobTitle
            : null;
    }

    /// <summary>
    /// Gives the station record of a card a job title of its own. Must run on the server thread.
    /// </summary>
    private void SetRecordTitle(EntityUid card, string title)
    {
        var key = SEntMan.GetComponent<StationRecordKeyStorageComponent>(card).Key!.Value;
        Assert.That(_records.TryGetRecord<GeneralStationRecord>(key, out var record), Is.True);
        record!.JobTitle = title;
        _records.Synchronize(key);
    }

    #region ID card console

    [Test]
    [Description("A job written to a character's own card at the ID card console moves them in the service record: the job, who their head is, where points go from then on, and one history line.")]
    public async Task ConsoleJobChangeMovesTheRecord()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);

        // Recorded before the move.
        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);
        Assert.That(await RosterLine(cmo.Session, engineer.Mind), Is.Null);

        await WriteJob(await Card(engineer.Mind), StationEngineer, MedicalDoctor);

        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
        Assert.That(await Moves(), Is.EqualTo(1));

        var line = await RosterLine(cmo.Session, engineer.Mind);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line, Is.Not.Null, "The new head is not offered the person.");
            Assert.That(line!.Departments.FirstOrDefault(), Is.EqualTo(Medical));
            Assert.That(line.MovedFrom, Is.EqualTo(StationEngineer));
            Assert.That(line.JobId, Is.EqualTo(MedicalDoctor));
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Null, "The old head is still offered the person.");

            var own = await RosterLine(ServerSession!, engineer.Mind);
            Assert.That(own?.Departments.FirstOrDefault(), Is.EqualTo(Medical));
            Assert.That(own?.MovedFrom, Is.EqualTo(StationEngineer));
        }

        // The old head can no longer change their points; the Captain's go to the new department.
        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        (success, message) = await Issue(captain, engineer.Mind);
        Assert.That(success, Is.True, message);

        Assert.That(await PointRows(engineer.User),
            Is.EqualTo(new[] { (Medical, 1), (Engineering, 1) }),
            "The entry of before the move must stay where it was recorded.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(1));
            Assert.That(await Standing(engineer.User, Medical), Is.EqualTo(1));

            // The history line: from, to, and the console in place of a name.
            var moves = await MoveRows(engineer.User);
            Assert.That(moves, Has.Count.EqualTo(1));
            Assert.That(moves[0].JobFrom, Is.EqualTo(StationEngineer));
            Assert.That(moves[0].JobTo, Is.EqualTo(MedicalDoctor));
            Assert.That(moves[0].Department, Is.EqualTo(Medical));
            Assert.That(moves[0].Amount, Is.Zero);
            Assert.That(moves[0].Applied, Is.Zero);
            Assert.That(moves[0].AuthorName, Is.EqualTo(Text("merits-move-author-console")));
            Assert.That(moves[0].AuthorJob, Is.Null);
            Assert.That(moves[0].Reason, Is.EqualTo(Text("merits-move-reason-console")));
        }
    }

    [Test]
    [Description("The real console: Save with a job moves the owner of the card, also when the access part of the same write is refused. Without an authorised card nothing happens.")]
    public async Task ConsoleWriteThroughTheRealConsole()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Passenger);
        var engineer = await MakeCrew(StationEngineer);

        var console = EntityUid.Invalid;
        var card = EntityUid.Invalid;
        IdCardConsoleComponent comp = null;

        await Server.WaitAssertion(() =>
        {
            (console, comp, card) = ConsoleWithCardOf(engineer.Mind);
            Assert.That(RecordJob(card), Is.Not.Null.And.Not.EqualTo(MedicalDoctor), "The card needs a station record naming another job.");

            // No card in the privileged slot.
            Save(console, MedicalDoctor);
        });
        await RunTicksSync(2);

        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer), "A write without an authorised card moved someone.");
        Assert.That(await Moves(), Is.Zero);

        await Server.WaitAssertion(() =>
        {
            Assert.That(RecordJob(card), Is.Not.EqualTo(MedicalDoctor));
            Authorise(console, comp, CaptainCard);

            // The access list names a tag the console does not know: that part of the write is refused,
            // after the job has been written.
            Save(console, MedicalDoctor, "NotAnAccessLevel");
            Assert.That(RecordJob(card), Is.EqualTo(MedicalDoctor), "The console did not write the job.");
        });
        await RunTicksSync(2);

        var doctorText = await JobText(MedicalDoctor);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
            Assert.That(await Moves(), Is.EqualTo(1));
            Assert.That(NoticesOf(engineer.Session),
                Is.EqualTo(new[]
                {
                    SLoc.GetString("merits-move-notice-console", ("job", doctorText), ("department", DepartmentText(Medical))),
                }));
        }

        // Saving again with the same job moves nobody and tells nobody.
        await Server.WaitPost(() => Save(console, MedicalDoctor));
        await RunTicksSync(2);
        Assert.That(await Moves(), Is.EqualTo(1));
        Assert.That(NoticesOf(engineer.Session), Has.Count.EqualTo(1));

        // Another job of the department they joined in: a job change like any other.
        await Server.WaitPost(() => Save(console, AtmosphericTechnician));
        await RunTicksSync(2);
        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(AtmosphericTechnician));
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
        Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.Null, "A Passenger is sent no roster.");

        // And back to the job they joined as.
        await Server.WaitPost(() => Save(console, StationEngineer));
        await RunTicksSync(2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));
            Assert.That(await Moves(), Is.EqualTo(3));
            Assert.That((await MoveRows(engineer.User)).Select(row => (row.JobFrom, row.JobTo)),
                Is.EqualTo(new[]
                {
                    (AtmosphericTechnician, StationEngineer),
                    (MedicalDoctor, AtmosphericTechnician),
                    (StationEngineer, MedicalDoctor),
                }));
        }
    }

    [Test]
    [Description("An antagonist writing their own card at the console: the card changes, the crew manifest and the service record keep the old job, and the admin log says so.")]
    public async Task AntagonistWritingTheirOwnCardKeepsTheRecords()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);
        await MakeAntagonist(mind);

        var console = EntityUid.Invalid;
        var card = EntityUid.Invalid;
        IdCardConsoleComponent comp = null;
        string job = null;
        string title = null;

        await Server.WaitAssertion(() =>
        {
            (console, comp, card) = ConsoleWithCardOf(mind);
            job = RecordJob(card);
            title = RecordTitle(card);
            Assert.That(job, Is.Not.Null.And.Not.EqualTo(MedicalDoctor), "The card needs a station record naming another job.");
            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor, "Medical");

            var id = SEntMan.GetComponent<IdCardComponent>(card);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(id.LocalizedJobTitle, Is.EqualTo("Some Title"));
                Assert.That(id.JobIcon, Is.EqualTo(SProtoMan.Index<JobPrototype>(MedicalDoctor).Icon));
                Assert.That(SEntMan.GetComponent<AccessComponent>(card).Tags.Select(tag => tag.Id), Does.Contain("Medical"));
                Assert.That(RecordJob(card), Is.EqualTo(job));
                Assert.That(RecordTitle(card), Is.EqualTo(title));
            }

            // The window shows what was written to the card, as after any other write.
            Assert.That(ShownJob(console), Is.EqualTo(MedicalDoctor));

            // A later save without a job, as a rename or an access change sends it, keeps them too, and
            // changes nothing that needs another log line.
            Save(console, null, "Medical");
            Assert.That(RecordTitle(card), Is.EqualTo(title));
            Assert.That(ShownJob(console), Is.EqualTo(MedicalDoctor));
            Assert.That(MoveLog().Count(line => line.Text.Contains("their own card")), Is.EqualTo(1));

            // Picking the old job again is a change in the window, so the card gets its icon and department back.
            Save(console, job);
            var old = SProtoMan.Index<JobPrototype>(job!);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(id.JobIcon, Is.EqualTo(old.Icon));
                Assert.That(id.JobDepartments.Select(department => department.Id),
                    Is.EquivalentTo(SProtoMan.EnumeratePrototypes<DepartmentPrototype>()
                        .Where(department => department.Roles.Contains(job!))
                        .Select(department => department.ID)));
                Assert.That(RecordJob(card), Is.EqualTo(job));
                Assert.That(ShownJob(console), Is.EqualTo(job));
            }
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(mind), Is.EqualTo(StationEngineer));
            Assert.That(await DepartmentOf(mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(await MoveRows(PlayerUser), Is.Empty);
            Assert.That(MoveLog().Count(line => line.Text.Contains("their own card")), Is.EqualTo(2));
        }
    }

    [Test]
    [Description("Any card linked to an antagonist's own station record is in their own name: a second card they write changes that card only.")]
    public async Task AntagonistWritingTheirReplacementCardKeepsTheRecords()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);
        await MakeAntagonist(mind);

        await Server.WaitAssertion(() =>
        {
            var (console, comp, card) = ConsoleWithCardOf(mind);
            var job = RecordJob(card);
            var title = RecordTitle(card);
            var key = SEntMan.GetComponent<StationRecordKeyStorageComponent>(card).Key;
            Assert.That(key, Is.Not.Null);
            Assert.That(job, Is.Not.Null.And.Not.EqualTo(MedicalDoctor));

            Assert.That(_slots.TryEject(console, comp.TargetIdSlot, null, out _), Is.True);
            var replacement = SSpawnAtPosition(PassengerCard, SEntMan.GetComponent<TransformComponent>(console).Coordinates);
            _records.SetIdKey(replacement, key!.Value);
            Assert.That(_slots.TryInsert(console, comp.TargetIdSlot, replacement, null), Is.True);

            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor, "Medical");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ShownJob(console), Is.EqualTo(MedicalDoctor), "The console did not write the card.");
                Assert.That(RecordJob(replacement), Is.EqualTo(job));
                Assert.That(RecordTitle(replacement), Is.EqualTo(title));
            }
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(mind), Is.EqualTo(StationEngineer));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(MoveLog().Count(line => line.Text.Contains("their own card")), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("A card an antagonist wrote to themselves stays shown with that job until the records follow a write: someone else's access change keeps it and the record's title, a changed title alone is taken by the record, and someone else's job change replaces the job so that the card can be restored.")]
    public async Task SomeoneElseRestoresTheCardOfAnAntagonist()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);
        await MakeAntagonist(mind);
        var other = await MakeCrew(Passenger);

        await Server.WaitAssertion(() =>
        {
            var (console, comp, card) = ConsoleWithCardOf(mind);
            var actor = other.Session.AttachedEntity!.Value;
            var title = RecordTitle(card);
            Assert.That(title, Is.Not.Null.And.Not.EqualTo("Some Title"));
            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor);

            // An access change or a rename by someone else sends the card's title along; the record keeps its own.
            SaveAs(actor, console, null, "Medical");
            Assert.That(ShownJob(console), Is.EqualTo(MedicalDoctor));
            Assert.That(RecordTitle(card), Is.EqualTo(title));

            // A save that changes the card's title gives the record that title, job picked or not.
            SaveTitled(actor, console, "Another Title", null, "Medical");
            Assert.That(RecordTitle(card), Is.EqualTo("Another Title"));
            Assert.That(ShownJob(console), Is.EqualTo(MedicalDoctor));

            SaveAs(actor, console, StationEngineer);
            Assert.That(RecordTitle(card), Is.EqualTo("Some Title"), "A write that changes the job is followed.");
            var id = SEntMan.GetComponent<IdCardComponent>(card);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ShownJob(console), Is.EqualTo(StationEngineer));
                Assert.That(RecordJob(card), Is.EqualTo(StationEngineer));
                Assert.That(id.JobIcon, Is.EqualTo(SProtoMan.Index<JobPrototype>(StationEngineer).Icon));
            }

            Save(console, MedicalDoctor);
            SaveAs(actor, console, AtmosphericTechnician);
            Assert.That(ShownJob(console), Is.EqualTo(AtmosphericTechnician), "A write the records followed did not replace the card's job.");
        });
        await RunTicksSync(2);

        Assert.That(await JobOf(mind), Is.EqualTo(AtmosphericTechnician));
    }

    [Test]
    [Description("Owner answer S19: a save with no job picked gives the station record the card's title only when it changes that title. It holds with the service record switched off too.")]
    public async Task SaveWithoutAJobTakesOnlyAChangedTitle()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);

        EntityUid console = default;
        EntityUid card = default;
        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(mind);
            Authorise(console, comp, CaptainCard);
        });

        foreach (var enabled in new[] { true, false })
        {
            await OverrideCVar(Side.Server, MeritCVars.Enabled, enabled);
            await RunTicksSync(2);

            await Server.WaitAssertion(() =>
            {
                var me = ServerSession!.AttachedEntity!.Value;
                var id = SEntMan.GetComponent<IdCardComponent>(card);
                var job = RecordJob(card);

                SetRecordTitle(card, "Record Title");
                var cardTitle = id.LocalizedJobTitle;
                SaveTitled(me, console, cardTitle, null, "Medical");
                Assert.That(RecordTitle(card), Is.EqualTo("Record Title"), "The title was not changed.");

                // Spaces around it are trimmed off again, so this changes nothing either.
                SaveTitled(me, console, $"  {cardTitle} ", null, "Medical");
                Assert.That(RecordTitle(card), Is.EqualTo("Record Title"));

                var changed = $"Changed {enabled}";
                SaveTitled(me, console, changed, null, "Medical");
                Assert.That(RecordTitle(card), Is.EqualTo(changed));
                Assert.That(RecordJob(card), Is.EqualTo(job));

                // An emptied title falls back to the card's own; that is what the record takes.
                SaveTitled(me, console, string.Empty, null, "Medical");
                Assert.That(id.LocalizedJobTitle, Is.Not.EqualTo(changed));
                Assert.That(RecordTitle(card), Is.EqualTo(id.LocalizedJobTitle));

                SetRecordTitle(card, "Record Title");
                SaveTitled(me, console, id.LocalizedJobTitle, null, "Medical");
                Assert.That(RecordTitle(card), Is.EqualTo("Record Title"));
            });
        }
    }

    [Test]
    [Description("Owner answer S19 on a card an antagonist wrote to themselves: their own save with the title unchanged leaves the record's title, one that changes it gives the record the new title.")]
    public async Task AntagonistsOwnCardTakesOnlyAChangedTitle()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);
        await MakeAntagonist(mind);

        await Server.WaitAssertion(() =>
        {
            var (console, comp, card) = ConsoleWithCardOf(mind);
            var job = RecordJob(card);
            var title = RecordTitle(card);
            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor);
            Assert.That(RecordTitle(card), Is.EqualTo(title));

            Save(console, null, "Medical");
            Assert.That(RecordTitle(card), Is.EqualTo(title), "The title was not changed.");

            SaveTitled(ServerSession!.AttachedEntity!.Value, console, "Another Title", null, "Medical");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(RecordTitle(card), Is.EqualTo("Another Title"));
                Assert.That(RecordJob(card), Is.EqualTo(job));
                Assert.That(ShownJob(console), Is.EqualTo(MedicalDoctor));
            }
        });
    }

    [Test]
    [Description("A move with the crew ledger after an antagonist's card-only write: the window follows the record again, and a later access change does not copy the card's title over the new one.")]
    public async Task LedgerMoveAfterAnAntagonistsWriteKeepsTheNewTitle()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);
        await MakeAntagonist(mind);
        var captain = await MakeCrew(Captain);

        var console = EntityUid.Invalid;
        var card = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(mind);
            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor);
        });

        var answer = await Move(captain.Session, await Token(mind), CargoTechnician);
        Assert.That(answer.Success, Is.True, answer.Message);

        await Server.WaitAssertion(() =>
        {
            var title = SProtoMan.Index<JobPrototype>(CargoTechnician).LocalizedName;
            Assert.That(RecordTitle(card), Is.EqualTo(title));

            SaveAs(captain.Session.AttachedEntity!.Value, console, null, "Medical");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(RecordTitle(card), Is.EqualTo(title));
                Assert.That(ShownJob(console), Is.EqualTo(CargoTechnician));
            }
        });
    }

    [Test]
    [Description("Every card linked to an antagonist's record shows the record's job again once it changes, a replacement card they wrote included.")]
    public async Task ReplacementCardShowsTheRecordAgainAfterAMove()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);
        await MakeAntagonist(mind);
        var captain = await MakeCrew(Captain);

        var console = EntityUid.Invalid;
        var card = EntityUid.Invalid;
        var replacement = EntityUid.Invalid;
        IdCardConsoleComponent comp = null;

        await Server.WaitAssertion(() =>
        {
            (console, comp, card) = ConsoleWithCardOf(mind);
            var key = SEntMan.GetComponent<StationRecordKeyStorageComponent>(card).Key;
            Assert.That(_slots.TryEject(console, comp.TargetIdSlot, null, out _), Is.True);
            replacement = SSpawnAtPosition(PassengerCard, SEntMan.GetComponent<TransformComponent>(console).Coordinates);
            _records.SetIdKey(replacement, key!.Value);
            Assert.That(_slots.TryInsert(console, comp.TargetIdSlot, replacement, null), Is.True);
            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor);
            Assert.That(ShownJob(console), Is.EqualTo(MedicalDoctor));
        });

        var answer = await Move(captain.Session, await Token(mind), CargoTechnician);
        Assert.That(answer.Success, Is.True, answer.Message);

        await Server.WaitAssertion(() =>
        {
            var title = RecordTitle(replacement);
            SaveAs(captain.Session.AttachedEntity!.Value, console, null, "Medical");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ShownJob(console), Is.EqualTo(CargoTechnician));
                Assert.That(RecordTitle(replacement), Is.EqualTo(title));
            }

            // The same after a console write to another card of the record.
            Save(console, MedicalDoctor);
            Assert.That(_slots.TryEject(console, comp.TargetIdSlot, null, out _), Is.True);
            Assert.That(_slots.TryInsert(console, comp.TargetIdSlot, card, null), Is.True);
            SaveAs(captain.Session.AttachedEntity!.Value, console, AtmosphericTechnician);
            Assert.That(_slots.TryEject(console, comp.TargetIdSlot, null, out _), Is.True);
            Assert.That(_slots.TryInsert(console, comp.TargetIdSlot, replacement, null), Is.True);
            Assert.That(ShownJob(console), Is.EqualTo(AtmosphericTechnician));
        });
    }

    [Test]
    [Description("Someone who is no antagonist and writes their own card at the console is moved, manifest and service record alike.")]
    public async Task WritingOnesOwnCardMovesEveryoneElse()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);

        await Server.WaitAssertion(() =>
        {
            var (console, comp, card) = ConsoleWithCardOf(mind);
            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor);
            Assert.That(RecordJob(card), Is.EqualTo(MedicalDoctor));
            Assert.That(RecordTitle(card), Is.EqualTo("Some Title"));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(mind), Is.EqualTo(MedicalDoctor));
            Assert.That(await DepartmentOf(mind), Is.EqualTo(Medical));
            Assert.That(await Moves(), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("An antagonist writing another person's card moves that person like anyone else would.")]
    public async Task AntagonistWritingAnotherCardMovesThatPerson()
    {
        await OpenIssuing();
        var antagonist = await PlayerAs(Passenger);
        await MakeAntagonist(antagonist);
        var engineer = await MakeCrew(StationEngineer);

        await Server.WaitAssertion(() =>
        {
            var (console, comp, card) = ConsoleWithCardOf(engineer.Mind);
            Authorise(console, comp, CaptainCard);
            Save(console, MedicalDoctor);
            Assert.That(RecordJob(card), Is.EqualTo(MedicalDoctor));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));
            Assert.That(await Moves(), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("A write that names no job, or a job that does not exist, moves nobody: renaming a card or changing its access is no transfer.")]
    public async Task NameOrAccessEditMovesNobody()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var logged = MoveLog().Count;

        await Server.WaitAssertion(() =>
        {
            var (console, comp, card) = ConsoleWithCardOf(engineer.Mind);
            var job = RecordJob(card);
            Authorise(console, comp, CaptainCard);

            Save(console, null);
            Save(console, null, "Maintenance", "Engineering");
            Save(console, "NoSuchJobAnywhere");

            Assert.That(SEntMan.GetComponent<MetaDataComponent>(card).EntityName, Does.Contain("Some Name"), "The console did not write at all.");
            Assert.That(RecordJob(card), Is.EqualTo(job));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(engineer.Session), Is.Empty);
            Assert.That(MoveLog(), Has.Count.EqualTo(logged));
            Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.Null);
            Assert.That(await MoveRows(engineer.User), Is.Empty);
        }
    }

    [Test]
    [Description("A card whose station record is gone carries no job. The console's window then sends its default job with every save, so that write moves nobody; a second, deliberate one does.")]
    public async Task CardWithoutRecordIsNotMovedByARename()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);

        var console = EntityUid.Invalid;
        var card = EntityUid.Invalid;
        var logged = MoveLog().Count;

        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(engineer.Mind);
            Authorise(console, comp, CaptainCard);

            // As cryostorage or a deleted record leaves it.
            RemoveRecordOf(card);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null,
                "The card holds a job of its own, so this test proves nothing.");

            // A rename: the window sends the job its dropdown happens to show.
            Save(console, Passenger);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype?.Id, Is.EqualTo(Passenger));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer), "A rename moved someone.");
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(engineer.Session), Is.Empty);

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Low));
            Assert.That(lines[0].Text, Does.Contain("had no job on record").And.Contain("nobody was moved"));
        }

        // The card now carries a job, so a change is a change.
        await Server.WaitPost(() => Save(console, MedicalDoctor));
        await RunTicksSync(2);

        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));
        Assert.That(await Moves(), Is.EqualTo(1));
        Assert.That(NoticesOf(engineer.Session), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("A job the console's window cannot show (an event job nobody can pick) makes the window send its default job with every save. That write moves nobody; a second, deliberate one does.")]
    public async Task HiddenJobIsNotMovedByARename()
    {
        const string securityClown = "SecurityClown";

        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var clown = await MakeCrew(securityClown);

        await Server.WaitAssertion(() =>
        {
            var job = SProtoMan.Index<JobPrototype>(securityClown);
            Assert.That(job.OverrideConsoleVisibility ?? job.SetPreference, Is.False,
                "The console lists this job, so this test proves nothing.");
        });

        var home = await DepartmentOf(clown.Mind);
        Assert.That(home, Is.Not.Null, "The job needs a tracked department of its own.");

        var card = await Card(clown.Mind);
        var logged = MoveLog().Count;

        // A rename: the window sends the job its dropdown happens to show.
        await WriteJob(card, securityClown, Passenger);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(clown.Mind), Is.EqualTo(securityClown), "A rename moved someone.");
            Assert.That(await DepartmentOf(clown.Mind), Is.EqualTo(home));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(clown.Session), Is.Empty);

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Low));
            Assert.That(lines[0].Text, Does.Contain("which the console cannot show").And.Contain("nobody was moved"));
        }

        // The card now stands for a job the console lists, so a change is a change.
        await WriteJob(card, Passenger, MedicalDoctor);

        Assert.That(await DepartmentOf(clown.Mind), Is.EqualTo(Medical));
        Assert.That(await Moves(), Is.EqualTo(1));
        Assert.That(NoticesOf(clown.Session), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Writing the job a card already stands for is no move.")]
    public async Task SameJobIsIgnored()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var logged = MoveLog().Count;

        await WriteJob(await Card(engineer.Mind), StationEngineer, StationEngineer);
        await WriteJob(await Card(engineer.Mind), MedicalDoctor, MedicalDoctor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(Notices, Is.Empty);
            Assert.That(MoveLog(), Has.Count.EqualTo(logged));
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);
        }
    }

    [Test]
    [Description("A new job in the department the person is in already is a job change too: the service record names the new job, and the head keeps them.")]
    public async Task JobInTheSameDepartmentIsAJobChange()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);

        await WriteJob(await Card(engineer.Mind), StationEngineer, AtmosphericTechnician);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.EqualTo(1));
            Assert.That(NoticesOf(engineer.Session), Has.Count.EqualTo(1));

            var line = await RosterLine(chief.Session, engineer.Mind);
            Assert.That(line?.MovedFrom, Is.EqualTo(StationEngineer));
            Assert.That(line?.JobId, Is.EqualTo(AtmosphericTechnician));
            Assert.That(line?.Departments, Is.EqualTo(new[] { Engineering }));
        }

        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("Only the card a character spawned with moves its owner: a blank or copied card moves nobody.")]
    public async Task UnknownCardMovesNobody()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var logged = MoveLog().Count;

        var blank = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates;
            blank = SSpawnAtPosition(PassengerCard, coordinates);
        });

        await WriteJob(blank, StationEngineer, MedicalDoctor);
        await WriteJob(blank, null, MedicalDoctor);
        await WriteJob(EntityUid.Invalid, StationEngineer, MedicalDoctor);

        // A card that no longer exists.
        await Server.WaitPost(() => SEntMan.DeleteEntity(blank));
        await WriteJob(blank, StationEngineer, MedicalDoctor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(Notices, Is.Empty);
            Assert.That(MoveLog(), Has.Count.EqualTo(logged));
        }
    }

    [Test]
    [Description("A job the crew ledger could not give moves no ordinary crew member at the console either: a card written to Captain, to a head's job, to the station AI or to Passenger changes nothing in the service record and makes nobody a head.")]
    public async Task JobsThatAreNeverGivenMoveNobody()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var doctor = await MakeCrew(MedicalDoctor);
        var card = await Card(engineer.Mind);

        await WriteJob(card, StationEngineer, Captain);
        await WriteJob(card, Captain, StationAi);
        await WriteJob(card, StationAi, ChiefMedicalOfficer);
        await WriteJob(card, ChiefMedicalOfficer, Passenger);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(await IsAuthority(engineer.Mind), Is.False);
            Assert.That(NoticesOf(engineer.Session), Is.Empty);
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Not.Null, "They are still crew to the Head of Personnel.");
            Assert.That(await RosterLine(cmo.Session, engineer.Mind), Is.Null);
            Assert.That(await MoveRows(engineer.User), Is.Empty);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.GetAuthorityData(engineer.Session), Is.Null);

            // Medical has the head who joined as one, and nobody else.
            Assert.That(Merits.TryGetRank(cmo.Mind, out var rank), Is.True);
            Assert.That(rank.Department?.Id, Is.EqualTo(Medical));
        });

        var (success, message) = await Issue(engineer.Mind, doctor.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        AssertNoView(await View(engineer.Session, await Token(doctor.Mind)));

        var moved = await Move(engineer.Session, await Token(doctor.Mind), Chemist, wait: false);
        Assert.That(moved.Success, Is.False);
        Assert.That(moved.Message, Is.EqualTo(Text("merits-move-fail")));
    }

    [Test]
    [Description("A Passenger earns nothing and is in nobody's crew ledger. Hired at the ID card console they hold the new job in the service record, earn there, and can then be moved with the ledger, also back to Passenger.")]
    public async Task PassengerIsHiredAtTheConsole()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var passenger = await MakeCrew(Passenger);
        var token = await Token(passenger.Mind);

        Assert.That(await RosterLine(ServerSession!, passenger.Mind), Is.Null);
        Assert.That(await DepartmentsOf(passenger.Mind), Is.Empty);

        var refused = await Move(ServerSession!, token, CargoTechnician, wait: false);
        Assert.That(refused.Success, Is.False);
        Assert.That(refused.Message, Is.EqualTo(Text("merits-move-fail")));

        await WriteJob(await Card(passenger.Mind), Passenger, CargoTechnician);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(passenger.Mind), Is.EqualTo(CargoTechnician));
            Assert.That(await DepartmentsOf(passenger.Mind), Is.EqualTo(new[] { Cargo }));

            var line = await RosterLine(ServerSession!, passenger.Mind);
            Assert.That(line, Is.Not.Null);
            Assert.That(line!.MovedFrom, Is.EqualTo(Passenger));
            Assert.That(line.Movable, Is.True);
        }

        var (success, message) = await Issue(hop, passenger.Mind);
        Assert.That(success, Is.True, message);
        Assert.That(await Standing(passenger.User, Cargo), Is.EqualTo(1));

        // Back to the job they joined as, with the ledger: they earn nothing again.
        var back = await Move(ServerSession!, token, Passenger);
        Assert.That(back.Success, Is.True, back.Message);
        Assert.That(await JobOf(passenger.Mind), Is.EqualTo(Passenger));
        Assert.That(await DepartmentsOf(passenger.Mind), Is.Empty);
        Assert.That(await RosterLine(ServerSession!, passenger.Mind), Is.Null);
        Assert.That(await Standing(passenger.User, Cargo), Is.EqualTo(1), "What was earned stays.");
    }

    [Test]
    [Description("Program first, console afterwards: a job given with the crew ledger and then written to the card writes one history line, not two.")]
    public async Task ProgramFirstConsoleAfterwardsWritesOneLine()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var card = await Card(engineer.Mind);

        var moved = await Move(ServerSession!, await Token(engineer.Mind), MedicalDoctor, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);

        await Server.WaitAssertion(() => Assert.That(RecordJob(card), Is.EqualTo(MedicalDoctor), "The crew manifest did not follow the job change."));

        // The console reads the previous job from the station record, which names the new job already.
        // And a console that still read the old job says the same thing.
        await WriteJob(card, MedicalDoctor, MedicalDoctor);
        await WriteJob(card, StationEngineer, MedicalDoctor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Moves(), Is.EqualTo(1));
            Assert.That(await MoveRows(engineer.User), Has.Count.EqualTo(1));
            Assert.That(NoticesOf(engineer.Session), Has.Count.EqualTo(1));
        }
    }

    #endregion

    #region Rank holders at the console

    [Test]
    [Description("With console_demotes off (not the default) a head who is moved to another job keeps the rank; the service record still follows the job.")]
    public async Task WithTheSwitchOffAMovedHeadKeepsTheRank()
    {
        await OpenIssuing();

        // The side the owner did not choose: the rank follows the joined job whatever happens since.
        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, false);
        await ListenForNotices();
        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await WriteJob(await Card(chief.Mind), ChiefEngineer, MedicalDoctor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(chief.Mind), Is.EqualTo(MedicalDoctor));
            Assert.That(await Moves(), Is.EqualTo(1));
            Assert.That(await IsAuthority(chief.Mind), Is.True);
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);
            Assert.That(NoticesOf(chief.Session), Has.Count.EqualTo(1), "Told of the move, and of no lost rank.");
            Assert.That(Merits.AlertsThisRound, Is.Empty);
        }

        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // The same for the Captain.
        var captainCard = await Card(PlayerMindNow());
        await WriteJob(captainCard, Captain, Passenger);
        Assert.That(await IsAuthority(PlayerMindNow()), Is.True);
    }

    [Test]
    [Description("The switch flipped during a round: with console_demotes off a head who was moved to another job keeps the rank; switched on, they have none until they are moved back.")]
    public async Task ConsoleDemotesSwitch()
    {
        await OpenIssuing();
        Assert.That(MeritCVars.ConsoleDemotes.DefaultValue, Is.True);

        // The side the owner did not choose.
        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, false);

        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var card = await Card(chief.Mind);

        await WriteJob(card, ChiefEngineer, MedicalDoctor);
        Assert.That(await IsAuthority(chief.Mind), Is.True, "With the switch off, the write takes no rank away.");

        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief.Mind), Is.False);
            Assert.That(await DepartmentOf(chief.Mind), Is.EqualTo(Medical));

            var (success, message) = await Issue(chief.Mind, engineer.Mind);
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(chief.Session), Is.Null));

        // Switched off again while the head is moved, as a server owner would to undo it: the head has
        // everything back at once, without a write.
        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, false);

        Assert.That(await IsAuthority(chief.Mind), Is.True, "Switching console_demotes off did not give a moved head the rank back.");
        await Server.WaitAssertion(() =>
        {
            var data = Merits.GetAuthorityData(chief.Session);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Department, Is.EqualTo(Engineering));
        });
        Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);

        var (allowed, why) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(allowed, Is.True, why);

        // And on once more: who was moved is remembered either way.
        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, true);
        Assert.That(await IsAuthority(chief.Mind), Is.False);
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(chief.Session), Is.Null));

        // Written back to the job they joined as.
        await WriteJob(card, MedicalDoctor, ChiefEngineer);
        Assert.That(await IsAuthority(chief.Mind), Is.True);
        Assert.That((await Issue(chief.Mind, engineer.Mind)).Success, Is.True);
    }

    [Test]
    [Description("The real console: a head moved while their station record existed is restored by writing the card back to the job they joined as, also when the record has gone since and the card names no previous job.")]
    public async Task DemotedHeadIsRestoredAfterTheRecordIsGone()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var chiefJob = await JobText(ChiefEngineer);

        var console = EntityUid.Invalid;
        var card = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(chief.Mind);
            Authorise(console, comp, CaptainCard);
            Assert.That(RecordJob(card), Is.Not.Null.And.Not.EqualTo(MedicalDoctor), "The card needs a station record naming another job.");

            Save(console, MedicalDoctor);
            Assert.That(RecordJob(card), Is.EqualTo(MedicalDoctor), "The console did not write the job.");
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null,
                "The card holds a job of its own, so this test proves nothing.");
        });
        await RunTicksSync(2);

        Assert.That(await IsAuthority(chief.Mind), Is.False, "The head kept the rank.");
        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        await Server.WaitAssertion(() =>
        {
            // As a clerical error, cryostorage or an admin leaves it.
            RemoveRecordOf(card);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null);

            Save(console, ChiefEngineer);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype?.Id, Is.EqualTo(ChiefEngineer));
        });
        await RunTicksSync(2);

        var took = SLoc.GetString("merits-demote-notice", ("job", chiefJob));
        var gave = SLoc.GetString("merits-demote-restored", ("job", chiefJob));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief.Mind), Is.True, "A write back to the head's own job did not restore a head whose station record was gone.");
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);
            Assert.That(await JobOf(chief.Mind), Is.EqualTo(ChiefEngineer));
            Assert.That(await Moves(), Is.EqualTo(2));
            Assert.That(NoticesOf(chief.Session).Where(text => text == took || text == gave), Is.EqualTo(new[] { took, gave }));
            Assert.That(took, Does.Contain(chiefJob).And.Contain("cannot change standing points"));

            // Every move of a rank holder tells the admins.
            Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(2));
            Assert.That(Merits.AlertsThisRound[0], Does.Contain("lost the rank"));
            Assert.That(Merits.AlertsThisRound[1], Does.Contain("is restored"));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(chief.Session), Is.Not.Null));
        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // The same write again says nothing more.
        var told = NoticesOf(chief.Session).Count;
        await Server.WaitPost(() => Save(console, ChiefEngineer));
        await RunTicksSync(2);
        Assert.That(await IsAuthority(chief.Mind), Is.True);
        Assert.That(NoticesOf(chief.Session), Has.Count.EqualTo(told));
    }

    [Test]
    [Description("The real console, a head's card whose station record is gone. The job the console's window sends with every save of such a card (a rename included) moves nobody and tells the admins; any other job was picked by hand and takes the rank at once. The console never grants: the head's own job on such a card changes nothing for a head who was not moved.")]
    public async Task HeadCardWithoutRecord()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var engineer = await MakeCrew(StationEngineer);

        // The server's idea of the window's default job is the window's.
        var field = typeof(Content.Client.Access.UI.IdCardConsoleWindow).GetField("_defaultJob",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.That(field, Is.Not.Null, "The console window's default job has moved; MeritSystem.ConsoleDefaultJob must follow it.");
        Assert.That(((ProtoId<JobPrototype>) field!.GetValue(null)!).Id, Is.EqualTo(MeritSystem.ConsoleDefaultJob.Id));
        Assert.That(MeritSystem.ConsoleDefaultJob.Id, Is.EqualTo(Passenger));

        var console = EntityUid.Invalid;
        var card = EntityUid.Invalid;
        var logged = MoveLog().Count;

        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(chief.Mind);
            Authorise(console, comp, CaptainCard);
            RemoveRecordOf(card);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null,
                "The card holds a job of its own, so this test proves nothing.");

            // A rename: the window sends the job its dropdown happens to show.
            Save(console, Passenger);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype?.Id, Is.EqualTo(Passenger));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief.Mind), Is.True, "A rename took a head's rank.");
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(chief.Session), Is.Empty);

            // The admins can see that this write took nothing away.
            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[0].Text, Does.Contain("had no job on record").And.Contain("nobody lost any authority"));
        }

        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // The same job once more is no change.
        await Server.WaitPost(() => Save(console, Passenger));
        await RunTicksSync(2);
        Assert.That(await IsAuthority(chief.Mind), Is.True);
        Assert.That(MoveLog().Skip(logged).ToList(), Has.Count.EqualTo(1));

        // The card now carries a job, so a change is a change.
        await Server.WaitPost(() => Save(console, MedicalDoctor));
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief.Mind), Is.False);
            Assert.That(await JobOf(chief.Mind), Is.EqualTo(MedicalDoctor));
            Assert.That(await Moves(), Is.EqualTo(1));
        }

        // Another head, the same missing record: the head's own job on a card with no record has nothing
        // to take and nothing to give.
        logged = MoveLog().Count;
        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(cmo.Mind);
            Authorise(console, comp, CaptainCard);
            RemoveRecordOf(card);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null);

            Save(console, ChiefMedicalOfficer);
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(cmo.Mind), Is.True);
            Assert.That(NoticesOf(cmo.Session), Has.None.Contain("your post").And.None.Contain("moved back to"),
                "A head who lost nothing was told of a lost or restored rank.");
            Assert.That(await Moves(), Is.EqualTo(1));
            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Low));
        }

        // A third head whose record-less card names no job: a hand-picked job takes the rank at once.
        var hos = await MakeCrew(HeadOfSecurity);
        Assert.That(await IsAuthority(hos.Mind), Is.True, "The Head of Security must hold a rank for this test.");

        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(hos.Mind);
            Authorise(console, comp, CaptainCard);
            RemoveRecordOf(card);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null);

            Save(console, MedicalDoctor);
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(hos.Mind), Is.False, "A hand-picked job on a card with no record did not take the head's rank.");
            Assert.That(await Moves(), Is.EqualTo(2));
            Assert.That(Merits.AlertsThisRound.Last(), Does.Contain("lost the rank"));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(hos.Session), Is.Null));

        // Written back.
        await Server.WaitPost(() => Save(console, HeadOfSecurity));
        await RunTicksSync(2);
        Assert.That(await IsAuthority(hos.Mind), Is.True);

        // Nobody else became anything.
        Assert.That(await IsAuthority(engineer.Mind), Is.False);
    }

    [Test]
    [Description("As shipped: a department head whose own card is written to another job at the ID card console can no longer change points, open a record or be sent the crew records, and is listed under the new job. Only the job they joined as restores it.")]
    public async Task DemotedHeadLosesAuthorityUntilWrittenBack()
    {
        await OpenIssuing();
        await ListenForNotices();

        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);
        await Seed(engineer.User, null, 2, Engineering);

        var card = await Card(chief);
        var token = await Token(engineer.Mind);
        var chiefJob = await JobText(ChiefEngineer);
        Assert.That(chiefJob, Is.Not.Empty);

        // Before: a head like any other.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief), Is.True);
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Not.Null);
            Assert.That((await View(ServerSession!, token)).Status, Is.EqualTo(MeritViewStatus.Ok));
        }

        var (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.True, message);

        await WriteJob(card, ChiefEngineer, MedicalDoctor);

        var demoteNotice = SLoc.GetString("merits-demote-notice", ("job", chiefJob));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief), Is.False);
            Assert.That(await JobOf(chief), Is.EqualTo(MedicalDoctor));
            Assert.That(await Moves(), Is.EqualTo(1));
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Null);

            // The head is told what happened and how it ends; a console notice names nobody.
            Assert.That(NoticesOf(ServerSession!), Has.Count.EqualTo(2));
            Assert.That(NoticesOf(ServerSession!).Last(), Is.EqualTo(demoteNotice));
            Assert.That(NoticesOf(captain.Session), Is.Empty);
            Assert.That(demoteNotice, Does.Contain("cannot change standing points").And.Contain("moved back"));
            Assert.That(string.Concat(NoticesOf(ServerSession!)), Does.Not.Contain(ServerSession!.Name));
            Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(1));
            Assert.That(Merits.AlertsThisRound[0], Does.Contain("lost the rank"));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!), Is.Null));

        (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        AssertNoView(await View(ServerSession!, token));

        var refused = await Move(ServerSession!, token, AtmosphericTechnician, wait: false);
        Assert.That(refused.Success, Is.False);
        Assert.That(refused.Message, Is.EqualTo(Text("merits-move-fail")));

        // The rest of the station is untouched: the Captain still changes the engineer's points and opens
        // their record.
        (success, message) = await Issue(captain.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);
        Assert.That((await View(captain.Session, token)).Status, Is.EqualTo(MeritViewStatus.Ok));

        // Another ordinary job, and another head's job: neither is the job they joined as, so neither
        // restores anything. The console never grants a rank, not even to someone who was a head.
        await WriteJob(card, MedicalDoctor, Passenger);
        Assert.That(await IsAuthority(chief), Is.False);

        var told = NoticesOf(ServerSession!).Count(text => text == demoteNotice);
        await WriteJob(card, Passenger, ChiefMedicalOfficer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief), Is.False, "A card written to another head's job made a head.");
            Assert.That(NoticesOf(ServerSession!).Count(text => text == demoteNotice), Is.EqualTo(told).And.EqualTo(1),
                "Told of the lost rank once, not with every further write.");
            Assert.That(Merits.AlertsThisRound.Count(alert => alert.Contains("lost the rank")), Is.EqualTo(1));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!), Is.Null));
        (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        // Written back to the job they joined as: everything is theirs again.
        await WriteJob(card, ChiefMedicalOfficer, ChiefEngineer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief), Is.True);
            Assert.That(await JobOf(chief), Is.EqualTo(ChiefEngineer));
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Not.Null);
            Assert.That(Merits.AlertsThisRound.Last(), Does.Contain("is restored"));
            Assert.That(NoticesOf(ServerSession!).Last(),
                Is.EqualTo(SLoc.GetString("merits-demote-restored", ("job", chiefJob))));
        }

        await Server.WaitAssertion(() =>
        {
            var data = Merits.GetAuthorityData(ServerSession!);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Department, Is.EqualTo(Engineering));
            Assert.That(data.Rank, Is.EqualTo(MeritRankKind.Head));
        });

        (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.True, message);

        var answer = await View(ServerSession!, token);
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(answer.Data!.PlusLeft, Is.EqualTo(5), "The points given before the rank was lost still count against the round's pool of seven.");
    }

    [Test]
    [Description("As shipped: a Head of Personnel whose own card is written to another job loses the job change form with everything else, and has it again once the card is written back. The same for the Captain.")]
    public async Task DemotedMoverCannotMoveUntilWrittenBack()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);
        var card = await Card(hop);
        var token = await Token(engineer.Mind);

        // Proof that this rank holder may move people at all.
        var moved = await Move(ServerSession!, token, MedicalDoctor, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);

        await WriteJob(card, HeadOfPersonnel, Passenger);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(hop), Is.False);

            var refused = await Move(ServerSession!, token, Scientist);
            Assert.That(refused.Success, Is.False);
            Assert.That(refused.Message, Is.EqualTo(Text("merits-move-fail")));

            // Not to send them home either.
            var back = await Move(ServerSession!, token, StationEngineer);
            Assert.That(back.Success, Is.False);
            Assert.That(back.Message, Is.EqualTo(Text("merits-move-fail")));

            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));

            var (success, message) = await Issue(hop, engineer.Mind);
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));
        }

        AssertNoView(await View(ServerSession!, token));
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!), Is.Null));

        // The same for the Captain: the highest rank is taken away like any other.
        await WriteJob(await Card(captain.Mind), Captain, Passenger);
        Assert.That(await IsAuthority(captain.Mind), Is.False);
        var captainRefused = await Move(captain.Session, token, Scientist, wait: false);
        Assert.That(captainRefused.Success, Is.False);
        Assert.That(captainRefused.Message, Is.EqualTo(Text("merits-move-fail")));
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(captain.Session), Is.Null));

        // Written back.
        await WriteJob(card, Passenger, HeadOfPersonnel);
        Assert.That(await IsAuthority(hop), Is.True);

        var again = await Move(ServerSession!, token, Scientist);
        Assert.That(again.Success, Is.True, again.Message);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Science));
        Assert.That((await View(ServerSession!, token)).Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That((await Issue(hop, engineer.Mind)).Success, Is.True);
    }

    #endregion

    #region Crew ledger

    [Test]
    [Description("A job change with the crew ledger: the crew manifest and the service record show the new job, the ID card is not touched, a history line is written, and the head of the new department can change the person's points at once.")]
    public async Task JobChangeMovesManifestAndRecordAndLeavesTheCard()
    {
        await OpenIssuing();
        await ListenForNotices();
        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var card = await Card(engineer.Mind);
        var token = await Token(engineer.Mind);

        var hopName = string.Empty;
        await Server.WaitPost(() => hopName = SEntMan.GetComponent<MindComponent>(hop).CharacterName);

        // The card as it is before.
        var title = string.Empty;
        var cardName = string.Empty;
        string cardJob = null;
        var icon = string.Empty;
        List<string> access = null;
        await Server.WaitAssertion(() =>
        {
            var id = SEntMan.GetComponent<IdCardComponent>(card);
            title = id.LocalizedJobTitle;
            cardJob = id.JobPrototype?.Id;
            icon = id.JobIcon.Id;
            cardName = SEntMan.GetComponent<MetaDataComponent>(card).EntityName;
            access = SEntMan.GetComponent<AccessComponent>(card).Tags.Select(tag => tag.Id).OrderBy(tag => tag).ToList();
            Assert.That(RecordJob(card), Is.Not.Null.And.Not.EqualTo(MedicalDoctor), "The card needs a station record naming another job.");
        });

        // A round twenty minutes old with the rule for new arrivals in force, so that a wait after the
        // move would show.
        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);
        await AgeRound(TimeSpan.FromMinutes(20));

        var moved = await Move(ServerSession!, token, MedicalDoctor, wait: false, reason: "Needed in the medical bay");
        var doctorText = await JobText(MedicalDoctor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved.Success, Is.True, moved.Message);
            Assert.That(moved.Message, Is.EqualTo(SLoc.GetString("merits-move-ok",
                ("name", "Crew Member 1"),
                ("job", doctorText),
                ("left", 9),
                ("overturns", 1))));

            // The service record.
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));
            Assert.That(await DepartmentsOf(engineer.Mind), Is.EqualTo(new[] { Medical }));
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Null);
            var line = await RosterLine(cmo.Session, engineer.Mind);
            Assert.That(line?.JobId, Is.EqualTo(MedicalDoctor));
            Assert.That(line?.MovedFrom, Is.EqualTo(StationEngineer));
            Assert.That(await Moves(), Is.EqualTo(1));
        }

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                // The crew manifest.
                var storage = SEntMan.GetComponent<StationRecordKeyStorageComponent>(card);
                Assert.That(_records.TryGetRecord<GeneralStationRecord>(storage.Key!.Value, out var record), Is.True);
                Assert.That(record!.JobPrototype, Is.EqualTo(MedicalDoctor));
                Assert.That(record.JobTitle, Is.EqualTo(doctorText));
                Assert.That(record.JobIcon, Is.EqualTo(SProtoMan.Index<JobPrototype>(MedicalDoctor).Icon.Id));

                // The ID card: title, icon, job, name and access as they were.
                var id = SEntMan.GetComponent<IdCardComponent>(card);
                Assert.That(id.LocalizedJobTitle, Is.EqualTo(title));
                Assert.That(id.JobPrototype?.Id, Is.EqualTo(cardJob));
                Assert.That(id.JobIcon.Id, Is.EqualTo(icon));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(card).EntityName, Is.EqualTo(cardName));
                Assert.That(SEntMan.GetComponent<AccessComponent>(card).Tags.Select(tag => tag.Id).OrderBy(tag => tag).ToList(),
                    Is.EqualTo(access));

                // The mind's own job is the one the character joined with.
                Assert.That(SEntMan.System<SharedJobSystem>().MindTryGetJobId(engineer.Mind, out var mindJob), Is.True);
                Assert.That(mindJob?.Id, Is.EqualTo(StationEngineer));
            }
        });

        // The history line, in the person's own record.
        var rows = await MoveRows(engineer.User);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].JobFrom, Is.EqualTo(StationEngineer));
            Assert.That(rows[0].JobTo, Is.EqualTo(MedicalDoctor));
            Assert.That(rows[0].Department, Is.EqualTo(Medical));
            Assert.That(rows[0].AuthorUserId, Is.EqualTo(PlayerUser.UserId));
            Assert.That(rows[0].AuthorName, Is.EqualTo(hopName));
            Assert.That(rows[0].AuthorJob, Is.EqualTo(HeadOfPersonnel));
            Assert.That(rows[0].Reason, Is.EqualTo("Needed in the medical bay"));
            Assert.That(rows[0].Amount, Is.Zero);
            Assert.That(rows[0].Status, Is.EqualTo((int) StandingChangeStatus.Applied));
            Assert.That(rows[0].Antag, Is.False);
            Assert.That(rows[0].AuthorAntag, Is.False);
        }

        // The new head changes their points at once and opens the record; the old one does neither.
        var (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);
        Assert.That((await View(cmo.Session, token)).Status, Is.EqualTo(MeritViewStatus.Ok));

        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        // And the station ranks as before.
        (success, message) = await Issue(hop, engineer.Mind);
        Assert.That(success, Is.True, message);
        Assert.That(await PointRows(engineer.User), Is.EqualTo(new[] { (Medical, 1), (Medical, 1) }));
    }

    [Test]
    [Description("The Captain, the station AI and the Head of Personnel pick a department and then a job. Nobody without a rank moves anyone, and a dead officer does not either. The server decides.")]
    public async Task StationRanksPickAnyDepartment()
    {
        await OpenIssuing();
        await PlayerAs(ChiefMedicalOfficer);
        var passenger = await MakeCrew(Passenger);
        var deadHop = await MakeCrew(HeadOfPersonnel);
        var hop = await MakeCrew(HeadOfPersonnel);
        var captain = await MakeCrew(Captain);
        var ai = await MakeCrew(StationAi);
        var engineer = await MakeCrew(StationEngineer);

        await KillCrew(deadHop.Mind);

        var token = await Token(engineer.Mind);

        foreach (var (session, what) in new[]
                 {
                     (ServerSession!, "the head of another department"), (passenger.Session, "a passenger"),
                     (deadHop.Session, "a dead Head of Personnel"), (engineer.Session, "the person themselves"),
                 })
        {
            var refused = await Move(session, token, MedicalDoctor, wait: false);
            Assert.That(refused.Success, Is.False, what);
            Assert.That(refused.Message, Is.EqualTo(Text("merits-move-fail")), what);
        }

        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));
        Assert.That(await Moves(), Is.Zero);

        foreach (var (session, job, department) in new[]
                 {
                     (hop.Session, MedicalDoctor, Medical), (captain.Session, Scientist, Science),
                     (ai.Session, CargoTechnician, Cargo), (hop.Session, Janitor, Service),
                     (captain.Session, SecurityOfficer, Security),
                 })
        {
            var answer = await Move(session, token, job);
            Assert.That(answer.Success, Is.True, answer.Message);
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(job));
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(department));
        }

        Assert.That(await Moves(), Is.EqualTo(5));

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Merits.GetAuthorityData(hop.Session)?.MovesLeft, Is.EqualTo(8));
                Assert.That(Merits.GetAuthorityData(captain.Session)?.MovesLeft, Is.EqualTo(8));
                Assert.That(Merits.GetAuthorityData(ai.Session)?.MovesLeft, Is.EqualTo(9));
                Assert.That(Merits.GetAuthorityData(ServerSession!)?.MovesLeft, Is.EqualTo(10));
                Assert.That(Merits.GetAuthorityData(passenger.Session), Is.Null);
            }
        });
    }

    [Test]
    [Description("The mark on a job in a department head's roster speaks of their own department's points only: the Head of Security does not learn from the Brigmedic that someone lacks Medical points. The Captain sees every shortage.")]
    public async Task TheMarkOfAHeadSaysNothingAboutOtherDepartments()
    {
        await OpenIssuing();
        await PlayerAs(HeadOfSecurity);
        var captain = await MakeCrew(Captain);
        var officer = await MakeCrew(SecurityOfficer);

        // Enough Security points for a Brigmedic, no Medical points.
        await SetPoints(officer.User, Security, 40);

        var head = await RosterLine(ServerSession!, officer.Mind);
        var top = await RosterLine(captain.Session, officer.Mind);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(head, Is.Not.Null);
            Assert.That(top, Is.Not.Null);
            Assert.That(head!.JobsShort, Does.Not.Contain(Brigmedic));
            Assert.That(top!.JobsShort, Does.Contain(Brigmedic));
            Assert.That(top.JobsShort, Does.Not.Contain(SecurityOfficer));
        }

        // A shortage in their own department is marked.
        await SetPoints(officer.User, Security, 39);
        Assert.That((await RosterLine(ServerSession!, officer.Mind))?.JobsShort, Does.Contain(Brigmedic));
    }

    [Test]
    [Description("A department head picks a job inside their own department for a member of their own department, and nothing else. The jobs of the department that need points may be given without them, and the roster marks them.")]
    public async Task HeadMovesOnlyInsideTheirOwnDepartment()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var doctor = await MakeCrew(MedicalDoctor);
        var hop = await MakeCrew(HeadOfPersonnel);
        var token = await Token(engineer.Mind);

        var line = await RosterLine(ServerSession!, engineer.Mind);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line, Is.Not.Null);
            Assert.That(line!.Movable, Is.True);
            Assert.That(line.MoveCostsOverturn, Is.False);
            Assert.That(line.JobsShort, Is.EquivalentTo(new[] { AtmosphericTechnician, StationEngineer }),
                "Only the jobs the head may give are marked, the one held now included: a head learns nothing about other departments.");
            Assert.That(await RosterLine(ServerSession!, doctor.Mind), Is.Null);
        }

        // Another department's job, a command job, a job that does not exist.
        foreach (var job in new[] { MedicalDoctor, Chemist, ChiefEngineer, Captain, "NoSuchJob" })
        {
            var refused = await Move(ServerSession!, token, job);
            Assert.That(refused.Success, Is.False, job);
            Assert.That(refused.Message, Is.EqualTo(Text("merits-move-fail-job")), job);
        }

        // Someone of another department.
        var other = await Move(ServerSession!, await Token(doctor.Mind), StationEngineer);
        Assert.That(other.Success, Is.False);
        Assert.That(other.Message, Is.EqualTo(Text("merits-move-fail")));

        // A senior job of their own department, without the points.
        Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
        var moved = await Move(ServerSession!, token, AtmosphericTechnician);
        Assert.That(moved.Success, Is.True, moved.Message);
        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(AtmosphericTechnician));

        // With the points the mark goes.
        await SetPoints(engineer.User, Engineering, 100);
        Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.JobsShort, Does.Not.Contain(AtmosphericTechnician));

        // And back.
        var back = await Move(ServerSession!, token, StationEngineer);
        Assert.That(back.Success, Is.True, back.Message);
        Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.Null);

        // Moved out of the department by the Head of Personnel, the head cannot pull them back in.
        var away = await Move(hop.Session, token, MedicalDoctor, wait: false);
        Assert.That(away.Success, Is.True, away.Message);
        var pull = await Move(ServerSession!, token, StationEngineer);
        Assert.That(pull.Success, Is.False);
        Assert.That(pull.Message, Is.EqualTo(Text("merits-move-fail")));
        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));

        // The Head of Personnel gives the senior jobs of every department the same way.
        foreach (var job in new[] { Warden, Chemist, "SalvageSpecialist" })
        {
            var senior = await Move(hop.Session, token, job);
            Assert.That(senior.Success, Is.True, $"{job}: {senior.Message}");
        }

        Assert.That(await IsAuthority(chief), Is.True);
    }

    [Test]
    [Description("A command job is never given, the station AI and cyborgs are never moved and nobody is made one, and what the client typed is never logged. A job change needs a reason and is refused for one's own account.")]
    public async Task CommandJobsAndSyntheticsAreNeverMoved()
    {
        await OpenIssuing();

        // The test client joined as an engineer and is now, as a second character, the Captain.
        var earlier = await PlayerAs(StationEngineer);
        await Server.WaitAssertion(() =>
        {
            var boss = MakeSecondCharacter(PlayerUser, "The Boss", Captain);
            Assert.That(ServerSession!.GetMind(), Is.EqualTo(boss));
        });
        await RunTicksSync(2);

        var ai = await MakeRealAi();
        var borg = await MakeCrew(Borg);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);

        using (Assert.EnterMultipleScope())
        {
            var aiLine = await RosterLine(ServerSession!, ai.Mind);
            Assert.That(aiLine, Is.Not.Null, "The Captain changes the station AI's points.");
            Assert.That(aiLine!.Movable, Is.False);
            var borgLine = await RosterLine(ServerSession!, borg.Mind);
            Assert.That(borgLine, Is.Not.Null);
            Assert.That(borgLine!.Movable, Is.False);
            Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.Movable, Is.True);
        }

        foreach (var synthetic in new[] { ai.Mind, borg.Mind })
        {
            var refused = await Move(ServerSession!, await Token(synthetic), StationEngineer);
            Assert.That(refused.Success, Is.False);
            Assert.That(refused.Message, Is.EqualTo(Text("merits-move-fail-synthetic")));
        }

        var logged = Merits.RecentLog.Count;
        var huge = new string('x', 10000);
        foreach (var job in new[]
                 {
                     Captain, HeadOfPersonnel, HeadOfSecurity, ChiefEngineer, ChiefMedicalOfficer, ResearchDirector,
                     Quartermaster, StationAi, Borg, Passenger, string.Empty, "NoSuchJob", "medicaldoctor", " MedicalDoctor", huge,
                 })
        {
            var answer = await Move(ServerSession!, token, job);
            Assert.That(answer.Success, Is.False, job);
            Assert.That(answer.Message, Is.EqualTo(Text("merits-move-fail-job")), job);
            Assert.That(answer.Message, Does.Not.Contain("xxxx"));
        }

        var self = await Move(ServerSession!, await Token(earlier), MedicalDoctor);
        Assert.That(self.Success, Is.False);
        Assert.That(self.Message, Is.EqualTo(Text("merits-move-fail")));

        var unknownToken = await Move(ServerSession!, 987654, MedicalDoctor);
        Assert.That(unknownToken.Success, Is.False);
        Assert.That(unknownToken.Message, Is.EqualTo(Text("merits-move-fail")));

        var same = await Move(ServerSession!, token, StationEngineer);
        Assert.That(same.Success, Is.False);
        Assert.That(same.Message, Is.EqualTo(Text("merits-move-fail-same")));

        var noReason = await Move(ServerSession!, token, MedicalDoctor, reason: "  x ");
        Assert.That(noReason.Success, Is.False);
        Assert.That(noReason.Message, Is.EqualTo(SLoc.GetString("merits-issue-fail-reason", ("min", MeritMath.MinReasonLength))));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));
            Assert.That(await JobOf(ai.Mind), Is.EqualTo(StationAi));
            Assert.That(await JobOf(borg.Mind), Is.EqualTo(Borg));
            Assert.That(await Moves(), Is.Zero);

            var lines = Merits.RecentLog.Skip(logged).Select(line => line.Text).ToList();
            Assert.That(string.Concat(lines), Does.Not.Contain("xxxx").And.Not.Contain("NoSuchJob"));
        }

        await Server.WaitAssertion(() =>
        {
            // The jobs offered: no command job, no synthetic, in any department.
            var rules = SProtoMan.Index(MeritMath.Rules);
            var offered = rules.Assignable.SelectMany(department => MeritMath.JobsOffered(rules, SProtoMan, department)).ToList();
            Assert.That(offered, Is.Not.Empty);
            Assert.That(offered.Where(job => rules.IsRankJob(job)), Is.Empty);
            Assert.That(offered.Where(job => SProtoMan.Index(job).JobEntity != null), Is.Empty);
            Assert.That(offered.Select(job => job.Id), Does.Contain(Warden).And.Contain(Chemist).And.Contain(AtmosphericTechnician).And.Contain("SalvageSpecialist"));
            Assert.That(MeritMath.JobsOffered(rules, SProtoMan, Command), Is.Empty);
            Assert.That(MeritMath.JobsOffered(rules, SProtoMan, Silicon), Is.Empty);
        });
    }

    [Test]
    [Description("Moving a head out of their job ends their powers until they are moved back, and costs the mover one overturn: the Head of Personnel can do it once, the Captain three times, a department head never. The Head of Personnel cannot move the Captain.")]
    public async Task MovingARankHolderCostsAnOverturn()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(HeadOfPersonnel);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var chiefToken = await Token(chief.Mind);
        var chiefJob = await JobText(ChiefEngineer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await RosterLine(ServerSession!, chief.Mind))?.MoveCostsOverturn, Is.True);
            Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MoveCostsOverturn, Is.False);
            Assert.That(await RosterLine(ServerSession!, captain.Mind), Is.Null, "The Head of Personnel does not reach the Captain.");
        }

        var top = await Move(ServerSession!, await Token(captain.Mind), Janitor, wait: false);
        Assert.That(top.Success, Is.False);
        Assert.That(top.Message, Is.EqualTo(Text("merits-move-fail")));

        // A department head cannot move a rank holder: none is within their reach.
        var byHead = await Move(cmo.Session, chiefToken, Chemist, wait: false);
        Assert.That(byHead.Success, Is.False);
        Assert.That(byHead.Message, Is.EqualTo(Text("merits-move-fail")));

        var moved = await Move(ServerSession!, chiefToken, StationEngineer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(moved.Success, Is.True, moved.Message);
            Assert.That(moved.Message, Is.EqualTo(SLoc.GetString("merits-move-ok-overturn",
                ("name", "Crew Member 1"),
                ("job", await JobText(StationEngineer)),
                ("left", 9),
                ("overturns", 0))));
            Assert.That(await IsAuthority(chief.Mind), Is.False);
            Assert.That(await JobOf(chief.Mind), Is.EqualTo(StationEngineer));
            Assert.That(NoticesOf(chief.Session).Last(), Is.EqualTo(SLoc.GetString("merits-demote-notice", ("job", chiefJob))));
            Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(1));
            Assert.That(Merits.AlertsThisRound[0], Does.Contain("lost the rank").And.Contain(ServerSession!.Name));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.GetAuthorityData(chief.Session), Is.Null);
            Assert.That(Merits.GetAuthorityData(ServerSession!)?.OverturnsLeft, Is.Zero);
        });

        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        // The single overturn is gone: a second head stays.
        var second = await Move(ServerSession!, await Token(cmo.Mind), Chemist);
        Assert.That(second.Success, Is.False);
        Assert.That(second.Message, Is.EqualTo(SLoc.GetString("merits-move-fail-overturn", ("limit", 1))));
        Assert.That(await IsAuthority(cmo.Mind), Is.True);

        // Someone who was moved already holds no rank: moving them on costs nothing.
        var onward = await Move(ServerSession!, chiefToken, AtmosphericTechnician);
        Assert.That(onward.Success, Is.True, onward.Message);

        // Moved back: the rank is restored. That is a move like any other and gives no overturn back.
        var back = await Move(ServerSession!, chiefToken, ChiefEngineer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(back.Success, Is.True, back.Message);
            Assert.That(await IsAuthority(chief.Mind), Is.True);
            Assert.That(NoticesOf(chief.Session).Last(), Is.EqualTo(SLoc.GetString("merits-demote-restored", ("job", chiefJob))));
            Assert.That(Merits.AlertsThisRound, Has.Some.Contain("is restored"));
            Assert.That(await Moves(), Is.EqualTo(3));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.GetAuthorityData(ServerSession!)?.OverturnsLeft, Is.Zero);
            Assert.That(Merits.GetAuthorityData(ServerSession!)?.MovesLeft, Is.EqualTo(7));
        });
        Assert.That((await Issue(chief.Mind, engineer.Mind)).Success, Is.True);

        // The Captain has three.
        var byCaptain = await Move(captain.Session, await Token(cmo.Mind), Chemist, wait: false);
        Assert.That(byCaptain.Success, Is.True, byCaptain.Message);
        Assert.That(await IsAuthority(cmo.Mind), Is.False);
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(captain.Session)?.OverturnsLeft, Is.EqualTo(2)));

        // The job-change lines are part of the moved person's history.
        Assert.That((await MoveRows(chief.User)).Select(row => (row.JobFrom, row.JobTo)),
            Is.EqualTo(new[]
            {
                (AtmosphericTechnician, ChiefEngineer),
                (StationEngineer, AtmosphericTechnician),
                (ChiefEngineer, StationEngineer),
            }));
    }

    [Test]
    [Description("One seat makes at most moves_per_round job changes in a round (10 as shipped). The count belongs to the seat; another seat has its own.")]
    public async Task MovesPerRoundAreCapped()
    {
        await OpenIssuing();
        Assert.That(MeritCVars.MovesPerRound.DefaultValue, Is.EqualTo(10));
        await OverrideCVar(Side.Server, MeritCVars.MovesPerRound, 2);

        await PlayerAs(HeadOfPersonnel);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);
        var logged = Merits.RecentLog.Count;

        Assert.That((await Move(ServerSession!, token, MedicalDoctor, wait: false)).Success, Is.True);
        Assert.That((await Move(ServerSession!, token, Scientist)).Success, Is.True);

        var third = await Move(ServerSession!, token, CargoTechnician);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(third.Success, Is.False);
            Assert.That(third.Message, Is.EqualTo(SLoc.GetString("merits-move-fail-limit", ("limit", 2))));
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(Scientist));
            Assert.That(await Moves(), Is.EqualTo(2));
            Assert.That(Merits.RecentLog.Skip(logged).Select(line => line.Text), Has.Some.Contain("was refused"),
                "A refusal for the limit is written to the admin log.");
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.GetAuthorityData(ServerSession!)?.MovesLeft, Is.Zero);
            Assert.That(Merits.GetAuthorityData(captain.Session)?.MovesLeft, Is.EqualTo(2));

            var report = Merits.GetLimitsReport(PlayerUser);
            Assert.That(report, Is.Not.Null);
            Assert.That(report!.MoveLimit, Is.EqualTo(2));
            Assert.That(report.MovesLeft, Is.Zero);
        });

        // Not the way back either: it is a move.
        var back = await Move(ServerSession!, token, StationEngineer);
        Assert.That(back.Success, Is.False);

        // Another seat has its own count.
        var other = await Move(captain.Session, token, CargoTechnician, wait: false);
        Assert.That(other.Success, Is.True, other.Message);

        // Raised during the round, the seat moves again.
        await OverrideCVar(Side.Server, MeritCVars.MovesPerRound, 3);
        Assert.That((await Move(ServerSession!, token, StationEngineer)).Success, Is.True);
        Assert.That(await Moves(), Is.EqualTo(4));
    }

    [Test]
    [Description("One job change request per two seconds, per player.")]
    public async Task MoveRateLimit()
    {
        await OpenIssuing();
        await PlayerAs(HeadOfPersonnel);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);

        var first = await Move(ServerSession!, token, MedicalDoctor, wait: false);
        Assert.That(first.Success, Is.True, first.Message);

        var second = await Move(ServerSession!, token, Scientist, wait: false);
        Assert.That(second.Success, Is.False);
        Assert.That(second.Message, Is.EqualTo(Text("merits-move-fail-busy")));
        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));

        // The limit is per player.
        var other = await Move(captain.Session, token, CargoTechnician, wait: false);
        Assert.That(other.Success, Is.True, other.Message);

        // After the two seconds the first player is heard again.
        var third = await Move(ServerSession!, token, Scientist);
        Assert.That(third.Success, Is.True, third.Message);
        Assert.That(await JobOf(engineer.Mind), Is.EqualTo(Scientist));
        Assert.That(await Moves(), Is.EqualTo(3));
    }

    [Test]
    [Description("Someone who has disconnected can be moved; their points from then on go to the new department.")]
    public async Task MoveWorksForADisconnectedTarget()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);

        await Server.RemoveDummySession(engineer.Session);
        await RunTicksSync(5);

        var answer = await Move(ServerSession!, token, MedicalDoctor, wait: false);
        Assert.That(answer.Success, Is.True, answer.Message);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));

        var (success, message) = await Issue(hop, engineer.Mind, count: 2);
        Assert.That(success, Is.True, message);

        Assert.That(await PointRows(engineer.User), Is.EqualTo(new[] { (Medical, 2) }));
        Assert.That(await MoveRows(engineer.User), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("With moved_in_wait set (not the default) a department head waits that many minutes before changing the points of someone just moved into the department; the Captain does not, and nobody waits after a move back.")]
    public async Task MovedInWaitForHeads()
    {
        await OpenIssuing();
        Assert.That(MeritCVars.MovedInWait.DefaultValue, Is.Zero);

        // The side the owner did not choose.
        await OverrideCVar(Side.Server, MeritCVars.MovedInWait, 10);

        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var card = await Card(engineer.Mind);

        // A round twenty minutes old, so that the wait is the one after the move and not the round's age.
        await AgeRound(TimeSpan.FromMinutes(20));

        await WriteJob(card, StationEngineer, MedicalDoctor);

        var (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-moved")));

        // The station ranks do not wait.
        (success, message) = await Issue(captain, engineer.Mind);
        Assert.That(success, Is.True, message);

        await AgeRound(TimeSpan.FromMinutes(9));
        (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-moved")));

        await AgeRound(TimeSpan.FromMinutes(2));
        (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // Moved back: their own head changes their points at once.
        await WriteJob(card, MedicalDoctor, StationEngineer);
        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        Assert.That((await PointRows(engineer.User)).Select(row => row.Department),
            Is.EqualTo(new[] { Engineering, Medical, Medical }));

        // Switched off again during the round, as shipped: there is no wait.
        await OverrideCVar(Side.Server, MeritCVars.MovedInWait, 0);
        var moved = await Move(ServerSession!, await Token(second.Mind), MedicalDoctor, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);
        (success, message) = await Issue(cmo.Mind, second.Mind);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("A move late in the round does not keep the Captain or the Head of Personnel from changing the person's points.")]
    public async Task MoveNearRoundEndDoesNotBlockStationWide()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);

        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);
        await AgeRound(TimeSpan.FromMinutes(90));

        var moved = await Move(ServerSession!, await Token(engineer.Mind), Janitor, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);

        var (success, message) = await Issue(hop, engineer.Mind, count: 2);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(captain.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(engineer.User, Service), Is.EqualTo(3));
            Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
        }
    }

    [Test]
    [Description("The per-employee limit belongs to the seat and the account: moving the person gives no second allowance.")]
    public async Task LimitSurvivesAMove()
    {
        await OpenIssuing();

        // The round's pool out of the way: this is about the limit per employee.
        await OverrideCVar(Side.Server, MeritCVars.StationPoolPlusPerX, 100);
        await OverrideCVar(Side.Server, MeritCVars.StationPoolMinusPerX, 100);

        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);

        var (success, message) = await Issue(hop, engineer.Mind, count: 12);
        Assert.That(success, Is.True, message);

        var moved = await Move(ServerSession!, await Token(engineer.Mind), MedicalDoctor, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);

        (success, message) = await Issue(hop, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText("merits-issue-fail-employee", 0, true)));

        var line = await RosterLine(ServerSession!, engineer.Mind);
        Assert.That(line?.PlusLeft, Is.Zero);
        Assert.That(line?.Departments, Is.EqualTo(new[] { Medical }));

        // Taking is its own count, here as everywhere. Nothing can be taken from an empty counter, so the
        // new department gets points first.
        Assert.That(await Grant(engineer.User, Medical, 20), Is.True);
        (success, message) = await Issue(hop, engineer.Mind, demerit: true, count: 10);
        Assert.That(success, Is.True, message);
        Assert.That(await PointRows(engineer.User), Is.EqualTo(new[] { (Medical, -10), (Engineering, 12) }));
    }

    [Test]
    [Description("Job-change lines survive the undo for antagonists at round end: they move no points.")]
    public async Task JobChangeLinesSurviveTheAntagonistUndo()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);

        await MakeAntagonist(engineer.Mind);

        var moved = await Move(ServerSession!, await Token(engineer.Mind), MedicalDoctor, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);
        var (success, message) = await Issue(hop, engineer.Mind, count: 2);
        Assert.That(success, Is.True, message);

        await EndRound();

        var rows = await Rows(engineer.User);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.Single(row => row.Kind == (int) StandingChangeKind.Award).Status,
                Is.EqualTo((int) StandingChangeStatus.Undone), "The award an antagonist received was not undone, so this test proves nothing.");
            Assert.That(rows.Single(row => row.Kind == (int) StandingChangeKind.JobChange).Status,
                Is.EqualTo((int) StandingChangeStatus.Applied));
        }
    }

    #endregion

    #region Notices, alerts and what a move counts for

    [Test]
    [Description("Who is told of a move: the person, and the heads of the department they left and the one they joined. A console move names nobody.")]
    public async Task MoveNotices()
    {
        await OpenIssuing();
        await ListenForNotices();

        var hopMind = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var quartermaster = await MakeCrew(Quartermaster);
        var bystander = await MakeCrew(StationEngineer);

        var hopName = string.Empty;
        var hopBody = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            var mind = SEntMan.GetComponent<MindComponent>(hopMind);
            mind.CharacterName = "Harriet Personnel";
            hopName = mind.CharacterName;
            hopBody = mind.OwnedEntity!.Value;
        });

        var hopJob = await JobText(HeadOfPersonnel);
        var engineerText = await JobText(StationEngineer);
        var doctorText = await JobText(MedicalDoctor);
        var cargoText = await JobText(CargoTechnician);
        Assert.That(hopJob, Is.Not.Empty);
        var logged = MoveLog().Count;

        // At the console, by the Head of Personnel's hands.
        await WriteJob(await Card(engineer.Mind), StationEngineer, MedicalDoctor, hopBody);

        var consoleNotice = SLoc.GetString("merits-move-notice-console", ("job", doctorText), ("department", DepartmentText(Medical)));
        var headNotice = SLoc.GetString("merits-move-notice-head",
            ("name", "Crew Member 1"),
            ("old", engineerText),
            ("new", doctorText),
            ("by", string.Empty));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(NoticesOf(engineer.Session), Is.EqualTo(new[] { consoleNotice }));
            Assert.That(consoleNotice, Does.Not.Contain(hopName).And.Not.Contain(ServerSession!.Name),
                "A console move must not name whoever used the console.");
            Assert.That(consoleNotice, Does.Contain("can move you back"));

            Assert.That(NoticesOf(chief.Session), Is.EqualTo(new[] { headNotice }));
            Assert.That(NoticesOf(cmo.Session), Is.EqualTo(new[] { headNotice }));
            Assert.That(headNotice, Does.EndWith($"to {doctorText}."));
            Assert.That(headNotice, Does.Not.Contain(hopName));

            Assert.That(NoticesOf(quartermaster.Session), Is.Empty, "A head of neither department was told.");
            Assert.That(NoticesOf(bystander.Session), Is.Empty);
            Assert.That(NoticesOf(ServerSession!), Is.Empty);

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[0].Text, Does.Contain("ID card console").And.Contain(ServerSession!.Name));
            Assert.That(lines[0].Text, Does.Contain($"from {StationEngineer} to {MedicalDoctor}"));

            // The history line names the console and no person; the account is kept for the admins.
            var row = (await MoveRows(engineer.User)).Single();
            Assert.That(row.AuthorName, Is.EqualTo(Text("merits-move-author-console")));
            Assert.That(row.AuthorJob, Is.Null);
            Assert.That(row.AuthorUserId, Is.EqualTo(PlayerUser.UserId));
        }

        // With the crew ledger: the mover is named.
        Notices.Clear();
        logged = MoveLog().Count;

        var answer = await Move(ServerSession!, await Token(engineer.Mind), CargoTechnician, wait: false, reason: "Cargo is short of hands");
        Assert.That(answer.Success, Is.True, answer.Message);

        var appNotice = SLoc.GetString("merits-move-notice-app",
            ("by", hopJob),
            ("name", hopName),
            ("job", cargoText),
            ("department", DepartmentText(Cargo)),
            ("reason", "Cargo is short of hands"));
        var namedNotice = SLoc.GetString("merits-move-notice-head",
            ("name", "Crew Member 1"),
            ("old", doctorText),
            ("new", cargoText),
            ("by", SLoc.GetString("merits-move-by", ("job", hopJob), ("name", hopName))));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(NoticesOf(engineer.Session), Is.EqualTo(new[] { appNotice }));
            Assert.That(appNotice, Does.StartWith($"{hopJob} {hopName} moved you to {cargoText}"));
            Assert.That(appNotice, Does.Contain("Your ID card is unchanged").And.Contain("Cargo is short of hands"));

            Assert.That(NoticesOf(cmo.Session), Is.EqualTo(new[] { namedNotice }));
            Assert.That(NoticesOf(quartermaster.Session), Is.EqualTo(new[] { namedNotice }));
            Assert.That(namedNotice, Does.EndWith($"to {cargoText} by {hopJob} {hopName}."));

            Assert.That(NoticesOf(chief.Session), Is.Empty, "The head of a department that is no part of this move was told.");
            Assert.That(NoticesOf(bystander.Session), Is.Empty);
            Assert.That(NoticesOf(ServerSession!), Is.Empty, "The mover has the answer in the window.");

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[0].Text, Does.Contain(hopName).And.Contain($"from {MedicalDoctor} to {CargoTechnician}"));
            Assert.That(lines[0].Text, Does.Contain("move 2 of this person").And.Contain("Cargo is short of hands"));
        }
    }

    [Test]
    [Description("A player who has come back as another character is not told that an earlier character of theirs was moved. A head who makes a transfer at the console is told like any other head.")]
    public async Task MoveNoticeFollowsTheCharacter()
    {
        await OpenIssuing();
        await ListenForNotices();

        await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);

        var card = await Card(engineer.Mind);
        var token = await Token(engineer.Mind);

        var second = EntityUid.Invalid;
        var chiefBody = EntityUid.Invalid;
        var name = string.Empty;
        await Server.WaitAssertion(() =>
        {
            name = SEntMan.GetComponent<MindComponent>(engineer.Mind).CharacterName;
            chiefBody = Body(chief.Mind);
            second = MakeSecondCharacter(engineer.User, "Second Character", StationEngineer);
        });
        await RunTicksSync(2);

        await Server.WaitAssertion(() => Assert.That(engineer.Session.GetMind(), Is.EqualTo(second)));

        // At the console, by the hands of the head of the department the earlier character leaves.
        await WriteJob(card, StationEngineer, MedicalDoctor, chiefBody);

        var headNotice = SLoc.GetString("merits-move-notice-head",
            ("name", name),
            ("old", await JobText(StationEngineer)),
            ("new", await JobText(MedicalDoctor)),
            ("by", string.Empty));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
            Assert.That(await DepartmentOf(second), Is.EqualTo(Engineering));
            Assert.That(NoticesOf(engineer.Session), Is.Empty,
                "The player was told about a character they no longer play.");
            Assert.That(NoticesOf(chief.Session), Is.EqualTo(new[] { headNotice }),
                "A head who used the console must be told of the move like any other head.");
        }

        // With the crew ledger: the same.
        Notices.Clear();
        var answer = await Move(ServerSession!, token, CargoTechnician, wait: false);
        Assert.That(answer.Success, Is.True, answer.Message);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Cargo));
            Assert.That(await DepartmentOf(second), Is.EqualTo(Engineering));
            Assert.That(NoticesOf(engineer.Session), Is.Empty,
                "The player was told about a character they no longer play.");
        }
    }

    [Test]
    [Description("Admins are alerted, once each, when one person is moved a third time in a round and when one player makes many moves.")]
    public async Task MoveAlerts()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.WatchRoundMoves, 2);

        await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var doctor = await MakeCrew(MedicalDoctor);
        var card = await Card(engineer.Mind);
        var token = await Token(engineer.Mind);

        Assert.That((await Move(ServerSession!, token, MedicalDoctor, wait: false)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Is.Empty);

        // The mover's second move of the round.
        Assert.That((await Move(ServerSession!, await Token(doctor.Mind), Scientist)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(1));
        Assert.That(Merits.AlertsThisRound[0], Does.Contain(ServerSession!.Name).And.Contain("2 times"));

        // Console moves with nobody at the console count for the person, not for a player.
        await WriteJob(card, MedicalDoctor, Scientist);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(1));

        // The engineer's third move.
        await WriteJob(card, Scientist, StationEngineer);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(2));
        Assert.That(Merits.AlertsThisRound[1], Does.Contain(engineer.Session.Name).And.Contain("3 times"));

        // Neither alert comes twice.
        await WriteJob(card, StationEngineer, MedicalDoctor);
        Assert.That((await Move(ServerSession!, token, CargoTechnician)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(2));
        Assert.That(await Moves(), Is.EqualTo(6));
    }

    [Test]
    [Description("A moved crew member counts where they work: for the size of a department, and for who may audit it.")]
    public async Task MoveCountsForAuditDraw()
    {
        await OpenIssuing();
        await PlayerAs(Captain);

        var engineers = new List<(ICommonSession Session, EntityUid Mind, NetUserId User)>();
        for (var i = 0; i < 3; i++)
        {
            engineers.Add(await MakeCrew(StationEngineer));
        }

        var stays = await MakeCrew(StationEngineer);

        await Server.WaitAssertion(() =>
        {
            var counts = Merits.CountLivingCrewByDepartment();
            Assert.That(counts.GetValueOrDefault(Engineering), Is.EqualTo(4));
            Assert.That(counts.GetValueOrDefault(Medical), Is.Zero);
            Assert.That(Merits.DepartmentsOfAccount(engineers[0].User).Select(d => d.Id), Is.EquivalentTo(new[] { Engineering }));
        });

        foreach (var engineer in engineers)
        {
            await WriteJob(await Card(engineer.Mind), StationEngineer, MedicalDoctor);
        }

        await Server.WaitAssertion(() =>
        {
            var counts = Merits.CountLivingCrewByDepartment();
            Assert.That(counts.GetValueOrDefault(Engineering), Is.EqualTo(1));
            Assert.That(counts.GetValueOrDefault(Medical), Is.EqualTo(3));

            // Neither the department they came from nor the one they work in may be audited by them.
            Assert.That(Merits.DepartmentsOfAccount(engineers[0].User).Select(d => d.Id),
                Is.EquivalentTo(new[] { Engineering, Medical }));
            Assert.That(Merits.DepartmentsOfAccount(stays.User).Select(d => d.Id), Is.EquivalentTo(new[] { Engineering }));
        });
    }

    [Test]
    [Description("A job change belongs to one character and one round.")]
    public async Task JobChangeIsPerMind()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);

        await WriteJob(await Card(engineer.Mind), StationEngineer, MedicalDoctor);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));

        var second = EntityUid.Invalid;
        await Server.WaitAssertion(() => second = MakeSecondCharacter(engineer.User, "Second Character", StationEngineer));
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(second), Is.EqualTo(Engineering), "The player's next character inherited the move.");
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
            Assert.That((await RosterLine(ServerSession!, second))?.MovedFrom, Is.Null);
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Null, "One roster line per account.");
        }

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(30);
        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

        await PlayerAs(Captain);
        var mindNow = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var mind = engineer.Session.GetMind();
            Assert.That(mind, Is.Not.Null, "The engineer's player is not in the new round.");
            mindNow = mind!.Value;
            SetJob(mindNow, StationEngineer);
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mindNow, Is.Not.EqualTo(engineer.Mind));
            Assert.That(await DepartmentOf(mindNow), Is.EqualTo(Engineering));
            Assert.That((await RosterLine(ServerSession!, mindNow))?.MovedFrom, Is.Null);
            Assert.That(await Moves(), Is.Zero);
            Assert.That(Merits.AlertsThisRound, Is.Empty);
        }

        await Server.WaitAssertion(() =>
        {
            var data = Merits.GetAuthorityData(ServerSession!);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.MovesLeft, Is.EqualTo(10), "The moves of the last round were carried over.");
        });
    }

    #endregion
}
