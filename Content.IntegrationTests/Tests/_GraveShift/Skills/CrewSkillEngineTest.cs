// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Ame.Components;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// The warning at the controls of an engine: someone Unfamiliar with Station Systems presses twice.
/// </summary>
[TestOf(typeof(CrewSkillEngineControlsComponent))]
public sealed class CrewSkillEngineTest : CrewSkillGameTest
{
    private const string Engine = "AmeController";

    [SidedDependency(Side.Server)] private SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _ui = default!;
    [SidedDependency(Side.Server)] private SharedVerbSystem _verbs = default!;
    [SidedDependency(Side.Server)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private SharedUserInterfaceSystem _clientUi = default!;
    [SidedDependency(Side.Client)] private IInputManager _inputs = default!;
    [SidedDependency(Side.Client)] private InputSystem _inputSystem = default!;

    private EntityUid _mind;
    private EntityUid _user;

    /// <summary>
    /// The test client as someone Unfamiliar with engines, in a round where penalties apply.
    /// </summary>
    private async Task MakeNovice()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        _mind = await JoinAs(ServerSession!, "Visitor");
        await Look(true);
        await Server.WaitAssertion(() =>
        {
            _user = Body(_mind);
            SetLevel(CrewSkillLevel.Unfamiliar);
            Assert.That(Skills.HasPenalty(_user, StationSystems), Is.True, "The penalty does not apply.");
        });
    }

    private void SetLevel(CrewSkillLevel level)
    {
        Skills.AdminSetLevel(_mind, StationSystems, level, "test");
    }

    private async Task<EntityUid> SpawnEngine()
    {
        var engine = EntityUid.Invalid;
        await Server.WaitPost(() => engine = SpawnBody(Engine));
        await RunTicksSync(10);
        return engine;
    }

    private bool IsOpen(EntityUid engine)
    {
        return _ui.IsUiOpen(engine, AmeControllerUiKey.Key, _user);
    }

    private NetEntity Warned()
    {
        return SEntMan.GetComponent<CrewSkillsComponent>(_user).WarnedEngine;
    }

    /// <summary>
    /// Uses the engine as the server sees it, without a client. Must run on the server thread.
    /// </summary>
    private void Use(EntityUid engine)
    {
        _interaction.InteractionActivate(_user, engine, checkUseDelay: false);
    }

