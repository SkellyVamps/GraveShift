// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Radio.Ui;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Interaction;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SurveillanceCamera.Components;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using InputSystem = Robust.Client.GameObjects.InputSystem;
using ClientActionsSystem = Content.Client.Actions.ActionsSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The station AI and its cyborgs: the AI talks on their channel, and they hear it.
/// </summary>
[TestOf(typeof(VoiceChatSystem))]
public sealed class VoiceSiliconTest : VoiceRadioDeviceGameTest
{
    private const string Borg = "BorgChassisGeneric";
    private const string OneUserIntercom = "VoiceTestOneUserIntercom";

    [TestPrototypes]
    private const string Prototypes = $"""
        - type: entity
          id: {OneUserIntercom}
          parent: {Intercom}
          components:
          - type: ActivatableUI
            singleUser: true
        """;

    [SidedDependency(Side.Client)] private ClientActionsSystem _clientActions = default!;
    [SidedDependency(Side.Client)] private VoiceChannelsMenuSystem _menu = default!;
    [SidedDependency(Side.Client)] private IInputManager _input = default!;
    [SidedDependency(Side.Client)] private IGameTiming _timing = default!;
    [SidedDependency(Side.Client)] private InputSystem _inputSystem = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _interface = default!;
    [SidedDependency(Side.Server)] private IPrototypeManager _prototypes = default!;
    [SidedDependency(Side.Server)] private SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private SharedStationAiSystem _stationAi = default!;

    [Test]
    public async Task TheAiTalksToCyborgsAndNotToPeopleByItsCamera()
    {
        await BuildCorridor();
        var (ai, brain) = await AddAi();
        var (borg, borgBody) = await AddPlayer(Far, prototype: Borg);
        var (beside, _) = await AddPlayer(1f);
        var camera = await Place("SurveillanceCameraConstructed", 0, 1);
        var (ghost, _) = await AddPlayer(1f, prototype: Ghost);
        await RunRefresh();
        await Server.WaitAssertion(() =>
        {
            Assert.That(_stationAi.TryGetCore(brain, out var core), Is.True);
            Assert.That(core.Comp?.RemoteEntity, Is.Not.Null, "The AI needs its eye for this test.");
            Assert.That(SEntMan.GetComponent<SurveillanceCameraComponent>(camera).Active, Is.True, "The camera has to work.");
        });

        Assert.That(await SentOn(ai), Is.EqualTo(VoiceChannels.Silicon));
        Assert.That(await Routes(ai, beside), Is.Empty, "Someone beside the camera and the core.");
        Assert.That(await Routes(ai, borg), Is.EqualTo(new[] { VoiceRoute.Radio }));
        Assert.That(await Routes(ai, ghost), Is.EqualTo(new[] { VoiceRoute.Radio }));

        // A cyborg still talks to those around it, and answers over the radio.
        Assert.That(await Routes(borg, ai), Is.Empty);
        await AlwaysOn(borg, VoiceChannels.Silicon);
        Assert.That(await Routes(borg, ai), Is.EqualTo(new[] { VoiceRoute.Radio }), "The AI has it in neither slot.");

        await Pick(borg, VoiceRadioSlot.Secondary, null);
        await RunRefresh();
        await AssertTuning(borgBody, Common, false, null, "after clearing");
        Assert.That(await Routes(ai, borg), Is.Empty, "The cyborg turned the channel off.");
    }

    [Test]
    public async Task AnotherChannelTakesThePlaceOfTheAisOwn()
    {
        var (ai, brain) = await AddAi();
        await AssertTuning(brain, Common, false, null, "at the start");
        await AlwaysOn(ai, "Security");
        Assert.That(await SentOn(ai), Is.EqualTo("Security"));
        await AlwaysOn(ai, null);
        Assert.That(await SentOn(ai), Is.EqualTo(VoiceChannels.Silicon));
    }

