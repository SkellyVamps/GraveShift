// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._NC.Radio.UI;
using Content.Client.Radio.Ui;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._NC.Radio;
using Content.Shared.Input;
using Content.Shared.Power.Components;
using Content.Shared.Radio;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using ClientDeviceSystem = Content.Goobstation.Client._GraveShift.VoiceChat.VoiceRadioDeviceSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The windows of handheld radios and intercoms on the player's screen, and the talk key.
/// </summary>
[TestOf(typeof(VoiceRadioControls))]
public sealed class VoiceRadioWindowTest : VoiceRadioDeviceGameTest
{
    private const Keyboard.Key TalkKey = Keyboard.Key.NumpadNum7;
    private const Keyboard.Key LocalKey = Keyboard.Key.N;

    [SidedDependency(Side.Client)] private IInputManager _bindings = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _interface = default!;
    [SidedDependency(Side.Client)] private ClientDeviceSystem _talk = default!;

    [TearDown]
    public async Task ForgetKey()
    {
        await PressKey(TalkKey, false);
        await PressKey(LocalKey, false);
        await Client.WaitPost(() => _bindings.ResetBindingsFor(ContentKeyFunctions.VoicePushToTalkDevice));
        await Talk(ServerSession!, null);
    }

    [Test]
    public async Task TheHandheldWindowSetsVolumeAndKey()
    {
        var body = await EmbodyClient(0f);
        var radio = await AddHandheld(0f);
        await SetVolume(radio, 0.2f);
        await Give(body, radio);
        await Client.WaitAssertion(() =>
            Assert.That(_bindings.TryGetKeyBinding(ContentKeyFunctions.VoicePushToTalkDevice, out _), Is.False, "The key has a default."));

        await Server.WaitPost(() => Ui.OpenUi(radio, HandheldRadioUiKey.Key, body));
        await RunTicksSync(10);
        var controls = await Controls<HandheldRadioMenu>();
        await Client.WaitAssertion(() =>
        {
            Assert.That(controls.Hold, Is.Null);
            Assert.That(controls.Volume.Value, Is.EqualTo(20f));
        });

        // The slider stays where it was let go until the server has answered.
        await Press(controls.Volume);
        for (var i = 0; i < 10; i++)
        {
            await Client.WaitAssertion(() => Assert.That(controls.Volume.Value, Is.EqualTo(50f).Within(5f), $"After {i} ticks."));
            await RunTicksSync(1);
        }

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<VoiceRadioDeviceComponent>(radio).Volume, Is.EqualTo(0.5f).Within(0.05f)));

        await Press(controls.Key);
        await PressKey(TalkKey, true);
        await PressKey(TalkKey, false);
        Assert.That(await SentOn(ServerSession!), Is.Empty);

        await PressKey(TalkKey, true);
        Assert.That(await SentOn(ServerSession!), Is.EqualTo(HandheldChannel));
        await PressKey(TalkKey, false);
        Assert.That(await SentOn(ServerSession!), Is.Empty);
    }

    [Test]
    public async Task TheLocalKeyTalksIntoARadioInTheHands()
    {
        var body = await EmbodyClient(0f);
        var radio = await AddHandheld(0f);
        await Give(body, radio);
        Assert.That(await SentOn(ServerSession!), Is.Empty);

        await PressKey(LocalKey, true);
        Assert.That(await SentOn(ServerSession!), Is.EqualTo(HandheldChannel));
        await PressKey(LocalKey, false);
        Assert.That(await SentOn(ServerSession!), Is.Empty);

        await Server.WaitAssertion(() =>
        {
            var clothes = SEntMan.Spawn("ClothingUniformJumpsuitColorGrey", new MapCoordinates(0f, 0f, Map));
            Assert.That(Inventory.TryEquip(body, clothes, "jumpsuit", silent: true, force: true), Is.True);
            Assert.That(Hands.TryDrop(body, radio), Is.True);
            Assert.That(Inventory.TryEquip(body, radio, "pocket1", silent: true, force: true), Is.True);
        });
        await RunTicksSync(5);
        await PressKey(LocalKey, true);
        Assert.That(await SentOn(ServerSession!), Is.Empty, "A radio in a pocket needs its own key.");
        await PressKey(LocalKey, false);

        await Client.WaitAssertion(() => Assert.That(_talk.FindDevice(false), Is.Null));
        await Client.WaitAssertion(() => Assert.That(_talk.FindDevice(), Is.EqualTo(ToClientUid(radio))));
    }

    [Test]
    public async Task TheSliderGoesBackIfTheVolumeIsRefused()
    {
        await BuildCorridor();
        var body = await EmbodyClient(0.5f, 0.5f);
        var intercom = await AddIntercom(1, SecurityChannel);
        await SetVolume(intercom, 0.2f);
        await OpenIntercom(intercom, body);
        await RunTicksSync(5);
        var controls = await Controls<IntercomMenu>();

        // As if the power had just failed, with the window still open.
        await Server.WaitPost(() => SEntMan.RemoveComponent<ActivatableUIRequiresPowerComponent>(intercom));
        await SetPower(intercom, false);
        await Press(controls.Volume);
        await Task.Delay(1100);
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(controls.Volume.Value, Is.EqualTo(20f)));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<VoiceRadioDeviceComponent>(intercom).Volume, Is.EqualTo(0.2f)));
    }

    [Test]
    public async Task TheIntercomButtonTalksWhileItIsHeld()
    {
        await BuildCorridor();
        var body = await EmbodyClient(0.5f, 0.5f);
        var radio = await AddHandheld(0.5f, 0.5f);
        await Give(body, radio);
        var intercom = await AddIntercom(1, SecurityChannel);
        await Client.WaitAssertion(() => Assert.That(_talk.FindDevice(), Is.EqualTo(ToClientUid(radio))));

        await OpenIntercom(intercom, body);
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
            Assert.That(_talk.FindDevice(), Is.EqualTo(ToClientUid(intercom)), "The open window comes before the radio."));

        await PressKey(LocalKey, true);
        Assert.That(await SentOn(ServerSession!), Is.EqualTo(SecurityChannel), "The local key.");
        await PressKey(LocalKey, false);
        Assert.That(await SentOn(ServerSession!), Is.Empty);

        var hold = (await Controls<IntercomMenu>()).Hold!;
        // The station AI has the button too.
        await Server.WaitPost(() => SEntMan.EnsureComponent<StationAiHeldComponent>(body));
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(hold.VisibleInTree, Is.True));
        await Server.WaitPost(() => SEntMan.RemoveComponent<StationAiHeldComponent>(body));
        await RunTicksSync(5);

        await Click(hold, BoundKeyState.Down);
        await RunTicksSync(5);
        Assert.That(await SentOn(ServerSession!), Is.EqualTo(SecurityChannel));
        await Click(hold, BoundKeyState.Up);
        await RunTicksSync(5);
        Assert.That(await SentOn(ServerSession!), Is.Empty);

        await Click(hold, BoundKeyState.Down);
        await RunTicksSync(5);
        await Server.WaitPost(() => Ui.CloseUi(intercom, IntercomUiKey.Key, body));
        await RunTicksSync(10);
        await OpenIntercom(intercom, body);
        Assert.That(await SentOn(ServerSession!), Is.Empty, "Closing the window lets go.");
    }

    private async Task<VoiceRadioControls> Controls<T>() where T : Control
    {
        VoiceRadioControls? controls = null;
        await Client.WaitAssertion(() =>
        {
            var window = _interface.WindowRoot.Children.OfType<T>().Single();
            controls = Descendants(window).OfType<VoiceRadioControls>().Single();
            Assert.That(controls.PixelSize.Y, Is.GreaterThan(0));
            // All of it has to fit into the window.
            Assert.That(controls.GlobalPixelPosition.Y + controls.PixelSize.Y, Is.LessThanOrEqualTo(window.GlobalPixelPosition.Y + window.PixelSize.Y));
            Assert.That(window.DesiredSize.Y, Is.LessThanOrEqualTo(window.Size.Y), "The window is too low.");
        });
        return controls!;
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }
}
