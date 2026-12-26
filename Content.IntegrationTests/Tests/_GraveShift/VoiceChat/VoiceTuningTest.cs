// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Radio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// What is in the primary and secondary slot, and who may change it.
/// </summary>
[TestOf(typeof(VoiceRadioSystem))]
public sealed class VoiceTuningTest : VoiceTuningGameTest
{
    private const string Common = "Common";

    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;

    [Test]
    public async Task StartsOnTheHeadsetsChannelAndClearGoesBackToIt()
    {
        var (session, body) = await AddWearer(0f);
        await AssertTuning(body, Channel, false, null, "at the start");
        await Server.WaitAssertion(() =>
        {
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(tuning.Default, Is.EqualTo(Channel));
                Assert.That(tuning.Channels, Does.Contain(SubChannel).And.Contain(OtherSubChannel));
                Assert.That(tuning.Channels, Does.Contain(Common).And.Contain("VoiceCommon1"), "Voice on Common is on by default.");
                Assert.That(tuning.Channels, Has.None.EqualTo("VoiceSecurity1"));
            });
        });

        await Pick(session, VoiceRadioSlot.Primary, SubChannel);
        await Pick(session, VoiceRadioSlot.Secondary, Channel);
        await AssertTuning(body, SubChannel, true, Channel, "after picking");
        await RunRefresh();
        await AssertTuning(body, SubChannel, true, Channel, "a second later");

        await Pick(session, VoiceRadioSlot.Primary, null);
        await Pick(session, VoiceRadioSlot.Secondary, null);
        await AssertTuning(body, Channel, false, null, "after clearing");
    }

    /// <summary>
    /// A headset with nothing but Common, such as a passenger's, has voice radio without any change of settings.
    /// </summary>
    [Test]
    public async Task APassengersHeadsetTalksOnCommon()
    {
        var (session, body) = await AddWearer(0f, "ClothingHeadsetGrey");
        await AssertTuning(body, Common, false, null, "at the start");
        await Pick(session, VoiceRadioSlot.Secondary, "VoiceCommon1");
        await AssertTuning(body, Common, false, "VoiceCommon1", "after picking");
    }

    [Test]
    public async Task CommonIsTheDefaultOnlyWhileTheServerAllowsIt()
    {
        var (session, body) = await AddPlayer(0f);
        var headset = await Wear(body, "ClothingHeadsetGrey");
        await Server.WaitAssertion(() =>
        {
            var keys = SEntMan.GetComponent<EncryptionKeyHolderComponent>(headset);
            var key = SEntMan.SpawnAtPosition("EncryptionKeySecurity", SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(_containers.Insert(key, keys.KeyContainer), Is.True);
            Assert.That(keys.DefaultChannel, Is.EqualTo(Common));
        });

        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioCommon, false);
        await RunRefresh();
        await AssertTuning(body, "Security", false, null, "with Common off");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Radio.TryTune(session, VoiceRadioSlot.Primary, Common), Is.False);
            Assert.That(Radio.TryTune(session, VoiceRadioSlot.Primary, "VoiceCommon1"), Is.False);
        });

        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioCommon, true);
        await RunRefresh();
        await AssertTuning(body, Common, false, null, "with Common on");
        await Server.WaitAssertion(() =>
        {
            var channels = SEntMan.GetComponent<VoiceTuningComponent>(body).Channels;
            Assert.That(channels, Is.SupersetOf(new[] { "VoiceCommon1", "VoiceCommon2", "VoiceCommon3", "VoiceCommon4" }));
        });

        await Pick(session, VoiceRadioSlot.Secondary, "VoiceCommon2");
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioCommon, false);
        await RunRefresh();
        await AssertTuning(body, "Security", false, null, "with Common off again");
    }

    [Test]
    public async Task AnotherHeadsetKeepsOnlyTheChannelsItHas()
    {
        var (session, body) = await AddWearer(0f);
        await Pick(session, VoiceRadioSlot.Primary, SubChannel);
        await Pick(session, VoiceRadioSlot.Secondary, OtherSubChannel);

        await TakeOff(body);
        await AssertTuning(body, SubChannel, true, OtherSubChannel, "without a headset");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(body).Channels, Is.Empty);
            Assert.That(Radio.TryTune(session, VoiceRadioSlot.Primary, Channel), Is.False);
        });

        await Wear(body, ChiefEngineer);
        await AssertTuning(body, SubChannel, true, OtherSubChannel, "with a headset that has them");

        await Wear(body, Security);
        await AssertTuning(body, "Security", false, null, "with a headset that lacks them");
    }

    [Test]
    public async Task AChannelThatIsAlwaysOnGoesOffWithItsRadio()
    {
        var (session, body) = await AddWearer(0f);
        await AlwaysOn(session, SubChannel);
        await Wear(body, ChiefEngineer);
        await AssertActive(SubChannel, "with a headset that has it");

        // The swap is quicker than the server looks, and must not put the player live on the next channel.
        await Wear(body, Security);
        await AssertTuning(body, "Security", false, null, "with a headset that lacks it");
        await AssertActive(null, "with a headset that lacks it");

        // The player's own change of channel does take it along.
        await AlwaysOn(session, "Security");
        await Pick(session, VoiceRadioSlot.Primary, "VoiceSecurity1");
        await AssertActive("VoiceSecurity1", "after picking another");

        async Task AssertActive(string? channel, string when)
        {
            await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<VoiceRadioComponent>(body).Active, Is.EqualTo(channel), when));
        }
    }

    [Test]
    public async Task ADefaultThatIsAlwaysOnStaysWhenTheDefaultChanges()
    {
        var (session, body) = await AddWearer(0f);
        await AlwaysOn(session, Channel);
        await AssertTuning(body, Channel, false, null, "at the start");

        await Wear(body, "ClothingHeadsetAltCommand");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(body).Default, Is.Not.EqualTo(Channel), "The test needs another default.");
            Assert.That(SEntMan.GetComponent<VoiceRadioComponent>(body).Active, Is.EqualTo(Channel));
        });
        await AssertTuning(body, Channel, true, null, "with another headset");
    }

    [Test]
    public async Task ChoicesOutliveTheHeadsetBesideAnotherRadio()
    {
        var (session, body) = await AddWearer(0f);
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<IntrinsicRadioTransmitterComponent>(body).Channels = ["Syndicate"];
            SEntMan.EnsureComponent<ActiveRadioComponent>(body).Channels = ["Syndicate"];
        });
        await RunRefresh();
        await Pick(session, VoiceRadioSlot.Primary, OtherSubChannel);
        await Pick(session, VoiceRadioSlot.Secondary, SubChannel);

        await TakeOff(body);
        await AssertTuning(body, "Syndicate", false, null, "with only the implant");
        await Wear(body, Headset);
        await AssertTuning(body, OtherSubChannel, true, SubChannel, "with the headset back on");

        // What is picked in between wins, and a headset without the channels ends it.
        await TakeOff(body);
        await Pick(session, VoiceRadioSlot.Secondary, "Syndicate");
        await Wear(body, Headset);
        await AssertTuning(body, OtherSubChannel, true, "Syndicate", "after picking in between");
        await TakeOff(body);
        await Wear(body, Security);
        await Wear(body, Headset);
        await AssertTuning(body, Channel, false, "Syndicate", "after a headset without the channel");
    }

    [Test]
    public async Task ABodyThatOnlyListensStartsOnWhatItHears()
    {
        var (session, body) = await AddPlayer(0f, prototype: "MobCosmicAstralProjection");
        await RunRefresh();
        await AssertTuning(body, "CosmicRadio", false, null, "in the projection");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(body).Channels, Is.Empty);
            Assert.That(Radio.TrySelect(session, "CosmicRadio"), Is.False, "It cannot talk.");
        });
    }

    [Test]
    public async Task ChannelsTheRadioCannotUseAreRefused()
    {
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioCommon, false);
        var (session, body) = await AddWearer(0f);
        await Server.WaitAssertion(() =>
        {
            foreach (var channel in new[]
                     {
                         "Security", "VoiceSecurity1", "Syndicate", Common, "NoSuchChannel", string.Empty,
                         new string('a', VoiceChannels.MaxIdLength + 1), Channel.ToLowerInvariant(),
                     })
            {
                Assert.That(Radio.TryTune(session, VoiceRadioSlot.Primary, channel), Is.False, $"Primary '{channel}'");
                Assert.That(Radio.TryTune(session, VoiceRadioSlot.Secondary, channel), Is.False, $"Secondary '{channel}'");
                Assert.That(Radio.TrySelect(session, channel), Is.False, $"Always on '{channel}'");
            }

            Assert.That(Radio.TryTune(session, (VoiceRadioSlot) 7, SubChannel), Is.False);
            Assert.That(SEntMan.GetComponent<VoiceRadioComponent>(body).Active, Is.Null);
        });
        await AssertTuning(body, Channel, false, null, "after bad requests");

        // An ordinary ghost has slots for the channel of the dead only.
        var (ghost, ghostBody) = await AddPlayer(0f, prototype: Ghost);
        await RunRefresh();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(ghostBody).Channels, Is.EqualTo(new[] { VoiceChannels.Dead }));
            Assert.That(Radio.TryTune(ghost, VoiceRadioSlot.Primary, Channel), Is.False);
            Assert.That(Radio.TrySelect(ghost, Channel), Is.False);
        });
    }

    [Test]
    public async Task TheClientsRequestsAreCheckedToo()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);

        await Send(new VoiceTuneEvent(VoiceRadioSlot.Primary, "Syndicate"));
        await Send(new VoiceTuneEvent((VoiceRadioSlot) 7, SubChannel));
        await Send(new VoiceRadioSelectEvent("Syndicate"));
        await AssertTuning(body, Channel, false, null, "after bad requests");
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<VoiceRadioComponent>(body).Active, Is.Null));

        await Send(new VoiceTuneEvent(VoiceRadioSlot.Primary, SubChannel));
        await Send(new VoiceTuneEvent(VoiceRadioSlot.Secondary, OtherSubChannel));
        await Send(new VoiceRadioSelectEvent(OtherSubChannel));
        await AssertTuning(body, SubChannel, true, OtherSubChannel, "after good requests");

        await Client.WaitAssertion(() =>
        {
            var tuning = CEntMan.GetComponent<VoiceTuningComponent>(Client.AttachedEntity!.Value);
            Assert.Multiple(() =>
            {
                Assert.That(tuning.Primary, Is.EqualTo(SubChannel));
                Assert.That(tuning.Secondary, Is.EqualTo(OtherSubChannel));
                Assert.That(CEntMan.GetComponent<VoiceRadioComponent>(Client.AttachedEntity!.Value).Active, Is.EqualTo(OtherSubChannel));
            });
        });

        async Task Send(EntityEventArgs message)
        {
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(message));
            await RunTicksSync(10);
        }
    }

    [Test]
    public async Task OnlySoManyChangesASecond()
    {
        var (session, body) = await AddWearer(0f);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < VoiceRadioSystem.MaxChangesPerSecond; i++)
            {
                Assert.That(Radio.TryTune(session, VoiceRadioSlot.Primary, i % 2 == 0 ? SubChannel : OtherSubChannel), Is.True, $"Change {i}");
            }

            Assert.That(Radio.TryTune(session, VoiceRadioSlot.Primary, Channel), Is.False);
            Assert.That(Radio.TrySelect(session, Channel), Is.False);
        });
        await AssertTuning(body, OtherSubChannel, true, null, "after too many changes");

        await Task.Delay(1200);
        await Pick(session, VoiceRadioSlot.Primary, SubChannel);
    }

    [Test]
    public async Task ANewBodyStartsFresh()
    {
        var (session, body) = await AddWearer(0f);
        await Pick(session, VoiceRadioSlot.Primary, SubChannel);
        await Pick(session, VoiceRadioSlot.Secondary, OtherSubChannel);

        var other = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            other = SpawnBody(Human, 2f);
            Assert.That(Players.SetAttachedEntity(session, other, true), Is.True);
        });
        await Wear(other, Headset);

        await AssertTuning(other, Channel, false, null, "in the new body");
        await AssertTuning(body, SubChannel, true, OtherSubChannel, "in the old body");
    }
}
