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

/// <summary>
/// The audit as far as this stage goes: the offer, the raffle and the auditor's arrival. Orders, reports and
/// verdicts come with the audit console.
/// </summary>
[TestOf(typeof(MeritAuditRuleSystem))]
public sealed class MeritAuditTest : MeritGameTest
{
    private const string SpawnerId = "MeritInspectorSpawner";

    [SidedDependency(Side.Server)] private MeritAuditRuleSystem _audit = default!;
    [SidedDependency(Side.Server)] private GhostRoleSystem _ghostRoles = default!;
    [SidedDependency(Side.Server)] private SharedJobSystem _jobs = default!;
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
    /// Lets a department with a single member be audited.
    /// </summary>
    private async Task OpenAudit()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AuditMinDepartmentCrew, 1);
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
                Assert.That(_audit.IsAuditRunning(), Is.False, "For now the audit is over once the auditor has arrived.");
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
    [Description("The player who takes the role becomes an auditor without a job, is given a department and is told which; with that the audit is over for now.")]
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
                Assert.That(Merits.TryGetRank(mind, out _), Is.False);
                Assert.That(Merits.TryGetReceiver(mind, out _, out _), Is.False);

                Assert.That(Rule(rule).Department?.Id, Is.EqualTo(Engineering), "Engineering is the only eligible department.");
                Assert.That(Rule(rule).InspectorAccount, Is.EqualTo(PlayerUser));
                Assert.That(Rule(rule).InspectorName, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(mob).EntityName));
                Assert.That(Rule(rule).ArrivedAt, Is.Not.Null);
                Assert.That(_audit.IsAuditRunning(), Is.False, "For now the audit is over once the auditor has arrived.");

                Assert.That(Merits.CountLivingCrew(), Is.LessThanOrEqualTo(before), "An inspector is not crew.");

                // The marker is used up.
                Assert.That(Spawners(), Is.Empty);
            }
        });

        Assert.That(await Heard(DepartmentName(Engineering)), Is.True, "The auditor was not told which department to audit.");
        await Client.WaitAssertion(() => Assert.That(_clientMerits.State?.Authority, Is.Null));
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
        });
    }

    [Test]
    [Description("When only the auditor's own department could be audited there is no audit.")]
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
                Assert.That(Rule(rule).ArrivedAt, Is.Null);
                Assert.That(SEntMan.EntityExists(mob), Is.True, "The player keeps the body as a visitor.");
            }
        });

        Assert.That(await Rows(engineer.User), Is.Empty);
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
