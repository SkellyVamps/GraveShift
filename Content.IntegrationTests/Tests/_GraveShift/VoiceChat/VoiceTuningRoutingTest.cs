// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._NC.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using ClientVoiceSystem = Content.Goobstation.Client.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Who hears whom with a primary and a secondary channel.
/// </summary>
[TestOf(typeof(VoiceChatSystem))]
public sealed class VoiceTuningRoutingTest : VoiceTuningGameTest
{
    private static readonly VoiceRoute[] Nothing = [];
    private static readonly VoiceRoute[] ByRadio = [VoiceRoute.Radio];
    private static readonly VoiceRoute[] InPerson = [VoiceRoute.Direct];

    [SidedDependency(Side.Server)] private SharedRadioDeviceSystem _devices = default!;

    [Test]
    public async Task OnlyTunedPeopleHearTheRadio()
    {
        var (speaker, _) = await AddWearer(0f);
        await AlwaysOn(speaker, Channel);
        var (listener, body) = await AddWearer(Far);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(ByRadio), "On the primary channel.");

        await Pick(listener, VoiceRadioSlot.Primary, SubChannel);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(Nothing), "On neither channel.");

        await Move(body, 2f);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(InPerson), "Near, on neither channel.");

        await Pick(listener, VoiceRadioSlot.Secondary, Channel);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(InPerson), "Near, on the secondary channel.");

        await Move(body, Far);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(ByRadio), "On the secondary channel.");

        await Pick(listener, VoiceRadioSlot.Primary, Channel);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(ByRadio), "On both.");

        await TakeOff(body);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(Nothing), "Without a headset.");
    }

    [Test]
    public async Task AnEarThatIsOffHearsNothing()
    {
        var (speaker, _) = await AddWearer(0f);
        await AlwaysOn(speaker, Channel);
        var body = await EmbodyClient(Far);
        await Wear(body, Headset);
        var client = ServerSession!;

        await SetEars(false, true);
        Assert.That(await Routes(speaker, client), Is.EqualTo(ByRadio), "Only the other ear is off.");
        await SetEars(true, false);
        Assert.That(await Routes(speaker, client), Is.EqualTo(Nothing), "The primary ear is off.");

        await Pick(client, VoiceRadioSlot.Primary, SubChannel);
        await Pick(client, VoiceRadioSlot.Secondary, Channel);
        Assert.That(await Routes(speaker, client), Is.EqualTo(ByRadio), "Now on the secondary channel.");
        await SetEars(false, true);
        Assert.That(await Routes(speaker, client), Is.EqualTo(Nothing), "The secondary ear is off.");

        await Move(body, 2f);
        Assert.That(await Routes(speaker, client), Is.EqualTo(InPerson), "Near, with the ear off.");
    }

    [Test]
    public async Task InBothSlotsOneEarIsEnough()
    {
        var (speaker, _) = await AddWearer(0f);
        await AlwaysOn(speaker, Channel);
        var body = await EmbodyClient(Far);
        await Wear(body, Headset);
        var client = ServerSession!;
        await Pick(client, VoiceRadioSlot.Secondary, Channel);

        await SetEars(true, false);
        Assert.That(await Routes(speaker, client), Is.EqualTo(ByRadio), "The primary ear is off.");
        await SetEars(false, true);
        Assert.That(await Routes(speaker, client), Is.EqualTo(ByRadio), "The secondary ear is off.");
        await SetEars(true, true);
        Assert.That(await Routes(speaker, client), Is.EqualTo(Nothing), "Both are off.");
    }

    [Test]
    public async Task ARadioThatOnlyReceivesIsHeard()
    {
        var (speaker, _) = await AddWearer(0f);
        await AlwaysOn(speaker, Channel);
        var (listener, body) = await AddPlayer(Far);
        await Server.WaitPost(() => SEntMan.EnsureComponent<ActiveRadioComponent>(body).Channels = [Channel]);
        await RunRefresh();
        Assert.That(await Routes(speaker, listener), Is.EqualTo(ByRadio));
    }

    [Test]
    public async Task BothKeysPutBothChannelsInTheLog()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        var speaker = ServerSession!;
        await Pick(speaker, VoiceRadioSlot.Secondary, SubChannel);
        await AssertLog([], "no key");

        await HoldKey(false, true);
        await AssertLog([Channel], "primary key");
        await HoldKey(true, true);
        await AssertLog([Channel, SubChannel], "both keys");

        await Speak(speaker);
        await Client.WaitAssertion(() =>
        {
            var label = CEntMan.System<ClientVoiceSystem>().GetSelfLabel();
            Assert.That(label, Does.Contain(VoiceChannels.GetInfo(CProtoMan, Channel).Name));
            Assert.That(label, Does.Contain(VoiceChannels.GetInfo(CProtoMan, SubChannel).Name));
        });

        async Task AssertLog(string[] channels, string when)
        {
            await Server.WaitAssertion(() => Assert.That(Voice.GetLogChannel(speaker), Is.EqualTo(VoiceChannels.Join(channels)), when));
        }
    }

    [Test]
    public async Task EachKeyTalksOnItsOwnChannel()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        var speaker = ServerSession!;
        await Pick(speaker, VoiceRadioSlot.Secondary, SubChannel);

        var (first, _) = await AddWearer(Far);
        var (second, _) = await AddWearer(Far + 1f);
        await Pick(second, VoiceRadioSlot.Primary, SubChannel);
        var (both, _) = await AddWearer(Far + 2f);
        await Pick(both, VoiceRadioSlot.Secondary, SubChannel);
        var (near, _) = await AddPlayer(2f);

        await Check(Nothing, Nothing, Nothing, "no key");

        await HoldKey(false, true);
        await Check(ByRadio, Nothing, ByRadio, "primary key");

        await HoldKey(true, true);
        await Check(ByRadio, ByRadio, ByRadio, "both keys");

        await HoldKey(false, false);
        await Check(Nothing, ByRadio, ByRadio, "secondary key");
        await HoldKey(true, false);

        // A held key takes the place of the channel that is always on, and the local key silences it.
        await AlwaysOn(speaker, Channel);
        await Check(ByRadio, Nothing, ByRadio, "always on");
        await HoldKey(true, true);
        await Check(Nothing, ByRadio, ByRadio, "secondary key over always on");
        await HoldKey(true, false);
        await HoldLocalKey(true);
        await Check(Nothing, Nothing, Nothing, "local key");
        await HoldLocalKey(false);

        // An empty slot leaves the voice local.
        await Pick(speaker, VoiceRadioSlot.Secondary, null);
        await HoldKey(true, true);
        await Check(Nothing, Nothing, Nothing, "secondary key without a channel");

        async Task Check(VoiceRoute[] onFirst, VoiceRoute[] onSecond, VoiceRoute[] onBoth, string when)
        {
            Assert.That(await Routes(speaker, first), Is.EqualTo(onFirst), $"First channel, {when}.");
            Assert.That(await Routes(speaker, second), Is.EqualTo(onSecond), $"Second channel, {when}.");
            Assert.That(await Routes(speaker, both), Is.EqualTo(onBoth), $"Both channels, {when}.");
            Assert.That(await Routes(speaker, near), Is.EqualTo(InPerson), $"Near, {when}.");
        }
    }

    [Test]
    public async Task GhostsHearEveryChannelWithoutASlot()
    {
        var (speaker, _) = await AddWearer(0f);
        var (ghost, _) = await AddPlayer(Far, prototype: Ghost);

        await AlwaysOn(speaker, Channel);
        Assert.That(await Routes(speaker, ghost), Is.EqualTo(ByRadio));
        await AlwaysOn(speaker, SubChannel);
        Assert.That(await Routes(speaker, ghost), Is.EqualTo(ByRadio), "A voice-only channel.");
    }

    [Test]
    public async Task LoudspeakersPlayRadioChannelsToAnyoneButNeverVoiceOnlyOnes()
    {
        var (speaker, _) = await AddWearer(0f, Security);
        var (stranger, _) = await AddPlayer(Far);
        await Server.WaitPost(() =>
        {
            var radio = SEntMan.Spawn("RadioHandheldSecurity", new MapCoordinates(Far + 1f, 0f, Map));
            _devices.SetSpeakerEnabled(radio, null, true, true);
        });
        await RunTicksSync(5);

        await AlwaysOn(speaker, "Security");
        Assert.That(await Routes(speaker, stranger), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }));

        await AlwaysOn(speaker, "VoiceSecurity1");
        Assert.That(await Routes(speaker, stranger), Is.EqualTo(Nothing));
    }
}
