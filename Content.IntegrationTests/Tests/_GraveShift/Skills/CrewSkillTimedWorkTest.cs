// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Content.Goobstation.Common.DoAfter;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Body.Systems;
using Content.Shared._ES.Construction.Components;
using Content.Shared._GraveShift.Construction;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._Shitmed.Tourniquet;
using Content.Shared.Anomaly;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Botany;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Events;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Construction;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Lock.BypassLock.Systems;
using Content.Shared.Medical;
using Content.Shared.Medical.CPR;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs;
using Content.Shared.Nutrition.Components;
using Content.Shared.Prying.Components;
using Content.Shared.Prying.Systems;
using Content.Shared.Repairable;
using Content.Shared.Standing;
using Content.Shared.Swab;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Wires;
using Content.Shared.Xenoarchaeology.Artifact.XAT.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// How long timed work takes at each skill level, and which work skills leave alone.
/// </summary>
[TestOf(typeof(SharedCrewSkillsSystem))]
public sealed class CrewSkillTimedWorkTest : CrewSkillGameTest
{
    private const string Workmanship = "Workmanship";
    private const string GalleyCraft = "GalleyCraft";
    private const string GreenThumb = "GreenThumb";

    [SidedDependency(Side.Server)] private SharedDoAfterSystem _doAfter = default!;
    [SidedDependency(Side.Server)] private SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private StandingStateSystem _standing = default!;
    [SidedDependency(Side.Server)] private DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private SharedCuffableSystem _cuffs = default!;
    [SidedDependency(Side.Server)] private PryingSystem _prying = default!;
    [SidedDependency(Side.Server)] private SharedBodySystem _bodies = default!;

    private EntityUid _mind;
    private EntityUid _user;

