// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Server._GraveShift.NanoChat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Implants;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.NanoChat;

/// <summary>
/// The voice disguiser in a NanoChat call.
/// </summary>
[TestOf(typeof(NanoChatCallSystem))]
public sealed class NanoChatCallDisguiseTest : NanoChatGameTest
{
    private const string RealName = "Quentin Truename";
    private const string FakeName = "Olga Madeup";
    private const string Words = "reactor is humming";

    [SidedDependency(Side.Server)] private ChatSystem _chat = default!;
    [SidedDependency(Side.Server)] private MetaDataSystem _metadata = default!;
    [SidedDependency(Side.Server)] private SharedSubdermalImplantSystem _implants = default!;
    [SidedDependency(Side.Server)] private VoiceDisguiseSystem _disguise = default!;

    private readonly List<MsgVoiceSpeakerInfo> _infos = new();

    [TearDown]
    public async Task StopReadingInfos()
    {
        await Client.WaitPost(() => ClientVoice.SpeakerInfoReceived -= OnInfo);
    }

    private void OnInfo(MsgVoiceSpeakerInfo message)
    {
        _infos.Add(message);
    }

    [Test]
    public async Task TheOtherSideGetsTheShownPerson()
    {
        var client = await AddClientPerson(30f, "Adam Called");
        var caller = await AddPerson(0f, "Mara Caller");
        await Server.WaitAssertion(() =>
        {
            _metadata.SetEntityName(caller.Body, RealName);
            _implants.AddImplant(caller.Body, "VoiceMaskImplant");
            Assert.That(_disguise.TrySetName(caller.Session!, FakeName), Is.True);
            Assert.That(_disguise.TrySwitch(caller.Session!, true), Is.True);
        });
        await Connect(caller, client);
        await Client.WaitPost(() => ClientVoice.SpeakerInfoReceived += OnInfo);

        var frames = await Speak(caller.Session!);
        Assert.That(frames, Has.Count.EqualTo(1));
        Assert.That(frames[0].Route, Is.EqualTo(VoiceRoute.Call));
        await Client.WaitAssertion(() =>
            Assert.That(_infos.Where(info => info.Speaker == frames[0].Speaker).Select(info => info.Name), Is.EqualTo(new[] { FakeName })));

        await Client.WaitPost(() => History().Clear());
        await Server.WaitPost(() => _chat.TrySendInGameICMessage(caller.Body, $"the {Words}", InGameICChatType.Speak, false));
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var lines = History().Select(line => line.Msg.WrappedMessage).Where(text => text.Contains(Words)).ToList();
            Assert.That(lines, Has.Count.EqualTo(1));
            Assert.That(lines[0], Does.Contain(FakeName).And.Not.Contain(RealName));
        });
    }

    private List<(Robust.Shared.Timing.GameTick Tick, ChatMessage Msg)> History()
    {
        return Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
    }
}
