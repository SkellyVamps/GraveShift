// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits.Audit;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Shuttles.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Paper;
using Content.Shared.Station.Components;
using Robust.Client.UserInterface.Controls;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Network;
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
/// The department audit: the offer and the raffle, the auditor's arrival by shuttle, the audit terminal,
/// the orders, reports and verdicts, and the auditor's own reward.
/// </summary>
[TestOf(typeof(MeritAuditRuleSystem))]
public sealed class MeritAuditTest : MeritGameTest
{
    private const string SpawnerId = "MeritInspectorSpawner";
    private const string PlatingTile = "Plating";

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

    private string Arrival(EntityUid mob)
    {
        var name = string.Empty;
        Server.WaitPost(() => name = SEntMan.GetComponent<MetaDataComponent>(mob).EntityName).Wait();
        return SLoc.GetString("merits-audit-announce-arrival", ("name", name));
    }

    /// <summary>
    /// An airlock a shuttle can dock at, on a strip of floor added to the station, facing open space.
    /// </summary>
    private async Task<EntityUid> AddStationDock()
    {
        EntityUid dock = default;
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var station = _stations.GetStations().First();
            var grid = SEntMan.GetComponent<StationDataComponent>(station).Grids.First();
            var comp = SEntMan.GetComponent<MapGridComponent>(grid);
            var floor = new Tile(SProtoMan.Index<ContentTileDefinition>(PlatingTile).TileId);
            var bottom = (int) MathF.Floor(comp.LocalAABB.Bottom);

            for (var x = 0; x < 3; x++)
            {
                maps.SetTile(grid, comp, new Vector2i(x, bottom - 1), floor);
            }

            dock = SEntMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(grid, new Vector2(1.5f, bottom - 0.5f)));
        });

        await RunTicksSync(5);
        return dock;
    }

    /// <summary>
    /// An audit whose auditor, the test client, has arrived, with one engineer to audit and no shuttle.
    /// </summary>
    private async Task<(EntityUid Mob, EntityUid Terminal, string Name,
        (ICommonSession Session, EntityUid Mind, NetUserId User) Member)> Arrived()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditShuttle, false);
        var member = await MakeCrew(StationEngineer);
        var (rule, mob) = await Inspect();

        EntityUid terminal = default;
        var name = string.Empty;
        await Server.WaitAssertion(() =>
        {
            terminal = FindTerminal(mob)!.Value;
            name = Rule(rule).InspectorName;
        });

        return (mob, terminal, name, member);
    }

    private EntityUid? FindTerminal(EntityUid mob)
    {
        var query = SEntMan.EntityQueryEnumerator<MeritAuditTerminalComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.ParentUid == mob)
                return uid;
        }

        return null;
    }

    private void Send(EntityUid terminal, EntityUid actor, BoundUserInterfaceMessage message)
    {
        message.Actor = actor;
        message.UiKey = MeritAuditTerminalUiKey.Key;
        SEntMan.EventBus.RaiseLocalEvent(terminal, (object) message);
    }

    private async Task<MeritAuditStatusMessage> Ask(EntityUid terminal, EntityUid mob, BoundUserInterfaceMessage message)
    {
        MeritAuditStatusMessage status = null;
        await Server.WaitPost(() =>
        {
            // An answer given earlier, by another test on this server even, is not the answer to this message.
            var before = _audit.LastStatusForTest;
            Send(terminal, mob, message);
            status = ReferenceEquals(before, _audit.LastStatusForTest) ? null : _audit.LastStatusForTest;
        });
        await RunTicksSync(2);
        return status;
    }

    private Task<MeritAuditStatusMessage> Start(
        (EntityUid Mob, EntityUid Terminal, string Name, (ICommonSession, EntityUid, NetUserId) Member) audit)
    {
        return Ask(audit.Terminal, audit.Mob, new MeritAuditStartMessage());
    }

    private Task<MeritAuditStatusMessage> File(
        (EntityUid Mob, EntityUid Terminal, string Name, (ICommonSession, EntityUid, NetUserId) Member) audit,
        MeritAuditOutcome outcome,
        string text = "I walked through the whole department and spoke to the people working in it.")
    {
        return Ask(audit.Terminal, audit.Mob, new MeritAuditReportMessage(outcome, text));
    }

    private async Task FastVerdicts()
    {
        await OverrideCVar(Side.Server, MeritCVars.AuditReportMinMinutes, 0);
        await OverrideCVar(Side.Server, MeritCVars.AuditVerdictBaseSeconds, 2);
    }

    private async Task WaitForVerdict(
        (EntityUid Mob, EntityUid Terminal, string Name, (ICommonSession, EntityUid, NetUserId) Member) audit)
    {
        await RunTicksSync(90);
        await Server.WaitAssertion(() => Assert.That(_audit.StatusFor(audit.Mob).Pending, Is.Empty, "No verdict came."));
        await RunTicksSync(30);
    }

    private List<string> PaperTexts()
    {
        var texts = new List<string>();
        var query = SEntMan.EntityQueryEnumerator<PaperComponent>();
        while (query.MoveNext(out _, out var paper))
        {
            texts.Add(paper.Content);
        }

        return texts;
    }

    private MeritAuditTerminalWindow Window()
    {
        var window = _clientUi.WindowRoot.Children.OfType<MeritAuditTerminalWindow>().SingleOrDefault();
        Assert.That(window, Is.Not.Null, "The terminal window is not open.");
        return window;
    }

    private static void Press(Button button)
    {
        var press = typeof(BaseButton).GetField("OnPressed", BindingFlags.Instance | BindingFlags.NonPublic);
        var handler = (Action<BaseButton.ButtonEventArgs>) press!.GetValue(button);
        handler!.Invoke(new BaseButton.ButtonEventArgs(button, null!));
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
                Assert.That(Rule(rule).Shuttle, Is.Not.Null, "No shuttle was prepared.");
                Assert.That(SEntMan.GetComponent<TransformComponent>(spawner).GridUid, Is.EqualTo(Rule(rule).Shuttle),
                    "The offer must be aboard the shuttle.");
                Assert.That(_ghostRoles.GetGhostRoleCount(), Is.EqualTo(roles + 1), "The ghost role is not registered.");

                // Nothing has arrived, so nothing was announced.
                Assert.That(Rule(rule).Inspector, Is.Null);
                Assert.That(Rule(rule).ArrivedAt, Is.Null);
            }

            // Nobody can fly it: the flight console was taken out.
            var consoles = SEntMan.EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var console, out _, out var xform))
            {
                if (xform.GridUid == Rule(rule).Shuttle)
                    Assert.That(SEntMan.IsQueuedForDeletion(console), Is.True, "The shuttle kept a flight console.");
            }
        });
    }

    [Test]
    [Description("With the shuttle switched off, or a shuttle file that cannot be loaded, the offer is at an arrivals point on the station.")]
    public async Task WithoutShuttleTheOfferIsOnTheStation()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditShuttle, false);
        await MakeCrew(StationEngineer);

        var rule = await StartAudit();

        await Server.WaitAssertion(() =>
        {
            var spawner = Rule(rule).SpawnerEntity!.Value;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Rule(rule).Shuttle, Is.Null);
                Assert.That(_stations.GetOwningStation(spawner), Is.Not.Null, "The offer must be on the station.");
            }
        });
    }

    [Test]
    [Description("With no free dock the auditor is moved to the station when the role is taken, the shuttle is removed and the arrival is announced.")]
    public async Task NoFreeDockFallsBack()
    {
        await OpenAudit();
        await MakeCrew(StationEngineer);
        await PlayerAs(Passenger);

        var rule = await StartAudit();
        EntityUid shuttle = default;
        await Server.WaitPost(() => shuttle = Rule(rule).Shuttle!.Value);

        var mob = await TakeRole(rule, ServerSession!);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Rule(rule).Shuttle, Is.Null);
                Assert.That(SEntMan.EntityExists(shuttle), Is.False, "The unused shuttle was left behind.");
                Assert.That(_stations.GetOwningStation(mob), Is.Not.Null, "The auditor is not on the station.");
            }
        });

        Assert.That(await Heard(Arrival(mob)), Is.True, "The arrival was not announced.");
    }

    [Test]
    [Description("The shuttle flies to a free airlock of the station, the auditor is announced on docking, and an empty shuttle leaves.")]
    public async Task ShuttleDocksAndLeaves()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, CCVars.FTLStartupTime, 1f);
        await OverrideCVar(Side.Server, CCVars.FTLTravelTime, 1f);
        await OverrideCVar(Side.Server, CCVars.FTLArrivalTime, 1f);
        await MakeCrew(StationEngineer);
        await PlayerAs(Passenger);
        var dock = await AddStationDock();

        var rule = await StartAudit();
        EntityUid shuttle = default;
        await Server.WaitPost(() => shuttle = Rule(rule).Shuttle!.Value);
        var mob = await TakeRole(rule, ServerSession!);

        for (var i = 0; i < 100 && Rule(rule).DockedAt == null; i++)
        {
            await RunTicksSync(30);
        }

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Rule(rule).DockedAt, Is.Not.Null, "The shuttle never docked.");
                Assert.That(SEntMan.GetComponent<DockingComponent>(dock).Docked, Is.True);
                Assert.That(SEntMan.GetComponent<TransformComponent>(mob).GridUid, Is.EqualTo(shuttle));
            }
        });
        Assert.That(await Heard(Arrival(mob)), Is.True, "The arrival was not announced on docking.");

        // Someone aboard keeps it past the short stay.
        await Server.WaitPost(() => Rule(rule).ShuttleEmptyStay = TimeSpan.Zero);
        await RunTicksSync(5);
        Assert.That(SEntMan.EntityExists(shuttle), Is.True, "The shuttle left with someone aboard.");

        // The longest stay is over: whoever is aboard is put on the station first.
        await Server.WaitPost(() => Rule(rule).ShuttleLongestStay = TimeSpan.Zero);
        await RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.EntityExists(shuttle), Is.False, "The shuttle did not leave.");
                Assert.That(SEntMan.EntityExists(mob), Is.True, "The auditor was deleted with the shuttle.");
                Assert.That(_stations.GetOwningStation(mob), Is.Not.Null);
                Assert.That(SEntMan.GetComponent<DockingComponent>(dock).Docked, Is.False);
            }
        });
    }

    /// <summary>
    /// A shuttle that has been sent to an airlock added to the station, with the test client as auditor.
    /// </summary>
    private async Task<(EntityUid Rule, EntityUid Shuttle, EntityUid Dock, EntityUid Mob)> SendShuttleToDock()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, CCVars.FTLStartupTime, 1f);
        await OverrideCVar(Side.Server, CCVars.FTLTravelTime, 1f);
        await OverrideCVar(Side.Server, CCVars.FTLArrivalTime, 1f);
        await MakeCrew(StationEngineer);
        await PlayerAs(Passenger);
        var dock = await AddStationDock();

        var rule = await StartAudit();
        EntityUid shuttle = default;
        await Server.WaitPost(() => shuttle = Rule(rule).Shuttle!.Value);
        var mob = await TakeRole(rule, ServerSession!);
        return (rule, shuttle, dock, mob);
    }

    private async Task WaitForDocking(EntityUid rule)
    {
        for (var i = 0; i < 100 && Rule(rule).DockedAt == null; i++)
        {
            await RunTicksSync(30);
        }

        await Server.WaitAssertion(() => Assert.That(Rule(rule).DockedAt, Is.Not.Null, "The shuttle never docked."));
    }

    [Test]
    [Description("A ghost watching aboard does not keep an empty shuttle docked.")]
    public async Task ShuttleWithOnlyAGhostLeaves()
    {
        var (rule, shuttle, _, mob) = await SendShuttleToDock();
        await WaitForDocking(rule);

        EntityUid ghost = default;
        await Server.WaitPost(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            ghost = SSpawnAtPosition("MobObserver", SEntMan.GetComponent<TransformComponent>(mob).Coordinates);
            var mind = Minds.CreateMind(null, "Onlooker");
            Minds.TransferTo(mind, ghost, mind: mind.Comp);

            var station = _stations.GetStations().First();
            var grid = SEntMan.GetComponent<StationDataComponent>(station).Grids.First();
            transform.SetCoordinates(mob, new EntityCoordinates(grid, new Vector2(1.5f, 1.5f)));
            Rule(rule).ShuttleEmptyStay = TimeSpan.Zero;
        });
        await RunTicksSync(90);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.EntityExists(shuttle), Is.False, "The ghost kept the shuttle docked."));
    }

    [Test]
    [Description("A shuttle that ends up at a dock with a priority (arrivals, evacuation) leaves at once, so that the dock stays free.")]
    public async Task ShuttleDoesNotStayAtAPriorityDock()
    {
        var (_, shuttle, dock, mob) = await SendShuttleToDock();
        await Server.WaitPost(() => SEntMan.EnsureComponent<PriorityDockComponent>(dock));

        for (var i = 0; i < 100 && SEntMan.EntityExists(shuttle); i++)
        {
            await RunTicksSync(30);
        }

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.EntityExists(shuttle), Is.False, "The shuttle stayed at the dock.");
                Assert.That(SEntMan.GetComponent<DockingComponent>(dock).Docked, Is.False);
                Assert.That(_stations.GetOwningStation(mob), Is.Not.Null, "The auditor is not on the station.");
            }
        });
    }

    [TestCase(null)]
    [TestCase("Engineering")]
    [Description("A department the auditor's account belonged to as crew is never ordered, not even when an administrator named it.")]
    public async Task OwnDepartmentIsNeverOrdered(string named)
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditShuttle, false);
        await MakeCrew(StationEngineer);
        await MakeCrew(MedicalDoctor);
        await PlayerAs(StationEngineer);

        var rule = await StartAudit(named, named != null);
        var mob = await TakeRole(rule, ServerSession!);

        EntityUid terminal = default;
        await Server.WaitPost(() => terminal = FindTerminal(mob)!.Value);
        var status = await Ask(terminal, mob, new MeritAuditStartMessage());

        Assert.That(status.Department, Is.EqualTo(Medical));

        // A named department that had to be replaced is told to the admins in chat.
        await Server.WaitAssertion(() =>
            Assert.That(Merits.AlertsThisRound.Count(alert => alert.Contains("was named")),
                Is.EqualTo(named == null ? 0 : 1)));
    }

    [Test]
    [Description("A named department that is the auditor's own, with no other to draw, is told to the admins once, however often Start is pressed.")]
    public async Task RefusedNamedDepartmentIsAlertedOnce()
    {
        await OpenAudit();
        await OverrideCVar(Side.Server, MeritCVars.AuditShuttle, false);
        await MakeCrew(StationEngineer);
        await PlayerAs(StationEngineer);

        var rule = await StartAudit(Engineering, true);
        var mob = await TakeRole(rule, ServerSession!);

        EntityUid terminal = default;
        await Server.WaitPost(() => terminal = FindTerminal(mob)!.Value);
        await Ask(terminal, mob, new MeritAuditStartMessage());
        await Ask(terminal, mob, new MeritAuditStartMessage());

        await Server.WaitAssertion(() =>
            Assert.That(Merits.AlertsThisRound.Count(alert => alert.Contains("was named")), Is.EqualTo(1)));
    }

    [Test]
    [Description("Points an audit gives count towards the alert about what one account gained in a round.")]
    public async Task AuditPointsCountForTheGainAlert()
    {
        var audit = await Arrived();
        await FastVerdicts();
        await OverrideCVar(Side.Server, MeritCVars.WatchReceiverRound, 2);
        await Start(audit);
        await File(audit, MeritAuditOutcome.Clean);
        await WaitForVerdict(audit);

        await Server.WaitAssertion(() =>
            Assert.That(Merits.AlertsThisRound.Count(alert => alert.Contains("has gained")), Is.EqualTo(1)));
    }

    [Test]
    [Description("A failed database read while a reward is worked out does not fault, and does not use up the round's reward.")]
    public async Task FailedRewardReadCanBeTriedAgain()
    {
        await OpenIssuing();
        await OverrideCVar(Side.Server, MeritCVars.AuditReportsPerPoint, 1);

        async Task<bool> Report()
        {
            await Merits.RecordAuditReport(PlayerUser, "Auditor", "accepted", "reward");
            return true;
        }

        try
        {
            await Server.WaitPost(() =>
                Manager.BeforeOfflineReadForTest = _ => throw new InvalidOperationException("Read refused by the test."));
            await RunOnServer(Report);
        }
        finally
        {
            await Server.WaitPost(() => Manager.BeforeOfflineReadForTest = null);
        }

        Assert.That(await StoredStanding(PlayerUser, Command), Is.Zero);
        await RunOnServer(Report);
        Assert.That(await StoredStanding(PlayerUser, Command), Is.EqualTo(1));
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
                Assert.That(Rule(rule).ArrivedAt, Is.Not.Null);
                Assert.That(_audit.IsAuditRunning(), Is.True, "The audit lasts as long as there is an auditor.");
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
    [Description("The player who takes the role becomes an auditor without a job, with the terminal and access everywhere, and is told what to do. No department is named before an order.")]
    public async Task ArrivalMakesAnAuditor()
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
            var access = SEntMan.System<AccessReaderSystem>().FindAccessTags(mob).Select(tag => tag.Id).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.GetComponent<MeritInspectorComponent>(mob).Rule, Is.EqualTo(rule));

                var mind = PlayerMind();
                _jobs.MindTryGetJobId(mind, out var job);
                Assert.That(job, Is.Null, "The inspector must have no job.");
                Assert.That(Merits.TryGetRank(mind, out _), Is.False);
                Assert.That(Merits.TryGetReceiver(mind, out _, out _), Is.False);

                Assert.That(Rule(rule).InspectorAccount, Is.EqualTo(PlayerUser));
                Assert.That(Rule(rule).InspectorName, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(mob).EntityName));
                Assert.That(Merits.CountLivingCrew(), Is.LessThanOrEqualTo(before), "An inspector is not crew.");
                Assert.That(Spawners(), Is.Empty);

                Assert.That(access, Does.Contain("Command"));
                Assert.That(access, Does.Contain("Armory"));
                Assert.That(access, Does.Contain("CentralCommand"));
                Assert.That(FindTerminal(mob), Is.Not.Null, "The auditor has no audit terminal.");
            }
        });

        Assert.That(await Heard(Text("merits-audit-brief")), Is.True, "The auditor was not briefed.");
        await Client.WaitAssertion(() => Assert.That(_clientMerits.State?.Authority, Is.Null));
    }

    [Test]
    [Description("The terminal answers to the auditor only. Anyone else is told they are not authorised, and nothing they send does anything.")]
    public async Task TerminalAnswersOnlyTheAuditor()
    {
        var audit = await Arrived();
        var stranger = await MakeCrew(Captain);

        await Server.WaitAssertion(() =>
        {
            var other = Body(stranger.Mind);
            Send(audit.Terminal, other, new MeritAuditStartMessage());

            var seen = _audit.StatusFor(other);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(seen.Authorised, Is.False);
                Assert.That(seen.Department, Is.Null);
                Assert.That(seen.Pending, Is.Empty);
                Assert.That(_audit.StatusFor(audit.Mob).Authorised, Is.True);
                Assert.That(_audit.StatusFor(audit.Mob).Department, Is.Null, "A stranger started an audit.");
            }
        });
    }

    [Test]
    [Description("The window of the terminal opens for the auditor, and its button orders an audit.")]
    public async Task TerminalWindowOrdersAnAudit()
    {
        var audit = await Arrived();

        await Server.WaitPost(() => SEntMan.System<UserInterfaceSystem>()
            .OpenUi(audit.Terminal, MeritAuditTerminalUiKey.Key, audit.Mob));
        await RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var window = Window();
            Assert.That(window.Body.Visible, Is.True);
            Assert.That(window.LockedLabel.Visible, Is.False);
            Assert.That(window.StartButton.Disabled, Is.False);
            Press(window.StartButton);
        });
        await RunTicksSync(15);

        await Client.WaitAssertion(() =>
        {
            var window = Window();
            Assert.That(window.ReportBox.Visible, Is.True, "No audit was ordered.");
            Assert.That(window.StartButton.Disabled, Is.True);
            Assert.That(window.SendButton.Disabled, Is.True, "An empty report could be sent.");
        });
    }

    [Test]
    [Description("An order names a department, announces it, prints at the holder and fixes who it consists of, the dead included.")]
    public async Task OrderNamesADepartment()
    {
        var audit = await Arrived();
        var dead = await MakeCrew(StationEngineer);
        await KillCrew(dead.Mind);

        var status = await Start(audit);

        // The terminal prints after a few seconds.
        var printed = false;
        for (var i = 0; i < 20 && !printed; i++)
        {
            await RunTicksSync(30);
            await Server.WaitPost(() =>
                printed = PaperTexts().Any(text => text.Contains(DepartmentName(Engineering))));
        }

        Assert.That(printed, Is.True, "No order was printed.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(status.Department, Is.EqualTo(Engineering));
            Assert.That(status.AuditsLeft, Is.EqualTo(2));
            Assert.That(await Heard(DepartmentName(Engineering)), Is.True, "The order was not announced.");
        }

        await Server.WaitAssertion(() =>
        {
            var members = Merits.AuditMembers(Engineering).Select(member => member.Account).ToList();
            Assert.That(members, Is.EquivalentTo(new[] { audit.Member.User, dead.User }));
        });

        // One at a time.
        Assert.That((await Start(audit)).Message, Is.EqualTo(Text("merits-audit-start-open")));
    }

    [Test]
    [Description("A report is refused too early, too short or too long, and with no audit open.")]
    public async Task ReportIsChecked()
    {
        var audit = await Arrived();

        Assert.That((await File(audit, MeritAuditOutcome.Clean)).Message, Is.EqualTo(Text("merits-audit-report-none")));

        await Start(audit);
        Assert.That((await File(audit, MeritAuditOutcome.Clean)).Message, Is.EqualTo(Text("merits-audit-report-early")),
            "A report before five minutes must be refused.");
    }

    [Test]
    [Description("The text of a report has a shortest and a longest length.")]
    public async Task ReportLengthIsChecked()
    {
        var audit = await Arrived();
        await OverrideCVar(Side.Server, MeritCVars.AuditReportMinMinutes, 0);
        await Start(audit);

        var refusal = SLoc.GetString("merits-audit-report-length",
            ("min", MeritAuditText.MinLength), ("max", MeritAuditText.MaxLength));

        foreach (var text in new[] { "", "   short   ", new string('a', MeritAuditText.MaxLength + 1) })
        {
            var status = await File(audit, MeritAuditOutcome.Clean, text);
            Assert.That(status.Message, Is.EqualTo(refusal));
            Assert.That(status.Department, Is.EqualTo(Engineering), "The audit must stay open.");
        }
    }

    [TestCase(MeritAuditOutcome.Clean, 2)]
    [TestCase(MeritAuditOutcome.Minor, 0)]
    [TestCase(MeritAuditOutcome.Serious, -2)]
    [TestCase(MeritAuditOutcome.Obstructed, -4)]
    [TestCase(MeritAuditOutcome.Impossible, 0)]
    [Description("Each outcome moves the points of the accepted numbers, those that take points only with an administrator's yes.")]
    public async Task OutcomeMovesPoints(MeritAuditOutcome outcome, int points)
    {
        var audit = await Arrived();
        await FastVerdicts();
        await SetPoints(audit.Member.User, Engineering, 50);
        await Start(audit);

        var filed = await File(audit, outcome);
        Assert.That(filed.Pending, Has.Count.EqualTo(1));

        if (points < 0)
            Assert.That((await Run("merits_audit_review", "1", "accept")).Errors, Is.Empty);

        await WaitForVerdict(audit);

        var rows = (await Rows(audit.Member.User)).Where(row => row.AuthorName == audit.Name).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Standing(audit.Member.User, Engineering), Is.EqualTo(50 + points));
            Assert.That(rows, Has.Count.EqualTo(points == 0 ? 0 : 1));
            Assert.That((await Rows(PlayerUser)).Count(row => row.Kind == (int) StandingChangeKind.AuditReport),
                Is.EqualTo(outcome == MeritAuditOutcome.Impossible ? 0 : 1),
                "Every accepted report but an impossible one counts for the auditor.");
        }

        if (points != 0)
        {
            Assert.That(rows[0].Kind, Is.EqualTo((int) StandingChangeKind.Audit));
            Assert.That(rows[0].AuthorUserId, Is.Null);
        }
    }

    [TestCase(null)]
    [TestCase("reject")]
    [Description("A report that takes points does nothing when no administrator answers, or one rejects it.")]
    public async Task NegativeNeedsAnAdministrator(string answer)
    {
        var audit = await Arrived();
        await FastVerdicts();
        await SetPoints(audit.Member.User, Engineering, 50);
        await Start(audit);
        await File(audit, MeritAuditOutcome.Serious);

        if (answer != null)
            Assert.That((await Run("merits_audit_review", "1", answer)).Errors, Is.Empty);

        await WaitForVerdict(audit);

        Assert.That(await Standing(audit.Member.User, Engineering), Is.EqualTo(50));
        Assert.That((await Rows(PlayerUser)).Where(row => row.Kind == (int) StandingChangeKind.AuditReport), Is.Empty);

        // The report has had its verdict.
        Assert.That((await Run("merits_audit_review", "1", "accept")).Errors,
            Does.Contain(Text("cmd-merits-audit-review-gone")));
    }

    [Test]
    [Description("The verdict waits two minutes on the first report and two more for each earlier one, and at most three audits are ordered in a round.")]
    public async Task WaitsGrowAndAuditsAreCapped()
    {
        var audit = await Arrived();
        await OverrideCVar(Side.Server, MeritCVars.AuditReportMinMinutes, 0);
        await OverrideCVar(Side.Server, MeritCVars.AuditMaxPerRound, 2);
        await MakeCrew(MedicalDoctor);

        foreach (var seconds in new[] { 120, 240 })
        {
            await Start(audit);
            var status = await File(audit, MeritAuditOutcome.Minor);

            var now = TimeSpan.Zero;
            await Server.WaitPost(() => now = Server.ResolveDependency<IGameTiming>().CurTime);
            Assert.That((status.Pending[^1].VerdictAt - now).TotalSeconds, Is.EqualTo(seconds).Within(1));
        }

        Assert.That((await Start(audit)).Message, Is.EqualTo(Text("merits-audit-start-limit")));
    }

    [Test]
    [Description("A report still waiting at the round end gets its verdict then, before the antagonist undo, which takes it back from an antagonist.")]
    public async Task RoundEndSettlesBeforeTheUndo()
    {
        var audit = await Arrived();
        await OverrideCVar(Side.Server, MeritCVars.AuditReportMinMinutes, 0);
        var traitor = await MakeCrew(StationEngineer);
        await MakeAntagonist(traitor.Mind);
        await Start(audit);
        await File(audit, MeritAuditOutcome.Clean);

        await EndRound();
        await RunTicksSync(30);

        var honest = (await Rows(audit.Member.User)).Single(row => row.AuthorName == audit.Name);
        var undone = (await Rows(traitor.User)).Single(row => row.AuthorName == audit.Name);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(honest.Status, Is.EqualTo((int) StandingChangeStatus.Applied));
            Assert.That(undone.Status, Is.EqualTo((int) StandingChangeStatus.Undone));
        }
    }

    [Test]
    [Description("The third accepted report on record earns the auditor one Command point, and no more than one a round.")]
    public async Task ThirdReportEarnsACommandPoint()
    {
        await OpenIssuing();
        foreach (var round in new[] { 1, 2 })
        {
            await RunOnServer(() => Manager.Apply(new StandingChange
            {
                ReceiverUserId = PlayerUser.UserId,
                Department = Command,
                Kind = (int) StandingChangeKind.AuditReport,
                Status = (int) StandingChangeStatus.Applied,
                Reason = Reason,
                AuthorName = "Earlier Auditor",
                RoundId = -round,
                IssuedAt = DateTime.UtcNow,
            }));
        }

        for (var i = 0; i < 4; i++)
        {
            await RunOnServer(async () =>
            {
                await Merits.RecordAuditReport(PlayerUser, "Auditor", "accepted", "reward");
                return true;
            });
        }

        var rewards = (await Rows(PlayerUser)).Where(row => row.Kind == (int) StandingChangeKind.Audit).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rewards, Has.Count.EqualTo(1), "Six reports on record, but one reward a round.");
            Assert.That(await StoredStanding(PlayerUser, Command), Is.EqualTo(1));
        }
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