    /// <summary>
    /// Someone who is Familiar in everything, in a round where penalties apply.
    /// </summary>
    private async Task MakeWorker()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        (_, _mind) = await Join("Visitor");
        await Look(true);
        await Server.WaitAssertion(() =>
        {
            // The species of a test player is random. A human gives the same result every time.
            _user = SSpawnAtPosition("MobHuman", SEntMan.GetComponent<TransformComponent>(Body(_mind)).Coordinates);
            Minds.TransferTo(_mind, _user);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(_user), Is.True);
            MakeHandsPlain(_user);
        });
    }

    /// <summary>
    /// The hands of some species, humans among them, shorten every timed action.
    /// </summary>
    private void MakeHandsPlain(EntityUid body)
    {
        foreach (var (part, _) in _bodies.GetBodyChildren(body))
        {
            SEntMan.RemoveComponent<DoAfterDelayMultiplierComponent>(part);
        }
    }

    private void SetLevel(string skill, CrewSkillLevel level)
    {
        Skills.AdminSetLevel(_mind, skill, level, "test");
    }

    private void SetAll(CrewSkillLevel level)
    {
        foreach (var skill in SProtoMan.EnumeratePrototypes<CrewSkillPrototype>())
        {
            SetLevel(skill.ID, level);
        }
    }

    /// <summary>
    /// What the user's skills and body make of the length of an action.
    /// </summary>
    private float Share(DoAfterEvent ev, EntityUid target, EntityUid? used = null, EntityUid? user = null, bool tool = false)
    {
        var who = user ?? _user;
        if (tool)
            ev = new SharedToolSystem.ToolDoAfterEvent(0f, ev, SEntMan.GetNetEntity(target));

        var args = new DoAfterArgs(SEntMan, who, 100f, ev, target, target, used) { DistanceThreshold = null };
        Assert.That(_doAfter.TryStartDoAfter(args, out var id), Is.True, $"{ev.GetType().Name} did not start.");
        _doAfter.Cancel(id);
        return (float) args.Delay.TotalSeconds / 100f;
    }

    /// <summary>
    /// Checks the length of an action at each level of a skill, as a share of the normal length.
    /// </summary>
    private void AssertLevels(string skill, float unfamiliar, float skilled, float expert, Func<float> share, string what)
    {
        // Nothing but the one skill may matter.
        SetAll(CrewSkillLevel.Familiar);
        Assert.That(share(), Is.EqualTo(1f).Within(0.001f), $"{what}, Familiar");

        SetLevel(skill, CrewSkillLevel.Unfamiliar);
        Assert.That(share(), Is.EqualTo(unfamiliar).Within(0.001f), $"{what}, Unfamiliar");
        SetLevel(skill, CrewSkillLevel.Skilled);
        Assert.That(share(), Is.EqualTo(skilled).Within(0.001f), $"{what}, Skilled");
        SetLevel(skill, CrewSkillLevel.Expert);
        Assert.That(share(), Is.EqualTo(expert).Within(0.001f), $"{what}, Expert");

        SetAll(CrewSkillLevel.Expert);
        Assert.That(share(), Is.EqualTo(expert).Within(0.001f), $"{what}: more than one skill counts.");
    }

    private void AssertUntouched(Func<float> share, string what)
    {
        foreach (var level in Enum.GetValues<CrewSkillLevel>())
        {
            SetAll(level);
            Assert.That(share(), Is.EqualTo(1f).Within(0.001f), $"{what}, {level} in everything");
        }
    }

    /// <summary>
    /// Does something through the game's own interactions and returns the length of the action it started.
    /// </summary>
    private async Task<double> Start(Action act, string what)
    {
        var first = 0;
        var length = double.NaN;
        await Server.WaitPost(() =>
        {
            first = SEntMan.GetComponent<DoAfterComponent>(_user).NextId;
            act();
        });
        await RunTicksSync(2); // Construction works through its interactions once a tick.
        await Server.WaitAssertion(() =>
        {
            var started = SEntMan.GetComponent<DoAfterComponent>(_user).DoAfters.Values.Where(doAfter => doAfter.Index >= first).ToList();
            Assert.That(started, Has.Count.EqualTo(1), $"Not one timed action: {what}");
            length = started[0].Args.Delay.TotalSeconds;
            _doAfter.Cancel(started[0].Id);
        });
        await RunTicksSync(2);
        return length;
    }

    private void Use(EntityUid used, EntityUid target)
    {
        _interaction.InteractUsing(_user, used, target, SEntMan.GetComponent<TransformComponent>(target).Coordinates, false, false);
    }

    /// <summary>
    /// The length of a real action at a level of every skill, as a share of the normal length.
    /// </summary>
    private async Task<double> RealShare(CrewSkillLevel level, Action act, [CallerArgumentExpression(nameof(act))] string what = "")
    {
        await Server.WaitPost(() => SetAll(CrewSkillLevel.Familiar));
        var normal = await Start(act, what);
        await Server.WaitPost(() => SetAll(level));
        return await Start(act, $"{what}, again") / normal;
    }

    private async Task<EntityUid> SpawnHere(string prototype, bool anchored = false)
    {
        var uid = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            uid = SSpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(_user).Coordinates);
            if (anchored)
                _transform.AnchorEntity(uid);
            else
                _transform.Unanchor(uid);
            Assert.That(SEntMan.GetComponent<TransformComponent>(uid).Anchored, Is.EqualTo(anchored), $"{prototype} is not placed as the test needs it.");
        });
        return uid;
    }

    private async Task<EntityUid> Hold(string prototype)
    {
        var uid = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            foreach (var held in _hands.EnumerateHeld(_user).ToList())
            {
                SDeleteNow(held);
            }

            uid = SSpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(_user).Coordinates);
            Assert.That(_hands.TryForcePickupAnyHand(_user, uid, false), Is.True);
            _hands.TrySelect(_user, uid);
        });
        return uid;
    }

    [Test]
    [Description("Building, repairing and anchoring use Workmanship. Taking apart and unanchoring do not.")]
    public async Task Workshop()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var thing = SpawnBody("Emitter");
            var build = new ConstructionInteractDoAfterEvent(SEntMan, new InteractUsingEvent(_user, thing, thing, SEntMan.GetComponent<TransformComponent>(thing).Coordinates));
            var dismantle = new ConstructionInteractDoAfterEvent(SEntMan, new InteractUsingEvent(_user, thing, thing, SEntMan.GetComponent<TransformComponent>(thing).Coordinates));
            build.Constructive = true;

            using (Assert.EnterMultipleScope())
            {
                // Everyday skills have no penalty, not even for someone an administrator made Unfamiliar.
                AssertLevels(Workmanship, 1f, 0.85f, 0.75f, () => Share(build, thing), "building by hand");
                AssertLevels(Workmanship, 1f, 0.85f, 0.75f, () => Share(build, thing, tool: true), "building with a tool");
                AssertLevels(Workmanship, 1f, 0.85f, 0.75f, () => Share(new RepairDoAfterEvent(), thing, tool: true), "repairing");
                AssertLevels(Workmanship, 1f, 0.85f, 0.75f, () => Share(new AnchorableSystem.TryAnchorCompletedEvent(), thing, tool: true), "anchoring");
                _transform.Unanchor(thing);
                AssertLevels(Workmanship, 1f, 0.85f, 0.75f, () => Share(new ESToggleAnchorDoAfterEvent(), thing), "anchoring by hand");

                AssertUntouched(() => Share(dismantle, thing, tool: true), "taking apart");
                AssertUntouched(() => Share(new AnchorableSystem.TryUnanchorCompletedEvent(), thing, tool: true), "unanchoring");
                _transform.AnchorEntity(thing);
                Assert.That(SEntMan.GetComponent<TransformComponent>(thing).Anchored, Is.True);
                AssertUntouched(() => Share(new ESToggleAnchorDoAfterEvent(), thing), "unanchoring by hand");
            }
        });
    }

    [Test]
    [Description("On a marked machine the same work is Station Systems: everything has the penalty, only building, repairing and anchoring the bonus.")]
    public async Task Machines()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var pump = SpawnBody("GasPressurePump");
            var coordinates = SEntMan.GetComponent<TransformComponent>(pump).Coordinates;
            var build = new ConstructionInteractDoAfterEvent(SEntMan, new InteractUsingEvent(_user, pump, pump, coordinates)) { Constructive = true };
            var dismantle = new ConstructionInteractDoAfterEvent(SEntMan, new InteractUsingEvent(_user, pump, pump, coordinates));

            using (Assert.EnterMultipleScope())
            {
                AssertLevels(StationSystems, 1.25f, 0.85f, 0.75f, () => Share(build, pump, tool: true), "building");
                AssertLevels(StationSystems, 1.25f, 0.85f, 0.75f, () => Share(new RepairDoAfterEvent(), pump, tool: true), "repairing");
                AssertLevels(StationSystems, 1.25f, 0.85f, 0.75f, () => Share(new AnchorableSystem.TryAnchorCompletedEvent(), pump, tool: true), "anchoring");
                AssertLevels(StationSystems, 1.25f, 0.85f, 0.75f, () => Share(new TrySetNextPipeLayerCompletedEvent(), pump, tool: true), "next pipe layer");
                AssertLevels(StationSystems, 1.25f, 0.85f, 0.75f, () => Share(new TrySettingPipeLayerCompletedEvent(AtmosPipeLayer.Secondary), pump, tool: true), "choosing a pipe layer");
                AssertLevels(StationSystems, 1.25f, 0.85f, 0.75f, () => Share(new VentScrewedDoAfterEvent(), pump), "vent screws");
                AssertLevels(StationSystems, 1.25f, 1f, 1f, () => Share(dismantle, pump, tool: true), "taking apart");
                AssertLevels(StationSystems, 1.25f, 1f, 1f, () => Share(new AnchorableSystem.TryUnanchorCompletedEvent(), pump, tool: true), "unanchoring");
            }
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("Every pipe, device with pipe layers, antimatter engine part and particle accelerator part carries the marker.")]
    public void MachinesAreMarked()
    {
        string[] others =
        [
            "AmeController", "AmeShielding", "ParticleAcceleratorEndCap", "ParticleAcceleratorEndCapUnfinished", "ParticleAcceleratorControlBox",
            "PortableScrubber", "SpaceHeater", "GasMinerOxygen", "AirSensor", "TegCenter", "TegCirculator",
        ];

        using (Assert.EnterMultipleScope())
        {
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>().Where(proto => !proto.Abstract && !Pair.IsTestPrototype(proto)))
            {
                if (proto.Components.ContainsKey("AtmosPipeLayers")
                    || proto.Components.ContainsKey("PipeRestrictOverlap")
                    || others.Contains(proto.ID))
                    Assert.That(proto.Components.ContainsKey("StationSystemsMachine"), $"{proto.ID} is not marked as a machine.");
            }

            foreach (var id in others)
            {
                Assert.That(SProtoMan.HasIndex<EntityPrototype>(id), $"{id} does not exist.");
            }
        }
    }

    [Test]
    [Description("Wire panels, laboratory work, chemistry by hand, the kitchen and plants each use their own skill.")]
    public async Task OtherWork()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var thing = SpawnBody("Autolathe");
            var bread = SpawnBody("FoodBreadPlain");
            var light = SpawnBody("LightTube");
            var spoon = SpawnBody("Spoon");
            var centrifuge = SpawnBody("HandheldMixerPaperCentrifuge");
            var bible = SpawnBody("Bible");
            var node = SEntMan.GetNetEntity(thing);
            var victim = SpawnBody("MobHuman");
            Assert.That(SEntMan.HasComponent<ToolRefinableComponent>(bread) && SEntMan.HasComponent<ToolRefinableComponent>(light), Is.True);

            using (Assert.EnterMultipleScope())
            {
                AssertLevels(Wirecraft, 1.25f, 0.8f, 0.65f, () => Share(new WirePanelDoAfterEvent(), thing, tool: true), "wire panel");

                AssertLevels(LabWork, 1.25f, 0.85f, 0.7f, () => Share(new ScannerDoAfterEvent(), thing), "anomaly scan");
                AssertLevels(LabWork, 1.25f, 0.85f, 0.7f, () => Share(new XATInteractWithDoAfterEvent(node), thing), "artifact by hand");
                AssertLevels(LabWork, 1.25f, 0.85f, 0.7f, () => Share(new XATToolUseDoAfterEvent(node), thing, tool: true), "artifact with a tool");

                AssertLevels(Compounding, 1.25f, 0.85f, 0.7f, () => Share(new HandheldGrinderDoAfterEvent(), thing), "grinding by hand");
                AssertLevels(Compounding, 1.25f, 0.85f, 0.7f, () => Share(new ReactionMixDoAfterEvent(), spoon, spoon), "stirring");
                AssertLevels(Compounding, 1.25f, 0.85f, 0.7f, () => Share(new ReactionMixDoAfterEvent(), centrifuge, centrifuge), "hand centrifuge");
                AssertUntouched(() => Share(new ReactionMixDoAfterEvent(), spoon, bible), "blessing");

                AssertLevels(GalleyCraft, 1f, 0.85f, 0.7f, () => Share(new ToolRefineDoAfterEvent(), bread, tool: true), "slicing bread");
                AssertUntouched(() => Share(new ToolRefineDoAfterEvent(), light, tool: true), "breaking up a light tube");
                AssertUntouched(() => Share(new SpikeButcherDoAfterEvent(), victim), "butchering someone alive");
                MobStates.ChangeMobState(victim, MobState.Dead);
                AssertLevels(GalleyCraft, 1f, 0.85f, 0.7f, () => Share(new SpikeButcherDoAfterEvent(), victim), "butchering a body");

                AssertLevels(GreenThumb, 1f, 0.85f, 0.7f, () => Share(new BotanySwabDoAfterEvent(), thing), "plant swab");
                AssertLevels(GreenThumb, 1f, 0.85f, 0.7f, () => Share(new PlantAnalyzerDoAfterEvent(), thing), "plant scan");
            }
        });
    }

    [Test]
    [Description("Patient Care works on someone else only. An injection also needs a patient who is down, critical or on a medical bed, and moving liquid between containers never counts.")]
    public async Task Patients()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var patient = SpawnBody("MobHuman");
            var beaker = SpawnBody("Beaker");
            DoAfterEvent[] treatments =
            [
                new HealingDoAfterEvent(), new TourniquetDoAfterEvent(), new RemoveTourniquetDoAfterEvent(), new HealthAnalyzerDoAfterEvent(),
            ];

            using (Assert.EnterMultipleScope())
            {
                foreach (var treatment in treatments)
                {
                    AssertLevels(PatientCare, 1f, 0.85f, 0.7f, () => Share(treatment, patient), treatment.GetType().Name);
                    AssertUntouched(() => Share(treatment, _user), $"{treatment.GetType().Name} on yourself");
                }

                Assert.That(_standing.IsDown(patient), Is.False);
                AssertUntouched(() => Share(new InjectorDoAfterEvent(), patient), "injecting someone standing");
                AssertUntouched(() => Share(new InjectorDoAfterEvent(), beaker), "filling a beaker");

                _standing.Down(patient);
                Assert.That(_standing.IsDown(patient), Is.True);
                AssertLevels(PatientCare, 1f, 0.85f, 0.7f, () => Share(new InjectorDoAfterEvent(), patient), "injecting someone lying down");
                _standing.Stand(patient, force: true);
                AssertUntouched(() => Share(new InjectorDoAfterEvent(), patient), "injecting someone who stood up");

                _standing.Down(_user);
                AssertUntouched(() => Share(new InjectorDoAfterEvent(), _user), "injecting yourself while down");
                _standing.Stand(_user, force: true);

                MobStates.ChangeMobState(patient, MobState.Critical);
                AssertLevels(PatientCare, 1f, 0.85f, 0.7f, () => Share(new InjectorDoAfterEvent(), patient), "injecting someone critical");
            }
        });
    }

    [Test]
    [Description("Someone buckled to a medical bed, stasis bed or operating table is a patient even when they do not count as lying down. A chair does not make one.")]
    public async Task Beds()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                AssertBed("MedicalBed", 0.7f);
                AssertBed("StasisBed", 0.7f);
                AssertBed("OperatingTable", 0.7f);
                AssertBed("Chair", 1f);
            }
        });
        return;

        void AssertBed(string bed, float expected)
        {
            SetAll(CrewSkillLevel.Expert);
            var patient = SpawnBody("MobHuman");
            var strap = SpawnBody(bed);
            Assert.That(SEntMan.System<Content.Shared.Buckle.SharedBuckleSystem>().TryBuckle(patient, null, strap), Is.True, $"Could not buckle to {bed}.");
            Assert.That(SEntMan.GetComponent<BuckleComponent>(patient).BuckledTo, Is.EqualTo(strap));
            _standing.Stand(patient, force: true);
            Assert.That(_standing.IsDown(patient), Is.False);
            Assert.That(Share(new InjectorDoAfterEvent(), patient), Is.EqualTo(expected).Within(0.001f), bed);
            SDeleteNow(patient);
            SDeleteNow(strap);
        }
    }

    [Test]
    [Description("What is not on the list keeps its length at every level: cuffing, prying, stripping, resuscitation, break-ins, surgery steps and the start of a construction, with or without a tool.")]
    public async Task UnlistedWork()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var target = SpawnBody("MobHuman");
            _standing.Down(target);

            using (Assert.EnterMultipleScope())
            {
                AssertUntouched(() => Share(new AddCuffDoAfterEvent(), target), "cuffing");
                AssertUntouched(() => Share(new UnCuffDoAfterEvent(), target), "uncuffing");
                AssertUntouched(() => Share(new CPRDoAfterEvent(), target), "resuscitation");
                AssertUntouched(() => Share(new SurgeryDoAfterEvent("SurgeryOpenIncision", "SurgeryStepOpenIncisionScalpel", false), target), "the timed action of surgery");
                AssertUntouched(() => Share(new DoorPryDoAfterEvent(), target), "prying");
                AssertUntouched(() => Share(new ForceOpenLockDoAfterEvent(), target, tool: true), "breaking a lock");
                AssertUntouched(() => Share(new SharedCryoPodSystem.CryoPodPryFinished(), target, tool: true), "prying a cryo pod");
                AssertUntouched(() => Share(new WeldFinishedEvent(), target, tool: true), "welding shut");
                AssertUntouched(() => Share(new CableCuttingFinishedEvent(), target, tool: true), "cutting a cable");
                AssertUntouched(() => Share(new InitialConstructionDoAfterEvent(-1), target), "crafting an item or starting a structure");
            }
        });
    }

    [Test]
    [Description("Creatures and people without skills work at the normal speed, and the master switch brings that back for everyone.")]
    public async Task WithoutSkills()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var monkey = SpawnBody("MobMonkey");
            var human = SpawnBody("MobHuman");
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(monkey) || SEntMan.HasComponent<CrewSkillsComponent>(human), Is.False);

            foreach (var worker in new[] { monkey, human })
            {
                MakeHandsPlain(worker);
                Assert.That(Share(new RepairDoAfterEvent(), _user, user: worker, tool: true), Is.EqualTo(1f));
                Assert.That(Share(new HealingDoAfterEvent(), _user, user: worker), Is.EqualTo(1f));
                Assert.That(Share(new WirePanelDoAfterEvent(), _user, user: worker, tool: true), Is.EqualTo(1f));
            }

            SetAll(CrewSkillLevel.Expert);
            Assert.That(Share(new WirePanelDoAfterEvent(), human, tool: true), Is.EqualTo(0.65f).Within(0.001f));
        });

        await OverrideCVar(Side.Server, CrewSkillCVars.Enabled, false);
        await Server.WaitAssertion(() => Assert.That(Share(new WirePanelDoAfterEvent(), _user, tool: true), Is.EqualTo(1f)));
    }

    [Test]
    [Description("Skill multiplies with what a hand does to the length of an action, and each counts once.")]
    public async Task HandAndSkill()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var thing = SpawnBody("Emitter");
            var hand = _bodies.GetBodyChildrenOfType(_user, BodyPartType.Hand).First().Id;
            SEntMan.EnsureComponent<DoAfterDelayMultiplierComponent>(hand).Multiplier = 0.8f;

            SetAll(CrewSkillLevel.Familiar);
            Assert.That(Share(new RepairDoAfterEvent(), thing, tool: true), Is.EqualTo(0.8f).Within(0.001f));
            SetAll(CrewSkillLevel.Expert);
            Assert.That(Share(new RepairDoAfterEvent(), thing, tool: true), Is.EqualTo(0.8f * 0.75f).Within(0.001f));
        });
    }

    [Test]
    [Description("A player is told when a penalty makes work slower, and is not told about anything else.")]
    public async Task PenaltyIsExplained()
    {
        await MakeWorker();
        await Server.WaitAssertion(() =>
        {
            var pump = SpawnBody("GasPressurePump");
            var record = SEntMan.GetComponent<CrewSkillRecordComponent>(_mind);

            SetAll(CrewSkillLevel.Expert);
            Share(new WirePanelDoAfterEvent(), pump, tool: true);
            Assert.That(record.NextNotice, Is.Empty);

            SetAll(CrewSkillLevel.Unfamiliar);
            Share(new DoorPryDoAfterEvent(), pump);
            Share(new HealingDoAfterEvent(), pump);
            Assert.That(record.NextNotice, Is.Empty);

            Share(new WirePanelDoAfterEvent(), pump, tool: true);
            Assert.That(record.NextNotice.Keys.Select(skill => skill.Id), Is.EquivalentTo(new[] { Wirecraft }));
            Share(new RepairDoAfterEvent(), pump, tool: true);
            Assert.That(record.NextNotice.Keys.Select(skill => skill.Id), Is.EquivalentTo(new[] { Wirecraft, StationSystems }));
        });
    }

    [Test]
    [Description("Real construction: putting up a wall is faster, taking the girder apart is not.")]
    public async Task RealConstruction()
    {
        await MakeWorker();
        var girder = await SpawnHere("Girder", true);
        var steel = await Hold("SheetSteel10");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(steel, girder)), Is.EqualTo(0.75).Within(0.001));

        // A girder keeps the step someone began, so this needs a new one.
        await Server.WaitPost(() => SDeleteNow(girder));
        girder = await SpawnHere("Girder");
        var screwdriver = await Hold("Screwdriver");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(screwdriver, girder)), Is.EqualTo(1).Within(0.001));
    }

    [Test]
    [Description("Real construction: steps that wreck a finished thing or pry it off lead away from the start as well, and still get no bonus.")]
    public async Task WreckingIsNotBuilding()
    {
        await MakeWorker();
        var fence = await SpawnHere("FenceMetalStraight", true);
        var welder = await Hold("Welder");
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<Content.Shared.Item.ItemToggle.ItemToggleSystem>().TryActivate(welder, _user), Is.True));
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(welder, fence)), Is.EqualTo(1).Within(0.001));

        var conveyor = await SpawnHere("ConveyorBelt", true);
        var crowbar = await Hold("Crowbar");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(crowbar, conveyor)), Is.EqualTo(1).Within(0.001));
    }

    [Test]
    [Description("Real tools: a wrench on a machine, a screwdriver on a panel, a knife on bread.")]
    public async Task RealTools()
    {
        await MakeWorker();
        var emitter = await SpawnHere("Emitter");
        var wrench = await Hold("Wrench");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(wrench, emitter)), Is.EqualTo(0.75).Within(0.001), "anchoring");
        await Server.WaitPost(() => _transform.AnchorEntity(emitter));
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(wrench, emitter)), Is.EqualTo(1).Within(0.001), "unanchoring");
        await Server.WaitPost(() => SDeleteNow(emitter));

        var machine = await SpawnHere("AmeController", true);
        Assert.That(await RealShare(CrewSkillLevel.Unfamiliar, () => Use(wrench, machine)), Is.EqualTo(1.25).Within(0.001), "unanchoring an engine");
        await Server.WaitPost(() => SDeleteNow(machine));

        var lathe = await SpawnHere("Autolathe", true);
        var screwdriver = await Hold("Screwdriver");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(screwdriver, lathe)), Is.EqualTo(0.65).Within(0.001), "opening a panel");
        Assert.That(await RealShare(CrewSkillLevel.Unfamiliar, () => Use(screwdriver, lathe)), Is.EqualTo(1.25).Within(0.001), "opening a panel");

        var bread = await SpawnHere("FoodBreadPlain");
        var knife = await Hold("KitchenKnife");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(knife, bread)), Is.EqualTo(0.7).Within(0.001), "slicing");
    }

    [Test]
    [Description("Real treatment: a bandage and a filled syringe on someone else and on yourself, cuffing them and prying a door.")]
    public async Task RealPatient()
    {
        await MakeWorker();
        var patient = await SpawnHere("MobHuman");
        await Server.WaitPost(() =>
        {
            foreach (var body in new[] { patient, _user })
            {
                _damageable.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } }, true, targetPart: TargetBodyPart.All, canMiss: false);
            }
        });

        var pack = await Hold("Brutepack");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(pack, patient)), Is.EqualTo(0.7).Within(0.001), "bandaging someone");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(pack, _user)), Is.EqualTo(1).Within(0.001), "bandaging yourself");

        var syringe = await Hold("SyringeInaprovaline");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(syringe, patient)), Is.EqualTo(1).Within(0.001), "injecting someone standing");
        await Server.WaitPost(() => _standing.Down(patient));
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Use(syringe, patient)), Is.EqualTo(0.7).Within(0.001), "injecting someone lying down");

        var cuffs = await Hold("Handcuffs");
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => _cuffs.TryCuffing(_user, patient, cuffs)), Is.EqualTo(1).Within(0.001), "cuffing");

        var crowbar = await Hold("Crowbar");
        await RunSeconds(1.1f); // Prying tools have a short delay after they are picked up.
        // A crowbar opens a door without power at once. This one takes its time.
        await Server.WaitPost(() => SEntMan.GetComponent<PryingComponent>(crowbar).InstaPry = false);
        var door = await SpawnHere("AirlockGlass", true);
        Assert.That(await RealShare(CrewSkillLevel.Expert, () => Assert.That(_prying.TryPry(door, _user, out var id, crowbar) && id != null)), Is.EqualTo(1).Within(0.001), "prying");
    }

    [Test]
    [Description("The player's own client works out the same length as the server, for a bonus and for a penalty.")]
    public async Task ClientAgrees()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        _mind = await JoinAs(ServerSession!, "Visitor");
        await Look(true);
        await Server.WaitPost(() => _user = Body(_mind));
        await RunTicksSync(10);

        // What the hands of this species do, which both sides know from the prototype.
        var hands = 1f;
        await Server.WaitPost(() =>
        {
            SetAll(CrewSkillLevel.Familiar);
            hands = Share(new WirePanelDoAfterEvent(), _user, tool: true);
        });

        foreach (var (level, expected) in new[] { (CrewSkillLevel.Expert, 0.65f), (CrewSkillLevel.Unfamiliar, 1.25f) })
        {
            await Server.WaitAssertion(() =>
            {
                SetAll(level);
                Assert.That(Share(new WirePanelDoAfterEvent(), _user, tool: true), Is.EqualTo(expected * hands).Within(0.001f));
            });
            await RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                var user = CEntMan.GetEntity(SEntMan.GetNetEntity(_user));
                var ev = new SharedToolSystem.ToolDoAfterEvent(0f, new WirePanelDoAfterEvent(), CEntMan.GetNetEntity(user));
                var args = new DoAfterArgs(CEntMan, user, 100f, ev, user, user);
                var system = CEntMan.System<SharedDoAfterSystem>();
                Assert.That(system.TryStartDoAfter(args, out var id), Is.True);
                system.Cancel(id);
                Assert.That(args.Delay.TotalSeconds, Is.EqualTo(expected * hands * 100).Within(0.1), $"The client disagrees at {level}.");
            });
            await RunTicksSync(10);
        }
    }
}
