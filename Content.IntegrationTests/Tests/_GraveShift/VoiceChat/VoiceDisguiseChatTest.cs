// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common.Barks;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared.TapeRecorder;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Chat;
using Content.Shared.Chat.RadioIconsEvents;
using Content.Shared.Radio.Components;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The disguise in typed chat.
/// </summary>
[TestOf(typeof(VoiceDisguiseSystem))]
public sealed class VoiceDisguiseChatTest : VoiceDisguiseGameTest
{
    private const string Words = "reactor is humming";

    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;
    [SidedDependency(Side.Server)] private ChatSystem _chat = default!;
    [SidedDependency(Side.Server)] private IChatManager _chatManager = default!;
    [SidedDependency(Side.Server)] private RadioSystem _radio = default!;

    // A whisper is clear within 2 tiles and muffled within 5.
    [TestCase(InGameICChatType.Speak, 2f, ChatChannel.Local)]
    [TestCase(InGameICChatType.Whisper, 1f, ChatChannel.Whisper)]
    [TestCase(InGameICChatType.Whisper, 4f, ChatChannel.Whisper)]
    public async Task SpeechShowsTheName(InGameICChatType type, float distance, ChatChannel channel)
    {
        await EmbodyClient(distance);
        var (session, body) = await AddDisguiser(0f);

        // A muffled whisper shows the face, not the voice, so only the others are looked at here.
        var before = await Say();
        if (distance < 3f)
            Assert.That(before.WrappedMessage, Does.Contain(RealName));

        await SwitchOn(session);
        var line = await Say();
        Assert.That(line.WrappedMessage, Does.Contain(FakeName));
        AssertNoRealName([line]);

        await SwitchOff(session);
        Assert.That((await Say()).WrappedMessage, Does.Not.Contain(FakeName));

        async Task<ChatMessage> Say()
        {
            var lines = await Read(() => _chat.TrySendInGameICMessage(body, Words, type, false));
            var spoken = lines.Where(message => message.Channel == channel).ToList();
            Assert.That(spoken, Has.Count.EqualTo(1));
            return spoken[0];
        }
    }

    /// <summary>
    /// An empty sender must not be the sign of a disguise, so nobody's radio message names its sender.
    /// </summary>
    [Test]
    public async Task RadioTextLeadsPlayersToNobody()
    {
        var listener = await EmbodyClient(Far);
        var listenerHeadset = await Wear(listener, Syndicate);
        var (session, body) = await AddDisguiser(0f);
        var headset = await Wear(body, Syndicate);

        await AsPlayer(async () =>
        {
            var before = await Transmit(body, headset);
            Assert.That(before.WrappedMessage, Does.Contain(RealName));
            AssertNobody(before);

            await SwitchOn(session);
            var line = await Transmit(body, headset);
            Assert.That(line.WrappedMessage, Does.Contain(FakeName));
            AssertNoRealName([line]);
            AssertNobody(line);
            Assert.That(line.SenderKey, Is.Not.EqualTo(before.SenderKey), "The key links two messages of one person.");

            // Players know their own messages, or their chat would ping them.
            var own = await Transmit(listener, listenerHeadset);
            Assert.That(own.SenderEntity, Is.EqualTo(SEntMan.GetNetEntity(listener)));
        });

        void AssertNobody(ChatMessage message)
        {
            Assert.That(message.SenderEntity, Is.EqualTo(NetEntity.Invalid));
            Assert.That(message.SenderKey, Is.Negative);
            Assert.That(message.WrappedMessage, Does.Contain("entity=\"0\"").And.Not.Contain($"entity=\"{SEntMan.GetNetEntity(body)}\""));
        }
    }

