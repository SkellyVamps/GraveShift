// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Threading;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Every ready-made voice as listeners get it.
/// </summary>
[TestOf(typeof(VoicePresetPrototype))]
public sealed class CharacterVoiceSoundTest : VoiceSoundGameTest
{
    [Test]
    public async Task EveryReadyMadeVoiceIsHeard()
    {
        var body = await EmbodyClient(0f);
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var page = await ConnectPage(limit.Token);

        var spoken = Encode(MakeVoice(FrameCount));
        var plain = await Talk(page, spoken, limit.Token);
        AssertUnchanged(plain);

        var input = Decode(spoken);
        var heardBefore = new List<short[]>();
        foreach (var preset in SProtoMan.EnumeratePrototypes<VoicePresetPrototype>().OrderBy(preset => preset.Order))
        {
            await Give(body, preset.Profile);
            var heard = await Talk(page, spoken, limit.Token);
            Assert.That(heard, Has.Count.EqualTo(FrameCount), $"{preset.ID}: {string.Join(' ', heard.Select(frame => $"{frame.Sequence}/{frame.Flags}"))}");

            var output = Decode(heard.Select(frame => frame.Payload));
            var loudness = Loudness(output) / Loudness(input);
            TestContext.Out.WriteLine($"{preset.ID}: loudness {loudness:F2}");
            Assert.Multiple(() =>
            {
                Assert.That(heard.Any(frame => spoken.Any(own => own.AsSpan().SequenceEqual(frame.Payload))), Is.False, $"{preset.ID} let a frame of the real voice through.");
                Assert.That(heard.Select(frame => frame.Speaker).Distinct(), Is.EqualTo(new[] { plain[0].Speaker }));
                Assert.That(loudness, Is.InRange(0.5, 2.0), preset.ID);
                Assert.That(heardBefore.Any(other => other.AsSpan().SequenceEqual(output)), Is.False, $"{preset.ID} sounds like another one.");
            });
            heardBefore.Add(output);
        }

        // The real voice again, byte for byte.
        await Give(body, default);
        AssertUnchanged(await Talk(page, spoken, limit.Token));

        await page.CloseAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token);
        await RunTicksSync(5);

        void AssertUnchanged(List<MsgVoiceFrame> frames)
        {
            Assert.That(frames, Has.Count.EqualTo(FrameCount));
            for (var i = 0; i < FrameCount; i++)
            {
                Assert.That(frames[i].Payload, Is.EqualTo(spoken[i]), $"Frame {i}");
            }
        }
    }
}
