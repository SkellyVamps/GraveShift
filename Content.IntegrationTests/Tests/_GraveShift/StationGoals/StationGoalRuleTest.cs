// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Goobstation.Server._GraveShift.StationGoals;
using Content.Goobstation.Server._GraveShift.StationGoals.Conditions;
using Content.Goobstation.Shared._GraveShift.StationGoals;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.StationEvents;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Content.Shared.StationEvents.Components;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.StationGoals;

/// <summary>
/// Shared setup of the station goal tests: a running round on the test station, with helpers to give
/// the station a bank account and to place machines on its grid.
/// </summary>
public abstract class StationGoalGameTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        Map = PoolManager.TestStation,
    };

    protected static readonly EntProtoId DirectiveRule = "StationGoalDirective";
    protected static readonly EntProtoId<StationGoalComponent> RainyDayFund = "StationGoalRainyDayFund";
    protected static readonly EntProtoId<StationGoalComponent> FullOrderBook = "StationGoalFullOrderBook";
    protected static readonly EntProtoId FaxCaptain = "FaxMachineCaptain";
    protected static readonly EntProtoId FaxPlain = "FaxMachineBase";
    protected static readonly ProtoId<CargoAccountPrototype> CargoAccount = "Cargo";

    [SidedDependency(Side.Server)] protected StationGoalSystem Goals = default!;
    [SidedDependency(Side.Server)] protected ServerGameTicker Ticker = default!;
    [SidedDependency(Side.Server)] protected StationSystem Stations = default!;
    [SidedDependency(Side.Server)] protected CargoSystem Cargo = default!;
    [SidedDependency(Side.Server)] protected PowerReceiverSystem Power = default!;
    [SidedDependency(Side.Server)] protected ILocalizationManager SLoc = default!;

    /// <summary>
    /// The test station.
    /// </summary>
    protected EntityUid Station;

    /// <summary>
    /// The test station's grid.
    /// </summary>
    protected EntityUid Grid;

    private int _spawned;

    /// <summary>
    /// Finds the event-eligible test station and its grid and optionally gives it a bank account.
    /// Must run on the server thread.
    /// </summary>
    protected void FindStation(bool bank = true)
    {
        Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound), "The station goal tests need a running round.");

        Station = EntityUid.Invalid;
        foreach (var station in Stations.GetStations())
        {
            if (!SEntMan.HasComponent<StationEventEligibleComponent>(station))
                continue;

            Station = station.Owner;
            Grid = Stations.GetLargestGrid(station.Owner) ?? EntityUid.Invalid;
            break;
        }

        Assert.That(Station.IsValid(), "No event-eligible station on the test map.");
        Assert.That(Grid.IsValid(), "The test station has no grid.");

        if (bank)
            SEntMan.EnsureComponent<StationBankAccountComponent>(Station);
    }

    /// <summary>
    /// Spawns an entity on the station grid, each one on its own tile. Must run on the server thread.
    /// </summary>
    protected EntityUid SpawnOnStation(string id)
    {
        // Stay on the first few tiles of the grid, which are known to be floor.
        var position = new Vector2(0.5f + _spawned++ % 4, 0.5f);
        var uid = SSpawnAtPosition(id, new EntityCoordinates(Grid, position));
        Assert.That(Stations.GetOwningStation(uid), Is.EqualTo(Station), $"{id} was not spawned on the test station.");
        return uid;
    }

    /// <summary>
    /// Spawns a fax machine on the station grid that prints without being wired up.
    /// Must run on the server thread.
    /// </summary>
    protected EntityUid SpawnFax(string id)
    {
        var fax = SpawnOnStation(id);
        Power.SetNeedsPower(fax, false);
        if (STryComp<ApcPowerReceiverComponent>(fax, out var receiver))
            receiver.Powered = true;

        return fax;
    }

    protected List<EntityUid> AllWith<T>() where T : IComponent
    {
        var result = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out _))
        {
            result.Add(uid);
        }

        return result;
    }

    /// <summary>
    /// Goal entities that were assigned to a station.
    /// </summary>
    protected List<EntityUid> AssignedGoals()
    {
        return AllWith<StationGoalComponent>()
            .Where(uid => SComp<StationGoalComponent>(uid).Station != null)
            .ToList();
    }

    /// <summary>
    /// Printouts waiting in the queues of every fax machine on the station.
    /// </summary>
    protected int QueuedPrintouts()
    {
        var total = 0;
        foreach (var fax in AllWith<FaxMachineComponent>())
        {
            if (Stations.GetOwningStation(fax) == Station)
                total += SComp<FaxMachineComponent>(fax).PrintingQueue.Count;
        }

        return total;
    }

    protected int HistoryCount()
    {
        return Ticker.GetRoundGameRules(DirectiveRule).Count();
    }

    protected int BankTotal()
    {
        var accounts = SComp<StationBankAccountComponent>(Station).Accounts;
        return accounts.Values.Sum();
    }

    protected string PrototypeOf(EntityUid uid)
    {
        return SComp<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}

