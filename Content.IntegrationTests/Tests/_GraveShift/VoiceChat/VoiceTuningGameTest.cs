// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Inventory;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// People with headsets who pick primary and secondary channels.
/// </summary>
public abstract class VoiceTuningGameTest : VoiceGameTest
{
    protected const string ChiefEngineer = "ClothingHeadsetCE";
    protected const string Security = "ClothingHeadsetSecurity";
    protected const string Syndicate = "ClothingHeadsetAltSyndicate";
    protected const string SubChannel = "VoiceEngineering1";
    protected const string OtherSubChannel = "VoiceAtmospherics";

    /// <summary>
    /// Too far to hear anything in person.
    /// </summary>
    protected const float Far = 40f;

    [SidedDependency(Side.Server)] protected VoiceRadioSystem Radio = default!;
    [SidedDependency(Side.Server)] protected InventorySystem Inventory = default!;
    [SidedDependency(Side.Client)] protected IClientNetManager ClientNet = default!;
    [SidedDependency(Side.Client)] private VoiceChannelsMenuSystem _panel = default!;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await StartVoiceRadio();
    }

    [TearDown]
    public async Task ForgetClientChoices()
    {
        // The server remembers these for the player, and other tests use the same client.
        await HoldKey(false, false);
        await HoldKey(true, false);
        await HoldLocalKey(false);
        await SetEars(false, false);
        // Activating a worn headset opens it, also in tests that only look at the server.
        await Client.WaitPost(() => _panel.CloseWindow());
    }

    /// <summary>
    /// Puts a headset on, in place of the one that is worn, and waits until the server has noticed.
    /// </summary>
    protected async Task<EntityUid> Wear(EntityUid body, string prototype, bool exempt = true)
    {
        var headset = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            RemoveHeadset(body);
            headset = SEntMan.SpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            // The map has no telecommunications server.
            if (exempt)
                SEntMan.EnsureComponent<TelecomExemptComponent>(headset);
            Assert.That(Inventory.TryEquip(body, headset, "ears", silent: true, force: true), Is.True, prototype);
        });
        await RunRefresh();
        return headset;
    }

    protected async Task TakeOff(EntityUid body)
    {
        await Server.WaitPost(() => RemoveHeadset(body));
        await RunRefresh();
    }

    private void RemoveHeadset(EntityUid body)
    {
        if (Inventory.TryUnequip(body, "ears", out var worn, silent: true, force: true))
            SEntMan.DeleteEntity(worn.Value);
    }

    /// <summary>
    /// The server looks at the radios once a second.
    /// </summary>
    protected Task RunRefresh()
    {
        return RunTicksSync(90);
    }

    protected async Task<(ICommonSession Session, EntityUid Body)> AddWearer(float x, string headset = Headset)
    {
        var (session, body) = await AddPlayer(x);
        await Wear(body, headset);
        return (session, body);
    }

    protected async Task Pick(ICommonSession session, VoiceRadioSlot slot, string? channel)
    {
        await Server.WaitAssertion(() => Assert.That(Radio.TryTune(session, slot, channel), Is.True, $"{slot} {channel}"));
        await RunTicksSync(5);
    }

    protected async Task AlwaysOn(ICommonSession session, string? channel)
    {
        await Server.WaitAssertion(() => Assert.That(Radio.TrySelect(session, channel), Is.True, channel));
        await RunTicksSync(5);
    }

    /// <summary>
    /// Holds or releases a radio key of the test client.
    /// </summary>
    protected async Task HoldKey(bool secondary, bool held)
    {
        await Client.WaitPost(() => ClientNet.ClientSendMessage(new MsgVoicePushToTalk
        {
            Pressed = held,
            Radio = true,
            Secondary = secondary,
        }));
        await RunTicksSync(5);
    }

    protected async Task HoldLocalKey(bool held)
    {
        await Client.WaitPost(() => ClientNet.ClientSendMessage(new MsgVoicePushToTalk { Pressed = held }));
        await RunTicksSync(5);
    }

    /// <summary>
    /// Turns the ears of the test client off or back on.
    /// </summary>
    protected async Task SetEars(bool primaryOff, bool secondaryOff)
    {
        await Client.WaitPost(() => ClientNet.ClientSendMessage(new MsgVoiceSettings
        {
            PrimaryOff = primaryOff,
            SecondaryOff = secondaryOff,
        }));
        await RunTicksSync(5);
    }

    protected async Task AssertTuning(EntityUid body, string? primary, bool chosen, string? secondary, string when)
    {
        await Server.WaitAssertion(() =>
        {
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(tuning.Primary, Is.EqualTo(primary), $"Primary, {when}.");
                Assert.That(tuning.PrimaryChosen, Is.EqualTo(chosen), $"Chosen, {when}.");
                Assert.That(tuning.Secondary, Is.EqualTo(secondary), $"Secondary, {when}.");
            });
        });
    }

    protected async Task<List<VoiceRoute>> Routes(ICommonSession speaker, ICommonSession listener)
    {
        return (await Audience(speaker, listener)).Select(entry => entry.Route).ToList();
    }
}
