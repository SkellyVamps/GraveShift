// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Client.VoiceChat.UI;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.VoiceMask;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using ClientActionsSystem = Content.Client.Actions.ActionsSystem;
using ClientDisguiseSystem = Content.Goobstation.Client._GraveShift.VoiceChat.VoiceDisguiseSystem;
using ClientVoiceSystem = Content.Goobstation.Client.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The voice disguiser on the player's own screen, and what admins see on theirs.
/// </summary>
[TestOf(typeof(ClientDisguiseSystem))]
public sealed class VoiceDisguiseClientTest : VoiceDisguiseGameTest
{
    [SidedDependency(Side.Client)] private ClientActionsSystem _clientActions = default!;
    [SidedDependency(Side.Client)] private ClientDisguiseSystem _clientDisguise = default!;
    [SidedDependency(Side.Client)] private ClientVoiceSystem _clientVoice = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private IStateManager _states = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private VoiceChannelsMenuSystem _menu = default!;
    [SidedDependency(Side.Server)] private SharedActionsSystem _serverActions = default!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _serverUi = default!;

    [TearDown]
    public async Task ClosePanel()
    {
        await Client.WaitPost(() => _menu.CloseWindow());
        await RunTicksSync(5);
    }

    [Test]
    public async Task TheButtonComesAndGoesWithTheDisguiser()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        await AssertButton(false, false, "an ordinary headset");

        await Wear(body, Syndicate);
        await AssertButton(true, false, "a disguiser");

        await PressButton();
        await AssertSwitch(body, true);
        await AssertButton(true, true, "switched on");

        await TakeOff(body);
        await AssertButton(false, false, "without the headset");

        await Wear(body, Syndicate);
        await AssertButton(true, true, "with the headset again");

