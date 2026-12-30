// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using ClientActionsSystem = Content.Client.Actions.ActionsSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The voice channels panel of ghosts on the player's screen.
/// </summary>
[TestOf(typeof(VoiceChannelsControl))]
public sealed class VoiceGhostPanelTest : VoiceGhostGameTest
{
    [SidedDependency(Side.Client)] private VoiceChannelsMenuSystem _menu = default!;
    [SidedDependency(Side.Client)] private ClientActionsSystem _clientActions = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;

    [Test]
    public async Task AnOrdinaryGhostTalksToTheDeadAndMutesTheRest()
    {
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatRadioMuted, string.Empty);
        await Haunt(Ghost);
        await OpenByAction();
        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(_menu.Window!.Title, Is.EqualTo(_loc.GetString("voice-channels-title-ghost")));
                Assert.That(Panel.Notice, Is.Null);
                Assert.That(Panel.Secondary.Visible, Is.False);
                Assert.That(Panel.Secondary.Volume.Visible, Is.False);
                Assert.That(Panel.GhostName.Visible, Is.False);
                Assert.That(Panel.Disguise.Visible, Is.False);
                Assert.That(Panel.Primary.Clear.Visible, Is.False);
                Assert.That(Panel.Primary.EarsVisible, Is.False);
                Assert.That(Panel.Primary.TitleText, Is.EqualTo(_loc.GetString("voice-channels-ghost-talk")));
                Assert.That(Panel.Primary.ChannelText, Is.EqualTo(_loc.GetString("voice-channel-dead")));
                Assert.That(Panel.Primary.Rows[0].Channel, Is.EqualTo(VoiceChannels.Dead));
                Assert.That(Panel.Primary.Rows.Select(row => row.Channel), Does.Contain(Channel).And.Contain(SecurityChannel));
                Assert.That(Panel.Primary.Rows.Select(row => row.Mute), Has.None.Null);
            });
        });

        // A click on a channel of the living does nothing, the button beside it mutes.
        var body = ServerSession!.AttachedEntity!.Value;
        await Press(Row(Panel.Primary, Channel));
        await RunTicksSync(5);
        await AssertTuning(body, VoiceChannels.Dead, false, null, "after a click on another channel");
        await Press(Row(Panel.Primary, Channel).Mute!);
        await Press(Row(Panel.Primary, VoiceChannels.Dead).Mute!);
        await AssertMuted(Channel, VoiceChannels.Dead);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Row(Panel.Primary, Channel).Mute!.Muted, Is.True);
            Assert.That(Row(Panel.Primary, SecurityChannel).Mute!.Muted, Is.False);
        });

        var (engineer, _) = await AddWearer(Far);
        await AlwaysOn(engineer, Channel);
        Assert.That(await Routes(engineer, ServerSession!), Is.Empty);
        await Press(Row(Panel.Primary, Channel).Mute!);
        await RunTicksSync(5);
        Assert.That(await Routes(engineer, ServerSession!), Is.EqualTo(new[] { VoiceRoute.Radio }));
        await AssertMuted(VoiceChannels.Dead);

        // What the server takes away is not listed either.
        await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, "none");
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Panel.Primary.Rows.Select(row => row.Channel), Is.EqualTo(new[] { VoiceChannels.Dead }));
            var texts = PopupTexts();
            Assert.That(texts, Does.Contain(_loc.GetString("voice-radio-popup-panel-ghost")));
            Assert.That(texts, Does.Contain(_loc.GetString("voice-channel-dead")));
            Assert.That(texts, Does.Not.Contain(_loc.GetString("voice-radio-popup-speakers")));
            Assert.That(texts, Does.Not.Contain(VoiceChannels.GetInfo(CProtoMan, SecurityChannel).Name));
        });
    }

    [Test]
    public async Task AnAdminGhostPicksChannelsAndAName()
    {
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatRadioMuted, string.Empty);
        var body = await Haunt(AdminGhost);
        await OpenByAction();
        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Panel.Secondary.Visible, Is.True);
                Assert.That(Panel.Primary.EarsVisible, Is.True);
                Assert.That(Panel.GhostName.Visible, Is.True);
                Assert.That(ShownName(), Is.EqualTo(VoiceGhostName.Own));
                Assert.That(Panel.Primary.Rows.Select(row => row.Channel),
                    Does.Contain(VoiceChannels.Dead).And.Contain(Channel).And.Contain(SubChannel));
                Assert.That(Row(Panel.Primary, SubChannel).Mute, Is.Null, "It goes with its radio channel.");
            });
        });

        await Press(Row(Panel.Primary, SubChannel));
        await Press(Row(Panel.Secondary, SecurityChannel));
        await RunTicksSync(5);
        await AssertTuning(body, SubChannel, true, SecurityChannel, "after picking");
        await Press(Panel.Primary.Clear);
        await RunTicksSync(5);
        await AssertTuning(body, VoiceChannels.Dead, false, SecurityChannel, "after clearing the primary channel");

        await Press(Row(Panel.Primary, Channel).Mute!);
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(Row(Panel.Secondary, SubChannel).Muted, Is.True));

        await Press(Panel.GhostName.Buttons[VoiceGhostName.CentralCommand]);
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(ShownName(), Is.EqualTo(VoiceGhostName.CentralCommand)));
        await Server.WaitAssertion(() => Assert.That(Ghosts.GetShownName(ServerSession!), Is.EqualTo("Central Command")));

        // Without the rights the open panel turns into that of an ordinary ghost.
        await Server.WaitPost(() => Admin.DeAdmin(ServerSession!));
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Panel.Secondary.Visible, Is.False);
            Assert.That(Panel.GhostName.Visible, Is.False);
            Assert.That(Panel.Primary.Rows.Where(row => row.Mute == null), Is.Empty);
        });

        // And in a body there is nothing of it.
        var living = await EmbodyClient(0f);
        await Wear(living, Headset);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_menu.Action, Is.Null);
            Assert.That(_menu.Window!.Title, Is.EqualTo(_loc.GetString("voice-channels-title")));
            Assert.That(Panel.Secondary.Visible, Is.True);
            Assert.That(Panel.Primary.TitleText, Is.EqualTo(_loc.GetString("voice-channels-primary")));
            Assert.That(Panel.Primary.Rows.Select(row => row.Channel), Does.Contain(Channel).And.Not.Contain(VoiceChannels.Dead));
            Assert.That(Panel.Primary.Rows.Where(row => row.Mute != null || row.Muted), Is.Empty);
        });
    }

    private VoiceChannelsControl Panel => _menu.Window!.Channels;

    private VoiceGhostName ShownName()
    {
        return Panel.GhostName.Buttons.Single(pair => pair.Value.Pressed).Key;
    }

    private static VoiceChannelRow Row(VoiceChannelColumn column, string channel)
    {
        return column.Rows.Single(row => row.Channel == channel);
    }

    private async Task AssertMuted(params string[] channels)
    {
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(
            Client.CfgMan.GetCVar(GoobCVars.VoiceChatRadioMuted).Split(','),
            Is.EquivalentTo(channels)));
    }

    /// <summary>
    /// Puts the client in a ghost.
    /// </summary>
    private async Task<EntityUid> Haunt(string prototype)
    {
        var body = await EmbodyClient(0f);
        var ghost = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            ghost = SEntMan.SpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(Players.SetAttachedEntity(ServerSession!, ghost, true), Is.True);
        });
        await RunTicksSync(10);
        return ghost;
    }

    private async Task OpenByAction()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(_menu.Action, Is.Not.Null, "There is no action button.");
            _clientActions.TriggerAction(_clientActions.GetAction(_menu.Action!.Value)!.Value);
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(_menu.WindowOpen, Is.True));
    }

    private static List<string> PopupTexts()
    {
        var button = new VoiceRadioButton();
        button.UpdateState();
        var texts = new List<string>();
        Add(button.Popup, true);
        button.Popup.Orphan();
        return texts;

        void Add(Control control, bool root = false)
        {
            if (!control.Visible && !root)
                return;

            if (control is Label { Text: { } text })
                texts.Add(text);

            foreach (var child in control.Children)
            {
                Add(child);
            }
        }
    }
}
