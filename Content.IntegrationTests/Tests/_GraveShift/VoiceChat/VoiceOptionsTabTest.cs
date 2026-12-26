// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Client.Options.UI;
using Content.Client.Options.UI.Tabs;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The Voice tab of the options menu.
/// </summary>
[TestOf(typeof(VoiceOptionsTab))]
public sealed class VoiceOptionsTabTest : GameTest
{
    private const int AdminTab = 5;

    [SidedDependency(Side.Client)] private IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Client)] private IInputManager _input = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private VoiceChannelsMenuSystem _panel = default!;

    [Test]
    public async Task TheTabIsLastAndShowsTheSettings()
    {
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatRadioVolume, 0.5f);

        OptionsMenu menu = default!;
        VoiceOptionsTab tab = default!;
        await Client.WaitAssertion(() =>
        {
            menu = new OptionsMenu();
            menu.OpenCentered();

            // The menu hides the admin tab by its number.
            Assert.That(menu.Tabs.GetChild(AdminTab), Is.TypeOf<AdminOptionsTab>());

            var last = menu.Tabs.GetChild(menu.Tabs.ChildCount - 1);
            Assert.That(last, Is.TypeOf<VoiceOptionsTab>());
            tab = (VoiceOptionsTab) last;
            Assert.That(TabContainer.GetTabTitle(tab), Is.EqualTo(_loc.GetString("ui-options-tab-voice")));
            Assert.That(tab.RadioVolumeSlider.Slider.Value, Is.EqualTo(0.5f).Within(0.01f));

            menu.Tabs.CurrentTab = menu.Tabs.ChildCount - 1;
        });
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(tab.VisibleInTree, Is.True);
            Assert.That(tab.StatusLabel.Text, Is.Not.Empty);
            Assert.That(tab.KeysLabel.Text, Does.Contain(_input.GetKeyBinding(ContentKeyFunctions.VoicePushToTalkRadio2).GetKeyString()));
            Assert.That(tab.KeysLabel.Text, Does.Not.Contain(_loc.GetString("voice-channels-key-unbound")));

            // Changed and never applied: opening the menu again shows what is in use.
            tab.RadioVolumeSlider.Slider.Value = 1.5f;
            Assert.That(_cfg.GetCVar(GoobCVars.VoiceChatRadioVolume), Is.EqualTo(0.5f));
            menu.Close();
            menu.OpenCentered();
            Assert.That(tab.RadioVolumeSlider.Slider.Value, Is.EqualTo(0.5f).Within(0.01f));
            menu.Close();
        });
    }

    [Test]
    public async Task TheButtonOpensThePanel()
    {
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatEnabled, true);
        await RunTicksSync(10);

        OptionsMenu menu = default!;
        VoiceOptionsTab tab = default!;
        await Client.WaitAssertion(() =>
        {
            menu = new OptionsMenu();
            menu.OpenCentered();
            menu.Tabs.CurrentTab = menu.Tabs.ChildCount - 1;
            tab = (VoiceOptionsTab) menu.Tabs.GetChild(menu.Tabs.ChildCount - 1);
        });
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(tab.PanelButton.Disabled, Is.False);
            Assert.That(_panel.WindowOpen, Is.False);
        });

        var button = tab.PanelButton;
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var middle = button.PixelSize / 2;
            var args = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state,
                new ScreenCoordinates(button.GlobalPixelPosition + middle, button.Window?.Id ?? default), false,
                middle / button.UIScale, middle);
            await Client.DoGuiEvent(button, args);
            await RunTicksSync(1);
        }

        await Client.WaitAssertion(() =>
        {
            Assert.That(_panel.WindowOpen, Is.True);
            _panel.CloseWindow();
            menu.Close();
        });
    }
}