        // The key does the same as the button.
        await Task.Delay(1100);
        await Client.WaitPost(() => _clientDisguise.Toggle());
        await RunTicksSync(10);
        await AssertSwitch(body, false);
        await AssertButton(true, false, "switched off");
    }

    [Test]
    public async Task TwoQuickPressesEndWhereTheyBegan()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Syndicate);
        await Client.WaitPost(() =>
        {
            _clientDisguise.Toggle();
            _clientDisguise.Toggle();
        });
        await RunTicksSync(10);
        await AssertSwitch(body, false);
    }

    [Test]
    public async Task TheButtonGoesBackToItsPlace()
    {
        // The action bar only exists in the game itself.
        await Client.WaitPost(() => _states.RequestStateChange<GameplayState>());
        var body = await EmbodyClient(0f);
        await Wear(body, Syndicate);

        var last = 0;
        await Client.WaitAssertion(() =>
        {
            var bar = _ui.GetUIController<ActionUIController>();
            var action = _clientDisguise.Action!.Value;
            last = bar.GetActionPosition(action);
            Assert.That(last, Is.GreaterThan(0), "The bar has to hold another action for this test.");
            bar.MoveAction(action, 0);
        });
        await RunTicksSync(2);

        await TakeOff(body);
        await Client.WaitAssertion(() => Assert.That(_clientDisguise.Action, Is.Null));

        await Wear(body, Syndicate);
        await Client.WaitAssertion(() =>
        {
            var bar = _ui.GetUIController<ActionUIController>();
            Assert.That(bar.GetActionPosition(_clientDisguise.Action!.Value), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task NobodyElseFindsTheButtonOrTheSetting()
    {
        var own = await EmbodyClient(2f);
        var (session, other) = await AddDisguiser(0f);
        await SwitchOn(session);
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var seen = CEntMan.GetEntity(SEntMan.GetNetEntity(other));
            Assert.That(CEntMan.EntityExists(seen), Is.True, "The client has to see the body.");
            Assert.That(CEntMan.HasComponent<VoiceDisguiseComponent>(seen), Is.False);
            Assert.That(Buttons(CEntMan, _clientActions.GetActions(seen)), Is.Empty);
            Assert.That(_clientDisguise.Action, Is.Null);
        });

        // The server has no such action, not even for the player who sees the button.
        await Wear(own, Syndicate);
        await AssertButton(true, false, "the client's own disguiser");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Buttons(SEntMan, _serverActions.GetActions(own)), Is.Empty);
            Assert.That(Buttons(SEntMan, _serverActions.GetActions(other)), Is.Empty);
        });
    }

    [Test]
    public async Task ThePanelOffersTheVoicesOfTheSource()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        await Client.WaitPost(() => _menu.OpenWindow());
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(Section.Visible, Is.False, "An ordinary headset."));

        await Server.WaitAssertion(() =>
        {
            var mask = SEntMan.SpawnAtPosition(Mask, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(Inventory.TryEquip(body, mask, "mask", silent: true, force: true), Is.True);
        });
        await RunRefresh();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Section.Visible, Is.True, "A mask.");
            Assert.That(Section.OfferedVoices, Is.EqualTo(VoiceDisguiseVoices.ForMask));
            Assert.That(Section.Voices.SelectedId, Is.EqualTo((int) VoiceEffect.None));
            Assert.That(Section.NameEdit.VisibleInTree, Is.False, "The name is set on the mask.");
            Assert.That(Section.Test.Visible, Is.False);
        });

        // The mask is still on and the disguiser switched off: others have to hear what the panel says.
        await Wear(body, Syndicate);
        var (_, heard) = await Shown(body);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Section.OfferedVoices, Is.EqualTo(VoiceDisguiseVoices.ForDisguiser));
            Assert.That(Section.Voices.SelectedId, Is.EqualTo((int) VoiceDisguiseVoices.Default));
            Assert.That(Section.Voices.SelectedId, Is.EqualTo((int) heard));
            Assert.That(Section.NameEdit.VisibleInTree, Is.True);
            Assert.That(Section.NameEdit.PlaceHolder, Is.Not.Empty);
            Assert.That(Section.Test.Visible, Is.True);
            Assert.That(Section.OwnVoice, Is.False);

            // As a cyborg has from the start.
            CEntMan.EnsureComponent<VoiceChatEffectComponent>(Client.AttachedEntity!.Value).Effect = VoiceEffect.Robot;
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Section.OwnVoice, Is.True);
            Assert.That(Section.Voices.Visible, Is.False);
            Assert.That(Section.NameEdit.VisibleInTree, Is.True);
        });
    }

    [Test]
    public async Task ThePanelSetsTheDisguiseAndDoesNotShowTheSwitch()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Syndicate);
        await Client.WaitPost(() => _menu.OpenWindow());
        await RunTicksSync(5);

        await Client.WaitPost(() =>
        {
            Section.NameEdit.Text = FakeName;
            Section.NameEdit.ForceSubmitText();
            _clientDisguise.SetVoice(VoiceEffect.High);
            _clientDisguise.SetStyle(false, "Robotic", null);
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var disguise = SEntMan.GetComponent<VoiceDisguiseComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(disguise.FakeName, Is.EqualTo(FakeName));
                Assert.That(disguise.Voice, Is.EqualTo(VoiceEffect.High));
                Assert.That(disguise.HideAccent, Is.False);
                Assert.That(disguise.SpeechVerb?.Id, Is.EqualTo("Robotic"));
            });
        });

        var off = await Look();
        var high = string.Empty;
        await Client.WaitPost(() => high = VoiceDisguiseControl.GetVoiceName(VoiceEffect.High));
        Assert.That(off, Does.Contain(high));
        await SwitchOn(ServerSession!);
        Assert.That(await Look(), Is.EqualTo(off), "The panel shows whether the disguise is on.");

        async Task<List<string>> Look()
        {
            await RunTicksSync(5);
            var texts = new List<string>();
            await Client.WaitPost(() => texts = Texts(Section));
            return texts;
        }
    }

    [Test]
    public async Task TheTestRunsOnlyOnceTheServerSaysSo()
    {
        // The server allows a player five changes per real second, and the test before this one may have used them up.
        await Task.Delay(1100);

        var body = await EmbodyClient(0f);
        await Wear(body, Syndicate);
        await Client.WaitPost(() => _menu.OpenWindow());
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            _clientDisguise.StartTest();
            Assert.That(_clientDisguise.Testing, Is.False, "The server has not answered yet.");
        });
        await RunTicksSync(10);
        await AssertTesting(body, true, "started");

        // Others cannot hear the player during a test, so closing the panel has to end it.
        await Client.WaitPost(() => _menu.CloseWindow());
        await RunTicksSync(10);
        await AssertTesting(body, false, "panel closed");

        await Task.Delay(1100);
        await Client.WaitPost(() => _clientDisguise.StartTest());
        await RunTicksSync(10);
        await AssertTesting(body, true, "started again");
        await TakeOff(body);
        await AssertTesting(body, false, "headset taken off");

        // Refused, and the player is told.
        await Client.WaitPost(() => _clientDisguise.StartTest());
        await RunTicksSync(10);
        await AssertTesting(body, false, "without a disguiser");
    }

    [Test]
    public async Task TheImplantsButtonOpensThePanel()
    {
        var body = await EmbodyClient(0f);
        await Server.WaitAssertion(() => Assert.That(Implants.AddImplant(body, Implant), Is.Not.Null));
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_menu.WindowOpen, Is.False);
            var button = _clientActions.GetActions(Client.AttachedEntity!.Value)
                .Single(action => CEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "ActionChangeVoiceMaskImplant");
            _clientActions.TriggerAction(button);
        });
        await RunTicksSync(10);

        await Client.WaitAssertion(() => Assert.That(_menu.WindowOpen, Is.True));
        await Server.WaitAssertion(() =>
            Assert.That(_serverUi.GetActorUis(body).Select(ui => ui.Key), Does.Not.Contain(VoiceMaskUIKey.Key), "The old window opened."));
    }

    [Test]
    public async Task TheSpeakerListShowsAdminsTheRealName()
    {
        await EmbodyClient(2f);
        var (session, _) = await AddDisguiser(0f);
        await SwitchOn(session);

        // The test client is a host, so the server tells it the real name.
        var speaker = (await SpeakOnce(session)).Frame.Speaker;
        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientVoice.TryGetRealName(speaker, out var name), Is.True);
            Assert.That(name, Is.EqualTo(RealName));
        });

        await AssertCard(_loc.GetString("voice-speaker-real", ("shown", FakeName), ("name", RealName)));

        // What losing admin status does.
        await Client.WaitPost(() => _clientVoice.ForgetRealNames());
        await AssertCard(FakeName);

        // The list itself stays empty here: the test client has no sound, so no voice ever plays.
        async Task AssertCard(string expected)
        {
            await Client.WaitAssertion(() =>
                Assert.That(VoiceSpeakerList.GetName(_clientVoice, speaker, out _), Is.EqualTo(expected)));
        }
    }

    private VoiceDisguiseControl Section => _menu.Window!.Channels.Disguise;

    private async Task PressButton()
    {
        await Client.WaitAssertion(() =>
        {
            var action = _clientActions.GetAction(_clientDisguise.Action!.Value);
            Assert.That(action, Is.Not.Null);
            _clientActions.TriggerAction(action!.Value);
        });
        await RunTicksSync(10);
    }

    private async Task AssertButton(bool shown, bool toggled, string when)
    {
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var buttons = Buttons(CEntMan, _clientActions.GetActions(Client.AttachedEntity!.Value));
            Assert.That(buttons, Has.Count.EqualTo(shown ? 1 : 0), when);
            if (shown)
                Assert.That(buttons[0].Comp.Toggled, Is.EqualTo(toggled), when);
        });
    }

    private async Task AssertSwitch(EntityUid body, bool on)
    {
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<VoiceDisguiseComponent>(body).On, Is.EqualTo(on)));
    }

    private async Task AssertTesting(EntityUid body, bool testing, string when)
    {
        await Server.WaitAssertion(() => Assert.That(Disguise.IsTesting(body), Is.EqualTo(testing), $"Server, {when}."));
        await Client.WaitAssertion(() => Assert.That(_clientDisguise.Testing, Is.EqualTo(testing), $"Client, {when}."));
    }

    private static List<Entity<ActionComponent>> Buttons(IEntityManager entities, IEnumerable<Entity<ActionComponent>> actions)
    {
        return actions
            .Where(action => entities.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == ClientDisguiseSystem.ActionPrototype.Id)
            .ToList();
    }

    private static List<string> Texts(Control control)
    {
        var texts = new List<string>();
        if (!control.Visible)
            return texts;

        if (control is Label { Text: { } text })
            texts.Add(text.Trim());

        foreach (var child in control.Children)
        {
            texts.AddRange(Texts(child));
        }

        return texts;
    }
}