[TestOf(typeof(StationGoalSystem)), TestOf(typeof(StationGoalRuleSystem)), TestOf(typeof(StationGoalCommand))]
public sealed class StationGoalRuleTest : StationGoalGameTest
{
    [SidedDependency(Side.Server)] private EventManagerSystem _events = default!;
    [SidedDependency(Side.Server)] private IConsoleHost _console = default!;

    [Test]
    [Description("A sent goal is faxed as a stamped, locked directive, counts as the round's single occurrence and keeps any second rule inert.")]
    public async Task IssueFaxAndOncePerRound()
    {
        var fax = EntityUid.Invalid;
        var goal = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            FindStation();
            fax = SpawnFax(FaxCaptain);

            Assert.That(Goals.SendGoal(RainyDayFund, out var sent), Is.True);
            goal = sent.Value.Owner;

            var rules = AllWith<StationGoalRuleComponent>();
            Assert.That(rules, Has.Count.EqualTo(1));
            var rule = SComp<StationGoalRuleComponent>(rules[0]);
            Assert.That(rule.Issued, Is.True);
            Assert.That(rule.Goal, Is.EqualTo(goal));
            Assert.That(SComp<StationGoalComponent>(goal).Station, Is.EqualTo(Station));

            var queue = SComp<FaxMachineComponent>(fax).PrintingQueue;
            Assert.That(queue, Has.Count.EqualTo(1));
            var printout = queue.Peek();
            Assert.That(printout.PrototypeId.Id, Is.EqualTo("PaperStationGoal"));
            Assert.That(printout.StampState, Is.EqualTo("paper_stamp-centcom"));
            Assert.That(printout.Locked, Is.True);
            Assert.That(printout.StampedBy, Has.Count.EqualTo(1));
        });

        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            var papers = AllWith<StationGoalPaperComponent>();
            Assert.That(papers, Has.Count.EqualTo(1));
            var paper = SComp<PaperComponent>(papers[0]);
            Assert.That(paper.Content, Does.Contain(SLoc.GetString("station-goal-rainy-day-fund-name")));
            Assert.That(paper.EditingDisabled, Is.True);
            Assert.That(paper.StampedBy, Has.Count.EqualTo(1));

            // Once per round: neither a scheduler nor the safety net may run the event again.
            var proto = SProtoMan.Index<EntityPrototype>(DirectiveRule);
            Assert.That(proto.TryComp<StationEventComponent>(out var stationEvent, SEntMan.ComponentFactory), Is.True);
            Assert.That(_events.CanRun(proto, stationEvent, 100, TimeSpan.FromHours(1)), Is.False);
            Assert.That(Goals.TryStartGuaranteedGoal(100, TimeSpan.FromHours(1)), Is.False);
            Assert.That(HistoryCount(), Is.EqualTo(1));

            // A second rule started by a path that skips CanRun stays inert.
            var queued = QueuedPrintouts();
            Assert.That(Ticker.StartGameRule(DirectiveRule), Is.True);
            Assert.That(AssignedGoals(), Is.EquivalentTo(new[] { goal }));
            Assert.That(QueuedPrintouts(), Is.EqualTo(queued));
            Assert.That(AllWith<StationGoalRuleComponent>().Count(uid => SComp<StationGoalRuleComponent>(uid).Issued),
                Is.EqualTo(1));
        });
    }

    [Test]
    [Description("The safety net starts the event once and only once.")]
    public async Task SafetyNetStartsEventOnce()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            Assert.That(HistoryCount(), Is.EqualTo(0));

            Assert.That(Goals.TryStartGuaranteedGoal(100, TimeSpan.FromHours(1)), Is.True);
            Assert.That(HistoryCount(), Is.EqualTo(1));

            Assert.That(Goals.TryStartGuaranteedGoal(100, TimeSpan.FromHours(1)), Is.False);
            Assert.That(HistoryCount(), Is.EqualTo(1));
        });
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(StationGoalCVars), nameof(StationGoalCVars.Enabled), false)]
    [Description("With the feature switched off a started rule assigns no goal and does not count as issued.")]
    public async Task DisabledRuleDoesNothing()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();

            Assert.That(Ticker.StartGameRule(DirectiveRule, out var rule), Is.True);
            var comp = SComp<StationGoalRuleComponent>(rule.Value);
            Assert.That(comp.Issued, Is.False);
            Assert.That(comp.Goal, Is.Null);
            Assert.That(AssignedGoals(), Is.Empty);
        });
    }

    [Test]
    [Description("Without a command fax the directive goes to another fax machine on the station.")]
    public async Task FallbackFax()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            var before = QueuedPrintouts();
            var fax = SpawnFax(FaxPlain);

            Assert.That(Goals.SendGoal(RainyDayFund, out _), Is.True);
            Assert.That(Goals.LastDeliveryCount, Is.EqualTo(1));
            Assert.That(QueuedPrintouts(), Is.EqualTo(before + 1));

            // The test map has no fax machine of its own, so the fallback can only be ours.
            if (before == 0 && AllWith<FaxMachineComponent>().Count == 1)
                Assert.That(SComp<FaxMachineComponent>(fax).PrintingQueue, Has.Count.EqualTo(1));
        });
    }

    [Test]
    [Description("Without any fax machine the goal is still assigned and tracked.")]
    public async Task NoFax()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            Assume.That(QueuedPrintouts(), Is.EqualTo(0));
            var stationFaxes = AllWith<FaxMachineComponent>().Count(fax => Stations.GetOwningStation(fax) == Station);
            Assume.That(stationFaxes, Is.EqualTo(0), "The test map is expected to have no fax machine.");

            Assert.That(Goals.SendGoal(RainyDayFund, out var sent), Is.True);
            Assert.That(Goals.LastDeliveryCount, Is.EqualTo(0));
            Assert.That(AssignedGoals(), Is.EquivalentTo(new[] { sent.Value.Owner }));
            Assert.That(Goals.TryGetCurrentGoal(out var current), Is.True);
            Assert.That(current.Owner, Is.EqualTo(sent.Value.Owner));
        });

        await RunSeconds(11);
    }

    [Test]
    [Description("Meeting the objective completes the goal, pays the reward exactly once and shows in the round-end text.")]
    public async Task CompletionRewardAndRoundEndText()
    {
        var goal = EntityUid.Invalid;
        var required = 0;
        var credits = 0;
        var before = 0;
        var afterCompletion = 0;

        await Server.WaitAssertion(() =>
        {
            FindStation();
            Assert.That(Goals.SendGoal(RainyDayFund, out var sent), Is.True);
            goal = sent.Value.Owner;
        });

        await RunSeconds(11);

        await Server.WaitAssertion(() =>
        {
            var comp = SComp<StationGoalComponent>(goal);
            Assert.That(comp.Completed, Is.False);
            credits = comp.Credits;
            Assert.That(credits, Is.GreaterThan(0));

            required = (int) SComp<StationGoalCounterConditionComponent>(goal).Required;
            Assert.That(required, Is.GreaterThan(0));

            // An open goal reports "not met" at round end.
            var open = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref open);
            Assert.That(open.Text, Does.Contain(SLoc.GetString("station-goal-rainy-day-fund-name")));
            Assert.That(open.Text, Does.Contain("Not met"));

            before = BankTotal();
            var bank = SComp<StationBankAccountComponent>(Station);
            Cargo.UpdateBankAccount((Station, bank), required, CargoAccount);
        });

        await RunSeconds(11);

        await Server.WaitAssertion(() =>
        {
            var comp = SComp<StationGoalComponent>(goal);
            Assert.That(comp.Completed, Is.True);
            Assert.That(comp.CompletedAt, Is.Not.Null);

            // Passive income may tick, but the reward is paid once.
            afterCompletion = BankTotal();
            var grown = afterCompletion - before;
            Assert.That(grown, Is.GreaterThanOrEqualTo(required + credits));
            Assert.That(grown, Is.LessThan(required + 2 * credits));

            // The rule stays active after the goal is met.
            Assert.That(Ticker.IsGameRuleActive<StationGoalRuleComponent>(), Is.True);

            var met = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref met);
            Assert.That(met.Text, Does.Contain(SLoc.GetString("station-goal-rainy-day-fund-name")));
            Assert.That(met.Text, Does.Contain(SLoc.GetString("station-goal-round-end-met",
                ("time", StationGoalSystem.FormatTime(comp.CompletedAt.Value)))));
        });

        await RunSeconds(11);

        await Server.WaitAssertion(() =>
        {
            Assert.That(BankTotal() - afterCompletion, Is.LessThan(credits));
            Assert.That(SComp<StationGoalComponent>(goal).Completed, Is.True);
        });
    }

    [Test]
    [Description("The admin command sends, replaces and withdraws the goal while the round keeps exactly one goal rule.")]
    public async Task Command()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            SpawnFax(FaxCaptain);

            _console.ExecuteCommand("stationgoal send StationGoalRainyDayFund");
            Assert.That(Goals.TryGetCurrentGoal(out var first), Is.True);
            Assert.That(PrototypeOf(first.Owner), Is.EqualTo(RainyDayFund.Id));
            Assert.That(HistoryCount(), Is.EqualTo(1));
            var queued = QueuedPrintouts();

            _console.ExecuteCommand("stationgoal send StationGoalFullOrderBook");
            Assert.That(SEntMan.Deleted(first.Owner), Is.True);
            Assert.That(Goals.TryGetCurrentGoal(out var second), Is.True);
            Assert.That(PrototypeOf(second.Owner), Is.EqualTo(FullOrderBook.Id));
            Assert.That(HistoryCount(), Is.EqualTo(1));
            Assert.That(QueuedPrintouts(), Is.EqualTo(queued + 1));

            _console.ExecuteCommand("stationgoal status");
            _console.ExecuteCommand("stationgoal resend");
            Assert.That(QueuedPrintouts(), Is.EqualTo(queued + 2));

            _console.ExecuteCommand("stationgoal clear");
            Assert.That(Goals.TryGetCurrentGoal(out _), Is.False);
            Assert.That(AssignedGoals(), Is.Empty);
            Assert.That(HistoryCount(), Is.EqualTo(1));

            // An unknown goal id is refused with a console error. The test console host turns any command error
            // into a test failure, so that path cannot be exercised here.
        });
    }
}
