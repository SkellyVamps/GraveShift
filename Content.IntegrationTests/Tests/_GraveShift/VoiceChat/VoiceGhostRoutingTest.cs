// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Where the voice of a ghost goes, and what the living never hear of it.
/// </summary>
[TestOf(typeof(VoiceGhostSystem))]
public sealed class VoiceGhostRoutingTest : VoiceGhostGameTest
{
    /// <summary>
    /// The body of an admin ghost without an admin in it is an ordinary ghost.
    /// </summary>
    [TestCase(Ghost, true)]
    [TestCase(AdminGhost, false)]
    public async Task AnOrdinaryGhostNeverReachesTheLiving(string prototype, bool admin)
    {
        var (near, _) = await AddWearer(1f);
        // A radio beside the ghost with an open microphone, and one far away that plays it.
        await AddHandheld(0.5f, microphone: true);
        var (stranger, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);
        var ghost = ServerSession!;
        await EmbodyClient(0f);
        Assert.That(await Routes(ghost, stranger), Is.EqualTo(BySpeaker), "Nothing plays the microphone, so this proves nothing.");
        await ChangeAdmin(ghost, admin);
        var body = await Haunt(ghost, prototype);

        await Server.WaitAssertion(() =>
        {
            foreach (var channel in new[] { Channel, SubChannel, Common, "NoSuchChannel", string.Empty })
            {
                Assert.That(Radio.TryTune(ghost, VoiceRadioSlot.Primary, channel), Is.False, $"Primary {channel}");
                Assert.That(Radio.TryTune(ghost, VoiceRadioSlot.Secondary, channel), Is.False, $"Secondary {channel}");
                Assert.That(Radio.TrySelect(ghost, channel), Is.False, $"Always on {channel}");
            }
        });
        await AssertTuning(body, VoiceChannels.Dead, false, null, "for an ordinary ghost");

        await Check(string.Empty, "no key");
        await HoldLocalKey(true);
        await Check(string.Empty, "local key");
        await HoldLocalKey(false);
        await HoldKey(false, true);
        await Check(VoiceChannels.Dead, "primary key");
        await HoldKey(true, true);
        await Check(VoiceChannels.Dead, "both keys");
        await HoldKey(false, false);
        await HoldKey(true, false);
        await AlwaysOn(ghost, VoiceChannels.Dead);
        await Check(VoiceChannels.Dead, "always on");

        async Task Check(string channel, string when)
        {
            Assert.That(await SentOn(ghost), Is.EqualTo(channel), when);
            Assert.That(await Routes(ghost, near), Is.Empty, $"Beside the ghost, {when}.");
            Assert.That(await Routes(ghost, stranger), Is.Empty, $"Over the microphone, {when}.");
        }
    }

    [Test]
    public async Task WhatAnAdminGhostSaysLocallyStaysAmongGhosts()
    {
        var (near, _) = await AddWearer(1f);
        var (bystander, _) = await AddPlayer(1f, 1f);
        var (other, _) = await AddPlayer(1f, -1f, Ghost);
        await AddHandheld(0.5f, microphone: true);
        var (stranger, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);
        var admin = ServerSession!;
        await EmbodyClient(0f);
        await Haunt(admin, AdminGhost);
        await Pick(admin, VoiceRadioSlot.Primary, Channel);

        await Check(Nothing, "no key");
        await HoldLocalKey(true);
        await Check(Nothing, "local key");
        await HoldLocalKey(false);
        await HoldKey(false, true);
        await Check(ByRadio, "primary key");
        await HoldKey(false, false);
        await Check(Nothing, "released");

        await AlwaysOn(admin, Channel);
        await Check(ByRadio, "always on");
        await HoldLocalKey(true);
        await Check(Nothing, "local key over always on");

        async Task Check(VoiceRoute[] tuned, string when)
        {
            Assert.That(await Routes(admin, near), Is.EqualTo(tuned), $"With a headset, {when}.");
            Assert.That(await Routes(admin, bystander), Is.Empty, $"Without one, {when}.");
            Assert.That(await Routes(admin, stranger), Is.Empty, $"Over the microphone, {when}.");
            Assert.That(await Routes(admin, other), Is.EqualTo(InPerson), $"The ghost nearby, {when}.");
        }
    }

    /// <summary>
    /// Whoever hears another name from where a named ghost stands knows who it is.
    /// </summary>
    [Test]
    public async Task AnotherNameIsNeverHeardInPerson()
    {
        var (near, _) = await AddPlayer(1f, prototype: Ghost);
        var (admin, _) = await AddPlayer(0f, prototype: AdminGhost);
        await ChangeAdmin(admin, true);
        await AlwaysOn(admin, Channel);
        Assert.That(await Routes(admin, near), Is.EqualTo(InPerson), "Under its own name.");

        await SetName(admin, VoiceGhostName.CentralCommand);
        Assert.That(await Routes(admin, near), Is.EqualTo(ByRadio), "On a channel the ghost hears.");
        await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, "none");
        Assert.That(await Routes(admin, near), Is.Empty, "On a channel it does not hear.");

