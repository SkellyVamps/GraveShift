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
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The sound itself, on its whole way: a made-up voice goes in through the connection that the web page uses, and comes
/// out at the test client, which hears itself.
/// </summary>
public abstract class VoiceSoundGameTest : CharacterVoiceGameTest
{
    protected const int FrameCount = 50;

    /// <summary>
    /// Connects as the web page of the test client, who needs a body for others to hear.
    /// </summary>
    protected async Task<ClientWebSocket> ConnectPage(CancellationToken cancel)
    {
        var port = FreePort();
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatWebSocketBind, $"127.0.0.1:{port}");
        await Client.WaitPost(() => ClientNet.ClientSendMessage(new MsgVoiceSettings { HearSelf = true }));
        await Client.WaitAssertion(() => Assert.That(ClientVoice.RequestLink(), Is.True));
        await RunTicksSync(10);

        string? code = null;
        await Client.WaitPost(() => code = ClientVoice.LinkCode);
        Assert.That(code, Is.Not.Null);

        var page = new ClientWebSocket();
        await page.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"), cancel);
        await page.SendAsync(Encoding.UTF8.GetBytes($"{{\"t\":\"auth\",\"token\":\"{code}\"}}"), WebSocketMessageType.Text, true, cancel);
        for (var i = 0; i < 50 && !ClientVoice.WebConnected; i++)
        {
            await Task.Delay(20);
            await RunTicksSync(2);
        }

        Assert.That(ClientVoice.WebConnected, Is.True);
        return page;
    }

    /// <summary>
    /// Sends frames as fast as a microphone makes them, and returns what the client received.
    /// </summary>
    /// <param name="flags">What the page says about every frame.</param>
    protected async Task<List<MsgVoiceFrame>> Talk(ClientWebSocket page, List<byte[]> payloads, CancellationToken cancel, byte flags = 0)
    {
        await ForgetFrames();
        for (var i = 0; i < payloads.Count; i++)
        {
            var message = new byte[3 + payloads[i].Length];
            message[0] = (byte) i;
            message[2] = (byte) (flags | (i == 0 ? VoiceCodec.FlagTransmissionStart : 0));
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
    protected static short[] MakeVoice(int frames)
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

    protected static List<byte[]> Encode(short[] samples)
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

    protected static short[] Decode(IEnumerable<byte[]> frames)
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
    protected static double Likeness(short[] a, short[] b)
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

    protected static double Loudness(short[] samples)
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
