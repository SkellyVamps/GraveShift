// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Polymorph.Systems;
using Content.Shared.Anomaly;
using Content.Shared.Bed.Sleep;
using Content.Shared.DoAfter;
using Content.Shared.Mobs;
using Content.Shared.Polymorph.Components;
using Content.Shared.Stealth.Components;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using ClientSkillsSystem = Content.Goobstation.Client._GraveShift.Skills.CrewSkillsSystem;
using CrewSkillsControl = Content.Goobstation.Client._GraveShift.Skills.CrewSkillsControl;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// Working right next to a trained colleague: which penalties it lifts, who counts as such a colleague, and that hidden
/// training does not.
/// </summary>
[TestOf(typeof(CrewSkillsSystem))]
public sealed class CrewSkillApprenticeTest : CrewSkillGameTest
{
    private const string HandMixTime = "HandMixTime";
    private static readonly string[] HelpedWork = ["SystemsTime", HandMixTime, "LabTime"];

    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private SharedDoAfterSystem _doAfter = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;

    [SidedDependency(Side.Server)] private ChameleonProjectorSystem _projectors = default!;

    private Entity<MapGridComponent> _grid;

    /// <summary>
    /// An empty floor of its own, in a round where every penalty applies.
    /// </summary>
    private async Task MakeFloor()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        await Look(true);

