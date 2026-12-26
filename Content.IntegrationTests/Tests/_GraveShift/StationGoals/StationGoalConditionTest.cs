// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.StationGoals;
using Content.Goobstation.Server._GraveShift.StationGoals.Conditions;
using Content.Goobstation.Shared.Power.PTL;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cargo.Systems;
using Content.Server.Mech.Systems;
using Content.Server.Research.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.StationGoals;

[TestOf(typeof(StationGoalSalesConditionSystem)), TestOf(typeof(StationGoalCounterConditionSystem))]
[TestOf(typeof(StationGoalExosuitsConditionSystem)), TestOf(typeof(StationGoalPowerExportConditionSystem))]
public sealed class StationGoalConditionTest : StationGoalGameTest
{
    private static readonly EntProtoId HardCurrency = "StationGoalHardCurrency";
    private static readonly EntProtoId MidnightBuffet = "StationGoalMidnightBuffet";
    private static readonly EntProtoId RareAir = "StationGoalRareAir";
    private static readonly EntProtoId MidnightOil = "StationGoalMidnightOil";
    private static readonly EntProtoId IronWatch = "StationGoalIronWatch";
    private static readonly EntProtoId Lighthouse = "StationGoalLighthouse";

    private static readonly EntProtoId Crate = "CrateGenericSteel";
    private static readonly EntProtoId Uranium = "SheetUranium";
    private static readonly EntProtoId Gold = "IngotGold";
    private static readonly EntProtoId Crowbar = "Crowbar";
    private static readonly EntProtoId Bread = "FoodBreadPlain";
    private static readonly EntProtoId BreadSlice = "FoodBreadPlainSlice";
    private static readonly EntProtoId Canister = "TritiumCanister";
    private static readonly EntProtoId ResearchServer = "ResearchAndDevelopmentServer";
    private static readonly EntProtoId Ripley = "MechRipley";
    private static readonly EntProtoId Vim = "MechVim";
    private static readonly EntProtoId Laser = "MachinePowerTransmissionLaser";

    [SidedDependency(Side.Server)] private EntityStorageSystem _storage = default!;
    [SidedDependency(Side.Server)] private ResearchSystem _research = default!;
    [SidedDependency(Side.Server)] private ServerMechSystem _mech = default!;

    /// <summary>
    /// Assigns a goal to the test station without its requirement checks. Must run on the server thread.
    /// </summary>
    private EntityUid Assign(EntProtoId id)
    {
        Assert.That(Goals.TryAssign(id, Station, new StationGoalCrew(), true, out var goal), Is.True);
        return goal.Value.Owner;
    }

    /// <summary>
    /// Spawns a closed crate on the station with the given entities inside.
    /// </summary>
    private EntityUid CrateWith(params EntityUid[] contents)
    {
        var crate = SpawnOnStation(Crate);
        foreach (var item in contents)
        {
            Assert.That(_storage.Insert(item, crate), Is.True);
            Assert.That(SComp<TransformComponent>(item).ParentUid, Is.EqualTo(crate));
        }

        return crate;
    }

    private void Sell(EntityUid station, params EntityUid[] sold)
    {
        var ev = new EntitySoldEvent(new HashSet<EntityUid>(sold), station);
        SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
    }

    private List<StationGoalProgressEntry> Progress(EntityUid goal)
    {
        return Goals.GetProgress((goal, SComp<StationGoalComponent>(goal)));
    }

    [Test]
    [Description("Sold stacks count by amount, also inside a crate; other stations and other materials do not count.")]
    public async Task ItemsSoldCountsStacksInCrates()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            var goal = Assign(HardCurrency);
            var condition = SComp<StationGoalItemsSoldConditionComponent>(goal);

            var uranium = SpawnOnStation(Uranium);
            var amount = SComp<StackComponent>(uranium).Count;
            Assert.That(amount, Is.GreaterThan(0));
            var crate = CrateWith(uranium, SpawnOnStation(Crowbar));

            Sell(Station, crate);
            Assert.That(condition.Sold, Is.EqualTo(amount));

            // Another station's sale.
            var otherCrate = CrateWith(SpawnOnStation(Uranium));
            Sell(crate, otherCrate);
            Assert.That(condition.Sold, Is.EqualTo(amount));