        await Server.WaitAssertion(() => Assert.That(Radio.TrySelect(admin, null), Is.True));
        Assert.That(await Routes(admin, near), Is.EqualTo(InPerson), "Local talk is under its own name.");
    }

    [Test]
    public async Task LoudspeakersPlayAdminGhosts()
    {
        await BuildCorridor();
        var (listener, body) = await AddPlayer(1.5f, 0.5f);
        await AddIntercom(1, SecurityChannel, speaker: true);
        var (far, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true, prototype: "RadioHandheldSecurity");
        var (dead, _) = await AddPlayer(Far, 1f, Ghost);
        var (admin, _) = await AddPlayer(Far * 2f, prototype: AdminGhost);
        await ChangeAdmin(admin, true);

        await AlwaysOn(admin, SecurityChannel);
        Assert.That(await Routes(admin, listener), Is.EqualTo(BySpeaker), "The intercom.");
        Assert.That(await Routes(admin, far), Is.EqualTo(BySpeaker), "The handheld radio.");
        await AlwaysOn(admin, "VoiceSecurity1");
        Assert.That(await Routes(admin, listener), Is.Empty, "A voice-only channel.");
        await AlwaysOn(admin, VoiceChannels.Dead);
        Assert.That(await Routes(admin, listener), Is.Empty, "The channel of the dead.");

        // A loudspeaker near a ghost is heard whatever the server lets it hear.
        await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, "none");
        await AlwaysOn(admin, SecurityChannel);
        Assert.That(await Routes(admin, dead), Is.EqualTo(BySpeaker));

        await Wear(body, Security);
        await Move(body, Far * 3f);
        Assert.That(await Routes(admin, listener), Is.EqualTo(ByRadio));
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioEnabled, false);
        await RunTicksSync(5);
        Assert.That(await Routes(admin, listener), Is.Empty, "Without voice radio.");
    }

    [Test]
    public async Task NothingBlocksTheChannelOfTheDeadButAMute()
    {
        var (speaker, _) = await AddPlayer(0f, prototype: Ghost);
        await AlwaysOn(speaker, VoiceChannels.Dead);
        await EmbodyClient(Far);
        await Haunt(ServerSession!, Ghost);
        await Server.WaitPost(() =>
        {
            foreach (var x in new[] { 1f, Far + 1f })
            {
                var jammer = SEntMan.Spawn("RadioJammer", new MapCoordinates(x, 0f, Map));
                SEntMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);
            }
        });
        Assert.That(await Routes(speaker, ServerSession!), Is.EqualTo(ByRadio), "Between jammers.");

        await Client.WaitPost(() => ClientNet.ClientSendMessage(new MsgVoiceSettings
        {
            MutedChannels = new List<string> { VoiceChannels.Dead },
        }));
        await RunTicksSync(5);
        Assert.That(await Routes(speaker, ServerSession!), Is.Empty, "Muted.");
    }

    [Test]
    public async Task TheSettingLeavesTypedRadioAlone()
    {
        var (_, body) = await AddPlayer(0f);
        var headset = await Wear(body, Headset);
        await EmbodyClient(Far);
        await Haunt(ServerSession!, Ghost);

        foreach (var value in new[] { "all", "alive", "none" })
        {
            await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, value);
            Assert.That(await ReadsTyped(body, headset, Channel), Is.True, value);
        }
    }

    [Test]
    public async Task AnUnknownSettingMeansAll()
    {
        var (engineer, _) = await AddWearer(0f);
        await AlwaysOn(engineer, Channel);
        var (ghost, _) = await AddPlayer(Far, prototype: Ghost);

        await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, "none");
        Assert.That(await Routes(engineer, ghost), Is.Empty);
        await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, "everything");
        Assert.That(await Routes(engineer, ghost), Is.EqualTo(ByRadio));
    }

    [Test]
    public async Task GhostsAreAlsoLimitedInHowOftenTheyChange()
    {
        var (admin, _) = await AddPlayer(0f, prototype: AdminGhost);
        await ChangeAdmin(admin, true);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < VoiceRadioSystem.MaxChangesPerSecond; i++)
            {
                Assert.That(Radio.TryTune(admin, VoiceRadioSlot.Primary, i % 2 == 0 ? Channel : SubChannel), Is.True, $"Change {i}");
            }

            Assert.That(Radio.TryTune(admin, VoiceRadioSlot.Primary, Channel), Is.False);
            Assert.That(Ghosts.TrySetName(admin, VoiceGhostName.Account), Is.False);
        });
    }
}