        var map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            _grid = map.Grid;
            var maps = SEntMan.System<SharedMapSystem>();
            var tile = maps.GetTileRef(_grid.Owner, _grid.Comp, Vector2i.Zero).Tile;
            for (var x = 0; x < 6; x++)
            {
                for (var y = 0; y < 6; y++)
                {
                    maps.SetTile(_grid.Owner, _grid.Comp, new Vector2i(x, y), tile);
                }
            }
        });
    }

    /// <summary>
    /// Puts someone in the middle of a tile. Must run on the server thread.
    /// </summary>
    private void Put(EntityUid body, int x, int y)
    {
        _transform.SetCoordinates(body, new EntityCoordinates(_grid.Owner, x + 0.5f, y + 0.5f));
    }

    private async Task<(EntityUid Mind, EntityUid Body)> PersonAt(string job, int x, int y, bool traitor = false)
    {
        var person = await Person(job, traitor);
        await Server.WaitPost(() => Put(person.Body, x, y));
        return person;
    }

    /// <summary>
    /// Has the server look who works beside whom. Must run on the server thread.
    /// </summary>
    private void AssertHelped(EntityUid worker, bool helped, string what)
    {
        Skills.CheckApprentices();
        var numbers = SEntMan.GetComponent<CrewSkillsComponent>(worker);
        Assert.That(numbers.Penalties.GetValueOrDefault(Compounding), Is.EqualTo(CrewSkillPenalty.Applies), $"{what}: there is no penalty, so this proves nothing.");
        Assert.That(numbers.Helped.Contains(Compounding), Is.EqualTo(helped), what);
        Assert.That(Skills.GetFactor(worker, HandMixTime), Is.EqualTo(helped ? 1f : 1.25f).Within(0.0001f), what);
    }

    [Test]
    [Description("A colleague trained in everything on a tile next to the worker lifts the penalty from the agreed timed work. Guns, flying, hacking, the engine warning and the waste of pills stay as they are.")]
    public async Task LiftsOnlyTheAgreedPenalties()
    {
        await MakeFloor();
        var (_, worker) = await PersonAt(Passenger, 2, 2);
        var (colleagueMind, colleague) = await PersonAt(Passenger, 5, 5);

        await Server.WaitAssertion(() =>
        {
            foreach (var skill in SProtoMan.EnumeratePrototypes<CrewSkillPrototype>())
            {
                Skills.AdminSetLevel(colleagueMind, skill.ID, CrewSkillLevel.Skilled, "Test");
            }

            AssertHelped(worker, false, "Far away");
            var alone = Numbers();
            var time = Length();

            Put(colleague, 3, 2);
            AssertHelped(worker, true, "Side by side");
            var together = Numbers();

            using (Assert.EnterMultipleScope())
            {
                foreach (var (effect, number) in alone)
                {
                    var expected = HelpedWork.Contains(effect) ? 1f : number;
                    Assert.That(together[effect], Is.EqualTo(expected).Within(0.0001f), effect);
                }

                Assert.That(alone["LabTime"], Is.EqualTo(1.25f).Within(0.0001f));
                Assert.That(together["GunSpread"], Is.EqualTo(1.3f).Within(0.0001f));
                Assert.That(together["EngineWarning"], Is.EqualTo(1f));
                Assert.That(together["PillWaste"], Is.EqualTo(0.1f).Within(0.0001f));
                Assert.That(time / Length(), Is.EqualTo(1.25).Within(0.001), "A real action does not follow.");
            }

            // The colleague has the bonus of the level and nothing on top.
            Assert.That(Skills.GetFactor(colleague, HandMixTime), Is.EqualTo(0.85f).Within(0.0001f));
        });

        return;

        Dictionary<string, float> Numbers()
        {
            return SProtoMan.EnumeratePrototypes<CrewSkillEffectPrototype>()
                .ToDictionary(effect => effect.ID, effect => Skills.GetFactor(worker, effect.ID));
        }

        double Length()
        {
            var args = new DoAfterArgs(SEntMan, worker, 100f, new ScannerDoAfterEvent(), worker, worker) { DistanceThreshold = null };
            Assert.That(_doAfter.TryStartDoAfter(args, out var id), Is.True);
            _doAfter.Cancel(id);
            return args.Delay.TotalSeconds;
        }
    }

    [Test]
    [Description("The same tile and the eight around it count, two tiles away does not. The penalty is back when the colleague leaves.")]
    public async Task OnlyRightNextToEachOther()
    {
        await MakeFloor();
        var (_, worker) = await PersonAt(Passenger, 2, 2);
        var (_, colleague) = await PersonAt(Chemist, 2, 2);

        await Server.WaitAssertion(() =>
        {
            for (var x = 0; x < 5; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    Put(colleague, x, y);
                    AssertHelped(worker, Math.Abs(x - 2) <= 1 && Math.Abs(y - 2) <= 1, $"Colleague at {x}, {y}, worker at 2, 2");
                }
            }
        });
    }

    [Test]
    [Description("The colleague must be conscious, in the open and in their own body. A cyborg body does not count.")]
    public async Task ColleagueMustBeThere()
    {
        await MakeFloor();
        var (_, worker) = await PersonAt(Passenger, 2, 2);
        var (mind, colleague) = await PersonAt(Chemist, 3, 2);

        await Server.WaitAssertion(() =>
        {
            AssertWithout("Asleep",
                () => SEntMan.EnsureComponent<SleepingComponent>(colleague),
                () => SEntMan.RemoveComponent<SleepingComponent>(colleague));

            AssertWithout("Critical",
                () => MobStates.ChangeMobState(colleague, MobState.Critical),
                () => MobStates.ChangeMobState(colleague, MobState.Alive));

            AssertWithout("Dead",
                () => MobStates.ChangeMobState(colleague, MobState.Dead),
                () => MobStates.ChangeMobState(colleague, MobState.Alive));

            var visited = SpawnBody(Human);
            AssertWithout("Visiting another body",
                () => Minds.Visit(mind, visited),
                () => Minds.UnVisit(mind));

            var box = SSpawnAtPosition(null, new EntityCoordinates(_grid.Owner, 3.5f, 2.5f));
            var container = _containers.EnsureContainer<Container>(box, "crew-skill-test");
            AssertWithout("Inside something",
                () => Assert.That(_containers.Insert(colleague, container), Is.True),
                () =>
                {
                    Assert.That(_containers.Remove(colleague, container), Is.True);
                    Put(colleague, 3, 2);
                });

            AssertHelped(worker, true, "Before the cyborg body");
            var borg = SpawnBody("PlayerBorgBattery");
            Put(borg, 3, 2);
            Minds.TransferTo(mind, borg);
            AssertHelped(worker, false, "In a cyborg body");
        });

        return;

        void AssertWithout(string state, Action begin, Action end)
        {
            AssertHelped(worker, true, $"Before: {state}");
            begin();
            AssertHelped(worker, false, state);
            end();
            AssertHelped(worker, true, $"After: {state}");
        }
    }

    [Test]
    [Description("The bonus gives nobody in hiding away: not behind a chameleon projector, not under a cloak and not as an animal.")]
    public async Task HiddenColleaguesStayHidden()
    {
        await MakeFloor();
        var (_, worker) = await PersonAt(Passenger, 2, 2);
        var (mind, colleague) = await PersonAt(Chemist, 3, 2);

        await Server.WaitAssertion(() =>
        {
            AssertHelped(worker, true, "Before the disguise");
            var projector = SpawnBody("ChameleonProjector");
            _projectors.Disguise((projector, SEntMan.GetComponent<ChameleonProjectorComponent>(projector)), colleague, SpawnBody("Crowbar"));
            Assert.That(SEntMan.HasComponent<ChameleonDisguisedComponent>(colleague), Is.True);
            AssertHelped(worker, false, "Disguised as an item");
            Assert.That(_projectors.TryReveal(colleague), Is.True);
            AssertHelped(worker, true, "Revealed");

            SEntMan.EnsureComponent<StealthComponent>(colleague);
            Assert.That(SEntMan.HasComponent<InStealthComponent>(colleague), Is.True);
            AssertHelped(worker, false, "Cloaked");
            SEntMan.RemoveComponent<StealthComponent>(colleague);
        });
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            AssertHelped(worker, true, "Without the cloak");
            var animal = SpawnBody("MobMonkey");
            Put(animal, 3, 2);
            Minds.TransferTo(mind, animal);
            AssertHelped(worker, false, "As a monkey");
        });
    }

    [Test]
    [Description("Hidden training of a chosen antagonist gives nobody away, and a level borrowed from a job helps nobody. What an antagonist visibly knows does help.")]
    public async Task OnlyVisibleTrainingHelps()
    {
        await MakeFloor();
        var (_, worker) = await PersonAt(Passenger, 2, 2);
        var (traitorMind, traitor) = await PersonAt(Passenger, 3, 2, true);
        var (movedMind, _) = await PersonAt(Janitor, 1, 2);
        Assert.That(await Effective(traitorMind, Compounding), Is.EqualTo(CrewSkillLevel.Skilled), "No antagonist, so this proves nothing.");

        await Server.WaitAssertion(() =>
        {
            MoveJob(movedMind, Janitor, Chemist);
            Assert.That(Skills.GetVisibleLevel(movedMind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar));
            AssertHelped(worker, false, "Hidden training and a borrowed level");

            // An antagonist has no penalty to lift, so nothing changes for them either.
            Assert.That(SEntMan.GetComponent<CrewSkillsComponent>(traitor).Helped, Is.Empty);

            Skills.AdminSetLevel(traitorMind, Compounding, CrewSkillLevel.Skilled, "Test");
            AssertHelped(worker, true, "Visible training");
        });
    }

    [Test]
    [Description("Without a penalty there is nothing to lift: on a quiet round, and for someone who has learned the basics.")]
    public async Task NothingToLift()
    {
        await MakeFloor();
        var (mind, worker) = await PersonAt(Passenger, 2, 2);
        await PersonAt(Chemist, 3, 2);
        await Server.WaitAssertion(() => AssertHelped(worker, true, "Side by side"));

        await OverrideCVar(Side.Server, CrewSkillCVars.SmallCrew, 15);
        await Server.WaitAssertion(() =>
        {
            Skills.CheckApprentices();
            var numbers = SEntMan.GetComponent<CrewSkillsComponent>(worker);
            Assert.That(numbers.Penalties[Compounding], Is.EqualTo(CrewSkillPenalty.QuietRound));
            Assert.That(numbers.Helped, Is.Empty);
        });

        await IgnoreSmallCrew();
        await Server.WaitAssertion(() =>
        {
            AssertHelped(worker, true, "After the quiet round");
            Skills.AdminSetLevel(mind, Compounding, CrewSkillLevel.Familiar, "Test");
            Assert.That(NumbersOf(mind)!.Helped, Is.Empty);
            Assert.That(Skills.GetFactor(worker, HandMixTime), Is.EqualTo(1f));
        });
    }

    [Test]
    [Description("The server looks by itself about once a second, the client gets the same number, and the window says that someone helps but not who.")]
    public async Task WindowAndClient()
    {
        await MakeFloor();
        var mind = await JoinAs(ServerSession!, Passenger);
        await Server.WaitPost(() =>
        {
            var body = SpawnBody(Human);
            Minds.TransferTo(mind, body);
            Put(body, 2, 2);
        });
        var (_, colleague) = await PersonAt(Chemist, 3, 2);
        await RunSeconds(2);

        CrewSkillsControl control = null!;
        await AssertClient(1f, () =>
        {
            control = CEntMan.System<Content.Client.CharacterInfo.CharacterInfoSystem>()
                .GetCharacterInfoControls(Client.AttachedEntity!.Value)
                .OfType<CrewSkillsControl>()
                .Single();
            Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.AddChild(control);
            Assert.That(control.Lines, Has.Exactly(1).EqualTo(Helped()));
            Assert.That(Helped(), Does.Not.Contain("crew-skills"), "A text is missing.");
        });

        await Server.WaitPost(() => Put(colleague, 5, 5));
        await RunSeconds(2);
        await AssertClient(1.25f, () =>
        {
            Assert.That(control.Lines, Has.None.EqualTo(Helped()), "The open window did not follow.");
            control.Orphan();
        });

        return;

        string Helped() => Client.ResolveDependency<ILocalizationManager>().GetString("crew-skills-window-helped");

        async Task AssertClient(float expected, Action check)
        {
            Assert.That(await Factor(mind, HandMixTime), Is.EqualTo(expected).Within(0.0001f), "On the server");
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.System<ClientSkillsSystem>().GetFactor(Client.AttachedEntity, HandMixTime),
                    Is.EqualTo(expected).Within(0.0001f), "On the client");
                check();
            });
        }
    }
}
