// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Power.EntitySystems;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Voice-only channels, and how the channel that is always on follows the two slots.
/// </summary>
[TestOf(typeof(VoiceRadioSystem))]
public sealed class VoiceSubChannelTest : VoiceTuningGameTest
{
    [SidedDependency(Side.Server)] private PowerReceiverSystem _power = default!;

    [Test]
    public async Task OnlyThoseTunedToItHearIt()
    {
        var (speaker, _) = await AddWearer(0f);
        await AlwaysOn(speaker, SubChannel);
        var (parent, _) = await AddWearer(Far);
        var (tuned, _) = await AddWearer(Far + 1f);
        await Pick(tuned, VoiceRadioSlot.Secondary, SubChannel);
        var (sibling, _) = await AddWearer(Far + 2f);
        await Pick(sibling, VoiceRadioSlot.Primary, OtherSubChannel);
        var (stranger, _) = await AddWearer(Far + 3f, Security);

        Assert.That(await Routes(speaker, tuned), Is.EqualTo(new[] { VoiceRoute.Radio }));
        Assert.That(await Routes(speaker, parent), Is.Empty, "Heard on the radio channel it belongs to.");
        Assert.That(await Routes(speaker, sibling), Is.Empty, "Heard on another channel of the department.");
        Assert.That(await Routes(speaker, stranger), Is.Empty, "Heard in another department.");
    }

    [Test]
    public async Task ItNeedsTheTelecommunicationsOfItsRadioChannel()
    {
        var (speaker, speakerBody) = await AddPlayer(0f);
        var (listener, listenerBody) = await AddPlayer(Far);
        await Wear(speakerBody, Headset, exempt: false);
        await Wear(listenerBody, Headset, exempt: false);
        await Pick(listener, VoiceRadioSlot.Primary, SubChannel);
        await Pick(listener, VoiceRadioSlot.Secondary, Channel);

        await Check(false, "without a server");

        var telecoms = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            telecoms = SEntMan.Spawn("TelecomServerFilled", new MapCoordinates(0f, 20f, Map));
            _power.SetNeedsPower(telecoms, false);
        });
        await RunTicksSync(60);
        await Check(true, "with a server");

        await Server.WaitPost(() => _power.SetNeedsPower(telecoms, true));
        await RunTicksSync(60);
        await Check(false, "with a server that has no power");

        async Task Check(bool heard, string when)
        {
            foreach (var channel in new[] { SubChannel, Channel })
            {
                await AlwaysOn(speaker, channel);
                Assert.That(await Routes(speaker, listener), Is.EqualTo(heard ? new[] { VoiceRoute.Radio } : []), $"{channel} {when}.");
            }
        }
    }

    [Test]
    public async Task AJammerStopsItLikeItsRadioChannel()
    {
        var (speaker, _) = await AddWearer(0f);
        var (listener, _) = await AddWearer(Far);
        await Pick(listener, VoiceRadioSlot.Primary, SubChannel);
        await AlwaysOn(speaker, SubChannel);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(new[] { VoiceRoute.Radio }));

        await Server.WaitPost(() =>
        {
            var jammer = SEntMan.Spawn("RadioJammer", new MapCoordinates(1f, 0f, Map));
            // What switching it on adds. Doing that itself logs an error that has nothing to do with voice.
            SEntMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);
        });
        Assert.That(await Routes(speaker, listener), Is.Empty);
    }

    [Test]
    public async Task AlwaysOnTakesTheChannelIntoTheSlots()
    {
        var (session, body) = await AddWearer(0f);

        // In neither slot: it becomes the primary channel.
        await AlwaysOn(session, SubChannel);
        await AssertAlwaysOn(SubChannel, true, null, SubChannel, "picked from outside the slots");

        // Already the secondary channel: the slots stay.
        await Pick(session, VoiceRadioSlot.Secondary, OtherSubChannel);
        await AlwaysOn(session, OtherSubChannel);
        await AssertAlwaysOn(SubChannel, true, OtherSubChannel, OtherSubChannel, "picked from the secondary slot");

        await AlwaysOn(session, null);
        await AssertAlwaysOn(SubChannel, true, OtherSubChannel, null, "turned off");

        async Task AssertAlwaysOn(string? primary, bool chosen, string? secondary, string? active, string when)
        {
            await AssertTuning(body, primary, chosen, secondary, when);
            await AssertActive(body, active, when);
        }
    }

    [Test]
    public async Task AlwaysOnFollowsItsSlot()
    {
        var (session, body) = await AddWearer(0f);
        await AlwaysOn(session, Channel);

        await Pick(session, VoiceRadioSlot.Primary, SubChannel);
        await AssertActive(body, SubChannel, "after its slot changed");

        await Pick(session, VoiceRadioSlot.Secondary, SubChannel);
        await Pick(session, VoiceRadioSlot.Primary, OtherSubChannel);
        await AssertActive(body, SubChannel, "while still in the other slot");

        await Pick(session, VoiceRadioSlot.Secondary, null);
        await AssertActive(body, null, "after its slot was emptied");
    }

    private async Task AssertActive(EntityUid body, string? active, string when)
    {
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<VoiceRadioComponent>(body).Active, Is.EqualTo(active), $"Always on, {when}."));
    }
}