            // A material Cargo can order.
            Sell(Station, SpawnOnStation(Gold));
            Assert.That(condition.Sold, Is.EqualTo(amount));
        });
    }

    [Test]
    [Description("The whitelist and blacklist of an items-sold condition are both applied.")]
    public async Task ItemsSoldAppliesWhitelistAndBlacklist()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            var goal = Assign(MidnightBuffet);
            var condition = SComp<StationGoalItemsSoldConditionComponent>(goal);

            var crate = CrateWith(SpawnOnStation(Bread), SpawnOnStation(BreadSlice));
            Sell(Station, crate);

            Assert.That(condition.Sold, Is.EqualTo(1));
        });
    }

    [Test]
    [Description("Only the listed gases in a sold canister count.")]
    public async Task GasSoldCountsListedGases()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            var goal = Assign(RareAir);
            var condition = SComp<StationGoalGasSoldConditionComponent>(goal);

            var canister = SpawnOnStation(Canister);
            var air = SComp<GasCanisterComponent>(canister).Air;
            var tritium = air.GetMoles(Gas.Tritium);
            Assert.That(tritium, Is.GreaterThan(0f));
            air.AdjustMoles(Gas.Oxygen, 50f);

            Sell(Station, canister);
            Assert.That(condition.Sold, Is.EqualTo(tritium).Within(0.01));
        });
    }

    [Test]
    [Description("Technologies unlocked after the directive count, and stay counted when the server is lost.")]
    public async Task TechnologiesCountSinceIssue()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            var server = SpawnOnStation(ResearchServer);
            var goal = Assign(MidnightOil);
            var condition = SComp<StationGoalCounterConditionComponent>(goal);

            var unlocked = SComp<TechnologyDatabaseComponent>(server).UnlockedTechnologies;
            var known = new HashSet<string>(unlocked.Select(id => id.Id));
            var locked = SProtoMan.EnumeratePrototypes<TechnologyPrototype>()
                .Where(tech => !known.Contains(tech.ID))
                .OrderBy(tech => tech.ID)
                .Take(2)
                .ToList();
            Assert.That(locked, Has.Count.EqualTo(2));

            Progress(goal);
            Assert.That(condition.Best, Is.EqualTo(0));

            foreach (var tech in locked)
            {
                _research.AddTechnology(server, tech);
            }

            Progress(goal);
            Assert.That(condition.Best, Is.EqualTo(2));

            SEntMan.DeleteEntity(server);
            var entries = Progress(goal);
            Assert.That(condition.Best, Is.EqualTo(2));
            Assert.That(entries, Has.Count.EqualTo(1));
        });
    }

    [Test]
    [Description("Only exosuits built after the directive count, excluded models never do, and a broken one stops counting.")]
    public async Task ExosuitsCountNewWorkingOnes()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            SpawnOnStation(Ripley);
            var goal = Assign(IronWatch);
            var condition = SComp<StationGoalExosuitsConditionComponent>(goal);
            var required = (int) Math.Round(condition.Required, MidpointRounding.AwayFromZero);

            Assert.That(Progress(goal)[0].Status, Is.EqualTo(Status(0, required)));

            var built = SpawnOnStation(Ripley);
            SpawnOnStation(Vim);
            Assert.That(Progress(goal)[0].Status, Is.EqualTo(Status(1, required)));

            _mech.BreakMech(built);
            Assert.That(SComp<MechComponent>(built).State, Is.EqualTo(MechState.Broken));
            Assert.That(Progress(goal)[0].Status, Is.EqualTo(Status(0, required)));
        });

        string Status(int current, int required)
        {
            return SLoc.GetString("station-goal-status-exosuits", ("current", current), ("required", required));
        }
    }

    [Test]
    [Description("Energy sold by a power transmission laser after the directive counts once.")]
    public async Task PowerExportCountsNewEnergy()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation();
            var laser = SpawnOnStation(Laser);
            var ptl = SComp<PTLComponent>(laser);
            ptl.TotalEnergy = 5e8;

            var goal = Assign(Lighthouse);
            var condition = SComp<StationGoalPowerExportConditionComponent>(goal);

            Progress(goal);
            Assert.That(condition.Transmitted, Is.EqualTo(0d));

            ptl.TotalEnergy += 1e9;
            Progress(goal);
            Assert.That(condition.Transmitted, Is.EqualTo(1e9).Within(1d));

            Progress(goal);
            Assert.That(condition.Transmitted, Is.EqualTo(1e9).Within(1d));
        });
    }

    [Test]
    [Description("Targets scale with crew and difficulty, respect the cap and never drop below one step.")]
    public void TargetScaling()
    {
        var target = new StationGoalTarget { Base = 6, PerPlayer = 0.15, Max = 14 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StationGoalSystem.ResolveTarget(target, 0, 1d), Is.EqualTo(6d));
            Assert.That(StationGoalSystem.ResolveTarget(target, 20, 1d), Is.EqualTo(9d));
            Assert.That(StationGoalSystem.ResolveTarget(target, 200, 1d), Is.EqualTo(14d));
            Assert.That(StationGoalSystem.ResolveTarget(target, 20, 0.5d), Is.EqualTo(5d));

            var tiny = new StationGoalTarget { Base = 0.2 };
            Assert.That(StationGoalSystem.ResolveTarget(tiny, 0, 1d), Is.EqualTo(1d));

            var stepped = new StationGoalTarget { Base = 2, Step = 10 };
            Assert.That(StationGoalSystem.ResolveTarget(stepped, 0, 1d), Is.EqualTo(10d));
        }
    }
}
