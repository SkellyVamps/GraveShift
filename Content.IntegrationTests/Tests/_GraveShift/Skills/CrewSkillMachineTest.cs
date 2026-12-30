// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Xenoarchaeology.Ui;
using Content.Goobstation.Common._GraveShift.Skills;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Placeable;
using Content.Shared.Storage;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Content.Shared.Xenoarchaeology.Equipment.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// Work without a timed action: pills and bottles, the microwave, the electric grinder, harvests and the research
/// points of artifacts.
/// </summary>
[TestOf(typeof(SharedCrewSkillsSystem))]
public sealed class CrewSkillMachineTest : CrewSkillGameTest
{
    private const string GalleyCraft = "GalleyCraft";
    private const string GreenThumb = "GreenThumb";

    // The bun recipe of the game. Recipes made for a test would count towards the limit of MicrowaveRecipesFreezeTest.
    private const string Ingredient = "FoodDoughSlice";
    private const string Dish = "FoodBreadBun";
    private const string Node = "CrewSkillTestArtifactNode";

    /// <summary>
    /// How long the recipe takes, in seconds.
    /// </summary>
    private const uint RecipeTime = 5;

    private const int Worth = 1000;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Node}
  name: artifact node
  components:
  - type: XenoArtifactNode
    maxDurability: 3