    [TestCase(Borg, Common)]
    [TestCase("BorgChassisSyndicateAssault", "Syndicate")]
    [TestCase("XenoborgEngi", "Xenoborg")]
    public async Task ACyborgStartsWithItsOwnChannelAndTheAis(string prototype, string primary)
    {
        var (session, body) = await AddPlayer(0f, prototype: prototype);
        await RunRefresh();
        await AssertTuning(body, primary, false, VoiceChannels.Silicon, "at the start");

        await Pick(session, VoiceRadioSlot.Secondary, primary);
        await RunRefresh();
        await AssertTuning(body, primary, false, primary, "after picking");
    }

    [Test]
    public async Task EveryCyborgHasTheChannel()
    {
        await Server.WaitAssertion(() =>
        {
            var seen = 0;
            Assert.Multiple(() =>
            {
                foreach (var prototype in _prototypes.EnumeratePrototypes<EntityPrototype>())
                {
                    // The core of the mothership is not a cyborg, although it is built like one.
                    if (prototype.Abstract ||
                        !prototype.TryGetComponent<BorgChassisComponent>(out _, SEntMan.ComponentFactory) ||
                        prototype.ID.StartsWith("MothershipCore"))
                    {
                        continue;
                    }

                    seen++;
                    Assert.That(prototype.TryGetComponent<IntrinsicRadioTransmitterComponent>(out var transmitter, SEntMan.ComponentFactory) &&
                                transmitter.Channels.Contains(VoiceChannels.Silicon), Is.True, $"{prototype.ID} cannot talk on it.");
                    Assert.That(prototype.TryGetComponent<ActiveRadioComponent>(out var radio, SEntMan.ComponentFactory) &&
                                radio.Channels.Contains(VoiceChannels.Silicon), Is.True, $"{prototype.ID} cannot hear it.");
                }
            });
            Assert.That(seen, Is.GreaterThan(10));
        });
    }

