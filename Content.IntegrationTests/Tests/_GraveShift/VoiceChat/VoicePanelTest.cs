// SPDX-License-Identifier: AGPL-3.0-or-later
// Partly ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Inventory;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CartridgeLoader;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.PDA;
using Robust.Client.Console;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The Headset channels panel on the player's screen.
/// </summary>
[TestOf(typeof(VoiceChannelsControl))]
public sealed class VoicePanelTest : VoiceTuningGameTest
{
    private const string Program = "HeadsetChannelsCartridge";
    private const Keyboard.Key NewKey = Keyboard.Key.NumpadNum7;
    private const Keyboard.Key OtherKey = Keyboard.Key.NumpadNum8;
    private const Keyboard.Key SecondKey = Keyboard.Key.NumpadNum9;

    [SidedDependency(Side.Client)] private VoiceChannelsMenuSystem _menu = default!;
    [SidedDependency(Side.Client)] private IClientConsoleHost _console = default!;
    [SidedDependency(Side.Client)] private ClientInventorySystem _clientInventory = default!;
    [SidedDependency(Side.Client)] private IInputManager _input = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private SharedInteractionSystem _interaction = default!;

    [TearDown]
    public async Task ClosePanel()
    {
        await Client.WaitPost(() =>
        {
            _menu.CloseWindow();
            _input.ResetBindingsFor(ContentKeyFunctions.VoicePushToTalkRadio);
            _input.ResetBindingsFor(ContentKeyFunctions.VoicePushToTalkRadio2);
        });
    }

    [Test]
    public async Task EveryPdaHasTheProgram()
    {
        await Server.WaitAssertion(() =>
        {
            var pdas = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(prototype => !prototype.Abstract &&
                                    prototype.HasComp<PdaComponent>(SEntMan.ComponentFactory) &&
                                    prototype.HasComp<CartridgeLoaderComponent>(SEntMan.ComponentFactory))
                .Select(prototype => prototype.ID)
                .ToList();
            Assert.That(pdas, Is.Not.Empty);

            var missing = new List<string>();
            foreach (var id in pdas)
            {
                var pda = SEntMan.Spawn(id, new MapCoordinates(0f, 0f, Map));
                if (!_containers.TryGetContainer(pda, "preinstalled-program-container", out var programs) ||
                    programs.ContainedEntities.All(program => SEntMan.GetComponent<MetaDataComponent>(program).EntityPrototype?.ID != Program))
                {
                    missing.Add(id);
                }

                SEntMan.DeleteEntity(pda);
            }

            Assert.That(missing, Is.Empty, "PDAs without the Headset channels program.");
        });
    }