";

    [SidedDependency(Side.Server)] private DeviceLinkSystem _links = default!;
    [SidedDependency(Side.Server)] private ItemSlotsSystem _slots = default!;
    [SidedDependency(Side.Server)] private PlantHarvestSystem _harvest = default!;
    [SidedDependency(Side.Server)] private PowerReceiverSystem _power = default!;
    [SidedDependency(Side.Server)] private ResearchSystem _research = default!;
    [SidedDependency(Side.Server)] private ServerMicrowaveSystem _microwave = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private SharedSolutionContainerSystem _solutions = default!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _serverUi = default!;
    [SidedDependency(Side.Server)] private SharedXenoArtifactSystem _artifacts = default!;

    private EntityUid _mind;
    private EntityUid _user;

    /// <summary>
    /// Someone who is Familiar in everything, in a round where penalties apply.
    /// </summary>
    /// <param name="own">Whether it is the character of the test client.</param>
    private async Task MakeWorker(bool own = false)
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        _mind = own ? await JoinAs(ServerSession!, "Visitor") : (await Join("Visitor")).Mind;
        await Look(true);
        await Server.WaitPost(() => _user = Body(_mind));
    }

    /// <summary>
    /// Gives the worker a level in one skill. Must run on the server thread.
    /// </summary>
    private void SetLevel(string skill, CrewSkillLevel level)
    {
        Skills.AdminSetLevel(_mind, skill, level, "test");
    }

    /// <summary>
    /// Presses a button of a machine, as the server sees it. Must run on the server thread.
    /// </summary>
    private void Send(EntityUid machine, BoundUserInterfaceMessage message)
    {
        message.Actor = _user;
        SEntMan.EventBus.RaiseLocalEvent(machine, (object) message, true);
    }

    private EntityUid SpawnHere(string prototype)
    {
        return SSpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(_user).Coordinates);
    }

    /// <summary>
    /// A new machine beside the worker that runs without a power net.
    /// </summary>
    private async Task<EntityUid> MakeMachine(string prototype)
    {
        var machine = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            machine = SpawnHere(prototype);
            _power.SetNeedsPower(machine, false);
        });
        await RunTicksSync(5);
        return machine;
    }

    #region Pills and bottles

    private void Fill(EntityUid holder, string name, float amount)
    {
        Assert.That(_solutions.TryGetSolution(holder, name, out var solution, out var contents), Is.True, $"No solution {name}.");
        Assert.That(contents!.Volume, Is.EqualTo(FixedPoint2.Zero));
        Assert.That(_solutions.TryAddReagent(solution!.Value, "Water", FixedPoint2.New(amount), out _), Is.True);
        Assert.That(contents.Volume, Is.EqualTo(FixedPoint2.New(amount)));
    }

    private FixedPoint2 Volume(EntityUid holder, string name)
    {
        Assert.That(_solutions.TryGetSolution(holder, name, out _, out var contents), Is.True, $"No solution {name}.");
        return contents!.Volume;
    }

    /// <summary>
    /// Makes two pills of 10 units from the buffer of a new machine and returns what is left in the buffer.
    /// </summary>
    private float MakePills(float buffer)
    {
        var machine = SpawnHere("ChemMaster");
        var canister = SpawnHere("PillCanister");
        Assert.That(_slots.TryInsert(machine, SharedChemMaster.OutputSlotName, canister, null), Is.True);
        Fill(machine, SharedChemMaster.BufferSolutionName, buffer);

        Send(machine, new ChemMasterCreatePillsMessage(10, 2, "test"));

        var pills = SEntMan.GetComponent<StorageComponent>(canister).Container.ContainedEntities;
        Assert.That(pills, Has.Count.EqualTo(2), "The machine refused to make the pills.");
        foreach (var pill in pills)
        {
            Assert.That(Volume(pill, SharedChemMaster.PillSolutionName), Is.EqualTo(FixedPoint2.New(10)), "The dose is wrong.");
        }

        var left = Volume(machine, SharedChemMaster.BufferSolutionName).Float();
        SDeleteNow(machine);
        return left;
    }

    /// <summary>
    /// Fills a bottle with 20 units from a beaker with 50 and returns what is left in the beaker.
    /// </summary>
    private float FillBottle()
    {
        var machine = SpawnHere("ChemMaster");
        var bottle = SpawnHere("ChemistryEmptyBottle01");
        var beaker = SpawnHere("Beaker");
        Fill(beaker, "beaker", 50);
        Assert.That(_slots.TryInsert(machine, SharedChemMaster.OutputSlotName, bottle, null), Is.True);
        Assert.That(_slots.TryInsert(machine, SharedChemMaster.InputSlotName, beaker, null), Is.True);

        Send(machine, new ChemMasterOutputDrawSourceMessage(ChemMasterDrawSource.External));
        Send(machine, new ChemMasterOutputToBottleMessage(20, "test"));

        Assert.That(Volume(bottle, SharedChemMaster.BottleSolutionName), Is.EqualTo(FixedPoint2.New(20)), "The bottle holds the wrong amount.");
        var left = Volume(beaker, "beaker").Float();
        SDeleteNow(machine);
        return left;
    }

    [Test]
    [Description("Pills and bottles always hold the right amount. Only Unfamiliar hands waste 10% more, or what is left if that is less, and are told.")]
    public async Task PillsAndBottles()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var record = SEntMan.GetComponent<CrewSkillRecordComponent>(_mind);

            foreach (var level in new[] { CrewSkillLevel.Familiar, CrewSkillLevel.Skilled, CrewSkillLevel.Expert })
            {
                SetLevel(Compounding, level);
                Assert.That(MakePills(100), Is.EqualTo(80f).Within(0.001f), $"pills, {level}");
                Assert.That(FillBottle(), Is.EqualTo(30f).Within(0.001f), $"bottle, {level}");
            }

            SetLevel(Compounding, CrewSkillLevel.Unfamiliar);
            Assert.That(MakePills(20), Is.Zero, "a source with just enough");
            Assert.That(record.NextNotice, Is.Empty, "Told about a waste that did not happen.");

            Assert.That(MakePills(100), Is.EqualTo(78f).Within(0.001f), "pills, Unfamiliar");
            Assert.That(record.NextNotice.Keys.Select(skill => skill.Id), Is.EquivalentTo(new[] { Compounding }));
            Assert.That(FillBottle(), Is.EqualTo(28f).Within(0.001f), "bottle, Unfamiliar");
            Assert.That(MakePills(21), Is.Zero, "a source with less than the waste");
        });

        await OverrideCVar(Side.Server, CrewSkillCVars.Penalties, false);
        await Server.WaitAssertion(() => Assert.That(MakePills(100), Is.EqualTo(80f).Within(0.001f), "The penalty is off and still counts."));
    }

    #endregion

    #region Microwave

    /// <summary>
    /// Starts a new microwave with one item in it, set to the time of the recipe. Returns how long it will run.
    /// </summary>
    private async Task<(EntityUid Microwave, double Seconds)> Cook(string item, bool byHand = true)
    {
        var microwave = await MakeMachine("KitchenMicrowave");
        var seconds = 0d;
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<MicrowaveComponent>(microwave);
            _microwave.SetCookTime((microwave, comp), RecipeTime);
            Assert.That(_containers.Insert(SpawnHere(item), _containers.GetContainer(microwave, comp.ContainerId)), Is.True);

            if (byHand)
                Send(microwave, new MicrowaveStartCookMessage());
            else
                _microwave.StartCooking((microwave, comp), null);

            Assert.That(SEntMan.TryGetComponent(microwave, out ActiveMicrowaveComponent active), Is.True, "The microwave did not start.");
            Assert.That(active!.PortionedRecipe != null, Is.EqualTo(item == Ingredient), "The microwave chose the wrong recipe.");
            seconds = (active.CookTimeEnd - SGameTiming.CurTime).TotalSeconds;
        });
        return (microwave, seconds);
    }

    [Test]
    [Description("A recipe is done sooner for a trained cook and still works. Heating something without a recipe and a start by signal take the normal time.")]
    public async Task Microwave()
    {
        await MakeWorker();

        // Everyday skills have no penalty, not even for someone an administrator made Unfamiliar.
        foreach (var (level, share) in new[]
                 {
                     (CrewSkillLevel.Unfamiliar, 1f),
                     (CrewSkillLevel.Familiar, 1f),
                     (CrewSkillLevel.Skilled, 0.85f),
                     (CrewSkillLevel.Expert, 0.7f),
                 })
        {
            await Server.WaitPost(() => SetLevel(GalleyCraft, level));
            var (microwave, seconds) = await Cook(Ingredient);
            Assert.That(seconds, Is.EqualTo(RecipeTime * share).Within(0.001), $"{level}");
            await Server.WaitPost(() => SDeleteNow(microwave));
        }

        // Still an Expert.
        var (heating, normal) = await Cook(Dish);
        Assert.That(normal, Is.EqualTo((double) RecipeTime).Within(0.001), "heating without a recipe");
        await Server.WaitPost(() => SDeleteNow(heating));

        var (automatic, signal) = await Cook(Ingredient, false);
        Assert.That(signal, Is.EqualTo((double) RecipeTime).Within(0.001), "started by a signal");
        await Server.WaitPost(() => SDeleteNow(automatic));

        var dishes = await Count(Dish);
        var (oven, _) = await Cook(Ingredient);
        await RunSeconds(RecipeTime * 0.7f + 0.3f);
        await Server.WaitAssertion(() => Assert.That(_microwave.IsActiveMicrowave(oven), Is.False, "The microwave is not done."));
        Assert.That(await Count(Dish), Is.EqualTo(dishes + 1), "The shorter time spoiled the recipe.");
    }

    private async Task<int> Count(string prototype)
    {
        var count = 0;
        await Server.WaitPost(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == prototype)
                    count++;
            }
        });
        return count;
    }

    #endregion

    #region Grinder

    /// <summary>
    /// How long a new grinder with an apple in it runs. In auto mode the worker only puts the apple in.
    /// </summary>
    private async Task<double> Grind(bool auto = false)
    {
        var grinder = await MakeMachine("KitchenReagentGrinder");
        var seconds = 0d;
        await Server.WaitAssertion(() =>
        {
            Assert.That(_slots.TryInsert(grinder, ReagentGrinderComponent.BeakerSlotId, SpawnHere("Beaker"), null), Is.True);
            var comp = SEntMan.GetComponent<ReagentGrinderComponent>(grinder);

            if (auto)
            {
                Send(grinder, new ReagentGrinderToggleAutoModeMessage());
                Send(grinder, new ReagentGrinderToggleAutoModeMessage());
                Assert.That(comp.AutoMode, Is.EqualTo(GrinderAutoMode.Juice));
            }

            var apple = SpawnHere("FoodApple");
            SEntMan.EventBus.RaiseLocalEvent(grinder,
                new InteractUsingEvent(_user, apple, grinder, SEntMan.GetComponent<TransformComponent>(grinder).Coordinates));

            if (!auto)
                Send(grinder, new ReagentGrinderStartMessage(GrinderProgram.Juice));

            Assert.That(comp.EndTime, Is.Not.Null, "The grinder did not start.");
            seconds = (comp.EndTime!.Value - SGameTiming.CurTime).TotalSeconds / comp.WorkTime.TotalSeconds;
            SDeleteNow(grinder);
        });
        return seconds;
    }

    [Test]
    [Description("The electric grinder is faster for trained people and normal for everyone else, also for Unfamiliar ones and in auto mode.")]
    public async Task Grinder()
    {
        await MakeWorker();
        foreach (var (level, share) in new[]
                 {
                     (CrewSkillLevel.Unfamiliar, 1f),
                     (CrewSkillLevel.Familiar, 1f),
                     (CrewSkillLevel.Skilled, 0.85f),
                     (CrewSkillLevel.Expert, 0.7f),
                 })
        {
            await Server.WaitPost(() => SetLevel(Compounding, level));
            Assert.That(await Grind(), Is.EqualTo(share).Within(0.001), $"{level}");
            Assert.That(await Grind(true), Is.EqualTo(1).Within(0.001), $"auto mode, {level}");
        }

        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<CrewSkillRecordComponent>(_mind).NextNotice, Is.Empty,
            "Told about a penalty that the grinder does not have."));
    }

    #endregion

    #region Harvest

    private EntityUid SpawnRipePlant()
    {
        var plant = SpawnHere("WheatPlants");
        SEntMan.GetComponent<PlantHolderComponent>(plant).ReadyForHarvest = true;
        return plant;
    }

    /// <summary>
    /// How many items a harvest gives. Must run on the server thread.
    /// </summary>
    private int Harvest(bool byItself = false)
    {
        var plant = SpawnRipePlant();
        var before = Produce().Count;

        if (byItself)
            _harvest.DoHarvest(plant, plant);
        else
            Assert.That(_harvest.TryHandleHarvest(plant, _user), Is.True);

        var after = Produce();
        SDeleteNow(plant);
        foreach (var item in after)
        {
            SDeleteNow(item);
        }

        return after.Count - before;
    }

    private List<EntityUid> Produce()
    {
        var found = new List<EntityUid>();
        var query = SEntMan.EntityQueryEnumerator<ProduceComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            found.Add(uid);
        }

        return found;
    }

    [Test]
    [Description("A trained harvest can give one extra item, never more. A plant that harvests itself gives the normal number.")]
    public async Task Harvesting()
    {
        await MakeWorker();

        await Server.WaitAssertion(() =>
        {
            // The wheat of the prototype gives three.
            foreach (var level in new[] { CrewSkillLevel.Unfamiliar, CrewSkillLevel.Familiar })
            {
                SetLevel(GreenThumb, level);
                Assert.That(Harvest(), Is.EqualTo(3), $"{level}");
            }
        });

        // At this strength the chance of both trained levels is 100%, so nothing is left to luck.
        await OverrideCVar(Side.Server, CrewSkillCVars.Strength, 5f);
        await Server.WaitAssertion(() =>
        {
            foreach (var level in new[] { CrewSkillLevel.Skilled, CrewSkillLevel.Expert })
            {
                SetLevel(GreenThumb, level);
                Assert.That(Harvest(), Is.EqualTo(4), $"{level}");
                Assert.That(Harvest(true), Is.EqualTo(3), $"by itself, {level} beside it");
            }

            var nothing = new GetHarvestAmountEvent(SpawnRipePlant(), 0);
            SEntMan.EventBus.RaiseLocalEvent(_user, ref nothing);
            Assert.That(nothing.Amount, Is.Zero, "A harvest that gives nothing gave something.");
        });
    }

    [Test]
    [Description("The chance of an extra item is the agreed one.")]
    public async Task HarvestChance()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            // Every plant has a roll of its own.
            var plants = Enumerable.Range(0, 2000).Select(_ => SSpawn(null)).ToList();

            foreach (var (level, chance) in new[] { (CrewSkillLevel.Skilled, 0.2), (CrewSkillLevel.Expert, 0.4) })
            {
                SetLevel(GreenThumb, level);
                var extra = 0;
                foreach (var plant in plants)
                {
                    var ev = new GetHarvestAmountEvent(plant, 3);
                    SEntMan.EventBus.RaiseLocalEvent(_user, ref ev);
                    Assert.That(ev.Amount, Is.InRange(3, 4));
                    extra += ev.Amount - 3;
                }

                Assert.That(extra / (double) plants.Count, Is.EqualTo(chance).Within(0.06), $"{level}");
            }

            foreach (var plant in plants)
            {
                SDeleteNow(plant);
            }
        });
    }

    [Test]
    [Description("The player's own client comes to the same number of items as the server in the same tick.")]
    public async Task HarvestIsPredicted()
    {
        await MakeWorker(true);
        var plant = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            SetLevel(GreenThumb, CrewSkillLevel.Expert);
            plant = SpawnHere("WheatPlants");
        });
        await RunTicksSync(10);

        var server = new Dictionary<uint, int>();
        var client = new Dictionary<uint, int>();
        for (var i = 0; i < 100; i++)
        {
            await RunTicksSync(1);
            await Server.WaitPost(() =>
            {
                var ev = new GetHarvestAmountEvent(plant, 3);
                SEntMan.EventBus.RaiseLocalEvent(_user, ref ev);
                server[SGameTiming.CurTick.Value] = ev.Amount;
            });
            await Client.WaitPost(() =>
            {
                var ev = new GetHarvestAmountEvent(ToClientUid(plant), 3);
                CEntMan.EventBus.RaiseLocalEvent(ToClientUid(_user), ref ev);
                client[CGameTiming.CurTick.Value] = ev.Amount;
            });
        }

        // The client runs a few ticks ahead.
        var shared = server.Keys.Where(client.ContainsKey).ToList();
        Assert.That(shared, Has.Count.GreaterThan(50), "Client and server hardly share a tick.");
        Assert.That(shared.Select(tick => client[tick]), Is.EqualTo(shared.Select(tick => server[tick])));
        Assert.That(shared.Select(tick => server[tick]).Distinct(), Is.EquivalentTo(new[] { 3, 4 }), "The roll always falls the same way.");
    }

    #endregion

    #region Artifacts

    private EntityUid _console;
    private Entity<XenoArtifactNodeComponent> _node;

    /// <summary>
    /// A console with an analyzer, a research server, and an artifact with one unlocked node on the analyzer.
    /// </summary>
    private async Task MakeLaboratory()
    {
        await MakeMachine("ResearchAndDevelopmentServer");
        var analyzer = await MakeMachine("MachineArtifactAnalyzer");
        _console = await MakeMachine("ComputerAnalysisConsole");

        await Server.WaitAssertion(() =>
        {
            _links.SaveLinks(null, _console, analyzer, new List<DeviceLink> { new("ArtifactAnalyzerSender", "ArtifactAnalyzerReceiver") });
            Assert.That(SEntMan.GetComponent<AnalysisConsoleComponent>(_console).AnalyzerEntity, Is.EqualTo(analyzer), "The console is not linked.");
            Assert.That(_research.TryGetClientServer(_console, out _, out _), Is.True, "The console has no research server.");

            var artifact = SpawnHere("DummyArtifactItem");
            Assert.That(_artifacts.AddNode(artifact, Node, out var node), Is.True);
            _node = node!.Value;
            _artifacts.SetNodeUnlocked(_node.AsNullable());

            var placed = new ItemPlacedEvent(artifact);
            SEntMan.EventBus.RaiseLocalEvent(analyzer, ref placed);
            Refill();
        });
        await RunTicksSync(10);
    }

    /// <summary>
    /// Makes the node worth the same as before anything was extracted. Must run on the server thread.
    /// </summary>
    private void Refill()
    {
        _artifacts.SetConsumedResearchValue(_node, _node.Comp.ResearchValue - Worth);
        Assert.That(_artifacts.GetResearchValue(_node), Is.EqualTo(Worth));
    }

    private int Points()
    {
        Assert.That(_research.TryGetClientServer(_console, out _, out var server), Is.True);
        return server!.Points;
    }

    [Test]
    [Description("Trained people are credited more points for an artifact, and the artifact loses the same for everyone.")]
    public async Task ArtifactPoints()
    {
        await MakeWorker();
        await MakeLaboratory();
        await Server.WaitAssertion(() =>
        {
            foreach (var (level, expected) in new[]
                     {
                         (CrewSkillLevel.Unfamiliar, 1000),
                         (CrewSkillLevel.Familiar, 1000),
                         (CrewSkillLevel.Skilled, 1050),
                         (CrewSkillLevel.Expert, 1100),
                     })
            {
                SetLevel(LabWork, level);
                Refill();
                var before = Points();
                Send(_console, new AnalysisConsoleExtractButtonPressedMessage());

                Assert.That(Points() - before, Is.EqualTo(expected), $"{level}");
                Assert.That(_node.Comp.ConsumedResearchValue, Is.EqualTo(_node.Comp.ResearchValue), $"What the artifact lost, {level}");

                Send(_console, new AnalysisConsoleExtractButtonPressedMessage());
                Assert.That(Points() - before, Is.EqualTo(expected), $"An empty artifact gave more points, {level}");
            }
        });
    }

    [Test]
    [Description("The console shows the player who presses Extract the total they are credited, bonus included.")]
    public async Task ArtifactEstimate()
    {
        await MakeWorker(true);
        await MakeLaboratory();
        await Server.WaitPost(() =>
        {
            SetLevel(LabWork, CrewSkillLevel.Expert);
            _serverUi.OpenUi(_console, ArtifactAnalyzerUiKey.Key, ServerSession!);
        });
        await RunTicksSync(15);

        var before = 0;
        await Server.WaitPost(() => before = Points());

        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var loc = Client.ResolveDependency<ILocalizationManager>();
        AnalysisConsoleMenu window = null;
        Button extract = null;
        await Client.WaitAssertion(() =>
        {
            window = Below(ui.RootControl).OfType<AnalysisConsoleMenu>().Single();
            extract = Below(window).OfType<Button>().Single(button => button.Text == loc.GetString("analysis-console-extract-button"));
            Assert.That(extract.Disabled, Is.False, "The console sees no artifact.");
        });

        await Press(extract);

        await Client.WaitAssertion(() =>
        {
            var texts = Below(window).OfType<RichTextLabel>().Select(label => label.GetMessage() ?? string.Empty).ToList();
            Assert.That(texts, Has.Some.Contains("+1000"), "The worth of the node is not shown.");
            Assert.That(texts, Has.Some.Contains("+100)"), "The bonus is not shown.");
            Assert.That(texts, Has.Some.Contains("Total Research: 1100"), "The total is wrong.");
        });

        await RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(Points() - before, Is.EqualTo(1100), "The console promised something else."));
    }

    private static IEnumerable<Control> Below(Control control)
    {
        return control.Children.SelectMany(child => Below(child).Prepend(child));
    }

    /// <summary>
    /// Presses a button the way a click does.
    /// </summary>
    private async Task Press(Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var screen = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            var args = new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick,
                state,
                screen,
                default,
                screen.Position / control.UIScale - control.GlobalPosition,
                screen.Position - control.GlobalPixelPosition);

            await Client.DoGuiEvent(control, args);
            await RunTicksSync(1);
        }
    }

    #endregion
}
