// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Chat;
using Content.Shared.Implants;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// People with a voice disguiser, and what the test client gets to know about them.
/// </summary>
public abstract class VoiceDisguiseGameTest : VoiceTuningGameTest
{
    protected const string RealName = "Quentin Truename";
    protected const string FakeName = "Olga Madeup";
    protected const string Implant = "VoiceMaskImplant";
    protected const string Mask = "ClothingMaskGasVoiceChameleon";

    [SidedDependency(Side.Server)] protected VoiceDisguiseSystem Disguise = default!;
    [SidedDependency(Side.Server)] protected SharedSubdermalImplantSystem Implants = default!;
    [SidedDependency(Side.Server)] protected MetaDataSystem Metadata = default!;

    protected readonly List<MsgVoiceSpeakerInfo> Infos = new();

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Client.WaitPost(() => ClientVoice.SpeakerInfoReceived += OnInfo);
    }

    [TearDown]
    public async Task StopReadingInfos()
    {
        await Client.WaitPost(() => ClientVoice.SpeakerInfoReceived -= OnInfo);
    }

    private void OnInfo(MsgVoiceSpeakerInfo message)
    {
        Infos.Add(message);
    }

    /// <summary>
    /// A player with a Syndicate headset, whose real name is easy to find in a message.
    /// </summary>
    protected async Task<(ICommonSession Session, EntityUid Body)> AddDisguiser(float x, string headset = Syndicate)
    {
        var (session, body) = await AddWearer(x, headset);
        await Server.WaitPost(() => Metadata.SetEntityName(body, RealName));
        return (session, body);
    }

    /// <summary>
    /// Asks for a change that has to work. The server takes only a few in a second of real time.
    /// </summary>
    protected async Task Change(Func<bool> request, string what = "The change was refused.")
    {
        var done = false;
        await Server.WaitPost(() => done = request());
        if (!done)
        {
            await Task.Delay(1100);
            await Server.WaitPost(() => done = request());
        }

        Assert.That(done, Is.True, what);
        await RunTicksSync(5);
    }

    /// <summary>
    /// Asks for a change that has to be refused, and not because there were too many.
    /// </summary>
    protected async Task Refuse(Func<bool> request, string what)
    {
        await Task.Delay(1100);
        await Server.WaitAssertion(() => Assert.That(request(), Is.False, what));
    }

    protected async Task SwitchOn(ICommonSession session, string? name = FakeName)
    {
        await Change(() => Disguise.TrySetName(session, name));
        await Change(() => Disguise.TrySwitch(session, true));
    }

    protected Task SwitchOff(ICommonSession session)
    {
        return Change(() => Disguise.TrySwitch(session, false));
    }

    protected async Task<bool> HasDisguiser(EntityUid body)
    {
        var available = false;
        await Server.WaitPost(() => available = Disguise.Refresh(body) is { Available: true });
        return available;
    }

    /// <summary>
    /// The name and the voice that others get now.
    /// </summary>
    protected async Task<(string Name, VoiceEffect Voice)> Shown(EntityUid body)
    {
        var shown = (string.Empty, VoiceEffect.None);
        await Server.WaitPost(() =>
        {
            var name = new TransformSpeakerNameEvent(body, SEntMan.GetComponent<MetaDataComponent>(body).EntityName);
            SEntMan.EventBus.RaiseLocalEvent(body, name);
            shown = (name.VoiceName, Disguise.GetVoice(body));
        });
        return shown;
    }

    /// <summary>
    /// Speaks one frame and returns it with the name that the test client knows for its speaker id.
    /// </summary>
    protected async Task<(MsgVoiceFrame Frame, string Name)> SpeakOnce(ICommonSession speaker)
    {
        var frames = await Speak(speaker);
        Assert.That(frames, Has.Count.EqualTo(1));
        return (frames[0], await NameOf(frames[0].Speaker));
    }

    protected async Task<string> NameOf(ushort speaker)
    {
        string? name = null;
        await Client.WaitPost(() => name = Infos.LastOrDefault(info => info.Speaker == speaker)?.Name);
        Assert.That(name, Is.Not.Null, "The client was not told who is speaking.");
        return name!;
    }

    /// <summary>
    /// Runs something on the server and returns the chat lines that the test client got from it.
    /// </summary>
    protected async Task<List<ChatMessage>> Read(Action action)
    {
        await Client.WaitPost(() => History().Clear());
        await Server.WaitPost(action);
        await RunTicksSync(10);

        var lines = new List<ChatMessage>();
        await Client.WaitPost(() => lines = History().Select(line => line.Msg).ToList());
        return lines;
    }

    protected List<(Robust.Shared.Timing.GameTick Tick, ChatMessage Msg)> History()
    {
        return Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
    }

    protected static void AssertNoRealName(IEnumerable<ChatMessage> lines)
    {
        foreach (var line in lines)
        {
            Assert.That(line.Message, Does.Not.Contain(RealName));
            Assert.That(line.WrappedMessage, Does.Not.Contain(RealName));
        }
    }
}
