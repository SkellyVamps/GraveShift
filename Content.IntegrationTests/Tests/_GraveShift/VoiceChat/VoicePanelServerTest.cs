// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// What the server tells a client with the voice panel, and what it keeps to itself.
/// </summary>
[TestOf(typeof(VoicePanelSystem))]
public sealed class VoicePanelServerTest : VoiceTuningGameTest
{
    private const string SyndicateChannel = "Syndicate";

    [SidedDependency(Side.Server)] private VoicePanelSystem _panel = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private SharedInteractionSystem _interaction = default!;

    private readonly List<object> _messages = new();
    private readonly List<MsgVoiceSpeakerInfo> _infos = new();

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.ReceivedSystemMessage += OnMessage;
            ClientVoice.SpeakerInfoReceived += OnInfo;
        });
    }

    [TearDown]
    public async Task StopReadingMessages()
    {
        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.ReceivedSystemMessage -= OnMessage;
            ClientVoice.SpeakerInfoReceived -= OnInfo;
        });
    }

    private void OnMessage(object? sender, object message)
    {
        _messages.Add(message);
    }

    private void OnInfo(MsgVoiceSpeakerInfo message)
    {
        _infos.Add(message);
    }

    [Test]
    public async Task EveryListenerIsCountedOnce()
    {
        var client = await EmbodyClient(0f);
        await Wear(client, Headset);
        var (both, _) = await AddWearer(1f);
        await Pick(both, VoiceRadioSlot.Secondary, Channel);
        var (other, otherBody) = await AddWearer(2f);
        await Pick(other, VoiceRadioSlot.Primary, SubChannel);
        await Pick(other, VoiceRadioSlot.Secondary, Channel);
        await AddPlayer(3f, prototype: Ghost);

        Assert.That(await Count(Channel), Is.EqualTo(3));
        Assert.That(await Count(SubChannel), Is.EqualTo(1));

        // Someone with the ear off is still on the channel.
        await SetEars(true, true);
        Assert.That(await Count(Channel), Is.EqualTo(3));

        // Without a headset the channels are only remembered.
        await TakeOff(otherBody);
        Assert.That(await Count(Channel), Is.EqualTo(2));
        Assert.That(await Count(SubChannel), Is.Zero);

        async Task<int> Count(string channel)
        {
            var counts = new Dictionary<string, int>();
            await Server.WaitPost(() => _panel.CountListeners(counts));
            return counts.GetValueOrDefault(channel);
        }
    }

    [Test]
    public async Task TheAnswerNamesOnlyTheAskersChannels()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        await AddWearer(1f, Syndicate);
        await AddWearer(2f, Security);
        await Server.WaitAssertion(() =>
        {
            var counts = new Dictionary<string, int>();
            _panel.CountListeners(counts);
            Assert.That(counts.GetValueOrDefault(SyndicateChannel), Is.EqualTo(1), "Nobody is on the Syndicate's channel, so this proves nothing.");
        });

        // Another test may have asked with this client a moment ago, and counts are kept for a second.
        await Task.Delay(1200);
        var answers = await Ask(2);
        Assert.That(answers, Has.Count.EqualTo(1), "Asking twice at once is answered once.");
        await Server.WaitAssertion(() =>
        {
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(body);
            var own = tuning.Channels.Concat(tuning.Listen).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(own, Does.Not.Contain(SyndicateChannel));
                Assert.That(answers[0].Counts.Keys, Is.SubsetOf(own));
                Assert.That(answers[0].Counts.GetValueOrDefault(Channel), Is.EqualTo(1));
                Assert.That(answers[0].Unreachable, Is.Empty, "This headset needs no server.");
            });
        });

        // The map has no telecommunications server, and an ordinary headset needs one.
        await Wear(body, Headset, exempt: false);
        await Task.Delay(1200);
        answers = await Ask(1);
        Assert.That(answers, Has.Count.EqualTo(1));
        Assert.That(answers[0].Unreachable, Does.Contain(Channel).And.Contain(SubChannel));
        Assert.That(answers[0].Unreachable, Does.Not.Contain(SyndicateChannel).And.Not.Contain("Security"));
    }

    [Test]
    public async Task ABystanderIsNotToldTheChannel()
    {
        var body = await EmbodyClient(1f);
        var (speaker, _) = await AddWearer(0f, Syndicate);
        await AlwaysOn(speaker, SyndicateChannel);

        await ForgetMessages();
        Assert.That(await Speak(speaker), Is.Not.Empty);
        var infos = await Infos();
        Assert.That(infos, Is.Not.Empty);
        Assert.That(infos.Select(info => info.Channel), Has.All.Empty);

        // The speaker is told their own.
        await Wear(body, Syndicate);
        await AlwaysOn(ServerSession!, SyndicateChannel);
        await ForgetMessages();
        await Speak(ServerSession!);
        Assert.That((await Infos()).Select(info => info.Channel), Does.Contain(SyndicateChannel));
    }

    /// <summary>
    /// Only the worn headset opens the panel. Using one in the hand, with either key, swaps it with the worn one.
    /// </summary>
    [Test]
    public async Task OnlyTheWornHeadsetOpensThePanel()
    {
        var body = await EmbodyClient(0f);
        var first = EntityUid.Invalid;
        var second = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            first = SEntMan.SpawnAtPosition(Headset, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            second = SEntMan.SpawnAtPosition(Headset, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(_hands.TryPickupAnyHand(body, first), Is.True);
            _interaction.UseInHandInteraction(body, first);
            AssertWorn(first, "the use key puts it on");

            Assert.That(_hands.TryPickupAnyHand(body, second), Is.True);
            _interaction.UseInHandInteraction(body, second);
            AssertWorn(second, "the use key swaps");
            Assert.That(_hands.IsHolding(body, first), Is.True);

            _interaction.InteractionActivate(body, first);
            AssertWorn(first, "the activate key swaps");
            Assert.That(_hands.IsHolding(body, second), Is.True);
        });
        await RunTicksSync(10);
        Assert.That(await Opened(), Is.Zero, "Swapping headsets opened the panel.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_interaction.InteractionActivate(body, first), Is.True);
            AssertWorn(first, "opening the panel leaves it on");
        });
        await RunTicksSync(10);
        Assert.That(await Opened(), Is.EqualTo(1));

        void AssertWorn(EntityUid headset, string when)
        {
            Assert.That(Inventory.TryGetSlotEntity(body, "ears", out var worn), Is.True, when);
            Assert.That(worn, Is.EqualTo(headset), when);
        }

        async Task<int> Opened()
        {
            return (await Received<VoiceChannelsOpenEvent>()).Count;
        }
    }

    private async Task<List<VoiceChannelCountsEvent>> Ask(int times)
    {
        await ForgetMessages();
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < times; i++)
            {
                CEntMan.EntityNetManager.SendSystemNetworkMessage(new VoiceChannelCountsRequestEvent());
            }
        });
        await RunTicksSync(10);
        return await Received<VoiceChannelCountsEvent>();
    }

    private async Task ForgetMessages()
    {
        await Client.WaitPost(() =>
        {
            _messages.Clear();
            _infos.Clear();
        });
    }

    private async Task<List<T>> Received<T>()
    {
        var received = new List<T>();
        await Client.WaitPost(() => received = _messages.OfType<T>().ToList());
        return received;
    }

    private async Task<List<MsgVoiceSpeakerInfo>> Infos()
    {
        var infos = new List<MsgVoiceSpeakerInfo>();
        await Client.WaitPost(() => infos = _infos.ToList());
        return infos;
    }
}
