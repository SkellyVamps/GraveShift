// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Goobstation.Client.VoiceChat.Logs;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The character's voice in voice recordings. The recorded sound is the real voice.
/// </summary>
[TestOf(typeof(VoiceLogManager))]
public sealed class CharacterVoiceRecordingTest : GameTest
{
    private const int Round = 7;
    private const string Username = "player";
    private const string RealName = "Quentin Truename";
    private const long Start = 1_000_000;

    private static readonly CharacterVoiceSettings Voice =
        new(new VoiceProfile(-2.5f, 1.5f, -0.3f, 0.2f, 0.1f, 0.6f, 0.4f), VoiceSpeciesColour.Hiss);

    private static readonly VoiceShownIdentity Plain = VoiceShownIdentity.None;
    private static readonly VoiceShownIdentity Own = Plain with { Character = Voice };
    private static readonly VoiceShownIdentity Hiss = Plain with { Character = new CharacterVoiceSettings(default, VoiceSpeciesColour.Hiss) };
    private static readonly VoiceShownIdentity Disguiser = new(true, true, VoiceEffect.Deep, "Olga Madeup");
    private static readonly VoiceShownIdentity Mask = new(true, false, VoiceEffect.None, "Unknown") { Character = Voice };

    [Test]
    public async Task TheVoiceComesBack()
    {
        await InDirectory(async directory =>
        {
            var segments = await Write(directory, Plain, Own, Own, Mask, Disguiser, Hiss, Plain);
            Assert.That(segments.Select(segment => segment.Levels.Length), Is.EqualTo(new[] { 1, 2, 1, 1, 1, 1 }));
            Assert.That(segments.Select(segment => new CharacterVoiceSettings(segment.CharacterVoice, segment.SpeciesVoice)),
                Is.EqualTo(new[] { Plain, Own, Mask, Disguiser, Hiss, Plain }.Select(shown => shown.Character)));
            Assert.That(segments.Select(segment => segment.ShownName), Is.EqualTo(new[] { null, null, Mask.Name, Disguiser.Name, null, null }));
        });
    }

    /// <summary>
    /// Written out by hand, so that the files cannot change with the code.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    public async Task AnOlderFileCanBeReadAndContinued(int version)
    {
        await InDirectory(async directory =>
        {
            WriteOldFile(directory, (byte) version);
            var segments = await Write(directory);
            Assert.That(segments, Has.Count.EqualTo(1));
            Assert.That((segments[0].Name, segments[0].Levels.Length, segments[0].CharacterVoice, segments[0].SpeciesVoice),
                Is.EqualTo((RealName, 3, default(VoiceProfile), VoiceSpeciesColour.None)));
            Assert.That(segments[0].ShownName, Is.EqualTo(version == 1 ? null : "Olga Madeup"));

            segments = await Write(directory, Own);
            Assert.That(segments, Has.Count.EqualTo(2));
            Assert.That(segments[0].CharacterVoice, Is.EqualTo(default(VoiceProfile)));
            Assert.That(segments[1].CharacterVoice, Is.EqualTo(Voice.Voice));
            Assert.That(segments[1].ShownName, Is.Null);
        });
    }

    [Test]
    public async Task AdminsSeeIt()
    {
        await Client.WaitAssertion(() =>
        {
            var plain = new VoiceLogSegment(0, VoiceLogFlags.None, RealName, string.Empty, Array.Empty<byte>());
            Assert.That(VoiceLogLane.SegmentLabel(CProtoMan, plain), Is.EqualTo(RealName));

            var species = VoiceLogLane.SegmentLabel(CProtoMan, plain with { SpeciesVoice = VoiceSpeciesColour.Hiss });
            Assert.That(species, Does.Contain(RealName).And.Not.EqualTo(RealName));

            // A ready-made voice has a name, any other its numbers.
            var preset = CProtoMan.EnumeratePrototypes<VoicePresetPrototype>().First();
            Assert.That(VoiceLogLane.SegmentLabel(CProtoMan, plain with { CharacterVoice = preset.Profile }),
                Does.Contain(RealName).And.Contain(Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString(preset.Name)));
            Assert.That(VoiceLogLane.SegmentLabel(CProtoMan, plain with { CharacterVoice = Voice.Voice }),
                Does.Contain(RealName).And.Contain(Voice.Voice.ToString()));
        });
    }

    private static async Task InDirectory(Func<string, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"graveshift-voice-logs-{Guid.NewGuid()}");
        Directory.CreateDirectory(directory);
        try
        {
            await test(directory);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static readonly Guid User = Guid.NewGuid();

    /// <summary>
    /// Records one frame for each of these, after what is in the file already, and reads everything back.
    /// </summary>
    private static async Task<List<VoiceLogSegment>> Write(string directory, params VoiceShownIdentity[] frames)
    {
        var logs = new VoiceLogManager();
        logs.Open(directory, new DummySawmill());
        for (var i = 0; i < frames.Length; i++)
        {
            var number = 100 + i;
            logs.Record(Round,
                User,
                Username,
                Start + number * 20,
                (ushort) number,
                VoiceLogFlags.None,
                new byte[VoiceCodec.FrameBytes],
                RealName,
                string.Empty,
                frames[i]);
        }

        // Writes what is left.
        logs.Shutdown();
        var track = await logs.ReadTrack(Round, User);
        Assert.That(track, Is.Not.Null);
        return track!.Value.Segments;
    }

    private static void WriteOldFile(string directory, byte version)
    {
        // Where the manager looks for it.
        directory = Path.Combine(directory, "voice_logs", Round.ToString());
        Directory.CreateDirectory(directory);
        using var writer = new BinaryWriter(File.Create(Path.Combine(directory, $"{User}.vlog")));
        writer.Write("GVL1"u8);
        writer.Write(version);
        writer.Write(Username);

        writer.Write((byte) 2);
        writer.Write(RealName);
        writer.Write(string.Empty);
        if (version == 2)
        {
            writer.Write((byte) 3);
            writer.Write((byte) 3);
            writer.Write((byte) VoiceEffect.Deep);
            writer.Write("Olga Madeup");
        }

        for (var i = 0; i < 3; i++)
        {
            writer.Write((byte) 1);
            writer.Write(Start + i * 20);
            writer.Write((ushort) i);
            writer.Write((byte) VoiceLogFlags.None);
            writer.Write((byte) 0);
            writer.Write(new byte[VoiceCodec.FrameBytes]);
        }
    }
}
