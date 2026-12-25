// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The disguise in voice recordings, and recordings from before there was one.
/// </summary>
[TestOf(typeof(VoiceLogManager))]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // Tests of one class run side by side
public sealed class VoiceDisguiseRecordingTest
{
    private const int Round = 7;
    private const string Username = "player";
    private const string RealName = "Quentin Truename";
    private const string FakeName = "Olga Madeup";
    private const long Start = 1_000_000;
    private const int FrameMs = 20;

    private static readonly VoiceShownIdentity Disguiser = new(true, true, VoiceEffect.Deep, FakeName);
    private static readonly VoiceShownIdentity OldMask = new(true, false, VoiceEffect.None, "Unknown");

    private readonly Guid _user = Guid.NewGuid();
    private string _directory = default!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"graveshift-voice-logs-{Guid.NewGuid()}");
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, true);
    }

    [Test]
    public async Task TheDisguiseComesBack()
    {
        var segments = await Write(
            VoiceShownIdentity.None,
            VoiceShownIdentity.None,
            Disguiser,
            Disguiser,
            Disguiser,
            OldMask,
            VoiceShownIdentity.None);

        Assert.That(segments.Select(segment => segment.Levels.Length), Is.EqualTo(new[] { 2, 3, 1, 1 }));
        Assert.That(segments.Select(segment => segment.Name), Has.All.EqualTo(RealName));
        using (Assert.EnterMultipleScope())
        {
            AssertShown(segments[0], VoiceShownIdentity.None);
            AssertShown(segments[1], Disguiser);
            AssertShown(segments[2], OldMask);
            AssertShown(segments[3], VoiceShownIdentity.None);
        }
    }

    [Test]
    public async Task AnOldFileStillReads()
    {
        WriteOldFile(3);
        var segments = await Write();

        Assert.That(segments, Has.Count.EqualTo(1));
        Assert.That(segments[0].Levels, Has.Length.EqualTo(3));
        Assert.That((segments[0].StartMs, segments[0].Name, segments[0].Channel), Is.EqualTo((Start, RealName, "Engineering")));
        AssertShown(segments[0], VoiceShownIdentity.None);
    }

    [Test]
    public async Task AnOldFileCanBeContinued()
    {
        WriteOldFile(3);
        var segments = await Write(Disguiser, Disguiser);

        Assert.That(segments.Select(segment => segment.Levels.Length), Is.EqualTo(new[] { 3, 2 }));
        AssertShown(segments[0], VoiceShownIdentity.None);
        AssertShown(segments[1], Disguiser);
    }

    private static void AssertShown(VoiceLogSegment segment, VoiceShownIdentity shown)
    {
        Assert.That(segment.Disguised, Is.EqualTo(shown.Disguised));
        Assert.That(segment.ByDisguiser, Is.EqualTo(shown.ByDisguiser));
        Assert.That(segment.ShownVoice, Is.EqualTo(shown.Voice));
        Assert.That(segment.ShownName, Is.EqualTo(shown.Disguised ? shown.Name : null));
    }

    /// <summary>
    /// Records one frame for each of these, after what is in the file already, and reads everything back.
    /// </summary>
    private async Task<List<VoiceLogSegment>> Write(params VoiceShownIdentity[] frames)
    {
        var logs = new VoiceLogManager();
        logs.Open(_directory, new DummySawmill());
        for (var i = 0; i < frames.Length; i++)
        {
            var number = 100 + i;
            logs.Record(Round,
                _user,
                Username,
                Start + number * FrameMs,
                (ushort) number,
                VoiceLogFlags.None,
                new byte[VoiceCodec.FrameBytes],
                RealName,
                string.Empty,
                frames[i]);
        }

        // Writes what is left.
        logs.Shutdown();

        var track = await logs.ReadTrack(Round, _user);
        Assert.That(track, Is.Not.Null);
        Assert.That(track!.Value.Username, Is.EqualTo(Username));
        return track.Value.Segments;
    }

    /// <summary>
    /// The first version of the format, written out by hand so that it cannot change with the code.
    /// </summary>
    private void WriteOldFile(int frames)
    {
        // Where the manager looks for it.
        var directory = Path.Combine(_directory, "voice_logs", Round.ToString());
        Directory.CreateDirectory(directory);
        using var writer = new BinaryWriter(File.Create(Path.Combine(directory, $"{_user}.vlog")));
        writer.Write("GVL1"u8);
        writer.Write((byte) 1);
        writer.Write(Username);

        writer.Write((byte) 2);
        writer.Write(RealName);
        writer.Write("Engineering");
        for (var i = 0; i < frames; i++)
        {
            writer.Write((byte) 1);
            writer.Write(Start + i * FrameMs);
            writer.Write((ushort) i);
            writer.Write((byte) VoiceLogFlags.Radio);
            writer.Write((byte) 0);
            writer.Write(new byte[VoiceCodec.FrameBytes]);
        }
    }
}