    [Test]
    public async Task RadioTextLeadsAdminsToTheSpeaker()
    {
        var listener = await EmbodyClient(Far);
        await Wear(listener, Syndicate);
        var (session, body) = await AddDisguiser(0f);
        var headset = await Wear(body, Syndicate);
        await SwitchOn(session);

        // The test client plays on the same machine as the server, which makes it a host.
        await Server.WaitAssertion(() => Assert.That(_admins.IsAdmin(ServerSession!), Is.True));
        var line = await Transmit(body, headset);
        var sender = SEntMan.GetNetEntity(body);
        Assert.That(line.SenderEntity, Is.EqualTo(sender));
        Assert.That(line.WrappedMessage, Does.Contain($"[textlink=\"{FakeName}\" entity=\"{sender}\""));
        AssertNoRealName([line]);
    }

    [Test]
    public async Task ErasingAPlayerDeletesTheirRadioText()
    {
        var listener = await EmbodyClient(Far);
        await Wear(listener, Syndicate);
        var (session, body) = await AddDisguiser(0f);
        var headset = await Wear(body, Syndicate);
        var (_, other) = await AddWearer(1f, Syndicate);
        var otherHeadset = SEntMan.GetComponent<WearingHeadsetComponent>(other).Headset;

        await AsPlayer(async () =>
        {
            await Client.WaitPost(() => History().Clear());
            await Server.WaitPost(() =>
            {
                // As for every player who types. The server refuses typed text from a dummy player, who has no mind.
                _chatManager.EnsurePlayer(session.UserId)!.AddEntity(SEntMan.GetNetEntity(body));
                _chat.TrySendInGameICMessage(body, $":t {Words} one", InGameICChatType.Speak, false);
            });
            await RunTicksSync(10);
            await SwitchOn(session);
            await Server.WaitPost(() =>
            {
                _radio.SendRadioMessage(body, $"{Words} two", "Syndicate", headset);
                _radio.SendRadioMessage(other, $"{Words} three", "Syndicate", otherHeadset);
            });
            await RunTicksSync(10);
            Assert.That(await RadioLines(), Has.Count.EqualTo(3));

            await Server.WaitPost(() => _chatManager.DeleteMessagesBy(session.UserId));
            await RunTicksSync(10);
            var left = await RadioLines();
            Assert.That(left, Has.Count.EqualTo(1));
            Assert.That(left[0], Does.Contain("three").IgnoreCase);
        });

        async Task<List<string>> RadioLines()
        {
            var lines = new List<string>();
            await Client.WaitPost(() => lines = History()
                .Where(line => line.Msg.Channel == ChatChannel.Radio)
                .Select(line => line.Msg.Message)
                .ToList());
            return lines;
        }
    }

    private async Task<ChatMessage> Transmit(EntityUid body, EntityUid headset)
    {
        var lines = await Read(() => _radio.SendRadioMessage(body, Words, "Syndicate", headset));
        var heard = lines.Where(message => message.Channel == ChatChannel.Radio).ToList();
        Assert.That(heard, Has.Count.EqualTo(1));
        return heard[0];
    }

    /// <summary>
    /// Runs something while the test client is no admin. Other tests use the same client.
    /// </summary>
    private async Task AsPlayer(Func<Task> action)
    {
        await Server.WaitPost(() => _admins.DeAdmin(ServerSession!));
        await RunTicksSync(5);
        try
        {
            await action();
        }
        finally
        {
            await Server.WaitPost(() => _admins.ReAdmin(ServerSession!));
            await RunTicksSync(5);
        }
    }

