// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The sound itself, on its whole way: a made-up voice goes in through the connection that the web page uses, and what
/// the game client receives is compared with it.
/// </summary>
[TestOf(typeof(VoiceDisguiseVoices))]
public sealed class VoiceDisguiseSoundTest : VoiceDisguiseGameTest
{
    private const int FrameCount = 50;

    [Test]
    public async Task OnlyTheChangedVoiceLeavesTheServer()
    {
        var port = FreePort();
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatWebSocketBind, $"127.0.0.1:{port}");

        // The player hears themselves, which is the sound that everybody else gets.
        var body = await EmbodyClient(0f);
        await Wear(body, Syndicate);
        await Server.WaitPost(() => Metadata.SetEntityName(body, RealName));
        await Client.WaitPost(() => ClientNet.ClientSendMessage(new MsgVoiceSettings { HearSelf = true }));
        await Client.WaitAssertion(() => Assert.That(ClientVoice.RequestLink(), Is.True));
        await RunTicksSync(10);

        string? code = null;
        await Client.WaitPost(() => code = ClientVoice.LinkCode);
        Assert.That(code, Is.Not.Null);

        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var page = new ClientWebSocket();
        await page.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"), limit.Token);
        await page.SendAsync(Encoding.UTF8.GetBytes($"{{\"t\":\"auth\",\"token\":\"{code}\"}}"), WebSocketMessageType.Text, true, limit.Token);
        for (var i = 0; i < 50 && !ClientVoice.WebConnected; i++)
        {
            await Task.Delay(20);
            await RunTicksSync(2);
        }

        Assert.That(ClientVoice.WebConnected, Is.True);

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

    /// <summary>
    /// Sends frames as fast as a microphone makes them, and returns what the client received.
    /// </summary>
    private async Task<List<MsgVoiceFrame>> Talk(ClientWebSocket page, List<byte[]> payloads, CancellationToken cancel)
    {
        await ForgetFrames();
        for (var i = 0; i < payloads.Count; i++)
        {
            var message = new byte[3 + payloads[i].Length];
            message[0] = (byte) i;
            message[2] = i == 0 ? VoiceCodec.FlagTransmissionStart : (byte) 0;
            payloads[i].CopyTo(message, 3);
            await page.SendAsync(message, WebSocketMessageType.Binary, true, cancel);

            // The server takes no more than a microphone makes.
            await Task.Delay(20, cancel);
            await RunTicksSync(1);
        }

        await Task.Delay(100, cancel);
        await RunTicksSync(10);
        return await Frames();
    }

    /// <summary>
    /// Something like a sung "a" with a wavering pitch: overtones of about 140 Hz, loudest where a mouth makes them so.
    /// </summary>
    private static short[] MakeVoice(int frames)
    {
        var samples = new short[frames * VoiceCodec.FrameSamples];
        var phase = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            var time = (double) i / VoiceCodec.SampleRate;
            var pitch = 140 + 12 * Math.Sin(2 * Math.PI * 5 * time) + 20 * Math.Sin(2 * Math.PI * 0.7 * time);
            phase += 2 * Math.PI * pitch / VoiceCodec.SampleRate;

            var sample = 0.0;
            for (var overtone = 1; overtone <= 25; overtone++)
            {
                var frequency = overtone * pitch;
                var strength = Peak(frequency, 700, 130) + 0.5 * Peak(frequency, 1200, 150) + 0.25 * Peak(frequency, 2600, 200) + 0.05;
                sample += strength * Math.Sin(overtone * phase);
            }

            samples[i] = (short) Math.Clamp(sample * 5000, short.MinValue, short.MaxValue);
        }

        return samples;

        static double Peak(double frequency, double centre, double width)
        {
            var distance = (frequency - centre) / width;
            return Math.Exp(-distance * distance / 2);
        }
    }

    private static List<byte[]> Encode(short[] samples)
    {
        var predictor = 0;
        var index = 0;
        var frames = new List<byte[]>();
        for (var i = 0; i < samples.Length; i += VoiceCodec.FrameSamples)
        {
            var frame = new byte[VoiceCodec.FrameBytes];
            VoiceCodec.Encode(samples.AsSpan(i, VoiceCodec.FrameSamples), ref predictor, ref index, frame);
            frames.Add(frame);
        }

        return frames;
    }

    private static short[] Decode(IEnumerable<byte[]> frames)
    {
        var samples = new List<short>();
        var buffer = new short[VoiceCodec.FrameSamples];
        foreach (var frame in frames)
        {
            Assert.That(VoiceCodec.Decode(frame, buffer), Is.True);
            samples.AddRange(buffer);
        }

        return samples.ToArray();
    }

    /// <summary>
    /// How much of one sound is in the other, from 0 to 1, at whatever delay they fit best.
    /// </summary>
    private static double Likeness(short[] a, short[] b)
    {
        const int maxDelay = 1200;
        var length = Math.Min(a.Length, b.Length) - maxDelay;
        var best = 0.0;
        for (var delay = 0; delay <= maxDelay; delay++)
        {
            double product = 0, powerA = 0, powerB = 0;
            for (var i = 0; i < length; i++)
            {
                double x = a[i];
                double y = b[i + delay];
                product += x * y;
                powerA += x * x;
                powerB += y * y;
            }

            if (powerA > 0 && powerB > 0)
                best = Math.Max(best, Math.Abs(product) / Math.Sqrt(powerA * powerB));
        }

        return best;
    }

    private static double Loudness(short[] samples)
    {
        return Math.Sqrt(samples.Average(sample => (double) sample * sample));
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint) listener.LocalEndpoint).Port;
    }
}