    /// <summary>
    /// Has the client press the key for using something in the world.
    /// </summary>
    private async Task Press(EntityUid engine)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await Client.WaitPost(() =>
            {
                var target = CEntMan.GetEntity(SEntMan.GetNetEntity(engine));
                var key = ContentKeyFunctions.ActivateItemInWorld;
                var message = new ClientFullInputCmdMessage(CGameTiming.CurTick, CGameTiming.TickFraction, _inputs.NetworkBindMap.KeyFunctionID(key))
                {
                    State = state,
                    Coordinates = CEntMan.GetComponent<TransformComponent>(target).Coordinates,
                    Uid = target,
                };
                _inputSystem.HandleInputCommand(Client.Session, key, message);
            });
            await RunTicksSync(1);
        }

        // Long enough for the client to hear back and to have predicted the press again several times.
        await RunTicksSync(5);
    }

    private async Task AssertWindow(EntityUid engine, bool open, string what)
    {
        await Server.WaitAssertion(() => Assert.That(IsOpen(engine), Is.EqualTo(open), $"{what}, on the server"));
        await Client.WaitAssertion(() =>
        {
            var target = CEntMan.GetEntity(SEntMan.GetNetEntity(engine));
            Assert.That(_clientUi.IsUiOpen(target, AmeControllerUiKey.Key), Is.EqualTo(open), $"{what}, on the client");
        });
    }

    [Test]
    [Description("On a connected client the first press leaves the window shut, a double click does too, and a press after that opens it. The warning lasts ten seconds.")]
    public async Task PressTwice()
    {
        await MakeNovice();
        var engine = await SpawnEngine();

        await Press(engine);
        await AssertWindow(engine, false, "the first press");
        await Server.WaitAssertion(() => Assert.That(Warned(), Is.EqualTo(SEntMan.GetNetEntity(engine)), "No warning. The press did not arrive."));
        await Client.WaitAssertion(() =>
        {
            var numbers = CEntMan.GetComponent<CrewSkillsComponent>(Client.AttachedEntity!.Value);
            Assert.That(numbers.WarnedEngine, Is.EqualTo(SEntMan.GetNetEntity(engine)), "The client does not know about the warning.");
        });

        await Press(engine);
        await AssertWindow(engine, false, "a double click");

        await RunSeconds(1);
        await Press(engine);
        await AssertWindow(engine, true, "the second press");

        // Pressing again closes the window, as always.
        await Press(engine);
        await AssertWindow(engine, false, "closing");

        await RunSeconds(11);
        await Press(engine);
        await AssertWindow(engine, false, "a press after the warning is forgotten");
        await RunSeconds(1);
        await Press(engine);
        await AssertWindow(engine, true, "a press after the new warning");

        await Server.WaitPost(() => SDeleteNow(engine));
        await RunTicksSync(5);
    }

    [Test]
    [Description("One press is enough for anyone Familiar, and when the penalty is off.")]
    public async Task OnePressWithoutPenalty()
    {
        await MakeNovice();
        await Server.WaitPost(() => SetLevel(CrewSkillLevel.Familiar));
        var engine = await SpawnEngine();

        await Press(engine);
        await AssertWindow(engine, true, "Familiar");
        await Press(engine);
        await AssertWindow(engine, false, "closing");

        await Server.WaitPost(() => SetLevel(CrewSkillLevel.Unfamiliar));
        await OverrideCVar(Side.Server, CrewSkillCVars.Penalties, false);
        await RunTicksSync(10);
        await Press(engine);
        await AssertWindow(engine, true, "penalties switched off");
        await Server.WaitAssertion(() => Assert.That(Warned(), Is.EqualTo(NetEntity.Invalid), "Warned without a penalty."));

        await Server.WaitPost(() => SDeleteNow(engine));
        await RunTicksSync(5);
    }

    [Test]
    [Description("A warning at one engine does not open another.")]
    public async Task EachEngineWarns()
    {
        await MakeNovice();
        var first = await SpawnEngine();
        var second = await SpawnEngine();

        await Server.WaitAssertion(() =>
        {
            Use(first);
            Assert.That(IsOpen(first), Is.False);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Use(second);
            Assert.That(IsOpen(second), Is.False, "The warning of one engine opened another.");
            Assert.That(Warned(), Is.EqualTo(SEntMan.GetNetEntity(second)));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Use(second);
            Assert.That(IsOpen(second), Is.True);
            SDeleteNow(first);
            SDeleteNow(second);
        });
        await RunTicksSync(5);
    }

    [Test]
    [Description("The right-click menu lists the controls and gives no warning by looking. Choosing the entry does.")]
    public async Task MenuIsSilent()
    {
        await MakeNovice();
        var engine = await SpawnEngine();

        await Server.WaitAssertion(() =>
        {
            var text = _loc.GetString("ui-verb-toggle-open");
            var verb = _verbs.GetLocalVerbs(engine, _user, typeof(ActivationVerb)).Single(entry => entry.Text == text);
            Assert.That(Warned(), Is.EqualTo(NetEntity.Invalid), "Opening the menu warned.");

            verb.Act!.Invoke();
            Assert.That(IsOpen(engine), Is.False);
            Assert.That(Warned(), Is.EqualTo(SEntMan.GetNetEntity(engine)));
        });

        await Server.WaitPost(() => SDeleteNow(engine));
        await RunTicksSync(5);
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The antimatter engine and the particle accelerator are the engine controls.")]
    public void MarkedControls()
    {
        var marked = SProtoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(proto => proto.TryComp<CrewSkillEngineControlsComponent>(out _, SEntMan.ComponentFactory))
            .Select(proto => proto.ID);

        Assert.That(marked, Is.EquivalentTo(new[] { Engine, "AmeControllerUnanchored", "ParticleAcceleratorControlBox" }));
    }
}
