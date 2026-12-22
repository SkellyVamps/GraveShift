// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits.Audit;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Actions;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Station.Systems;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestOf(typeof(MeritAuditRuleSystem))]
public sealed class MeritAuditTest : MeritGameTest
{
    private const string SpawnerId = "MeritInspectorSpawner";
    private const string OpenRecordAction = "ActionMeritsOpenRecord";
    private const string Service = "Service";
    private const string Bartender = "Bartender";

    [SidedDependency(Side.Server)] private MeritAuditRuleSystem _audit = default!;
    [SidedDependency(Side.Server)] private GhostRoleSystem _ghostRoles = default!;
    [SidedDependency(Side.Server)] private MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private SharedJobSystem _jobs = default!;
    [SidedDependency(Side.Server)] private SharedActionsSystem _actions = default!;
    [SidedDependency(Side.Server)] private StationSystem _stations = default!;
    [SidedDependency(Side.Server)] private IConsoleHost _console = default!;
    [SidedDependency(Side.Client)] private MeritClientSystem _clientMerits = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _clientUi = default!;

    /// <summary>
    /// A console that keeps what a command printed.
    /// </summary>
    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public readonly List<string> Errors = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }

    private async Task<RecordingShell> Run(string command, params string[] args)
    {
        var shell = new RecordingShell(_console);
        await Server.WaitPost(() =>
        {
            Assert.That(_console.AvailableCommands, Does.ContainKey(command));
            _console.AvailableCommands[command].Execute(shell, $"{command} {string.Join(' ', args)}", args);
        });
        await RunTicksSync(2);
        return shell;
    }

    /// <summary>
    /// Lets a verdict be given at once on a nearly empty station.
    /// </summary>
    private async Task OpenAudit()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AuditMinDepartmentCrew, 1);
        await OverrideCVar(Side.Server, MeritCVars.AuditMinMinutes, 0);
    }

    /// <summary>
    /// Adds and starts the audit rule: as a scheduler does, or as the admin command does.
    /// </summary>
    private async Task<EntityUid> StartAudit(string department = null, bool adminSent = false)
    {
        EntityUid? rule = null;
        await Server.WaitPost(() => rule = _audit.StartAudit(department, adminSent));
        await RunTicksSync(2);

        Assert.That(rule, Is.Not.Null, "The audit rule could not be added.");
        return rule!.Value;
    }

    private MeritAuditRuleComponent Rule(EntityUid rule)
    {
        return SEntMan.GetComponent<MeritAuditRuleComponent>(rule);
    }

    /// <summary>
    /// The markers that offer the inspector role. Must run on the server thread.
    /// </summary>
    private List<EntityUid> Spawners()
    {
        var found = new List<EntityUid>();
        var query = SEntMan.EntityQueryEnumerator<GhostRoleComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == SpawnerId && meta.EntityLifeStage < EntityLifeStage.Terminating)
                found.Add(uid);
        }

        return found;
    }

    /// <summary>
    /// Has a session take the inspector role, past the raffle, and returns the inspector's body.
    /// </summary>
    private async Task<EntityUid> TakeRole(EntityUid rule, ICommonSession session)
    {
        await Server.WaitAssertion(() =>
        {
            var spawner = Rule(rule).SpawnerEntity;
            Assert.That(spawner, Is.Not.Null, "The audit has no offer to take.");

            var role = SEntMan.GetComponent<GhostRoleComponent>(spawner!.Value);
            Assert.That(_ghostRoles.Takeover(session, role.Identifier), Is.True, "The inspector role could not be taken.");
        });

        await RunTicksSync(5);

        var mob = Rule(rule).Inspector;
        Assert.That(mob, Is.Not.Null, "Taking the role did not make an inspector.");
        Assert.That(session.AttachedEntity, Is.EqualTo(mob), "The player is not in the inspector's body.");
        return mob!.Value;
    }

    /// <summary>
    /// The test client stops being crew of an audited department, starts an audit and plays its inspector.
    /// </summary>
    private async Task<(EntityUid Rule, EntityUid Mob)> Inspect(string department = null)
    {
        await PlayerAs(Passenger);
        var rule = await StartAudit(department, department != null);
        var mob = await TakeRole(rule, ServerSession!);
        return (rule, mob);
    }

    private async Task<(bool Success, string Message)> Verdict(ICommonSession session, MeritAuditVerdict verdict)
    {
        var success = false;
        var message = string.Empty;
        await Server.WaitPost(() => success = _audit.TryVerdict(session, verdict, out message));
        await RunTicksSync(2);
        return (success, message);
    }

    private async Task Kill(EntityUid body)
    {
        await Server.WaitAssertion(() =>
        {
            _mobState.ChangeMobState(body, MobState.Dead);
            Assert.That(_mobState.IsDead(body), Is.True);
        });
        await RunTicksSync(2);
    }

    private EntityUid BodyOf(EntityUid mind)
    {
        return SEntMan.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
    }

    /// <summary>
    /// Whether the test client, who has joined the game, was sent a chat line with this text.
    /// </summary>
    private async Task<bool> Heard(string text)
    {
        await RunTicksSync(5);

        var heard = false;
        await Client.WaitPost(() =>
        {
            heard = _clientUi.GetUIController<ChatUIController>()
                .History
                .Any(line => line.Msg.Message.Contains(text) || line.Msg.WrappedMessage.Contains(text));
        });

        return heard;
    }

    private string DepartmentName(string id)
    {
        return SLoc.GetString(SProtoMan.Index<DepartmentPrototype>(id).Name);
    }

    private async Task<string> RoundEndText()
    {
        var text = string.Empty;
        await Server.WaitPost(() =>
        {
            var ev = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            text = ev.Text;
        });

        return text;
    }

    [Test]
    [Description("A started audit puts the inspector role on offer on the station and says nothing yet.")]
    public async Task RuleSpawnsOffer()
    {
        await OpenIssuing();
        for (var i = 0; i < 3; i++)
        {
            await MakeCrew(StationEngineer);
        }

        var roles = 0;
        await Server.WaitPost(() => roles = _ghostRoles.GetGhostRoleCount());

        var rule = await StartAudit();

        await Server.WaitAssertion(() =>
        {
            var spawners = Spawners();
            Assert.That(spawners, Has.Count.EqualTo(1));
            var spawner = spawners[0];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_audit.IsAuditRunning(), Is.True);
                Assert.That(Rule(rule).SpawnerEntity, Is.EqualTo(spawner));
                Assert.That(SEntMan.GetComponent<TransformComponent>(spawner).GridUid, Is.Not.Null,
                    "The offer must be on a grid.");
                Assert.That(_stations.GetOwningStation(spawner), Is.Not.Null, "The offer must be on the station.");
                Assert.That(_ghostRoles.GetGhostRoleCount(), Is.EqualTo(roles + 1), "The ghost role is not registered.");

                // Nothing has arrived, so nothing was announced.
                Assert.That(Rule(rule).Inspector, Is.Null);
                Assert.That(Rule(rule).Department, Is.Null);
                Assert.That(Rule(rule).ArrivedAt, Is.Null);
            }
        });
    }

    [Test]
    [Description("With no department that has enough living crew the rule ends at once.")]
    public async Task NoEligibleDepartmentEndsRule()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AuditMinDepartmentCrew, 3);
        await MakeCrew(StationEngineer);

        await StartAudit();

        await Server.WaitAssertion(() =>
        {
            Assert.That(_audit.IsAuditRunning(), Is.False);
            Assert.That(Spawners(), Is.Empty);
        });
    }

    [Test]
    [Description("A scheduled audit does nothing when switched off or on a nearly empty station; an admin's still starts.")]
    public async Task DisabledOrTooFewCrewEndsRule()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AuditMinDepartmentCrew, 1);
        await MakeCrew(StationEngineer);

        await OverrideCVar(Side.Server, MeritCVars.AuditEnabled, false);
        await StartAudit();
        await Server.WaitAssertion(() =>
        {
            Assert.That(_audit.IsAuditRunning(), Is.False, "A switched-off audit must not start.");
            Assert.That(Spawners(), Is.Empty);
        });

        await OverrideCVar(Side.Server, MeritCVars.AuditEnabled, true);
        await OverrideCVar(Side.Server, MeritCVars.MinCrew, 5);
        await StartAudit();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.CountLivingCrew(), Is.LessThan(5));
            Assert.That(_audit.IsAuditRunning(), Is.False, "Too few living crew for an audit.");
            Assert.That(Spawners(), Is.Empty);
        });

        await StartAudit(adminSent: true);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_audit.IsAuditRunning(), Is.True, "An admin's audit skips both checks.");
            Assert.That(Spawners(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    [Description("An offer nobody takes is withdrawn and nothing is recorded.")]
    public async Task OfferExpires()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditWaitMinutes, 0);
        var chief = await MakeCrew(ChiefEngineer);

        var rule = await StartAudit();
        await RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_audit.IsAuditRunning(), Is.False);
            Assert.That(Spawners(), Is.Empty);
            Assert.That(Rule(rule).Verdict, Is.Null);
        });

        Assert.That(await Rows(chief.User), Is.Empty);
    }

    [Test]
    [Description("A ghost wins the role through the real raffle, and an offer that runs out while the raffle is under way is not withdrawn from under them.")]
    public async Task RaffleOutlastsOffer()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditWaitMinutes, 0);
        await MakeCrew(StationEngineer);
        await PlayerAs(Passenger);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<GhostSystem>().OnGhostAttempt(PlayerMind(), false, forced: true), Is.True);
        });
        await RunTicksSync(5);
        Assert.That(SEntMan.HasComponent<GhostComponent>(ServerSession!.AttachedEntity), Is.True, "The player is no ghost.");

        // The offer has run out the moment it is made. The ghost asks for the role before the rule's next
        // update, as one who joins in the offer's last seconds does.
        EntityUid rule = default;
        EntityUid spawner = default;
        await Server.WaitAssertion(() =>
        {
            var started = _audit.StartAudit(null, false);
            Assert.That(started, Is.Not.Null);
            rule = started!.Value;

            Assert.That(Rule(rule).SpawnerEntity, Is.Not.Null);
            spawner = Rule(rule).SpawnerEntity!.Value;

            var role = SEntMan.GetComponent<GhostRoleComponent>(spawner);
            Assert.That(role.RaffleConfig, Is.Not.Null, "The inspector role must be raffled.");
            _ghostRoles.Request(ServerSession!, role.Identifier);
            Assert.That(SEntMan.HasComponent<GhostRoleRaffleComponent>(spawner), Is.True, "No raffle began.");
        });

        await RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_audit.IsAuditRunning(), Is.True, "The offer was withdrawn during the raffle.");
                Assert.That(Spawners(), Is.EqualTo(new[] { spawner }));
                Assert.That(Rule(rule).Inspector, Is.Null, "The raffle is over already.");
            }
        });

        // The raffle takes 30 seconds.
        for (var i = 0; i < 80 && Rule(rule).Inspector == null; i++)
        {
            await RunTicksSync(30);
        }

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Rule(rule).Inspector, Is.Not.Null, "Nobody won the raffle.");
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(Rule(rule).Inspector));
                Assert.That(Rule(rule).InspectorAccount, Is.EqualTo(PlayerUser));
                Assert.That(Rule(rule).Department?.Id, Is.EqualTo(Engineering));
                Assert.That(_audit.IsAuditRunning(), Is.True);
            }
        });
    }

    [Test]
    [Description("A raffle everybody left no longer holds the offer open.")]
    public async Task AbandonedRaffleLetsOfferExpire()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditWaitMinutes, 0);
        await MakeCrew(StationEngineer);
        await PlayerAs(Passenger);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<GhostSystem>().OnGhostAttempt(PlayerMind(), false, forced: true), Is.True);
        });
        await RunTicksSync(5);

        uint identifier = 0;
        await Server.WaitAssertion(() =>
        {
            var rule = _audit.StartAudit(null, false);
            Assert.That(rule, Is.Not.Null);

            var spawner = Rule(rule!.Value).SpawnerEntity!.Value;
            identifier = SEntMan.GetComponent<GhostRoleComponent>(spawner).Identifier;
            _ghostRoles.Request(ServerSession!, identifier);
            Assert.That(SEntMan.HasComponent<GhostRoleRaffleComponent>(spawner), Is.True, "No raffle began.");
        });

        await RunTicksSync(10);
        Assert.That(_audit.IsAuditRunning(), Is.True);

        await Server.WaitPost(() => _ghostRoles.LeaveRaffle(ServerSession!, identifier));
        await RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_audit.IsAuditRunning(), Is.False);
            Assert.That(Spawners(), Is.Empty);
        });
    }

    [Test]
    [Description("The number of entries a verdict recorded is the number stored, once the database has answered.")]
    public async Task AffectedCountsStoredEntries()
    {
        await OpenAudit();

        // Two accounts held the head's job this round, as when one head leaves and another is hired.
        var kept = await MakeCrew(ChiefEngineer);
        var lost = await MakeCrew(ChiefEngineer);
        var (rule, _) = await Inspect(Engineering);

        // The test database answers within the call. This holds the writes open, as a real database does,
        // and then fails one of them.
        var gate = new TaskCompletionSource();

        try
        {
            await Server.WaitPost(() => Manager.BeforeStoreForTest = async row =>
            {
                await gate.Task;
                if (row.ReceiverUserId == lost.User.UserId)
                    throw new InvalidOperationException("This entry is not stored.");
            });

            var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
            Assert.That(success, Is.True, message);

            // Nothing is stored yet: the number is that of the heads.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(message, Is.EqualTo(SLoc.GetString("merits-audit-ok", ("count", 2))));
                Assert.That(Rule(rule).Heads, Is.EqualTo(2));
                Assert.That(Rule(rule).Affected, Is.EqualTo(2));
                Assert.That(await Rows(kept.User), Is.Empty);
            }

            await Server.WaitPost(() => gate.SetResult());
            await RunTicksSync(10);
        }
        finally
        {
            gate.TrySetResult();
            await Server.WaitPost(() => Manager.BeforeStoreForTest = null);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Rows(kept.User), Has.Count.EqualTo(1));
            Assert.That(await Rows(lost.User), Is.Empty);
            Assert.That(Rule(rule).Heads, Is.EqualTo(2));
            Assert.That(Rule(rule).Affected, Is.EqualTo(1));
        }

        Assert.That(await RoundEndText(), Does.Contain("(recorded for the department's head)"));

        await Client.WaitAssertion(() => Assert.That(_clientMerits.State?.Audit?.Affected, Is.EqualTo(1)));
    }

    [Test]
    [Description("An entry that cannot be stored is not counted, also when the database answers at once.")]
    public async Task AffectedLeavesOutFailedEntry()
    {
        await OpenAudit();
        var kept = await MakeCrew(ChiefEngineer);
        var lost = await MakeCrew(ChiefEngineer);
        var (rule, _) = await Inspect(Engineering);

        try
        {
            await Server.WaitPost(() => Manager.BeforeStoreForTest = row => row.ReceiverUserId == lost.User.UserId
                ? Task.FromException(new InvalidOperationException("This entry is not stored."))
                : Task.CompletedTask);

            var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Reprimanded);
            Assert.That(success, Is.True, message);
            Assert.That(message, Is.EqualTo(SLoc.GetString("merits-audit-ok", ("count", 1))));
        }
        finally
        {
            await Server.WaitPost(() => Manager.BeforeStoreForTest = null);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rule(rule).Affected, Is.EqualTo(1));
            Assert.That(await Rows(kept.User), Has.Count.EqualTo(1));
            Assert.That(await Rows(lost.User), Is.Empty);
        }
    }

    [Test]
    [Description("The player who takes the role becomes an inspector without a job, is given a department and sees the Audit tab.")]
    public async Task ArrivalAssignsDepartment()
    {
        await OpenAudit();
        await MakeCrew(StationEngineer);
        await PlayerAs(Passenger);

        var before = 0;
        await Server.WaitPost(() => before = Merits.CountLivingCrew());

        var rule = await StartAudit();
        var mob = await TakeRole(rule, ServerSession!);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.HasComponent<MeritInspectorComponent>(mob), Is.True);
                Assert.That(SEntMan.GetComponent<MeritInspectorComponent>(mob).Rule, Is.EqualTo(rule));

                var mind = PlayerMind();
                _jobs.MindTryGetJobId(mind, out var job);
                Assert.That(job, Is.Null, "The inspector must have no job.");
                Assert.That(Merits.TryGetAuthority(mind, out _, out _), Is.False);
                Assert.That(Merits.TryGetReceiver(mind, out _, out _), Is.False);

                Assert.That(Rule(rule).Department?.Id, Is.EqualTo(Engineering), "Engineering is the only eligible department.");
                Assert.That(Rule(rule).InspectorAccount, Is.EqualTo(PlayerUser));
                Assert.That(Rule(rule).InspectorName, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(mob).EntityName));
                Assert.That(_audit.IsAuditRunning(), Is.True);

                var data = _audit.GetAuditData(ServerSession!);
                Assert.That(data?.Department, Is.EqualTo(Engineering));
                Assert.That(data?.Verdict, Is.Null);

                Assert.That(
                    _actions.GetActions(mob).Select(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID),
                    Does.Contain(OpenRecordAction));

                Assert.That(Merits.CountLivingCrew(), Is.LessThanOrEqualTo(before), "An inspector is not crew.");

                // The marker is used up.
                Assert.That(Spawners(), Is.Empty);
            }
        });

        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientMerits.State?.Audit, Is.Not.Null, "The inspector's client was not told of the audit.");
            Assert.That(_clientMerits.State!.Audit!.Department, Is.EqualTo(Engineering));
            Assert.That(_clientMerits.State.Authority, Is.Null);
        });
    }

    [Test]
    [Description("A department the inspector's player belonged to this round is never drawn.")]
    public async Task OwnDepartmentIsNeverDrawn()
    {
        await OpenAudit();
        await MakeCrew(StationEngineer);
        await MakeCrew(MedicalDoctor);

        // The player dies as an engineer, so to speak, and takes the role.
        await PlayerAs(StationEngineer);
        var rule = await StartAudit();

        await Server.WaitAssertion(() =>
        {
            Assert.That(_audit.EligibleDepartments(null).Select(d => d.Id), Is.EquivalentTo(new[] { Engineering, Medical }));
            Assert.That(_audit.EligibleDepartments(PlayerUser).Select(d => d.Id), Is.EquivalentTo(new[] { Medical }));
        });

        await TakeRole(rule, ServerSession!);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Rule(rule).Department?.Id, Is.EqualTo(Medical));
            Assert.That(_audit.GetAuditData(ServerSession!)?.Department, Is.EqualTo(Medical));
        });
    }

    [Test]
    [Description("When only the inspector's own department could be audited there is no audit, and no Audit tab.")]
    public async Task OnlyOwnDepartmentEndsRule()
    {
        await OpenAudit();
        var engineer = await MakeCrew(ChiefEngineer);

        await PlayerAs(StationEngineer);
        var rule = await StartAudit();
        Assert.That(_audit.IsAuditRunning(), Is.True);

        var mob = await TakeRole(rule, ServerSession!);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Rule(rule).Department, Is.Null);
                Assert.That(_audit.IsAuditRunning(), Is.False);
                Assert.That(_audit.GetAuditData(ServerSession!), Is.Null);
                Assert.That(SEntMan.EntityExists(mob), Is.True, "The player keeps the body as a visitor.");
            }
        });

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-audit-fail-not-inspector")));
        Assert.That(await Rows(engineer.User), Is.Empty);

        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(_clientMerits.State?.Audit, Is.Null));
    }

    [Test]
    [Description("A commendation needs the time on station and the minimum crew; no finding is allowed at once.")]
    public async Task VerdictTooEarlyAndTooFewCrew()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditMinMinutes, 15);
        var engineer = await MakeCrew(ChiefEngineer);
        await Inspect();

        await Server.WaitAssertion(() =>
        {
            var data = _audit.GetAuditData(ServerSession!);
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.SecondsUntilVerdict, Is.InRange(14 * 60, 15 * 60));
        });

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-audit-fail-early", ("minutes", 15))));

        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Reprimanded);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-audit-fail-early", ("minutes", 15))));

        // Late enough, but the station is nearly empty.
        await OverrideCVar(Side.Server, MeritCVars.AuditMinMinutes, 0);
        await OverrideCVar(Side.Server, MeritCVars.MinCrew, 5);

        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-crew")));
        Assert.That(await Rows(engineer.User), Is.Empty);

        // No finding closes the audit whatever the hour and the crew.
        await OverrideCVar(Side.Server, MeritCVars.AuditMinMinutes, 15);

        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.NoFinding);
        Assert.That(success, Is.True, message);
        Assert.That(message, Is.EqualTo(Text("merits-audit-ok-none")));
        Assert.That(await Rows(engineer.User), Is.Empty);
        Assert.That(_audit.IsAuditRunning(), Is.False);
    }

    [Test]
    [Description("A commendation is one pending audit merit for the department's head and for nobody else, and uses nobody's limits.")]
    public async Task CommendWritesRowForHeadOnly()
    {
        await OpenAudit();

        var chief = await MakeCrew(ChiefEngineer);
        var captain = await MakeCrew(Captain);
        var dead = await MakeCrew(StationEngineer);
        var gone = await MakeCrew(StationEngineer);
        var doctor = await MakeCrew(MedicalDoctor);

        // This engineer has a merit of this round from the chief.
        var (issued, issueMessage) = await Issue(chief.Mind, dead.Mind);
        Assert.That(issued, Is.True, issueMessage);

        await Kill(BodyOf(dead.Mind));
        await Server.RemoveDummySession(gone.Session);
        await RunTicksSync(5);

        var (rule, _) = await Inspect(Engineering);
        var name = Rule(rule).InspectorName;

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.True, message);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-audit-ok", ("count", 1))));

        var row = (await Rows(chief.User)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Kind, Is.EqualTo((int) MeritEntryKind.Audit));
            Assert.That(row.Status, Is.EqualTo((int) MeritEntryStatus.Pending));
            Assert.That(row.Amount, Is.EqualTo(1));
            Assert.That(row.Department, Is.EqualTo(Engineering));
            Assert.That(row.ReasonId, Is.EqualTo(MeritAuditRuleSystem.CommendedReason));
            Assert.That(row.GiverUserId, Is.EqualTo(PlayerUser.UserId));
            Assert.That(row.GiverName, Is.EqualTo(name));
            Assert.That(row.GiverJob, Is.Null);
            Assert.That(row.ReceiverName, Does.StartWith("Crew Member"));
            Assert.That(row.RoundId, Is.EqualTo(Ticker.RoundId));
        }

        using (Assert.EnterMultipleScope())
        {
            // The rest of the department gets nothing from the audit, living, dead or gone.
            Assert.That((await Rows(dead.User)).Select(entry => entry.Kind),
                Is.EqualTo(new[] { (int) MeritEntryKind.Award }),
                "Only this round's merit from the chief.");
            Assert.That(await Rows(gone.User), Is.Empty);
            Assert.That(await Rows(doctor.User), Is.Empty);
            Assert.That(await Rows(captain.User), Is.Empty, "The Captain is the head of no audited department.");
            Assert.That(await Rows(PlayerUser), Is.Empty);
            Assert.That(Rule(rule).Verdict, Is.EqualTo(MeritAuditVerdict.Commended));
            Assert.That(Rule(rule).Heads, Is.EqualTo(1));
            Assert.That(Rule(rule).Affected, Is.EqualTo(1));
            Assert.That(_audit.IsAuditRunning(), Is.False);
        }

        Assert.That(await Heard(SLoc.GetString("merits-audit-announce-commended", ("department", DepartmentName(Engineering)))),
            Is.True,
            "The verdict was not announced.");

        // The audit used nothing of anyone's limits: the chief still records for the department, and the
        // Captain can still record a full three merit points for the head after the verdict.
        var late = await MakeCrew(StationEngineer);

        (issued, issueMessage) = await Issue(chief.Mind, gone.Mind);
        Assert.That(issued, Is.True, issueMessage);
        (issued, issueMessage) = await Issue(chief.Mind, late.Mind);
        Assert.That(issued, Is.True, issueMessage);

        (issued, issueMessage) = await Issue(captain.Mind, chief.Mind, count: 3);
        Assert.That(issued, Is.True, issueMessage);

        var awards = 0;
        await Server.WaitPost(() => awards = Merits.GetRoundStats().Entries);

        await Settle();

        // The settle line counts what merits_stats counts, ordinary entries, and names the verdict apart.
        var settled = Merits.RecentLog.Last(line => line.Text.Contains(" settled: ")).Text;
        Assert.That(settled, Does.Contain($" settled: {awards} entries filed (").And.Contain("1 other entries filed (audit verdicts)"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(chief.User, Engineering), Is.EqualTo(4), "The audit merit and the Captain's three.");
            Assert.That(await Standing(dead.User, Engineering), Is.EqualTo(1), "The chief's merit only.");
            // This player has left, so their standing is worked out from the stored rows.
            Assert.That(Manager.ComputeStanding(await Rows(gone.User)).GetValueOrDefault(Engineering), Is.EqualTo(1));
            Assert.That(await Standing(late.User, Engineering), Is.EqualTo(1));
            Assert.That((await Rows(chief.User)).Select(entry => entry.Status),
                Is.All.EqualTo((int) MeritEntryStatus.Filed));
        }

        // The inspector's client shows the verdict.
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientMerits.State?.Audit?.Verdict, Is.EqualTo(MeritAuditVerdict.Commended));
            Assert.That(_clientMerits.State!.Audit!.Affected, Is.EqualTo(1));
        });
    }

    [Test]
    [Description("A department without a head hears its verdict, and nothing is recorded for anyone.")]
    public async Task NoHeadRecordsNothing([Values] bool commend)
    {
        await OpenAudit();

        // Heads of other departments and the Captain are aboard; Engineering has none.
        var engineer = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        var captain = await MakeCrew(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var security = await MakeCrew(HeadOfSecurity);

        var (rule, _) = await Inspect(Engineering);

        var verdict = commend ? MeritAuditVerdict.Commended : MeritAuditVerdict.Reprimanded;
        var (success, message) = await Verdict(ServerSession!, verdict);
        Assert.That(success, Is.True, message);
        Assert.That(message, Is.EqualTo(Text("merits-audit-ok-no-head")));

        using (Assert.EnterMultipleScope())
        {
            foreach (var crew in new[] { engineer, second, captain, personnel, security })
            {
                Assert.That(await Rows(crew.User), Is.Empty);
            }

            Assert.That(await Rows(PlayerUser), Is.Empty);
            Assert.That(Rule(rule).Verdict, Is.EqualTo(verdict), "The verdict stands, though nothing is recorded.");
            Assert.That(Rule(rule).Heads, Is.Zero);
            Assert.That(Rule(rule).Affected, Is.Zero);
            Assert.That(_audit.IsAuditRunning(), Is.False);
        }

        // Everyone is told the verdict, and that nothing was recorded.
        var department = DepartmentName(Engineering);
        var announced = SLoc.GetString(
            commend ? "merits-audit-announce-commended-no-head" : "merits-audit-announce-reprimanded-no-head",
            ("department", department));
        var withHead = SLoc.GetString(
            commend ? "merits-audit-announce-commended" : "merits-audit-announce-reprimanded",
            ("department", department));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(announced, Is.Not.EqualTo(withHead));
            Assert.That(await Heard(announced), Is.True, "The verdict was not announced.");
            Assert.That(await Heard(withHead), Is.False, "The announcement promised the head an entry.");
        }

        var summary = SLoc.GetString("merits-audit-roundend-no-head",
            ("department", department),
            ("verdict", Text(commend ? "merits-audit-verdict-commended" : "merits-audit-verdict-reprimanded")));
        Assert.That(await RoundEndText(), Does.Contain(summary));

        // The verdict was given: there is no second one.
        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.NoFinding);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-audit-fail-done")));

        await Settle();
        Assert.That(await Standing(engineer.User, Engineering), Is.Zero);

        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientMerits.State?.Audit?.Verdict, Is.EqualTo(verdict));
            Assert.That(_clientMerits.State!.Audit!.Affected, Is.Zero);
        });
    }

    [Test]
    [Description("A head who died or left before the verdict still answers for the department.")]
    public async Task DeadOrGoneHeadStillReceives()
    {
        await OpenAudit();

        // The first chief died, the second left the game; an engineer keeps the department alive.
        var dead = await MakeCrew(ChiefEngineer);
        var gone = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await Kill(BodyOf(dead.Mind));
        await Server.RemoveDummySession(gone.Session);
        await RunTicksSync(5);

        var (rule, _) = await Inspect(Engineering);

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Reprimanded);
        Assert.That(success, Is.True, message);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-audit-ok", ("count", 2))));

        foreach (var chief in new[] { dead, gone })
        {
            var row = (await Rows(chief.User)).Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(row.Kind, Is.EqualTo((int) MeritEntryKind.Audit));
                Assert.That(row.Amount, Is.EqualTo(-1));
                Assert.That(row.Department, Is.EqualTo(Engineering));
                Assert.That(row.ReasonId, Is.EqualTo(MeritAuditRuleSystem.ReprimandedReason));
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Rows(engineer.User), Is.Empty);
            Assert.That(Rule(rule).Heads, Is.EqualTo(2));
            Assert.That(Rule(rule).Affected, Is.EqualTo(2));
        }
    }

    [Test]
    [Description("The head of a department is the job the rules name for it: an audit of Service goes on the Head of Personnel's record, under Service.")]
    public async Task ServiceVerdictGoesToHeadOfPersonnel()
    {
        await OpenAudit();

        var personnel = await MakeCrew(HeadOfPersonnel);
        var bartender = await MakeCrew(Bartender);
        var captain = await MakeCrew(Captain);
        var chief = await MakeCrew(ChiefEngineer);

        var (rule, _) = await Inspect(Service);

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.True, message);

        var row = (await Rows(personnel.User)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Kind, Is.EqualTo((int) MeritEntryKind.Audit));
            Assert.That(row.Amount, Is.EqualTo(1));
            Assert.That(row.Department, Is.EqualTo(Service), "The entry is stored under the audited department.");
            Assert.That(await Rows(bartender.User), Is.Empty);
            Assert.That(await Rows(captain.User), Is.Empty);
            Assert.That(await Rows(chief.User), Is.Empty);
            Assert.That(Rule(rule).Heads, Is.EqualTo(1));
        }

        await Settle();
        Assert.That(await Standing(personnel.User, Service), Is.EqualTo(1));
    }

    [Test]
    [Description("Every department that can be audited has exactly one head job in the rules, so a verdict always has one job to go to.")]
    public async Task EveryAuditedDepartmentHasOneHeadJob()
    {
        await Server.WaitAssertion(() =>
        {
            var rules = SProtoMan.Index(MeritMath.Rules);
            Assert.That(rules.AuditDepartments, Is.Not.Empty);

            foreach (var department in rules.AuditDepartments)
            {
                var heads = rules.Heads.Where(head => head.Value.Contains(department)).Select(head => head.Key.Id).ToList();
                Assert.That(heads, Has.Count.EqualTo(1), $"{department} must have exactly one head job, has: {string.Join(", ", heads)}");
            }
        });
    }

    [Test]
    [Description("A reprimand is a demerit like any other: it is recorded for the head, and the department floor still holds.")]
    public async Task ReprimandRespectsFloor()
    {
        await OpenAudit();
        var engineer = await MakeCrew(ChiefEngineer);

        Assert.That(await Grant(engineer.User, Engineering, -3), Is.True);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(-3));

        await Inspect();

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Reprimanded);
        Assert.That(success, Is.True, message);

        await Settle();

        var row = (await Rows(engineer.User)).Single(entry => entry.Kind == (int) MeritEntryKind.Audit);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Amount, Is.EqualTo(-1));
            Assert.That(row.ReasonId, Is.EqualTo(MeritAuditRuleSystem.ReprimandedReason));
            Assert.That(row.Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(-3));
        }
    }

    [Test]
    [Description("A head who joined too shortly before the verdict gets nothing: the department counts as having no head.")]
    public async Task LateJoinerIsSkipped()
    {
        await OpenAudit();
        var chief = await MakeCrew(ChiefEngineer);
        var (rule, _) = await Inspect();

        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 10);

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.True, message);
        Assert.That(message, Is.EqualTo(Text("merits-audit-ok-no-head")));

        Assert.That(await Rows(chief.User), Is.Empty);
        Assert.That(Rule(rule).Heads, Is.Zero);
        Assert.That(Rule(rule).Affected, Is.Zero);
    }

    [Test]
    [Description("The join rule looks at the head's own character: a head who came back as someone else just before the verdict still receives it.")]
    public async Task RespawnedHeadStillReceives()
    {
        await OpenAudit();
        var chief = await MakeCrew(ChiefEngineer);

        // The chief has been on the station for longer than the join rule asks.
        await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 1);
        var until = Ticker.RoundDuration() + TimeSpan.FromSeconds(65);
        for (var i = 0; i < 400 && Ticker.RoundDuration() < until; i++)
        {
            await RunTicksSync(60);
        }

        Assert.That(Ticker.RoundDuration(), Is.GreaterThanOrEqualTo(until), "The round did not get old enough.");

        // The same account is spawned again, as an admin's respawn does, and is now a passenger who has only
        // just joined.
        var second = EntityUid.Invalid;
        await Server.WaitPost(() => Ticker.Respawn(chief.Session));
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var spawned = chief.Session.GetMind();
            Assert.That(spawned, Is.Not.Null, "The game did not spawn the player again.");
            second = spawned!.Value;
            Assert.That(second, Is.Not.EqualTo(chief.Mind));
            SetJob(second, Passenger);
        });
        await RunTicksSync(2);

        var (rule, _) = await Inspect(Engineering);

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Reprimanded);
        Assert.That(success, Is.True, message);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-audit-ok", ("count", 1))));

        var row = (await Rows(chief.User)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Kind, Is.EqualTo((int) MeritEntryKind.Audit));
            Assert.That(row.Amount, Is.EqualTo(-1));
            Assert.That(row.Department, Is.EqualTo(Engineering));
            Assert.That(Rule(rule).Heads, Is.EqualTo(1));
            Assert.That(Rule(rule).Affected, Is.EqualTo(1));
        }
    }

    [Test]
    [Description("The verdict is given once, ends the audit and is on the round-end summary.")]
    public async Task OneVerdictOnly()
    {
        await OpenAudit();
        var engineer = await MakeCrew(ChiefEngineer);
        var (rule, _) = await Inspect();

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.True, message);

        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Reprimanded);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-audit-fail-done")));

        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.NoFinding);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-audit-fail-done")));

        var text = await RoundEndText();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_audit.IsAuditRunning(), Is.False);
            Assert.That(SEntMan.EntityExists(rule), Is.True, "The ended rule keeps its verdict for the summary.");
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1));
            Assert.That(text, Does.Contain("Audit of"));
            Assert.That(text, Does.Contain(Text("merits-audit-verdict-commended")));
            Assert.That(text, Does.Contain("(recorded for the department's head)"));
        }
    }

    [Test]
    [Description("An audit an admin ended before the verdict is over: the inspector can give no verdict, nothing is recorded, and asking about the ended rule logs no error.")]
    public async Task AuditEndedWithoutVerdictIsOver()
    {
        await OpenAudit();
        var chief = await MakeCrew(ChiefEngineer);
        var (rule, mob) = await Inspect();

        await Server.WaitAssertion(() => Assert.That(Ticker.EndGameRule(rule), Is.True));
        await RunTicksSync(2);

        // An ended rule has lost its game rule component. The checks below go through the same code as the
        // inspector's Service Record and verdict; an error logged there fails the test.
        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        await Server.WaitPost(() => Merits.SendState(ServerSession!));
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-audit-fail-not-inspector")));
            Assert.That(_audit.IsAuditRunning(), Is.False);
            Assert.That(_audit.GetAuditData(ServerSession!), Is.Null);
            Assert.That(Rule(rule).Verdict, Is.Null);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(mob), "The player keeps the inspector's body.");
            Assert.That(await Rows(chief.User), Is.Empty);
        }
    }

    [Test]
    [Description("Someone else put into the inspector's body cannot give the verdict.")]
    public async Task OnlyTheInspectorAccountRules()
    {
        await OpenAudit();
        var engineer = await MakeCrew(ChiefEngineer);
        var other = await MakeCrew(Passenger);
        var (_, mob) = await Inspect();

        await Server.WaitAssertion(() =>
        {
            // The inspector's player leaves the body and another player's mind is put into it.
            Minds.TransferTo(PlayerMind(), null);
            Minds.TransferTo(other.Mind, mob);
            Assert.That(other.Session.AttachedEntity, Is.EqualTo(mob));
        });
        await RunTicksSync(2);

        var (success, message) = await Verdict(other.Session, MeritAuditVerdict.Commended);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-audit-fail-not-inspector")));

        // Nor can the inspector's player from outside the body.
        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-audit-fail-not-inspector")));

        Assert.That(await Rows(engineer.User), Is.Empty);
        Assert.That(_audit.GetAuditData(other.Session), Is.Null);
    }

    [Test]
    [Description("A dead inspector gives no verdict.")]
    public async Task DeadInspectorCannotRule()
    {
        await OpenAudit();
        var engineer = await MakeCrew(ChiefEngineer);
        var (rule, mob) = await Inspect();

        await Kill(mob);
        Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(mob));

        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-issue-fail-giver")));

        (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.NoFinding);
        Assert.That(success, Is.False);

        Assert.That(await Rows(engineer.User), Is.Empty);
        Assert.That(Rule(rule).Verdict, Is.Null);
    }

    [Test]
    [Description("Audit rows carry the inspector's account as giver but use no counter: not the per-person limit, and no admin alert.")]
    public async Task AuditRowsUseNoCounters()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.PerReceiverMerits, 1);
        await OverrideCVar(Side.Server, MeritCVars.WatchPairMerits, 1);
        await OverrideCVar(Side.Server, MeritCVars.WatchReceiverMerits, 1);

        // The head of Engineering is the one an audit of Engineering writes a row for.
        var engineer = await MakeCrew(ChiefEngineer);

        // An audit of an earlier round by the same account.
        var earlier = new MeritEntry
        {
            ReceiverUserId = engineer.User.UserId,
            GiverUserId = PlayerUser.UserId,
            Department = Engineering,
            Amount = 1,
            Kind = (int) MeritEntryKind.Audit,
            Status = (int) MeritEntryStatus.Filed,
            ReasonId = MeritAuditRuleSystem.CommendedReason,
            RoundId = 0,
            IssuedAt = DateTime.UtcNow - TimeSpan.FromDays(1),
        };
        Assert.That(await RunOnServer(() => Manager.AddEntry(earlier)), Is.Not.Null);

        // And one of this round.
        await Inspect();
        var (success, message) = await Verdict(ServerSession!, MeritAuditVerdict.Commended);
        Assert.That(success, Is.True, message);

        await Server.WaitAssertion(() =>
        {
            var given = Manager.GetGivenRecent(PlayerUser);
            Assert.That(given.Count(row => row.Kind == (int) MeritEntryKind.Audit && row.ReceiverUserId == engineer.User.UserId),
                Is.EqualTo(2),
                "Both audit rows must be among the rows the account gave, or this test proves nothing.");

            Assert.That(Merits.AlertsThisRound, Is.Empty, "An audit row never raises an alert.");

            var stats = Merits.GetRoundStats();
            Assert.That((stats.Entries, stats.Merits, stats.Givers), Is.EqualTo((0, 0, 0)), "An audit row is in no counter.");
        });

        // The same account as the Captain, who may record entries for a head: with one merit point per
        // person allowed, the audit merit of this round would block this if it counted.
        var giver = await PlayerAs(Captain);
        (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.True, message);

        // The award itself does count: for the limit, and (with the two audit rows left out) for the alerts.
        (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(LimitText(1, 1)));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.AlertsThisRound, Has.Count.EqualTo(2));
            Assert.That(Merits.AlertsThisRound[0], Does.Contain("1 merit points in"), "One, not three: the audit rows are left out.");
            Assert.That(Merits.AlertsThisRound[1], Does.Contain("received 1 merit points"));
        });
    }

    [Test]
    [Description("merits_audit starts an audit of the named department, once.")]
    public async Task AdminCommand()
    {
        // The shipped settings: an admin's audit starts on a nearly empty station.
        await MakeCrew(StationEngineer);

        var shell = await Run("merits_audit", "Clowns");
        Assert.That(shell.Errors, Does.Contain(Text("cmd-merits-bad-department")));
        Assert.That(_audit.IsAuditRunning(), Is.False);

        shell = await Run("merits_audit", Engineering);
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-done")));

        await Server.WaitAssertion(() =>
        {
            Assert.That(_audit.IsAuditRunning(), Is.True);
            Assert.That(Spawners(), Has.Count.EqualTo(1));

            var rules = new List<MeritAuditRuleComponent>();
            var query = SEntMan.EntityQueryEnumerator<MeritAuditRuleComponent>();
            while (query.MoveNext(out _, out var comp))
            {
                rules.Add(comp);
            }

            Assert.That(rules, Has.Count.EqualTo(1));
            Assert.That(rules[0].ForcedDepartment?.Id, Is.EqualTo(Engineering));
            Assert.That(rules[0].AdminSent, Is.True);
        });

        shell = await Run("merits_audit");
        Assert.That(shell.Errors, Does.Contain(Text("cmd-merits-audit-running")));
        await Server.WaitAssertion(() => Assert.That(Spawners(), Has.Count.EqualTo(1)));
    }
}