    [Test]
    public async Task CyborgsAndTheAiHaveAButtonForThePanel()
    {
        var person = await EmbodyClient(0f);
        await Wear(person, Headset);
        await AssertButton(false, "a person");

        await Server.WaitAssertion(() =>
            Assert.That(Players.SetAttachedEntity(ServerSession!, SpawnBody(Borg, 3f), true), Is.True));
        await RunRefresh();
        await AssertButton(true, "a cyborg");
        await AssertChatButton("Local", "a cyborg");
        await Press();
        await Client.WaitAssertion(() => Assert.That(_menu.WindowOpen, Is.True));
        await Press();
        await Client.WaitAssertion(() => Assert.That(_menu.WindowOpen, Is.False));

        await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(ServerSession!, person, true), Is.True));
        await RunRefresh();
        await AssertButton(false, "a person again");

        var brain = await AddCore();
        await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(ServerSession!, brain, true), Is.True));
        await RunRefresh();
        await AssertButton(true, "the station AI");
        await AssertChatButton("Binary", "the station AI");

        // The button beside the chat box names the channel that is always on, or where you talk without one.
        async Task AssertChatButton(string text, string who)
        {
            await Client.WaitAssertion(() =>
            {
                var button = new VoiceRadioButton();
                button.UpdateState();
                Assert.That(button.Visible, Is.True, who);
                Assert.That(button.Text, Is.EqualTo(text), who);
                button.Popup.Orphan();
            });
        }

        async Task Press()
        {
            await Client.WaitAssertion(() => _clientActions.TriggerAction(_clientActions.GetAction(_menu.Action!.Value)!.Value));
            await RunTicksSync(5);
        }

        async Task AssertButton(bool shown, string who)
        {
            await Client.WaitAssertion(() =>
            {
                var buttons = _clientActions.GetActions(Client.AttachedEntity!.Value)
                    .Count(action => CEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == VoiceChannelsMenuSystem.ActionPrototype.Id);
                Assert.That(buttons, Is.EqualTo(shown ? 1 : 0), who);
            });
        }
    }

    /// <summary>
    /// With only one user at a time, the window flashed open and closed again while someone else had it open.
    /// </summary>
    [Test]
    public async Task AnIntercomWindowStaysOpenForTheAi()
    {
        await BuildCorridor();
        var brain = await AddCore();
        var intercom = await AddIntercom(3, SecurityChannel);
        await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(ServerSession!, brain, true), Is.True));
        await RunRefresh();

        // Someone at the intercom has it open already.
        var (_, person) = await AddPlayer(3.5f, 0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_interaction.InteractionActivate(person, intercom), Is.True);
            Assert.That(Ui.IsUiOpen(intercom, IntercomUiKey.Key, person), Is.True);
        });
        await RunTicksSync(5);

        await ClickOn(intercom, BoundKeyState.Down);
        await ClickOn(intercom, BoundKeyState.Up);
        var seen = new List<int>();
        for (var i = 0; i < 40; i++)
        {
            await RunTicksSync(1);
            await Client.WaitPost(() => seen.Add(_interface.WindowRoot.Children.OfType<IntercomMenu>().Count()));
        }

        Assert.That(seen[^1], Is.EqualTo(1), $"Windows: {string.Join(' ', seen)}");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Ui.IsUiOpen(intercom, IntercomUiKey.Key, brain), Is.True);
            Assert.That(Ui.IsUiOpen(intercom, IntercomUiKey.Key, person), Is.True);
        });
    }

    /// <summary>
    /// A machine for one person only says that it is in use, without showing its window for a moment.
    /// </summary>
    [Test]
    public async Task AMachineInUseDoesNotFlash()
    {
        await BuildCorridor();
        var brain = await AddCore();
        var intercom = await Place(OneUserIntercom, 3, 0);
        await SetPower(intercom, true);
        await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(ServerSession!, brain, true), Is.True));
        await RunRefresh();
        var (_, person) = await AddPlayer(3.5f, 0.5f);
        await Server.WaitAssertion(() => Assert.That(_interaction.InteractionActivate(person, intercom), Is.True));
        await RunTicksSync(5);

        await ClickOn(intercom, BoundKeyState.Down);
        for (var i = 0; i < 10; i++)
        {
            await Client.WaitAssertion(() => Assert.That(_interface.WindowRoot.Children.OfType<IntercomMenu>(), Is.Empty, $"After {i} ticks."));
            await RunTicksSync(1);
        }

        await ClickOn(intercom, BoundKeyState.Up);
        await Server.WaitAssertion(() => Assert.That(Ui.IsUiOpen(intercom, IntercomUiKey.Key, brain), Is.False));
    }

    private async Task ClickOn(EntityUid target, BoundKeyState state)
    {
        await Client.WaitPost(() =>
        {
            var uid = ToClientUid(target);
            var use = _input.NetworkBindMap.KeyFunctionID(EngineKeyFunctions.Use);
            var message = new ClientFullInputCmdMessage(_timing.CurTick, _timing.TickFraction, use)
            {
                State = state,
                Coordinates = CEntMan.GetComponent<TransformComponent>(uid).Coordinates,
                Uid = uid,
            };
            _inputSystem.HandleInputCommand(Client.Session, EngineKeyFunctions.Use, message);
        });
        await RunTicksSync(1);
    }

    private async Task<(ICommonSession Session, EntityUid Brain)> AddAi()
    {
        var core = await Place("PlayerStationAiEmpty", 0, 0);
        var (session, brain) = await AddPlayer(0.5f, 0.5f, "StationAiBrain");
        await Insert(core, brain);
        return (session, brain);
    }

    private async Task<EntityUid> AddCore()
    {
        var core = await Place("PlayerStationAiEmpty", 0, 0);
        var brain = EntityUid.Invalid;
        await Server.WaitPost(() => brain = SpawnBody("StationAiBrain", 0.5f, 0.5f));
        await Insert(core, brain);
        return brain;
    }

    private async Task Insert(EntityUid core, EntityUid brain)
    {
        await Server.WaitAssertion(() =>
            Assert.That(_containers.Insert(brain, _containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True));
        await RunRefresh();
    }
}
