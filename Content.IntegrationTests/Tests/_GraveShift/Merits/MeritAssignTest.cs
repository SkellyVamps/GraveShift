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
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Reassignment: a department per character for the rest of the round, set by a job change at the ID card
/// console or by the Assign control of the Head of Personnel, the Captain and the station AI.
/// </summary>
[TestOf(typeof(MeritSystem))]
public sealed class MeritAssignTest : MeritGameTest
{
    private static readonly EntProtoId IdConsole = "ComputerId";
    private static readonly EntProtoId CaptainCard = "CaptainIDCard";
    private static readonly EntProtoId PassengerCard = "PassengerIDCard";

    private const string Quartermaster = "Quartermaster";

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
        await Server.WaitPost(() => authority = Merits.TryGetAuthority(mind, out _, out _));
        return authority;
    }

    private async Task<int> Moves()
    {
        var moves = 0;
        await Server.WaitPost(() => moves = Merits.GetRoundStats().Moves);
        return moves;
    }

    /// <summary>
    /// The admin log lines the service record has written about moves between departments.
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
        var message = new IdCardConsoleComponent.WriteToTargetIdMessage(
            "Some Name",
            "Some Title",
            access.Select(tag => new ProtoId<AccessLevelPrototype>(tag)).ToList(),
            job == null ? (ProtoId<JobPrototype>?) null : new ProtoId<JobPrototype>(job))
        {
            Actor = ServerSession!.AttachedEntity!.Value,
        };

        SEntMan.EventBus.RaiseLocalEvent(console, message);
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

    [Test]
    [Description("A job change at the ID card console moves the person: who their head is, and where entries from now on are stored.")]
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

        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
        Assert.That(await Moves(), Is.EqualTo(1));

        var line = await RosterLine(cmo.Session, engineer.Mind);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(line, Is.Not.Null, "The new head is not offered the person.");
            Assert.That(line!.Department, Is.EqualTo(Medical));
            Assert.That(line.MovedFrom, Is.EqualTo(Engineering));
            Assert.That(line.JobId, Is.EqualTo(StationEngineer));
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Null, "The old head is still offered the person.");

            var own = await RosterLine(ServerSession!, engineer.Mind);
            Assert.That(own?.Department, Is.EqualTo(Medical));
            Assert.That(own?.MovedFrom, Is.EqualTo(Engineering));
        }

        // The old head can no longer record for them; the Captain's entry goes to the new department.
        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-scope")));

        (success, message) = await Issue(captain, engineer.Mind);
        Assert.That(success, Is.True, message);

        Assert.That((await Rows(engineer.User)).Select(row => (row.Department, row.Amount)),
            Is.EqualTo(new[] { (Medical, 1), (Engineering, 1) }),
            "The entry of before the move must stay where it was recorded.");

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(1));
            Assert.That(await Standing(engineer.User, Medical), Is.EqualTo(1));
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

        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering), "A write without an authorised card moved someone.");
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

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
            Assert.That(await Moves(), Is.EqualTo(1));
            Assert.That(NoticesOf(engineer.Session),
                Is.EqualTo(new[] { SLoc.GetString("merits-assign-notice-console", ("department", DepartmentText(Medical))) }));
        }

        // Saving again with the same job moves nobody and tells nobody.
        await Server.WaitPost(() => Save(console, MedicalDoctor));
        await RunTicksSync(2);
        Assert.That(await Moves(), Is.EqualTo(1));
        Assert.That(NoticesOf(engineer.Session), Has.Count.EqualTo(1));

        // And back to a job of the department they joined in.
        await Server.WaitPost(() => Save(console, AtmosphericTechnician));
        await RunTicksSync(2);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
        Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.Null);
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
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(engineer.Session), Is.Empty);
            Assert.That(MoveLog(), Has.Count.EqualTo(logged));
            Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.Null);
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
            var key = SEntMan.GetComponent<StationRecordKeyStorageComponent>(card).Key;
            Assert.That(key, Is.Not.Null);
            Assert.That(_records.RemoveRecord(key!.Value), Is.True);
            Assert.That(RecordJob(card), Is.Null);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null,
                "The card holds a job of its own, so this test proves nothing.");

            // A rename: the window sends the job its dropdown happens to show.
            Save(console, Passenger);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype?.Id, Is.EqualTo(Passenger));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering), "A rename moved someone to Civilian.");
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

        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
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
        Assert.That(home, Is.Not.Null.And.Not.EqualTo(Civilian), "The job needs a tracked department of its own.");

        var card = await Card(clown.Mind);
        var logged = MoveLog().Count;

        // A rename: the window sends the job its dropdown happens to show.
        await WriteJob(card, securityClown, Passenger);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(clown.Mind), Is.EqualTo(home), "A rename moved someone to Civilian.");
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
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(Notices, Is.Empty);
            Assert.That(MoveLog(), Has.Count.EqualTo(logged));
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);
        }
    }

    [Test]
    [Description("A new job in the department the person is in already is no move, and nobody is told.")]
    public async Task SameDepartmentIsIgnored()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var logged = MoveLog().Count;

        await WriteJob(await Card(engineer.Mind), StationEngineer, AtmosphericTechnician);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(Notices, Is.Empty);
            Assert.That(MoveLog(), Has.Count.EqualTo(logged));
            Assert.That(Merits.AlertsThisRound, Is.Empty);

            var line = await RosterLine(chief.Session, engineer.Mind);
            Assert.That(line?.MovedFrom, Is.Null);
            Assert.That(line?.JobId, Is.EqualTo(StationEngineer), "The service record names the job they joined as.");
        }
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
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(Notices, Is.Empty);
            Assert.That(MoveLog(), Has.Count.EqualTo(logged));
        }
    }

    [Test]
    [Description("A job outside the tracked departments moves nobody: a card written to Captain makes no Captain in the service record.")]
    public async Task UntrackedJobMovesNobody()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);

        await WriteJob(await Card(engineer.Mind), StationEngineer, Captain);
        await WriteJob(await Card(engineer.Mind), Captain, StationAi);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(await IsAuthority(engineer.Mind), Is.False);
            Assert.That(NoticesOf(engineer.Session), Is.Empty);
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Not.Null, "They are still crew to the Head of Personnel.");
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(engineer.Session), Is.Null));
    }

    [Test]
    [Description("Writing a job of the department the person joined in ends the assignment.")]
    public async Task HomeDepartmentRestores()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var card = await Card(engineer.Mind);

        await WriteJob(card, StationEngineer, MedicalDoctor);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
        Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Null);

        // Not the job they joined as, but one of the same department.
        await WriteJob(card, MedicalDoctor, AtmosphericTechnician);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.EqualTo(2));

            var line = await RosterLine(chief.Session, engineer.Mind);
            Assert.That(line, Is.Not.Null);
            Assert.That(line!.Department, Is.EqualTo(Engineering));
            Assert.That(line.MovedFrom, Is.Null);
        }

        // Home again, the head records at once.
        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(engineer.User)).Single().Department, Is.EqualTo(Engineering));
    }

    [Test]
    [Description("An authority's service record never moves. With console_demotes off (not the default), a head's own card written to another job changes nothing here.")]
    public async Task HeadsAreNeverMoved()
    {
        await OpenIssuing();

        // The side the owner did not choose: authority follows the joined job whatever the card says.
        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, false);
        await ListenForNotices();
        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var logged = MoveLog().Count;

        await WriteJob(await Card(chief.Mind), ChiefEngineer, MedicalDoctor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(chief.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(await IsAuthority(chief.Mind), Is.True);
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);
            Assert.That(NoticesOf(chief.Session), Is.Empty);

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Low));
            Assert.That(lines[0].Text, Does.Contain("does not move"));
        }

        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // The same for the Captain, the Head of Personnel and the station AI.
        var captainCard = await Card(await PlayerAs(Captain));
        await WriteJob(captainCard, Captain, Passenger);
        Assert.That(await IsAuthority(PlayerMindNow()), Is.True);
        Assert.That(await Moves(), Is.Zero);
    }

    private EntityUid PlayerMindNow()
    {
        return ServerSession!.GetMind()!.Value;
    }

    [Test]
    [Description("The switch of question Q3, flipped during a round: with console_demotes off a head whose own card is written to another job stays an authority; switched on, they are none until it is written back.")]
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
        Assert.That(await IsAuthority(chief.Mind), Is.True, "With the switch off, the write changes nothing.");

        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief.Mind), Is.False);
            Assert.That(await DepartmentOf(chief.Mind), Is.EqualTo(Engineering), "Demoted, not moved.");

            var (success, message) = await Issue(chief.Mind, engineer.Mind);
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(chief.Session), Is.Null));

        // Switched off again while the head is demoted, as a server owner would to undo it: the head has
        // everything back at once, without a write.
        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, false);

        Assert.That(await IsAuthority(chief.Mind), Is.True, "Switching console_demotes off did not give a demoted head authority back.");
        await Server.WaitAssertion(() =>
        {
            var data = Merits.GetAuthorityData(chief.Session);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Departments, Is.EqualTo(new[] { Engineering }));
        });
        Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);

        var (allowed, why) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(allowed, Is.True, why);

        // And on once more: who was demoted is remembered either way.
        await OverrideCVar(Side.Server, MeritCVars.ConsoleDemotes, true);
        Assert.That(await IsAuthority(chief.Mind), Is.False);
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(chief.Session), Is.Null));

        // Written back to the job they joined as.
        await WriteJob(card, MedicalDoctor, ChiefEngineer);
        Assert.That(await IsAuthority(chief.Mind), Is.True);
        Assert.That((await Issue(chief.Mind, engineer.Mind)).Success, Is.True);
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

    [Test]
    [Description("The real console: a head demoted while their station record existed is restored by writing the card back to the job they joined as, also when the record has gone since and the card names no previous job.")]
    public async Task DemotedHeadIsRestoredAfterTheRecordIsGone()
    {
        await OpenIssuing();
        await ListenForNotices();
        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var chiefJob = string.Empty;
        await Server.WaitPost(() => chiefJob = SProtoMan.Index<JobPrototype>(ChiefEngineer).LocalizedName);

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

        Assert.That(await IsAuthority(chief.Mind), Is.False, "The demotion did not take.");
        var (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        var logged = MoveLog().Count;

        await Server.WaitAssertion(() =>
        {
            // As a clerical error, cryostorage or an admin leaves it.
            RemoveRecordOf(card);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null);

            Save(console, ChiefEngineer);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype?.Id, Is.EqualTo(ChiefEngineer));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief.Mind), Is.True, "A write back to the head's own job did not restore a head whose station record was gone.");
            Assert.That(await RosterLine(chief.Session, engineer.Mind), Is.Not.Null);
            Assert.That(await DepartmentOf(chief.Mind), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(chief.Session), Is.EqualTo(new[]
            {
                SLoc.GetString("merits-demote-notice", ("job", chiefJob), ("assigner", "false")),
                SLoc.GetString("merits-demote-restored", ("job", chiefJob), ("assigner", "false")),
            }));

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Low));
            Assert.That(lines[0].Text, Does.Contain("had no job on record"));
            Assert.That(lines[1].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[1].Text, Does.Contain("is restored"));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(chief.Session), Is.Not.Null));
        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // The same write again says nothing more.
        await Server.WaitPost(() => Save(console, ChiefEngineer));
        await RunTicksSync(2);
        Assert.That(await IsAuthority(chief.Mind), Is.True);
        Assert.That(NoticesOf(chief.Session), Has.Count.EqualTo(2));
    }

    [Test]
    [Description("The real console, a head's card whose station record is gone. The job the console's window sends with every save of such a card (a rename included) demotes nobody and tells the admins; any other job was picked by hand and demotes at once. The console never grants: the head's own job on such a card changes nothing for a head who was not demoted.")]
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
            Assert.That(await IsAuthority(chief.Mind), Is.True, "A rename demoted a head.");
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
            Assert.That(NoticesOf(chief.Session), Has.Count.EqualTo(1));
            Assert.That(await DepartmentOf(chief.Mind), Is.EqualTo(Engineering), "Demoted, not moved.");
        }

        // Another head, the same missing record, and a job that the window never sends by itself.
        logged = MoveLog().Count;
        await Server.WaitAssertion(() =>
        {
            IdCardConsoleComponent comp;
            (console, comp, card) = ConsoleWithCardOf(cmo.Mind);
            Authorise(console, comp, CaptainCard);
            RemoveRecordOf(card);
            Assert.That(SEntMan.GetComponent<IdCardComponent>(card).JobPrototype, Is.Null);

            // The head's own job on a card with no record: nothing to take and nothing to give.
            Save(console, ChiefMedicalOfficer);
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(cmo.Mind), Is.True);
            Assert.That(NoticesOf(cmo.Session), Is.Empty);
            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Low));
        }

        // A second head whose record-less card names no job: a hand-picked job demotes at once.
        var hos = await MakeCrew(HeadOfSecurity);
        Assert.That(await IsAuthority(hos.Mind), Is.True, "The Head of Security must be an authority for this test.");
        logged = MoveLog().Count;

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
            Assert.That(await IsAuthority(hos.Mind), Is.False, "A hand-picked job on a card with no record did not demote the head.");
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(hos.Session), Has.Count.EqualTo(1));

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Low));
            Assert.That(lines[0].Text, Does.Contain("had no job on record").And.Contain("does not move"));
            Assert.That(lines[1].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[1].Text, Does.Contain("lost the authority"));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(hos.Session), Is.Null));

        // Written back.
        await Server.WaitPost(() => Save(console, HeadOfSecurity));
        await RunTicksSync(2);
        Assert.That(await IsAuthority(hos.Mind), Is.True);
        Assert.That(NoticesOf(hos.Session), Has.Count.EqualTo(2));

        // Nobody else became anything.
        Assert.That(await IsAuthority(engineer.Mind), Is.False);
    }

    [Test]
    [Description("As shipped: a department head whose own card is written to another job at the ID card console can no longer record, open a record or be sent the Crew records state, and is not moved. Only writing the card back to the job they joined as restores it.")]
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
        var logged = MoveLog().Count;

        var chiefJob = string.Empty;
        await Server.WaitPost(() => chiefJob = SProtoMan.Index<JobPrototype>(ChiefEngineer).LocalizedName);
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

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief), Is.False);
            Assert.That(await DepartmentOf(chief), Is.EqualTo(Engineering), "Demoted, not moved.");
            Assert.That(await Moves(), Is.Zero);
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Null);

            // The head is told what happened and how it ends; nobody else is told anything.
            var demoteNotice = SLoc.GetString("merits-demote-notice", ("job", chiefJob), ("assigner", "false"));
            Assert.That(demoteNotice, Does.Contain(chiefJob));
            Assert.That(demoteNotice, Does.Not.Contain("assign"), "A department head never could assign.");
            Assert.That(NoticesOf(ServerSession!), Is.EqualTo(new[] { demoteNotice }));
            Assert.That(NoticesOf(captain.Session), Is.Empty);
            Assert.That(demoteNotice, Does.Contain("cannot record").And.Contain("written back"));
            Assert.That(demoteNotice, Does.Not.Contain(ServerSession!.Name), "A console notice names nobody.");

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(2));
            Assert.That(lines[0].Text, Does.Contain("does not move"));
            Assert.That(lines[1].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[1].Text, Does.Contain("lost the authority"));
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!), Is.Null));

        (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        AssertNoView(await View(ServerSession!, token));

        // The rest of the station is untouched: the Captain still records for and opens the engineer.
        (success, message) = await Issue(captain.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);
        Assert.That((await View(captain.Session, token)).Status, Is.EqualTo(MeritViewStatus.Ok));

        // Another ordinary job, and another head's job: neither is the job they joined as, so neither
        // restores anything. The console never grants authority, not even to someone who was a head.
        await WriteJob(card, MedicalDoctor, Passenger);
        Assert.That(await IsAuthority(chief), Is.False);

        await WriteJob(card, Passenger, ChiefMedicalOfficer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief), Is.False, "A card written to another head's job made a head.");
            Assert.That(await DepartmentOf(chief), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.Zero);
            Assert.That(NoticesOf(ServerSession!), Has.Count.EqualTo(1), "Told once, not with every further write.");
        }

        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!), Is.Null));
        (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        // Written back to the job they joined as: everything is theirs again.
        logged = MoveLog().Count;
        await WriteJob(card, ChiefMedicalOfficer, ChiefEngineer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(chief), Is.True);
            Assert.That(await RosterLine(ServerSession!, engineer.Mind), Is.Not.Null);
            Assert.That(await Moves(), Is.Zero);
            Assert.That(MoveLog().Skip(logged).Select(line => line.Text), Has.Some.Contain("is restored"));
            Assert.That(NoticesOf(ServerSession!).Last(),
                Is.EqualTo(SLoc.GetString("merits-demote-restored", ("job", chiefJob), ("assigner", "false"))));
            Assert.That(NoticesOf(ServerSession!), Has.Count.EqualTo(2));
        }

        await Server.WaitAssertion(() =>
        {
            var data = Merits.GetAuthorityData(ServerSession!);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Departments, Is.EqualTo(new[] { Engineering }));
            Assert.That(data.StationWide, Is.False);
        });

        (success, message) = await Issue(chief, engineer.Mind);
        Assert.That(success, Is.True, message);

        var answer = await View(ServerSession!, token);
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That(answer.Data!.MeritsGiven, Is.EqualTo(2), "The points given before the demotion still count against the limit.");
    }

    [Test]
    [Description("As shipped: a Head of Personnel whose own card is written to another job at the ID card console loses the Assign control with everything else, and has it again once the card is written back.")]
    public async Task DemotedAssignerCannotAssignUntilWrittenBack()
    {
        await OpenIssuing();
        await ListenForNotices();
        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);
        var card = await Card(hop);
        var token = await Token(engineer.Mind);

        var hopJob = string.Empty;
        await Server.WaitPost(() => hopJob = SProtoMan.Index<JobPrototype>(HeadOfPersonnel).LocalizedName);

        // Proof that this assigner may assign at all.
        var moved = await Assign(ServerSession!, token, Medical, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!)?.CanAssign, Is.True));

        await WriteJob(card, HeadOfPersonnel, Passenger);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await IsAuthority(hop), Is.False);

            var refused = await Assign(ServerSession!, token, Science);
            Assert.That(refused.Success, Is.False);
            Assert.That(refused.Message, Is.EqualTo(Text("merits-assign-fail")));

            // Not to send them home either.
            var back = await Assign(ServerSession!, token, null);
            Assert.That(back.Success, Is.False);
            Assert.That(back.Message, Is.EqualTo(Text("merits-assign-fail")));

            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
            Assert.That(await Moves(), Is.EqualTo(1));

            var (success, message) = await Issue(hop, engineer.Mind);
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));
        }

        AssertNoView(await View(ServerSession!, token));
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!), Is.Null));

        // The same for the Captain: station-wide authority is taken away like any other.
        await WriteJob(await Card(captain.Mind), Captain, Passenger);
        Assert.That(await IsAuthority(captain.Mind), Is.False);
        var captainRefused = await Assign(captain.Session, token, Science, wait: false);
        Assert.That(captainRefused.Success, Is.False);
        Assert.That(captainRefused.Message, Is.EqualTo(Text("merits-assign-fail")));
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(captain.Session), Is.Null));

        // Written back.
        await WriteJob(card, Passenger, HeadOfPersonnel);
        Assert.That(await IsAuthority(hop), Is.True);

        // An assigner is told that assigning went and came back with the rest.
        var took = SLoc.GetString("merits-demote-notice", ("job", hopJob), ("assigner", "true"));
        var gave = SLoc.GetString("merits-demote-restored", ("job", hopJob), ("assigner", "true"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(took, Does.Contain("or assign departments."));
            Assert.That(gave, Does.Contain("and assign departments again."));
            Assert.That(NoticesOf(ServerSession!).Where(text => text == took || text == gave), Is.EqualTo(new[] { took, gave }));
        }
        await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(ServerSession!)?.CanAssign, Is.True));

        var again = await Assign(ServerSession!, token, Science);
        Assert.That(again.Success, Is.True, again.Message);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Science));
        Assert.That((await View(ServerSession!, token)).Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That((await Issue(hop, engineer.Mind)).Success, Is.True);
    }

    [Test]
    [Description("A card written to a head's job moves its owner into that department and makes nobody a head: authority comes from the job a character joined as.")]
    public async Task AssignedHeadJobGrantsNoAuthority()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AuditMinMinutes, 0);
        await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var doctor = await MakeCrew(MedicalDoctor);

        await WriteJob(await Card(engineer.Mind), StationEngineer, ChiefMedicalOfficer);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
            Assert.That(await IsAuthority(engineer.Mind), Is.False);

            var line = await RosterLine(cmo.Session, engineer.Mind);
            Assert.That(line, Is.Not.Null, "To the real head they are a member of the department.");
            Assert.That(line!.JobId, Is.EqualTo(StationEngineer));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.GetAuthorityData(engineer.Session), Is.Null);

            // An audit of Medical is recorded for the head who joined as one, and for nobody else.
            var receivers = Merits.AuditReceivers(Medical, null);
            Assert.That(receivers.Select(receiver => receiver.Mind), Is.EqualTo(new[] { cmo.Mind }));
        });

        var (success, message) = await Issue(engineer.Mind, doctor.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));

        AssertNoView(await View(engineer.Session, await Token(doctor.Mind)));

        var assigned = await Assign(engineer.Session, await Token(doctor.Mind), Engineering, wait: false);
        Assert.That(assigned.Success, Is.False);
        Assert.That(assigned.Message, Is.EqualTo(Text("merits-assign-fail")));
    }

    private static void AssertNoView(MeritViewResultEvent answer)
    {
        Assert.That(answer.Status, Is.EqualTo(MeritViewStatus.Refused));
        Assert.That(answer.Data, Is.Null);
    }

    [Test]
    [Description("The Assign control belongs to the Head of Personnel, the Captain and the station AI, and to nobody else. The server decides.")]
    public async Task AppAssignNeedsAnAssigner()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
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
                     (ServerSession!, "a department head"), (passenger.Session, "a passenger"),
                     (deadHop.Session, "a dead Head of Personnel"), (engineer.Session, "the person themselves"),
                 })
        {
            var refused = await Assign(session, token, Medical, wait: false);
            Assert.That(refused.Success, Is.False, what);
            Assert.That(refused.Message, Is.EqualTo(Text("merits-assign-fail")), what);
        }

        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));
        Assert.That(await Moves(), Is.Zero);

        var expected = Engineering;
        foreach (var (session, department) in new[] { (hop.Session, Medical), (captain.Session, Science), (ai.Session, Cargo) })
        {
            var answer = await Assign(session, token, department, wait: false);
            Assert.That(answer.Success, Is.True, answer.Message);
            Assert.That(answer.Message, Is.EqualTo(SLoc.GetString("merits-assign-ok",
                ("name", "Crew Member 6"),
                ("department", DepartmentText(department)))));

            expected = department;
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(expected));
        }

        Assert.That(await Moves(), Is.EqualTo(3));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.GetAuthorityData(hop.Session)?.CanAssign, Is.True);
            Assert.That(Merits.GetAuthorityData(captain.Session)?.CanAssign, Is.True);
            Assert.That(Merits.GetAuthorityData(ai.Session)?.CanAssign, Is.True);
            Assert.That(Merits.GetAuthorityData(ServerSession!)?.CanAssign, Is.False, "A department head records entries and assigns nobody.");
            Assert.That(Merits.GetAuthorityData(passenger.Session), Is.Null);
            Assert.That(Merits.GetAuthorityData(deadHop.Session)?.CanAssign, Is.Not.True);
        });
    }

    [Test]
    [Description("Assign refuses heads, the assigner's own account, and every department that is not one of the tracked seven. What the client typed is never logged.")]
    public async Task AppAssignRefusesHeadsSelfAndBadDepartments()
    {
        await OpenIssuing();

        // The test client joined as an engineer and is now, as a second character, the Head of Personnel.
        var earlier = await PlayerAs(StationEngineer);
        await Server.WaitAssertion(() =>
        {
            var boss = MakeSecondCharacter(PlayerUser, "The Boss", HeadOfPersonnel);
            Assert.That(ServerSession!.GetMind(), Is.EqualTo(boss));
            Assert.That(Merits.TryGetReceiver(earlier, out var account, out _), Is.True);
            Assert.That(account, Is.EqualTo(PlayerUser));
        });
        await RunTicksSync(2);

        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var logged = Merits.RecentLog.Count;

        // Proof that this assigner may assign at all.
        var ok = await Assign(ServerSession!, await Token(engineer.Mind), Medical, wait: false);
        Assert.That(ok.Success, Is.True, ok.Message);

        var head = await Assign(ServerSession!, await Token(chief.Mind), Medical);
        Assert.That(head.Success, Is.False);
        Assert.That(head.Message, Is.EqualTo(Text("merits-assign-fail-head")));

        var self = await Assign(ServerSession!, await Token(earlier), Medical);
        Assert.That(self.Success, Is.False);
        Assert.That(self.Message, Is.EqualTo(Text("merits-assign-fail")));

        var unknownToken = await Assign(ServerSession!, 987654, Medical);
        Assert.That(unknownToken.Success, Is.False);
        Assert.That(unknownToken.Message, Is.EqualTo(Text("merits-assign-fail")));

        var huge = new string('x', 10000);
        foreach (var department in new[] { "Command", string.Empty, "NoSuchDepartment", "engineering", " Engineering", "Silicon", huge })
        {
            var answer = await Assign(ServerSession!, await Token(engineer.Mind), department);
            Assert.That(answer.Success, Is.False, department);
            Assert.That(answer.Message, Is.EqualTo(Text("merits-assign-fail")), department);
            Assert.That(answer.Message, Does.Not.Contain("xxxx"));
        }

        var same = await Assign(ServerSession!, await Token(engineer.Mind), Medical);
        Assert.That(same.Success, Is.False);
        Assert.That(same.Message, Is.EqualTo(Text("merits-assign-fail-same")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));
            Assert.That(await DepartmentOf(chief.Mind), Is.EqualTo(Engineering));
            Assert.That(await DepartmentOf(earlier), Is.EqualTo(Engineering));
            Assert.That(await Moves(), Is.EqualTo(1));

            var lines = Merits.RecentLog.Skip(logged).Select(line => line.Text).ToList();
            Assert.That(lines, Has.Count.EqualTo(1), "A refused request writes no log line.");
            Assert.That(string.Concat(lines), Does.Not.Contain("xxxx").And.Not.Contain("NoSuchDepartment").And.Not.Contain("Command"));
        }
    }

    [Test]
    [Description("Assign with no department sends the person back to the department they joined in.")]
    public async Task AppAssignBackRestores()
    {
        await OpenIssuing();
        await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);

        var nowhere = await Assign(ServerSession!, token, null, wait: false);
        Assert.That(nowhere.Success, Is.False);
        Assert.That(nowhere.Message, Is.EqualTo(Text("merits-assign-fail-same")));

        var moved = await Assign(ServerSession!, token, Science);
        Assert.That(moved.Success, Is.True, moved.Message);
        Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.EqualTo(Engineering));

        var back = await Assign(ServerSession!, token, null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(back.Success, Is.True, back.Message);
            Assert.That(back.Message, Is.EqualTo(SLoc.GetString("merits-assign-ok",
                ("name", "Crew Member 1"),
                ("department", DepartmentText(Engineering)))));
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Engineering));

            var line = await RosterLine(ServerSession!, engineer.Mind);
            Assert.That(line?.Department, Is.EqualTo(Engineering));
            Assert.That(line?.MovedFrom, Is.Null);
            Assert.That(await Moves(), Is.EqualTo(2));
        }

        // Naming the home department does the same as naming none.
        Assert.That((await Assign(ServerSession!, token, Medical)).Success, Is.True);
        Assert.That((await Assign(ServerSession!, token, Engineering)).Success, Is.True);
        Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.Null);
    }

    [Test]
    [Description("One assign request per two seconds, per player.")]
    public async Task AssignRateLimit()
    {
        await OpenIssuing();
        await PlayerAs(HeadOfPersonnel);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);

        var first = await Assign(ServerSession!, token, Medical, wait: false);
        Assert.That(first.Success, Is.True, first.Message);

        var second = await Assign(ServerSession!, token, Science, wait: false);
        Assert.That(second.Success, Is.False);
        Assert.That(second.Message, Is.EqualTo(Text("merits-assign-fail-busy")));
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));

        // The limit is per player.
        var other = await Assign(captain.Session, token, Cargo, wait: false);
        Assert.That(other.Success, Is.True, other.Message);

        // After the two seconds the first player is heard again.
        var third = await Assign(ServerSession!, token, Science);
        Assert.That(third.Success, Is.True, third.Message);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Science));
        Assert.That(await Moves(), Is.EqualTo(3));
    }

    [Test]
    [Description("Someone who has disconnected can be assigned; their entries from then on go to the new department.")]
    public async Task AssignWorksForADisconnectedTarget()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);

        await Server.RemoveDummySession(engineer.Session);
        await RunTicksSync(5);

        var answer = await Assign(ServerSession!, token, Medical, wait: false);
        Assert.That(answer.Success, Is.True, answer.Message);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));

        var (success, message) = await Issue(hop, engineer.Mind, count: 2);
        Assert.That(success, Is.True, message);

        var row = (await Rows(engineer.User)).Single();
        Assert.That((row.Department, row.Amount), Is.EqualTo((Medical, 2)));
    }

    [Test]
    [Description("As shipped there is no wait after a move: the head of the department someone was just moved into records for them at once, whether the move was made at the console or with the Assign control.")]
    public async Task HeadRecordsForNewlyMovedAtOnce()
    {
        await OpenIssuing();

        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);

        // A round twenty minutes old with the ten minute rule for new arrivals in force, so that a wait
        // after the move would show.
        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);
        await AgeRound(TimeSpan.FromMinutes(20));

        // At the console.
        await WriteJob(await Card(engineer.Mind), StationEngineer, MedicalDoctor);
        Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));

        var (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // With the Assign control.
        var moved = await Assign(ServerSession!, await Token(second.Mind), Medical, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);

        (success, message) = await Issue(cmo.Mind, second.Mind, demerit: true);
        Assert.That(success, Is.True, message);

        // The head may open the record at once as well.
        Assert.That((await View(cmo.Session, await Token(second.Mind))).Status, Is.EqualTo(MeritViewStatus.Ok));

        // And the station-wide authorities as before.
        (success, message) = await Issue(hop, engineer.Mind);
        Assert.That(success, Is.True, message);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await Rows(engineer.User)).Select(row => (row.Department, row.Amount)),
                Is.EqualTo(new[] { (Medical, 1), (Medical, 1) }));
            Assert.That((await Rows(second.User)).Select(row => (row.Department, row.Amount)),
                Is.EqualTo(new[] { (Medical, -1) }));
        }
    }

    [Test]
    [Description("With moved_in_wait on (not the default) a department head waits before recording for someone just moved into the department; the Captain does not, and nobody waits after a restore.")]
    public async Task MovedInWaitForHeads()
    {
        await OpenIssuing();
        Assert.That(MeritCVars.MovedInWait.DefaultValue, Is.False);

        // The side the owner did not choose.
        await OverrideCVar(Side.Server, MeritCVars.MovedInWait, true);

        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var card = await Card(engineer.Mind);

        // A round twenty minutes old, with the ten minute wait that also applies to new arrivals.
        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);
        await AgeRound(TimeSpan.FromMinutes(20));

        await WriteJob(card, StationEngineer, MedicalDoctor);

        var (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-moved")));

        // Station-wide authorities do not wait.
        (success, message) = await Issue(captain, engineer.Mind);
        Assert.That(success, Is.True, message);

        await AgeRound(TimeSpan.FromMinutes(9));
        (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-moved")));

        await AgeRound(TimeSpan.FromMinutes(2));
        (success, message) = await Issue(cmo.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        // Sent home: their own head records at once.
        await WriteJob(card, MedicalDoctor, StationEngineer);
        (success, message) = await Issue(chief.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        Assert.That((await Rows(engineer.User)).Select(row => row.Department),
            Is.EqualTo(new[] { Engineering, Medical, Medical }));

        // Switched off again during the round, as shipped: there is no wait.
        await OverrideCVar(Side.Server, MeritCVars.MovedInWait, false);
        await WriteJob(await Card(second.Mind), StationEngineer, MedicalDoctor);
        (success, message) = await Issue(cmo.Mind, second.Mind);
        Assert.That(success, Is.True, message);
    }

    [Test]
    [Description("A move late in the round does not keep the Captain or the Head of Personnel from recording for the person.")]
    public async Task MoveNearRoundEndDoesNotBlockStationWide()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);

        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);
        await AgeRound(TimeSpan.FromMinutes(90));

        var moved = await Assign(ServerSession!, await Token(engineer.Mind), Service, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);

        var (success, message) = await Issue(hop, engineer.Mind, count: 2);
        Assert.That(success, Is.True, message);
        (success, message) = await Issue(captain.Mind, engineer.Mind);
        Assert.That(success, Is.True, message);

        await Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(engineer.User, Service), Is.EqualTo(3));
            Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
        }
    }

    [Test]
    [Description("The per-person limit belongs to the giver and the account: moving the person gives no second allowance.")]
    public async Task LimitSurvivesAMove()
    {
        await OpenIssuing();
        var hop = await PlayerAs(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);

        var (success, message) = await Issue(hop, engineer.Mind, count: 3);
        Assert.That(success, Is.True, message);

        var moved = await Assign(ServerSession!, await Token(engineer.Mind), Medical, wait: false);
        Assert.That(moved.Success, Is.True, moved.Message);

        (success, message) = await Issue(hop, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(3, 3)));

        var line = await RosterLine(ServerSession!, engineer.Mind);
        Assert.That(line?.MeritsGiven, Is.EqualTo(3));
        Assert.That(line?.Department, Is.EqualTo(Medical));

        // Demerits are their own count, here as everywhere.
        (success, message) = await Issue(hop, engineer.Mind, demerit: true, count: 3);
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(engineer.User)).Select(row => (row.Department, row.Amount)),
            Is.EqualTo(new[] { (Medical, -3), (Engineering, 3) }));
    }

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
        var hopJob = string.Empty;
        var hopBody = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            var mind = SEntMan.GetComponent<MindComponent>(hopMind);
            mind.CharacterName = "Harriet Personnel";
            hopName = mind.CharacterName;
            hopBody = mind.OwnedEntity!.Value;
            hopJob = SProtoMan.Index<JobPrototype>(HeadOfPersonnel).LocalizedName;
        });

        Assert.That(hopJob, Is.Not.Empty);
        var logged = MoveLog().Count;

        // At the console, by the Head of Personnel's hands.
        await WriteJob(await Card(engineer.Mind), StationEngineer, MedicalDoctor, hopBody);

        var consoleNotice = SLoc.GetString("merits-assign-notice-console", ("department", DepartmentText(Medical)));
        var headNotice = SLoc.GetString("merits-assign-notice-head",
            ("name", "Crew Member 1"),
            ("old", DepartmentText(Engineering)),
            ("new", DepartmentText(Medical)),
            ("by", string.Empty));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(NoticesOf(engineer.Session), Is.EqualTo(new[] { consoleNotice }));
            Assert.That(consoleNotice, Does.Not.Contain(hopName).And.Not.Contain(ServerSession!.Name),
                "A console move must not name whoever used the console.");
            Assert.That(consoleNotice, Does.Contain("can assign you back"));

            Assert.That(NoticesOf(chief.Session), Is.EqualTo(new[] { headNotice }));
            Assert.That(NoticesOf(cmo.Session), Is.EqualTo(new[] { headNotice }));
            Assert.That(headNotice, Does.EndWith($"to {DepartmentText(Medical)}."));
            Assert.That(headNotice, Does.Not.Contain(hopName));

            Assert.That(NoticesOf(quartermaster.Session), Is.Empty, "A head of neither department was told.");
            Assert.That(NoticesOf(bystander.Session), Is.Empty);
            Assert.That(NoticesOf(ServerSession!), Is.Empty);

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[0].Text, Does.Contain("ID card console").And.Contain(ServerSession!.Name));
            Assert.That(lines[0].Text, Does.Contain("from Engineering to Medical"));
        }

        // With the Assign control: the assigner is named.
        Notices.Clear();
        logged = MoveLog().Count;

        var answer = await Assign(ServerSession!, await Token(engineer.Mind), Cargo, wait: false);
        Assert.That(answer.Success, Is.True, answer.Message);

        var appNotice = SLoc.GetString("merits-assign-notice-app",
            ("job", hopJob),
            ("name", hopName),
            ("department", DepartmentText(Cargo)));
        var namedNotice = SLoc.GetString("merits-assign-notice-head",
            ("name", "Crew Member 1"),
            ("old", DepartmentText(Medical)),
            ("new", DepartmentText(Cargo)),
            ("by", SLoc.GetString("merits-assign-by", ("job", hopJob), ("name", hopName))));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(NoticesOf(engineer.Session), Is.EqualTo(new[] { appNotice }));
            Assert.That(appNotice, Does.StartWith($"{hopJob} {hopName} assigned you to {DepartmentText(Cargo)}."));

            Assert.That(NoticesOf(cmo.Session), Is.EqualTo(new[] { namedNotice }));
            Assert.That(NoticesOf(quartermaster.Session), Is.EqualTo(new[] { namedNotice }));
            Assert.That(namedNotice, Does.EndWith($"to {DepartmentText(Cargo)} by {hopJob} {hopName}."));

            Assert.That(NoticesOf(chief.Session), Is.Empty, "The head of a department that is no part of this move was told.");
            Assert.That(NoticesOf(bystander.Session), Is.Empty);
            Assert.That(NoticesOf(ServerSession!), Is.Empty, "The assigner has the answer in the window.");

            var lines = MoveLog().Skip(logged).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0].Impact, Is.EqualTo(LogImpact.Medium));
            Assert.That(lines[0].Text, Does.Contain(hopName).And.Contain("from Medical to Cargo"));
            Assert.That(lines[0].Text, Does.Contain("move 2 of this person"));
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

        var headNotice = SLoc.GetString("merits-assign-notice-head",
            ("name", name),
            ("old", DepartmentText(Engineering)),
            ("new", DepartmentText(Medical)),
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

        // With the Assign control: the same.
        Notices.Clear();
        var answer = await Assign(ServerSession!, token, Cargo, wait: false);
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

        Assert.That((await Assign(ServerSession!, token, Medical, wait: false)).Success, Is.True);
        Assert.That(Merits.AlertsThisRound, Is.Empty);

        // The assigner's second move of the round.
        Assert.That((await Assign(ServerSession!, await Token(doctor.Mind), Science)).Success, Is.True);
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
        Assert.That((await Assign(ServerSession!, token, Cargo)).Success, Is.True);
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
            Assert.That(Merits.DepartmentsOf(engineers[0].User).Select(d => d.Id), Is.EquivalentTo(new[] { Engineering }));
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
            Assert.That(Merits.DepartmentsOf(engineers[0].User).Select(d => d.Id),
                Is.EquivalentTo(new[] { Engineering, Medical }));
            Assert.That(Merits.DepartmentsOf(stays.User).Select(d => d.Id), Is.EquivalentTo(new[] { Engineering }));
        });
    }

    [Test]
    [Description("An assignment belongs to one character and one round.")]
    public async Task AssignmentIsPerMind()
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
            Assert.That((await RosterLine(ServerSession!, engineer.Mind))?.MovedFrom, Is.EqualTo(Engineering));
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
    }
}
