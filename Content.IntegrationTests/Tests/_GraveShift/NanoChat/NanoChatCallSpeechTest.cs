// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Server._GraveShift.NanoChat;
using Content.Goobstation.Shared._GraveShift.NanoChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.NanoChat;

/// <summary>
/// Who hears and reads what is said in a NanoChat call.
/// </summary>
[TestOf(typeof(NanoChatCallSystem))]
public sealed class NanoChatCallSpeechTest : NanoChatGameTest
{
    private const string Words = "reactor is humming";

    [SidedDependency(Side.Server)] private ChatSystem _chat = default!;

    [TearDown]
    public async Task ReleaseRadioKey()
    {
        // The server remembers the key for the player, and other tests use the same client.
        await HoldRadioKey(false);
    }

    [Test]
    public async Task VoiceGoesToTheOtherPersonOnly()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        var nearCaller = await AddPerson(3f, "Bert Near");
        var nearCallee = await AddPerson(33f, "Zoe Near");

        Assert.That(await Ring(caller, callee), Is.True);
        Assert.That(await Audience(caller.Session!, callee.Session!), Is.Empty, "The voice went through while it was ringing.");
        await Server.WaitAssertion(() => Assert.That(Calls.Accept(callee.Body), Is.True));

        foreach (var (speaker, listener) in new[] { (caller, callee), (callee, caller) })
        {
            var entries = await Audience(speaker.Session!, listener.Session!);
            Assert.That(entries.Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Call }));
        }

        // Bystanders hear the person beside them as always, and nothing of the other side.
        var direct = await Audience(caller.Session!, nearCaller.Session!);
        Assert.That(direct.Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Direct }));
        Assert.That(await Audience(caller.Session!, nearCallee.Session!), Is.Empty);
        Assert.That(await Audience(callee.Session!, nearCaller.Session!), Is.Empty);

        await Server.WaitPost(() => Calls.HangUp(caller.Body));
        Assert.That(await Audience(caller.Session!, callee.Session!), Is.Empty, "The voice went through after the call.");
    }

    [Test]
    public async Task SideBySideTheVoiceIsHeardOnce()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(3f, "Adam Called");
        var bystander = await AddPerson(8f, "Bert Near");
        await Connect(caller, callee);

        // Talk carries 10 tiles, a whisper 3. Past half of that the voice is faint, so the call takes over.
        foreach (var (mode, distance, route) in new[]
                 {
                     (VoiceTalkMode.Talk, 4f, VoiceRoute.Direct),
                     (VoiceTalkMode.Talk, 6f, VoiceRoute.Call),
                     (VoiceTalkMode.Whisper, 1f, VoiceRoute.Direct),
                     (VoiceTalkMode.Whisper, 2f, VoiceRoute.Call),
                 })
        {
            await SetMode(caller.Session!, mode);
            await Move(callee.Body, distance);
            var entries = await Audience(caller.Session!, callee.Session!);
            Assert.That(entries.Select(entry => entry.Route), Is.EqualTo(new[] { route }), $"{mode} at {distance}.");
        }

        await SetMode(caller.Session!, VoiceTalkMode.Talk);
        var direct = await Audience(caller.Session!, bystander.Session!);
        Assert.That(direct.Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Direct }));
    }

    [Test]
    public async Task TheRadioKeyKeepsTheVoiceOutOfTheCall()
    {
        var client = await AddClientPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(client, callee);
        Assert.That((await Audience(client.Session!, callee.Session!)).Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Call }));

        await HoldRadioKey(true);
        Assert.That(await Audience(client.Session!, callee.Session!), Is.Empty);

        await HoldRadioKey(false);
        Assert.That((await Audience(client.Session!, callee.Session!)).Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Call }));

        // A channel that is always on goes along with the call.
        await StartVoiceRadio();
        await WearHeadsets(client.Body, callee.Body);
        await Tune(client.Body);
        Assert.That((await Audience(client.Session!, callee.Session!)).Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Call }));

        await HoldRadioKey(true);
        Assert.That((await Audience(client.Session!, callee.Session!)).Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Radio }));
        await HoldRadioKey(false);
    }

    [Test]
    public async Task ARadioInTheHandOnlyListensInOnTheCall()
    {
        var client = await AddClientPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(client, callee);
        await StartVoiceRadio();
        var radio = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            radio = SEntMan.SpawnAtPosition("RadioHandheld", SEntMan.GetComponent<TransformComponent>(client.Body).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(client.Body, radio), Is.True);
        });
        await RunTicksSync(5);

        // The key for local talk also reaches the radio, and the call still gets the voice.
        await Client.WaitPost(() => ClientVoice.SendPushToTalk(true, false));
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Voice.HoldDevice(client.Session!, radio);
            Assert.That(Voice.GetLogChannel(client.Session!).Split('\n'), Is.EqualTo(new[] { "Handheld", SEntMan.GetComponent<MetaDataComponent>(callee.Body).EntityName }));
        });
        Assert.That((await Audience(client.Session!, callee.Session!)).Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Call }));

        // The radio's own key keeps it out.
        await Client.WaitPost(() => ClientVoice.SendPushToTalk(false, false));
        await RunTicksSync(10);
        Assert.That(await Audience(client.Session!, callee.Session!), Is.Empty);
        await Server.WaitPost(() => Voice.HoldDevice(client.Session!, null));
    }

    private async Task HoldRadioKey(bool held)
    {
        await Client.WaitPost(() => ClientVoice.SendPushToTalk(held, true));
        await RunTicksSync(10);
    }

    [Test]
    public async Task TheClientHearsTheOtherSide()
    {
        var client = await AddClientPerson(30f, "Adam Called");
        var caller = await AddPerson(0f, "Mara Caller");
        await Connect(caller, client);

        var frames = await Speak(caller.Session!);
        Assert.That(frames, Has.Count.EqualTo(1));
        Assert.That(frames[0].Route, Is.EqualTo(VoiceRoute.Call));
        Assert.That(frames[0].Global, Is.True);
    }

    [Test]
    public async Task ABystanderReceivesNothingOfTheOtherSide()
    {
        var caller = await AddPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await EmbodyClient(32f);
        await Connect(caller, callee);

        Assert.That(await Speak(caller.Session!), Is.Empty);
        Assert.That((await Speak(callee.Session!)).Select(frame => frame.Route), Is.EqualTo(new[] { VoiceRoute.Direct }));

        Assert.That(await Say(caller, InGameICChatType.Speak), Is.Empty);
        Assert.That(await Say(callee, InGameICChatType.Speak), Is.EqualTo(new[] { ChatChannel.Local }));
    }

    [Test]
    public async Task TypedSpeechReachesTheOtherSideOnce()
    {
        var client = await AddClientPerson(30f, "Adam Called");
        var caller = await AddPerson(0f, "Mara Caller");

        Assert.That(await Say(caller, InGameICChatType.Speak), Is.Empty, "Heard 30 tiles away without a call.");
        await Connect(caller, client);

        Assert.That(await Say(caller, InGameICChatType.Speak), Is.EqualTo(new[] { ChatChannel.Radio }));
        Assert.That(await Say(caller, InGameICChatType.Whisper), Is.EqualTo(new[] { ChatChannel.Radio }));
        // Emotes are seen, not heard.
        Assert.That(await Say(caller, InGameICChatType.Emote), Is.Empty);

        // At the very edge of the local chat, which counts the last tile in.
        await Move(client.Body, 10f);
        Assert.That(await Say(caller, InGameICChatType.Speak), Is.EqualTo(new[] { ChatChannel.Local }));
        await Move(client.Body, 2f);
        Assert.That(await Say(caller, InGameICChatType.Whisper), Is.EqualTo(new[] { ChatChannel.Whisper }));

        // Beside each other the local chat is enough.
        await Move(client.Body, 1f);
        Assert.That(await Say(caller, InGameICChatType.Speak), Is.EqualTo(new[] { ChatChannel.Local }));
        Assert.That(await Say(caller, InGameICChatType.Whisper), Is.EqualTo(new[] { ChatChannel.Whisper }));
    }

    [Test]
    public void ARecordingNamesBothPeople()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(NanoChatCallLog.Split(NanoChatCallLog.Join("Engineering", "Adam Called")), Is.EqualTo(("Engineering", "Adam Called")));
            Assert.That(NanoChatCallLog.Split(NanoChatCallLog.Join(string.Empty, "Adam Called")), Is.EqualTo((string.Empty, "Adam Called")));
            Assert.That(NanoChatCallLog.Split(NanoChatCallLog.Join("Engineering", null)), Is.EqualTo(("Engineering", (string?) null)));
        }
    }

    /// <summary>
    /// Says a sentence and returns the chat channels on which the test client read it.
    /// </summary>
    private async Task<List<ChatChannel>> Say(Person speaker, InGameICChatType type)
    {
        await Client.WaitPost(() => History().Clear());
        await Server.WaitPost(() => _chat.TrySendInGameICMessage(speaker.Body, $"the {Words}", type, false));
        await RunTicksSync(10);

        var channels = new List<ChatChannel>();
        await Client.WaitPost(() => channels = History()
            .Where(line => line.Msg.Message.Contains(Words))
            .Select(line => line.Msg.Channel)
            .ToList());
        return channels;
    }

    private List<(Robust.Shared.Timing.GameTick Tick, ChatMessage Msg)> History()
    {
        return Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
    }
}