    [Test]
    public async Task OnlyTheWornHeadsetOpensTheWindow()
    {
        var body = await EmbodyClient(0f);
        var worn = await Wear(body, Headset);
        var held = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            held = SEntMan.SpawnAtPosition(Headset, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(_hands.TryPickupAnyHand(body, held), Is.True);
            _interaction.InteractionActivate(body, held);
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(_menu.WindowOpen, Is.False, "Swapping headsets opened the panel."));

        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.IsHolding(body, worn), Is.True, "The headsets were not swapped.");
            Assert.That(_interaction.InteractionActivate(body, held), Is.True);
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(_menu.WindowOpen, Is.True));
    }

    /// <summary>
    /// The activate key over the ear slot, sent by the client as the inventory does.
    /// </summary>
    [Test]
    public async Task TheActivateKeyOnTheEarSlotOpensTheWindow()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        await Client.WaitPost(() => _clientInventory.UIInventoryActivateItem("ears", Client.AttachedEntity!.Value));
        await RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(_menu.WindowOpen, Is.True));
    }

    [Test]
    public async Task ThePanelShowsTheRadiosChannels()
    {
        var body = await EmbodyClient(0f);
        await Client.WaitPost(() => _console.ExecuteCommand("voicechannels"));
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_menu.WindowOpen, Is.True, "The command did not open the panel.");
            Assert.That(Panel.Notice, Is.EqualTo(_loc.GetString("voice-channels-no-radio")));
            Assert.That(Panel.Primary.Rows, Is.Empty);
        });

        await Wear(body, Headset);
        await Client.WaitAssertion(() =>
        {
            var tuning = CEntMan.GetComponent<VoiceTuningComponent>(Client.AttachedEntity!.Value);
            var expected = tuning.Channels.Concat(tuning.Listen).ToList();
            var name = VoiceChannels.GetInfo(CProtoMan, Channel).Name;
            Assert.Multiple(() =>
            {
                Assert.That(Panel.Notice, Is.Null);
                Assert.That(expected, Does.Contain(Channel).And.Contain(SubChannel));
                Assert.That(Panel.Primary.Rows.Select(row => row.Channel), Is.EqualTo(expected));
                Assert.That(Panel.Secondary.Rows.Select(row => row.Channel), Is.EqualTo(expected));
                Assert.That(Panel.Primary.ChannelText, Is.EqualTo(_loc.GetString("voice-channels-default", ("channel", name))));
                Assert.That(Panel.Secondary.ChannelText, Is.EqualTo(_loc.GetString("voice-channels-none")));
                Assert.That(Selected(Panel.Primary), Is.EqualTo(new[] { Channel }));
                Assert.That(Selected(Panel.Secondary), Is.Empty);
                Assert.That(Panel.Primary.Clear.Visible, Is.False);
                Assert.That(Panel.Secondary.Clear.Visible, Is.False);
            });
        });

        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioEnabled, false);
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(Panel.Notice, Is.EqualTo(_loc.GetString("voice-channels-off"))));
    }

    [Test]
    public async Task PickingAndClearingReachTheServer()
    {
        var body = await OpenPanel();

        await Press(Row(Panel.Primary, SubChannel));
        await Press(Row(Panel.Secondary, OtherSubChannel));
        await RunTicksSync(5);
        await AssertTuning(body, SubChannel, true, OtherSubChannel, "after picking");
        await Client.WaitAssertion(() =>
        {
            Assert.That(Selected(Panel.Primary), Is.EqualTo(new[] { SubChannel }));
            Assert.That(Selected(Panel.Secondary), Is.EqualTo(new[] { OtherSubChannel }));
            Assert.That(Panel.Secondary.ChannelText, Is.EqualTo(VoiceChannels.GetInfo(CProtoMan, OtherSubChannel).Name));
        });

        await Press(Panel.Primary.Clear);
        await RunTicksSync(5);
        await AssertTuning(body, Channel, false, OtherSubChannel, "after clearing the primary channel");

        await Press(Panel.Secondary.Clear);
        await RunTicksSync(5);
        await AssertTuning(body, Channel, false, null, "after clearing both");
    }

    [Test]
    public async Task CountsAndBrokenChannelsAreShown()
    {
        var body = await OpenPanel();
        var (other, _) = await AddWearer(1f);
        await Pick(other, VoiceRadioSlot.Secondary, SubChannel);

        await WaitForClient(() => Row(Panel.Primary, Channel).CountText == "2", "Both are on the radio channel.");
        await WaitForClient(() => Row(Panel.Primary, SubChannel).CountText == "1", "One is on the voice-only channel.");
        await Client.WaitAssertion(() => Assert.That(Row(Panel.Primary, Channel).Reachable, Is.True));

        // The map has no telecommunications server, and an ordinary headset needs one.
        await Wear(body, Headset, exempt: false);
        await WaitForClient(() => !Row(Panel.Primary, Channel).Reachable && !Row(Panel.Secondary, SubChannel).Reachable,
            "The channels are shown as broken.");
    }

    [Test]
    public async Task EarsAndVolumesAreSetInThePanel()
    {
        // Set first, so that the test puts them back.
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryEar, (int) VoiceEar.Left);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatSecondaryEar, (int) VoiceEar.Right);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryVolume, 1f);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatSecondaryVolume, 1f);

        await OpenPanel(Far);
        var (speaker, _) = await AddWearer(0f);
        await AlwaysOn(speaker, Channel);
        Assert.That(await Routes(speaker, ServerSession!), Is.EqualTo(new[] { VoiceRoute.Radio }));

        await Press(Ear(Panel.Primary, VoiceEar.Off));
        await RunTicksSync(5);
        Assert.That(await Routes(speaker, ServerSession!), Is.Empty, "The ear is off.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.CfgMan.GetCVar(GoobCVars.VoiceChatPrimaryEar), Is.EqualTo((int) VoiceEar.Off));
            Assert.That(Client.CfgMan.GetCVar(GoobCVars.VoiceChatSecondaryEar), Is.EqualTo((int) VoiceEar.Right));
            Assert.That(Ear(Panel.Primary, VoiceEar.Off).Selected, Is.True);
            Assert.That(Ear(Panel.Primary, VoiceEar.Left).Selected, Is.False);
            Assert.That(Panel.Primary.Volume.Disabled, Is.True);
            Assert.That(Panel.Secondary.Volume.Disabled, Is.False);
        });

        await Press(Ear(Panel.Primary, VoiceEar.Both));
        await RunTicksSync(5);
        Assert.That(await Routes(speaker, ServerSession!), Is.EqualTo(new[] { VoiceRoute.Radio }), "The ear is on again.");

        foreach (var (height, expected) in new[] { (0f, 2f), (1f, 0f), (0.75f, 0.5f), (0.49f, 1f) })
        {
            await Press(Panel.Secondary.Volume, height);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Client.CfgMan.GetCVar(GoobCVars.VoiceChatSecondaryVolume), Is.EqualTo(expected).Within(0.02f), $"At {height}.");
                Assert.That(Client.CfgMan.GetCVar(GoobCVars.VoiceChatPrimaryVolume), Is.EqualTo(1f));
                Assert.That(Panel.Secondary.Volume.Grabbed, Is.False);
            });
        }
    }

    [Test]
    public async Task ANewKeyTalksOnTheSecondaryChannel()
    {
        await OpenPanel();
        var client = ServerSession!;
        await Pick(client, VoiceRadioSlot.Secondary, SubChannel);
        var (listener, _) = await AddWearer(Far);
        await Pick(listener, VoiceRadioSlot.Primary, SubChannel);

        var before = string.Empty;
        await Client.WaitAssertion(() =>
        {
            before = _input.GetKeyBinding(ContentKeyFunctions.VoicePushToTalkRadio2).GetKeyString();
            Assert.That(Panel.Secondary.Key.Text, Is.EqualTo(before), "The panel does not show the default key.");
        });

        await Press(Panel.Secondary.Key);
        await Client.WaitAssertion(() => Assert.That(Panel.Secondary.Key.Listening, Is.True));
        await PressKey(Keyboard.Key.Escape, true);
        await PressKey(Keyboard.Key.Escape, false);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Panel.Secondary.Key.Listening, Is.False);
            Assert.That(Panel.Secondary.Key.Text, Is.EqualTo(before), "Escape was bound.");
            Assert.That(_menu.WindowOpen, Is.True, "Escape closed the panel.");
        });

        await Press(Panel.Secondary.Key);
        await PressKey(NewKey, true);
        await PressKey(NewKey, false);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_input.TryGetKeyBinding(ContentKeyFunctions.VoicePushToTalkRadio2, out var binding), Is.True);
            Assert.That(binding!.BaseKey, Is.EqualTo(NewKey));
            Assert.That(Panel.Secondary.Key.Text, Is.EqualTo(binding.GetKeyString()));
            if (_input.TryGetKeyBinding(ContentKeyFunctions.VoicePushToTalkRadio, out var primary))
                Assert.That(primary.BaseKey, Is.Not.EqualTo(NewKey), "The other key changed too.");
            _menu.CloseWindow();
        });

        Assert.That(await Routes(client, listener), Is.Empty);
        await PressKey(NewKey, true);
        Assert.That(await Routes(client, listener), Is.EqualTo(new[] { VoiceRoute.Radio }), "While the key is held.");
        await PressKey(NewKey, false);
        Assert.That(await Routes(client, listener), Is.Empty, "After letting go.");
    }

    /// <summary>
    /// M alone talks on the primary channel, Alt+M only on the secondary one.
    /// </summary>
    [Test]
    public async Task AltAndThePrimaryKeyTalksOnTheSecondaryChannelOnly()
    {
        await OpenPanel();
        var client = ServerSession!;
        await Pick(client, VoiceRadioSlot.Primary, SubChannel);
        await Pick(client, VoiceRadioSlot.Secondary, null);
        var (listener, _) = await AddWearer(Far);
        await Pick(listener, VoiceRadioSlot.Primary, SubChannel);
        await Client.WaitPost(() => _menu.CloseWindow());

        await PressKey(Keyboard.Key.M, true);
        Assert.That(await Routes(client, listener), Is.EqualTo(new[] { VoiceRoute.Radio }), "M, on the primary channel.");
        await PressKey(Keyboard.Key.M, false);
        await PressKey(Keyboard.Key.Alt, true);
        await PressKey(Keyboard.Key.M, true);
        Assert.That(await Routes(client, listener), Is.Empty, "Alt+M also talks on the primary channel.");
        await PressKey(Keyboard.Key.M, false);
        await PressKey(Keyboard.Key.Alt, false);

        await Pick(client, VoiceRadioSlot.Primary, null);
        await Pick(client, VoiceRadioSlot.Secondary, SubChannel);
        await PressKey(Keyboard.Key.Alt, true);
        await PressKey(Keyboard.Key.M, true);
        Assert.That(await Routes(client, listener), Is.EqualTo(new[] { VoiceRoute.Radio }), "Alt+M, on the secondary channel.");
        await PressKey(Keyboard.Key.M, false);
        await PressKey(Keyboard.Key.Alt, false);
        Assert.That(await Routes(client, listener), Is.Empty, "After letting go.");
    }

    [Test]
    public async Task AKeyThatWasAlreadyHeldIsLetGoOfAndNotBound()
    {
        var (client, listener) = await BindPrimaryKeys(NewKey);

        await PressKey(NewKey, true);
        Assert.That(await Routes(client, listener), Is.EqualTo(new[] { VoiceRoute.Radio }), "While the key is held.");
        await Press(Panel.Primary.Key);
        await PressKey(NewKey, false);
        Assert.That(await Routes(client, listener), Is.Empty, "After letting go.");
        await Client.WaitAssertion(() =>
        {
            Assert.That(Panel.Primary.Key.Listening, Is.True, "A key held from before was taken.");
            Assert.That(PrimaryKeys(), Is.EqualTo(new[] { NewKey }));
        });

        // Another key while the old one is still held.
        await Press(Panel.Primary.Key);
        await PressKey(Keyboard.Key.Escape, true);
        await PressKey(Keyboard.Key.Escape, false);
        await PressKey(NewKey, true);
        Assert.That(await Routes(client, listener), Is.EqualTo(new[] { VoiceRoute.Radio }), "While it is held again.");
        await Press(Panel.Primary.Key);
        await PressKey(OtherKey, true);
        await PressKey(OtherKey, false);
        Assert.That(await Routes(client, listener), Is.Empty, "After the held key was replaced.");
        await Client.WaitAssertion(() => Assert.That(PrimaryKeys(), Is.EqualTo(new[] { OtherKey })));
        await PressKey(NewKey, false);
    }

    [Test]
    public async Task TheSecondBindingFromTheControlsMenuStays()
    {
        await BindPrimaryKeys(NewKey, SecondKey);

        await Rebind(OtherKey);
        await Client.WaitAssertion(() =>
        {
            Assert.That(PrimaryKeys(), Is.EqualTo(new[] { OtherKey, SecondKey }));
            Assert.That(Panel.Primary.Key.Text, Is.EqualTo(_input.GetKeyBinding(ContentKeyFunctions.VoicePushToTalkRadio).GetKeyString()));
        });

        await Rebind(SecondKey);
        await Client.WaitAssertion(() => Assert.That(PrimaryKeys(), Is.EqualTo(new[] { SecondKey }), "The same key twice."));

        async Task Rebind(Keyboard.Key key)
        {
            await Press(Panel.Primary.Key);
            await PressKey(key, true);
            await PressKey(key, false);
        }
    }

    /// <summary>
    /// Opens the panel with these keys for the primary channel, and puts someone on that channel far away.
    /// </summary>
    private async Task<(ICommonSession Client, ICommonSession Listener)> BindPrimaryKeys(params Keyboard.Key[] keys)
    {
        await OpenPanel();
        var (listener, _) = await AddWearer(Far);
        await Client.WaitPost(() =>
        {
            foreach (var binding in _input.GetKeyBindings(ContentKeyFunctions.VoicePushToTalkRadio).ToArray())
            {
                _input.RemoveBinding(binding);
            }

            foreach (var key in keys)
            {
                _input.RegisterBinding(new KeyBindingRegistration
                {
                    Function = ContentKeyFunctions.VoicePushToTalkRadio,
                    BaseKey = key,
                    Type = KeyBindingType.State,
                });
            }
        });
        return (ServerSession!, listener);
    }

    private Keyboard.Key[] PrimaryKeys()
    {
        return _input.GetKeyBindings(ContentKeyFunctions.VoicePushToTalkRadio).Select(binding => binding.BaseKey).ToArray();
    }

    [Test]
    public async Task TheRadioButtonsMenuKnowsTheSlots()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        await Client.WaitAssertion(() =>
        {
            var subName = VoiceChannels.GetInfo(CProtoMan, SubChannel).Name;
            var button = new VoiceRadioButton();
            button.UpdateState();
            Assert.That(button.Visible, Is.True);
            var texts = Texts(button.Popup);
            Assert.That(texts, Does.Contain(_loc.GetString("voice-radio-popup-panel")));
            Assert.That(texts, Does.Contain(_loc.GetString("voice-radio-popup-speakers")));
            Assert.That(texts, Does.Not.Contain(subName));
            button.Popup.Orphan();
        });

        await Pick(ServerSession!, VoiceRadioSlot.Secondary, SubChannel);
        await Client.WaitAssertion(() =>
        {
            var button = new VoiceRadioButton();
            button.UpdateState();
            Assert.That(Texts(button.Popup), Does.Contain(VoiceChannels.GetInfo(CProtoMan, SubChannel).Name));
            button.Popup.Orphan();
        });

        static List<string> Texts(Control control)
        {
            var texts = new List<string>();
            if (!control.Visible && control is not VoiceRadioPopup)
                return texts;

            if (control is Label { Text: { } text })
                texts.Add(text);

            foreach (var child in control.Children)
            {
                texts.AddRange(Texts(child));
            }

            return texts;
        }
    }

    private VoiceChannelsControl Panel => _menu.Window!.Channels;

    /// <summary>
    /// Puts the client in a body with a headset and opens the panel. Returns the body.
    /// </summary>
    private async Task<EntityUid> OpenPanel(float x = 0f)
    {
        var body = await EmbodyClient(x);
        await Wear(body, Headset);
        await Client.WaitPost(() => _menu.OpenWindow());
        await RunTicksSync(5);
        return body;
    }

    private static string[] Selected(VoiceChannelColumn column)
    {
        return column.Rows.Where(row => row.Selected).Select(row => row.Channel).ToArray();
    }

    private static VoiceChannelRow Row(VoiceChannelColumn column, string channel)
    {
        return column.Rows.Single(row => row.Channel == channel);
    }

    private static VoiceEarButton Ear(VoiceChannelColumn column, VoiceEar ear)
    {
        return column.Ears.Single(button => button.Ear == ear);
    }

    /// <summary>
    /// Clicks a control, in the middle or at another part of its height.
    /// </summary>
    private async Task Press(Control control, float height = 0.5f)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var position = new Vector2(control.PixelSize.X * 0.5f, control.PixelSize.Y * height);
            var args = new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick,
                state,
                new ScreenCoordinates(control.GlobalPixelPosition + position, control.Window?.Id ?? default),
                false,
                position / control.UIScale,
                position);

            await Client.DoGuiEvent(control, args);
            await RunTicksSync(1);
        }
    }

    private async Task PressKey(Keyboard.Key key, bool down)
    {
        await Client.WaitPost(() =>
        {
            var args = new KeyEventArgs(key, false, false, false, false, false, 0);
            if (down)
                _input.KeyDown(args);
            else
                _input.KeyUp(args);
        });
        await RunTicksSync(5);
    }

    /// <summary>
    /// The panel asks for the counts every two seconds of real time.
    /// </summary>
    private async Task WaitForClient(Func<bool> done, string what)
    {
        var reached = false;
        for (var i = 0; i < 150 && !reached; i++)
        {
            await RunTicksSync(3);
            await Client.WaitPost(() => reached = done());
            if (!reached)
                await Task.Delay(50);
        }

        Assert.That(reached, Is.True, what);
    }
}
