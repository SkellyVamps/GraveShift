// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.NanoChat;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The key of the secondary channel keeps the voice out of a NanoChat call, as the primary one does.
/// </summary>
[TestOf(typeof(VoiceChatSystem))]
public sealed class VoiceTuningCallTest : NanoChatGameTest
{
    [SidedDependency(Side.Client)] private IClientNetManager _clientNet = default!;

    [TearDown]
    public async Task ReleaseKeys()
    {
        // The server remembers the keys for the player, and other tests use the same client.
        await Hold(true, false);
        await Hold(false, false);
    }

    [Test]
    public async Task EitherRadioKeySilencesTheCall()
    {
        var caller = await AddClientPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(caller, callee);
        await AssertCall(true, "no key");

        await Hold(true, true);
        await AssertCall(false, "secondary key");
        await Hold(false, true);
        await AssertCall(false, "both keys");
        await Hold(true, false);
        await AssertCall(false, "primary key");
        await Hold(false, false);
        await AssertCall(true, "keys released");

        async Task AssertCall(bool heard, string when)
        {
            var routes = (await Audience(caller.Session!, callee.Session!)).Select(entry => entry.Route);
            Assert.That(routes, Is.EqualTo(heard ? new[] { VoiceRoute.Call } : []), when);
        }
    }

    /// <summary>
    /// What is said into a handheld radio is for the radio only, as with the radio keys.
    /// </summary>
    [Test]
    public async Task TalkingIntoAHandheldRadioSilencesTheCall()
    {
        await StartVoiceRadio();
        var caller = await AddClientPerson(0f, "Mara Caller");
        var callee = await AddPerson(30f, "Adam Called");
        await Connect(caller, callee);
        var radio = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var body = caller.Session!.AttachedEntity!.Value;
            radio = SEntMan.SpawnAtPosition("RadioHandheld", SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(body, radio), Is.True);
            Voice.HoldDevice(caller.Session, radio);
        });
        Assert.That(await Audience(caller.Session!, callee.Session!), Is.Empty);

        await Server.WaitPost(() => Voice.HoldDevice(caller.Session!, null));
        Assert.That((await Audience(caller.Session!, callee.Session!)).Select(entry => entry.Route), Is.EqualTo(new[] { VoiceRoute.Call }));
    }

    private async Task Hold(bool secondary, bool held)
    {
        await Client.WaitPost(() => _clientNet.ClientSendMessage(new MsgVoicePushToTalk
        {
            Pressed = held,
            Radio = true,
            Secondary = secondary,
        }));
        await RunTicksSync(5);
    }
}