    [Test]
    public async Task ATapeKeepsTheShownPerson()
    {
        var (session, body) = await AddPlayer(0f, prototype: "MobReptilian");
        await Wear(body, Syndicate);
        await Server.WaitPost(() => Metadata.SetEntityName(body, RealName));
        await SwitchOn(session);

        await Server.WaitAssertion(() =>
        {
            var recorder = SEntMan.SpawnAtPosition("TapeRecorderFilled", SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording) { UiKey = TapeRecorderUIKey.Key });
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ListenEvent(Words, body));

            var tape = SEntMan.AllEntities<TapeCassetteComponent>().Single(entity => entity.Comp.Buffer.Count > 0);
            var entry = tape.Comp.Buffer.Single();
            Assert.That((entry.Name, entry.Verb?.Id), Is.EqualTo((FakeName, SharedChatSystem.DefaultSpeechVerb.Id)));

            // A recorder that is deleted while it runs plays a sound in the middle of that, which is an error.
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Stopped) { UiKey = TapeRecorderUIKey.Key });
        });
    }

    [Test]
    public async Task ABarkBelongsToTheShownPerson()
    {
        await OverrideCVar(Side.Server, GoobCVars.BarksEnabled, true);
        await EmbodyClient(2f);
        var (session, body) = await AddDisguiser(0f);

        // A voice of the character's own that no made-up name can lead to.
        var own = string.Empty;
        await Server.WaitPost(() =>
        {
            own = SProtoMan.EnumeratePrototypes<BarkPrototype>().First(bark => !bark.RoundStart || bark.SpeciesWhitelist != null).ID;
            SEntMan.EnsureComponent<SpeechSynthesisComponent>(body).VoicePrototypeId = own;
        });

        var barks = new List<string?>();
        var network = Client.ResolveDependency<IEntityNetworkManager>();
        void OnMessage(object? sender, object message)
        {
            if (message is PlayBarkEvent bark)
                barks.Add(bark.Voice);
        }

        await Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            Assert.That(await Bark(), Is.EqualTo(own));
            await SwitchOn(session);
            var shown = await Bark();
            Assert.That(shown, Is.Not.Null.And.Not.EqualTo(own));
            Assert.That(await Bark(), Is.EqualTo(shown), "The same name has to sound the same.");
        }
        finally
        {
            await Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
        }

        async Task<string?> Bark()
        {
            await Client.WaitPost(() => barks.Clear());
            await Server.WaitPost(() => _chat.TrySendInGameICMessage(body, Words, InGameICChatType.Speak, false));
            await RunTicksSync(10);

            string?[] heard = [];
            await Client.WaitPost(() => heard = barks.ToArray());
            Assert.That(heard, Has.Length.EqualTo(1));
            return heard[0];
        }
    }

    [Test]
    public async Task StyleHidesJobSpeciesAndAccent()
    {
        var (session, body) = await AddPlayer(0f, prototype: "MobReptilian");
        await Wear(body, Syndicate);
        await Server.WaitPost(() => SEntMan.EnsureComponent<LizardAccentComponent>(body));

        await AssertStyle("JobIconCaptain", "Reptilian", true, "never used");
        await SwitchOn(session);
        await AssertStyle("JobIconNoId", SharedChatSystem.DefaultSpeechVerb.Id, false, "switched on");
        await Change(() => Disguise.TrySetStyle(session, false, "Robotic", "JobIconChaplain"));
        await AssertStyle("JobIconChaplain", "Robotic", true, "picked");
        await SwitchOff(session);
        await AssertStyle("JobIconCaptain", "Reptilian", true, "switched off");

        const string sentence = "sister sees six ships";

        async Task AssertStyle(string icon, string verb, bool accent, string when)
        {
            await Server.WaitAssertion(() =>
            {
                var iconEv = new TransformSpeakerJobIconEvent(body, "JobIconCaptain", "Captain");
                SEntMan.EventBus.RaiseLocalEvent(body, iconEv);
                var nameEv = new TransformSpeakerNameEvent(body, RealName);
                SEntMan.EventBus.RaiseLocalEvent(body, nameEv);
                var speechEv = new TransformSpeechEvent(body, sentence);
                SEntMan.EventBus.RaiseLocalEvent(body, speechEv, true);

                Assert.Multiple(() =>
                {
                    Assert.That(iconEv.JobIcon.Id, Is.EqualTo(icon), when);
                    Assert.That(_chat.GetSpeechVerb(body, sentence, nameEv).ID, Is.EqualTo(verb), when);
                    Assert.That(speechEv.Message != sentence, Is.EqualTo(accent), when);
                });
            });
        }
    }
}
