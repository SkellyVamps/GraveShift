// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared._NC.Radio;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Content.Shared.Speech;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Voice goes by the frequency of a radio, as typed messages do.
/// </summary>
[TestOf(typeof(SharedRadioDeviceSystem))]
public sealed class VoiceRadioFrequencyTest : VoiceRadioDeviceGameTest
{
    [Test]
    public async Task ChannelsHaveTheFrequencyThatIsWrittenDown()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Frequency(Common), Is.EqualTo(1459), "145.9");
            Assert.That(Frequency(HandheldChannel), Is.EqualTo(1330), "133.0");
            Assert.That(Frequency("Syndicate"), Is.EqualTo(1213), "121.3");

            // A device that is made for one channel has to be on it.
            var wrong = new List<string>();
            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.Abstract ||
                    prototype.HasComp<IntercomComponent>(SEntMan.ComponentFactory) ||
                    !prototype.TryComp(out RadioMicrophoneComponent? microphone, SEntMan.ComponentFactory))
                {
                    continue;
                }

                if (microphone.Frequency != Frequency(microphone.BroadcastChannel))
                    wrong.Add($"{prototype.ID}: {microphone.Frequency} on {microphone.BroadcastChannel}");
            }

            Assert.That(wrong, Is.Empty);
        });

        int Frequency(string channel)
        {
            return SProtoMan.Index<RadioChannelPrototype>(channel).Frequency.FrequencyId;
        }
    }

    [Test]
    public async Task HandheldRadiosHearOnlyTheirOwnFrequency()
    {
        var (speaker, body) = await AddPlayer(0f);
        var sender = await AddHandheld(0.5f, microphone: true);
        await EmbodyClient(Far);
        var receiver = await AddHandheld(Far + 1f, speaker: true);

        Assert.That(await Routes(speaker, ServerSession!), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }), "Same frequency.");
        Assert.That(await ReadsTyped(body, sender, HandheldChannel), Is.True, "Same frequency, typed.");

        await SetFrequency(receiver, 1500);
        Assert.That(await Routes(speaker, ServerSession!), Is.Empty, "Another frequency.");
        Assert.That(await ReadsTyped(body, sender, HandheldChannel), Is.False, "Another frequency, typed.");

        await SetFrequency(sender, 1500);
        Assert.That(await Routes(speaker, ServerSession!), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }), "Both changed.");
        Assert.That(await ReadsTyped(body, sender, HandheldChannel), Is.True, "Both changed, typed.");
    }

    /// <summary>
    /// Both frequencies are on one channel, and must not be mixed together or drop one another.
    /// </summary>
    [Test]
    public async Task OneVoiceCanGoOutOnTwoFrequencies()
    {
        var (speaker, _) = await AddPlayer(0f);
        await AddHandheld(0.5f, microphone: true);
        await AddHandheld(1f, microphone: true, frequency: 1500);
        var (first, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);
        var (second, _) = await AddPlayer(-Far);
        await AddHandheld(-Far - 1f, speaker: true, frequency: 1500);

        Assert.That(await Routes(speaker, first), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }));
        Assert.That(await Routes(speaker, second), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }));
        Assert.That(await SentOn(speaker), Is.EqualTo(HandheldChannel), "The log names the channel once.");
    }

    [Test]
    public async Task AnIntercomFollowsItsChannel()
    {
        await BuildCorridor();
        var (speaker, speakerBody) = await AddPlayer(0.5f, 0.5f);
        var intercom = await AddIntercom(1, Common, speaker: true, microphone: true);
        await EmbodyClient(Far);
        var listener = ServerSession!;
        await Wear(listener.AttachedEntity!.Value, Security);
        await Pick(listener, Content.Goobstation.Shared._GraveShift.VoiceChat.VoiceRadioSlot.Primary, SecurityChannel);

        Assert.That(await Routes(speaker, listener), Is.Empty, "The intercom is on Common.");

        // Out of an intercom that was switched on before its channel changed, and into it.
        await SelectChannel(intercom, SecurityChannel);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(new[] { VoiceRoute.Radio }));
        Assert.That(await ReadsTyped(speakerBody, intercom, SecurityChannel), Is.True, "Typed.");

        var (talker, _) = await AddWearer(-Far, Security);
        await AlwaysOn(talker, SecurityChannel);
        Assert.That(await Routes(talker, speaker), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }), "From the speaker.");

        await SelectChannel(intercom, Common);
        Assert.That(await Routes(talker, speaker), Is.Empty, "The speaker stayed on the old channel.");
    }

    [Test]
    public async Task AnIntercomCanUseAllItsChannels()
    {
        await BuildCorridor();
        var (speaker, speakerBody) = await AddPlayer(0.5f, 0.5f);
        var intercom = await AddIntercom(1, Common, speaker: true, microphone: true);
        await EmbodyClient(Far);
        var listener = ServerSession!;
        await Wear(listener.AttachedEntity!.Value, Security);
        await Pick(listener, Content.Goobstation.Shared._GraveShift.VoiceChat.VoiceRadioSlot.Primary, SecurityChannel);
        var (talker, _) = await AddWearer(-Far, Security);

        await SelectAll(intercom);
        foreach (var channel in new[] { SecurityChannel, Common })
        {
            await Pick(listener, Content.Goobstation.Shared._GraveShift.VoiceChat.VoiceRadioSlot.Primary, channel);
            Assert.That(await Routes(speaker, listener), Is.EqualTo(new[] { VoiceRoute.Radio }), $"Into it, on {channel}.");
            Assert.That(await ReadsTyped(speakerBody, intercom, channel), Is.True, $"Typed, on {channel}.");
            await AlwaysOn(talker, channel);
            Assert.That(await Routes(talker, speaker), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }), $"Out of it, on {channel}.");
        }

        // With the talk key too.
        await Server.WaitPost(() => Devices.SetMicrophoneEnabled(intercom, null, false, true));
        await OpenIntercom(intercom, speakerBody);
        await Talk(speaker, intercom);
        Assert.That(await SentOn(speaker), Does.Contain(SecurityChannel).And.Contain(Common));
        await Talk(speaker, null);
        await Server.WaitPost(() => Devices.SetMicrophoneEnabled(intercom, null, true, true));

        await SelectChannel(intercom, Common);
        Assert.That(await SentOn(speaker), Is.EqualTo(Common), "One channel again.");
        await AlwaysOn(talker, SecurityChannel);
        Assert.That(await Routes(talker, speaker), Is.Empty);
    }

    [Test]
    public async Task WordsOnSeveralChannelsComeOutOnce()
    {
        await BuildCorridor();
        var (_, speaker) = await AddPlayer(0.5f, 0.5f);
        var sender = await AddIntercom(1, Common, microphone: true);
        var receiver = await AddIntercom(8, Common, speaker: true);
        await EmbodyClient(8.5f, 0.5f);

        foreach (var (send, receive) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            await SelectChannel(sender, Common);
            await SelectChannel(receiver, Common);
            if (send)
                await SelectAll(sender);
            if (receive)
                await SelectAll(receiver);

            var words = $"zebra {send} {receive}";
            var lines = await Read(() => SEntMan.EventBus.RaiseLocalEvent(sender, new ListenEvent(words, speaker)));
            Assert.That(lines.Count(line => line.Message.Contains(words, StringComparison.OrdinalIgnoreCase)), Is.EqualTo(1), words);
        }
    }

    private async Task SelectAll(EntityUid intercom)
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(intercom, new SelectAllIntercomChannelsMessage { Actor = intercom });
            Assert.That(SEntMan.GetComponent<IntercomComponent>(intercom).AllChannels, Is.True);
        });
        await RunTicksSync(5);
    }

    /// <summary>
    /// A changed client can send the messages of a handheld radio's window through any window it has open.
    /// </summary>
    [Test]
    public async Task AnIntercomIgnoresTheMessagesOfHandheldRadios()
    {
        await BuildCorridor();
        var intercom = await AddIntercom(1, Common);
        await Server.WaitAssertion(() =>
        {
            foreach (var key in new Enum[] { IntercomUiKey.Key, WiresUiKey.Key })
            {
                SEntMan.EventBus.RaiseLocalEvent(intercom, new SelectHandheldRadioFrequencyMessage(1500) { Actor = intercom, UiKey = key });
                SEntMan.EventBus.RaiseLocalEvent(intercom, new ToggleHandheldRadioMicMessage(true) { Actor = intercom, UiKey = key });
                SEntMan.EventBus.RaiseLocalEvent(intercom, new ToggleHandheldRadioSpeakerMessage(true) { Actor = intercom, UiKey = key });
            }

            var microphone = SEntMan.GetComponent<RadioMicrophoneComponent>(intercom);
            Assert.That(microphone.Frequency, Is.EqualTo(1459));
            Assert.That(microphone.Enabled, Is.False);
            Assert.That(SEntMan.GetComponent<RadioSpeakerComponent>(intercom).Enabled, Is.False);
        });
    }

    [Test]
    public async Task TheRadioShowIsStillHeard()
    {
        var (host, _) = await AddPlayer(0f);
        var (listener, _) = await AddPlayer(Far);
        await Server.WaitAssertion(() =>
        {
            foreach (var (prototype, x) in new[] { ("ClothingNeckSlayerCoat", 0.5f), ("StationRadioReceiver", Far + 1f) })
            {
                var uid = SEntMan.Spawn(prototype, new Robust.Shared.Map.MapCoordinates(x, 0f, Map));
                if (SEntMan.HasComponent<RadioMicrophoneComponent>(uid))
                    Devices.SetMicrophoneEnabled(uid, null, true, true);
                else
                    Devices.SetSpeakerEnabled(uid, null, true, true);

                SEntMan.EnsureComponent<TelecomExemptComponent>(uid);
                if (SEntMan.HasComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(uid))
                    Power.SetNeedsPower(uid, false);
            }
        });
        await RunTicksSync(5);
        Assert.That((await Routes(host, listener)).Single(), Is.EqualTo(VoiceRoute.RadioSpeaker));
    }
}
