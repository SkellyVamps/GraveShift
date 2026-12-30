// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The shared rules of the talking modes. No game is needed for these.
/// </summary>
[TestFixture]
[TestOf(typeof(VoiceTalkModes))]
public sealed class VoiceTalkModeTest
{
    [Test]
    public void CycleGoesShoutWhisperTalk()
    {
        Assert.Multiple(() =>
        {
            Assert.That(default(VoiceTalkMode), Is.EqualTo(VoiceTalkMode.Talk));
            Assert.That(VoiceTalkModes.Next(VoiceTalkMode.Talk), Is.EqualTo(VoiceTalkMode.Shout));
            Assert.That(VoiceTalkModes.Next(VoiceTalkMode.Shout), Is.EqualTo(VoiceTalkMode.Whisper));
            Assert.That(VoiceTalkModes.Next(VoiceTalkMode.Whisper), Is.EqualTo(VoiceTalkMode.Talk));
        });
    }

    [Test]
    public void ColoursFollowTheMode()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceTalkModes.GetColor(VoiceTalkMode.Whisper), Is.EqualTo(Color.FromHex("#3D7BE0")));
            Assert.That(VoiceTalkModes.GetColor(VoiceTalkMode.Talk), Is.EqualTo(Color.FromHex("#EDEDED")));
            Assert.That(VoiceTalkModes.GetColor(VoiceTalkMode.Shout), Is.EqualTo(Color.FromHex("#F2994A")));
        });
    }

    [TestCase(VoiceTalkMode.Whisper, 3f, 10f, 16f, 3f)]
    [TestCase(VoiceTalkMode.Talk, 3f, 10f, 16f, 10f)]
    [TestCase(VoiceTalkMode.Shout, 3f, 10f, 16f, 16f)]
    // A whisper never carries further than talking, and a shout never less far.
    [TestCase(VoiceTalkMode.Whisper, 12f, 10f, 16f, 10f)]
    [TestCase(VoiceTalkMode.Shout, 3f, 10f, 5f, 10f)]
    public void RangesAreClampedToTalking(VoiceTalkMode mode, float whisper, float talk, float shout, float expected)
    {
        Assert.That(VoiceTalkModes.GetRange(mode, whisper, talk, shout), Is.EqualTo(expected));
    }

    [Test]
    public void MegaphoneWinsAndDetectionOnlyCountsOnTalk()
    {
        Assert.Multiple(() =>
        {
            foreach (var selected in Enum.GetValues<VoiceTalkMode>())
            {
                foreach (var detected in Enum.GetValues<VoiceTalkMode>())
                {
                    Assert.That(VoiceTalkModes.Resolve(selected, detected, true), Is.EqualTo(VoiceTalkMode.Shout));

                    var expected = selected == VoiceTalkMode.Talk ? detected : selected;
                    Assert.That(VoiceTalkModes.Resolve(selected, detected, false), Is.EqualTo(expected),
                        $"Selected {selected}, detected {detected}.");
                }
            }
        });
    }
}
