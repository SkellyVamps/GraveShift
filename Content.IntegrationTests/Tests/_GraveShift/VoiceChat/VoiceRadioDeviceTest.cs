// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Speech.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Talking into a handheld radio or intercom while a key or button is held.
/// </summary>
[TestOf(typeof(VoiceRadioDeviceSystem))]
public sealed class VoiceRadioDeviceTest : VoiceRadioDeviceGameTest
{
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private SharedStationAiSystem _stationAi = default!;

    [TearDown]
    public async Task LetGo()
    {
        // The test client keeps its choices on the server.
        await Talk(ServerSession!, null);
    }

    [Test]
    public async Task ARadioInTheHandsSendsWhileTheKeyIsHeld()
    {
        var (speaker, body) = await AddPlayer(0f);
        var radio = await AddHandheld(0f);
        var (listener, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);
        await Give(body, radio);
        Assert.That(await Routes(speaker, listener), Is.Empty, "Its microphone is off and no key is held.");

        await Talk(speaker, radio);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }));

        // On the frequency it is set to now.
        await SetFrequency(radio, 1500);
        Assert.That(await Routes(speaker, listener), Is.Empty, "Another frequency.");
        await SetFrequency(radio, 1330);

        await Talk(speaker, null);
        Assert.That(await Routes(speaker, listener), Is.Empty, "Let go.");

        // The client never says that it let go of a radio that was dropped.
        await Talk(speaker, radio);
        await Server.WaitAssertion(() => Assert.That(Hands.TryDrop(body, radio), Is.True));
        Assert.That(await Routes(speaker, listener), Is.Empty, "Dropped.");
        // The server looks every half second, by real time, which the ticks of a test can outrun.
        await Task.Delay(600);
        await RunTicksSync(5);
        await Give(body, radio);
        Assert.That(await Routes(speaker, listener), Is.Empty, "Picked up again without the key.");
    }

    [Test]
    public async Task OnlyACarriedRadioCanBeTalkedInto()
    {
        var (speaker, body) = await AddPlayer(0f);
        var (_, other) = await AddPlayer(1f);
        var radio = await AddHandheld(0f);
        await Try(false, "on the floor");

        await Give(other, radio);
        await Try(false, "in the hands of someone else");

        await Server.WaitAssertion(() =>
        {
            Assert.That(Hands.TryDrop(other, radio), Is.True);
            Transforms.SetMapCoordinates(radio, new MapCoordinates(0f, 0f, Map));
            var clothes = SEntMan.Spawn("ClothingUniformJumpsuitColorGrey", new MapCoordinates(0f, 0f, Map));
            Assert.That(Inventory.TryEquip(body, clothes, "jumpsuit", silent: true, force: true), Is.True);
            Assert.That(Inventory.TryEquip(body, radio, "pocket1", silent: true, force: true), Is.True);
        });
        await Try(true, "in a pocket");

        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryUnequip(body, "pocket1", silent: true, force: true), Is.True);
            var bag = SEntMan.Spawn("ClothingBackpack", new MapCoordinates(0f, 0f, Map));
            Assert.That(Inventory.TryEquip(body, bag, "back", silent: true, force: true), Is.True);
            Assert.That(_containers.TryGetContainer(bag, "storagebase", out var storage), Is.True);
            Assert.That(_containers.Insert(radio, storage!), Is.True);
        });
        await Try(false, "in a bag");

        await Server.WaitPost(() => _containers.TryRemoveFromContainer(radio, true));
        await Give(body, radio);
        await Try(true, "in the hands");

        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        await Try(true, "in space");

        async Task Try(bool works, string where)
        {
            await Talk(speaker, radio);
            Assert.That(await SentOn(speaker), Is.EqualTo(works ? HandheldChannel : string.Empty), where);
            await Talk(speaker, null);
        }
    }

    [Test]
    public async Task AnIntercomNeedsItsWindowPowerAndAir()
    {
        await BuildCorridor();
        var (speaker, body) = await AddPlayer(0.5f, 0.5f);
        var intercom = await AddIntercom(1, SecurityChannel);
        await Try(false, "window closed");

        await OpenIntercom(intercom, body);
        await Try(true, "window open");
        await SelectChannel(intercom, Common);
        await Talk(speaker, intercom);
        Assert.That(await SentOn(speaker), Is.EqualTo(Common), "Another channel.");
        await SelectChannel(intercom, SecurityChannel);

        await Server.WaitPost(() => SEntMan.EnsureComponent<BlockListeningComponent>(intercom));
        await Try(false, "microphone wire cut");
        await Server.WaitPost(() => SEntMan.RemoveComponent<BlockListeningComponent>(intercom));

        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        await Try(false, "in vacuum");
        await Server.WaitPost(() => SetAir(Map));
        await RunTicksSync(60);
        await OpenIntercom(intercom, body);
        await Try(true, "air again");

        await Talk(speaker, intercom);
        await SetPower(intercom, false);
        Assert.That(await SentOn(speaker), Is.Empty, "without power");
        await SetPower(intercom, true);
        await OpenIntercom(intercom, body);

        // Walking off closes the window, and so ends it.
        await Talk(speaker, intercom);
        Assert.That(await SentOn(speaker), Is.EqualTo(SecurityChannel));
        await Move(body, 10.5f, 0.5f);
        await RunTicksSync(60);
        Assert.That(await SentOn(speaker), Is.Empty, "walked off");

        async Task Try(bool works, string when)
        {
            await Talk(speaker, intercom);
            Assert.That(await SentOn(speaker), Is.EqualTo(works ? SecurityChannel : string.Empty), when);
            await Talk(speaker, null);
        }
    }

    /// <summary>
    /// The station AI sits in its core, far away behind a wall, and speaks through the wires.
    /// </summary>
    [Test]
    public async Task TheStationAiTalksThroughAnIntercomFromItsCore()
    {
        await BuildCorridor();
        for (var y = -1; y <= 1; y++)
            await Place("WallSolid", 6, y);
        var intercom = await AddIntercom(1, SecurityChannel);
        var core = await Place("PlayerStationAiEmpty", 12, 0);
        var (speaker, brain) = await AddPlayer(12.5f, 0.5f, "StationAiBrain");
        await Server.WaitAssertion(() =>
            Assert.That(_containers.Insert(brain, _containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True));
        await RunRefresh();
        await Try(false, "window closed");

        await OpenIntercom(intercom, brain);
        await Try(true, "window open");
        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        await Try(true, "without air");

        await Server.WaitPost(() => SEntMan.EnsureComponent<BlockListeningComponent>(intercom));
        await Try(false, "microphone wire cut");
        await Server.WaitPost(() => SEntMan.RemoveComponent<BlockListeningComponent>(intercom));

        await SetAiWire(false);
        await Try(false, "AI wire cut");
        await SetAiWire(true);
        await OpenIntercom(intercom, brain);
        await Try(true, "AI wire mended");

        await SetPower(intercom, false);
        await Try(false, "without power");
        await SetPower(intercom, true);
        await OpenIntercom(intercom, brain);
        await Try(true, "power again");

        await Talk(speaker, intercom);
        Assert.That(await SentOn(speaker), Is.EqualTo(SecurityChannel));
        await Server.WaitPost(() => _containers.TryRemoveFromContainer(brain, true));
        await RunTicksSync(5);
        Assert.That(await SentOn(speaker), Is.Empty, "taken out of the core");

        async Task Try(bool works, string when)
        {
            await Talk(speaker, intercom);
            Assert.That(await SentOn(speaker), Is.EqualTo(works ? SecurityChannel : VoiceChannels.Silicon), when);
            await Talk(speaker, null);
        }

        async Task SetAiWire(bool whole)
        {
            await Server.WaitPost(() => _stationAi.SetWhitelistEnabled((intercom, SEntMan.GetComponent<StationAiWhitelistComponent>(intercom)), whole));
            await RunTicksSync(5);
        }
    }

    [Test]
    public async Task ItTakesThePlaceOfTheChannelThatIsAlwaysOn()
    {
        var (speaker, body) = await AddWearer(0f);
        await AlwaysOn(speaker, Channel);
        var radio = await AddHandheld(0f);
        await Give(body, radio);
        Assert.That(await SentOn(speaker), Is.EqualTo(Channel));

        await Talk(speaker, radio);
        Assert.That(await SentOn(speaker), Is.EqualTo(HandheldChannel));
        await Talk(speaker, null);
        Assert.That(await SentOn(speaker), Is.EqualTo(Channel));
    }

    [Test]
    public async Task AJammerStopsIt()
    {
        var (speaker, body) = await AddPlayer(0f);
        var radio = await AddHandheld(0f);
        await Give(body, radio);
        var (listener, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);
        await Talk(speaker, radio);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }));

        await Server.WaitPost(() =>
        {
            var jammer = SEntMan.Spawn("RadioJammer", new MapCoordinates(1f, 0f, Map));
            SEntMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);
        });
        Assert.That(await Routes(speaker, listener), Is.Empty);
    }

    /// <summary>
    /// What really arrives from the loudspeaker: the shown name, and nothing at all from someone an admin muted.
    /// </summary>
    [Test]
    public async Task DisguiseAndAdminMuteHold()
    {
        await EmbodyClient(Far);
        await AddHandheld(Far + 1f, speaker: true);
        var (speaker, body) = await AddDisguiser(0f);
        var radio = await AddHandheld(0f);
        await Give(body, radio);
        await SwitchOn(speaker);
        await Talk(speaker, radio);

        var frames = await SpeakLonger();
        Assert.That(frames, Is.Not.Empty, "Nothing came out of the loudspeaker.");
        Assert.That(frames, Has.All.Matches<MsgVoiceFrame>(frame => frame.Route == VoiceRoute.RadioSpeaker));
        await Client.WaitAssertion(() =>
            Assert.That(Infos.Select(info => info.Name).ToList(), Does.Contain(FakeName).And.Not.Contain(RealName)));

        await Server.WaitPost(() => Voice.ToggleAdminMute(speaker.UserId));
        try
        {
            await Drain();
            Assert.That(await SpeakLonger(), Is.Empty, "An admin muted them.");
        }
        finally
        {
            await Server.WaitPost(() => Voice.ToggleAdminMute(speaker.UserId));
        }

        // What was said before is still on its way out for a moment.
        async Task Drain()
        {
            for (var i = 0; i < 25; i++)
            {
                await Task.Delay(20);
                await RunTicksSync(2);
            }
        }

        async Task<List<MsgVoiceFrame>> SpeakLonger()
        {
            await ForgetFrames();
            // The radio mixer waits for a second frame and a short real delay before it sends.
            await Server.WaitPost(() =>
            {
                for (var i = 0; i < 4; i++)
                    HandleFrame(speaker);
            });

            var received = new List<MsgVoiceFrame>();
            for (var i = 0; i < 25 && received.Count == 0; i++)
            {
                await Task.Delay(20);
                await RunTicksSync(2);
                received = await Frames();
            }

            return received;
        }
    }
}
