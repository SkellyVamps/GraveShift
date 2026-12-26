// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using Content.Goobstation.Shared._GraveShift.VoiceChat;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The sound itself, on its whole way: a made-up voice goes in through the connection that the web page uses, and what
/// the game client receives is compared with it.
/// </summary>
[TestOf(typeof(VoiceDisguiseVoices))]
public sealed class VoiceDisguiseSoundTest : VoiceSoundGameTest
{
    [Test]
    public async Task OnlyTheChangedVoiceLeavesTheServer()
    {
        // The player hears themselves, which is the sound that everybody else gets.
        var body = await EmbodyClient(0f);
        await Wear(body, Syndicate);
        await Server.WaitPost(() => Metadata.SetEntityName(body, RealName));

        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var page = await ConnectPage(limit.Token);

        // Undisguised, not a single byte is changed.
        var spoken = Encode(MakeVoice(FrameCount));
        var plain = await Talk(page, spoken, limit.Token);
        Assert.That(plain, Has.Count.EqualTo(FrameCount));
        for (var i = 0; i < FrameCount; i++)
        {
            Assert.That(plain[i].Payload, Is.EqualTo(spoken[i]), $"Frame {i}");
        }

        Assert.That(Likeness(Decode(spoken), Decode(plain.Select(frame => frame.Payload))), Is.GreaterThan(0.99));

        await SwitchOn(ServerSession!);
        foreach (var voice in VoiceDisguiseVoices.ForDisguiser)
        {
            await Change(() => Disguise.TrySetVoice(ServerSession!, voice));

            var heard = await Talk(page, spoken, limit.Token);
            Assert.That(heard, Has.Count.EqualTo(FrameCount), $"{voice}");
            Assert.That(await NameOf(heard[0].Speaker), Is.EqualTo(FakeName));

            var input = Decode(spoken);
            var output = Decode(heard.Select(frame => frame.Payload));
            var likeness = Likeness(input, output);
            var loudness = Loudness(output) / Loudness(input);
            TestContext.Out.WriteLine($"{voice}: likeness {likeness:F3}, loudness {loudness:F2}");
            Assert.Multiple(() =>
            {
                Assert.That(heard.Select(frame => frame.Speaker).Distinct().Single(), Is.Not.EqualTo(plain[0].Speaker));
                Assert.That(heard.Any(frame => spoken.Any(own => own.AsSpan().SequenceEqual(frame.Payload))), Is.False, $"{voice} let a frame of the real voice through.");
                Assert.That(likeness, Is.LessThan(0.5), $"{voice} sounds like the real voice.");
                Assert.That(loudness, Is.InRange(0.1, 3.0), $"{voice} cannot be heard, or is far too loud.");
            });
        }

        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
        await RunTicksSync(5);
    }
}
