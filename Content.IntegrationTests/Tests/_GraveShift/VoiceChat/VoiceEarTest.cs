// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// How a voice is put in one ear, and which way its bars run. No game is needed for these.
/// </summary>
[TestFixture]
[TestOf(typeof(VoiceEarAudio))]
[TestOf(typeof(VoiceBarLayout))]
public sealed class VoiceEarTest
{
    private const float Width = 100f;

    [TestCase(VoiceEar.Left, new short[] { 5, 0, -7, 0 })]
    [TestCase(VoiceEar.Right, new short[] { 0, 5, 0, -7 })]
    [TestCase(VoiceEar.Both, new short[] { 5, 5, -7, -7 })]
    [TestCase(VoiceEar.Off, new short[] { 0, 0, 0, 0 })]
    public void OneEarSilencesTheOther(VoiceEar ear, short[] expected)
    {
        var mono = new short[] { 5, -7 };
        // Left over from an earlier sound.
        var stereo = new short[] { 9, 9, 9, 9 };
        VoiceEarAudio.ToStereo(mono, ear, stereo);
        Assert.That(stereo, Is.EqualTo(expected));
    }

    [Test]
    public void OnlyLeftAndRightAreOneEar()
    {
        Assert.Multiple(() =>
        {
            Assert.That(VoiceEarAudio.IsOneEar(VoiceEar.Left), Is.True);
            Assert.That(VoiceEarAudio.IsOneEar(VoiceEar.Right), Is.True);
            Assert.That(VoiceEarAudio.IsOneEar(VoiceEar.Both), Is.False);
            Assert.That(VoiceEarAudio.IsOneEar(VoiceEar.Off), Is.False);
        });
    }

    [TestCase(0, VoiceEar.Left)]
    [TestCase(1, VoiceEar.Both)]
    [TestCase(2, VoiceEar.Right)]
    [TestCase(3, VoiceEar.Off)]
    [TestCase(-1, VoiceEar.Both)]
    [TestCase(4, VoiceEar.Both)]
    [TestCase(int.MaxValue, VoiceEar.Both)]
    public void ASettingThatMeansNothingIsBothEars(int value, VoiceEar expected)
    {
        Assert.That(VoiceChannels.ToEar(value), Is.EqualTo(expected));
    }

    [Test]
    public void BarsStartAtTheSideOfTheEar()
    {
        var left = VoiceBarLayout.GetColumn(VoiceEar.Left, 0f, 10f, Width);
        var right = VoiceBarLayout.GetColumn(VoiceEar.Right, 0f, 10f, Width);
        var both = VoiceBarLayout.GetColumn(VoiceEar.Both, 0f, 10f, Width);
        Assert.Multiple(() =>
        {
            Assert.That(left.First, Is.EqualTo(new VoiceBarLayout.Span(0f, 10f)));
            Assert.That(left.Second.Empty, Is.True);
            Assert.That(right.First, Is.EqualTo(new VoiceBarLayout.Span(90f, 100f)));
            Assert.That(right.Second.Empty, Is.True);
            Assert.That(both.First, Is.EqualTo(new VoiceBarLayout.Span(40f, 50f)));
            Assert.That(both.Second, Is.EqualTo(new VoiceBarLayout.Span(50f, 60f)));
        });
    }

    [Test]
    public void OlderBarsAreFurtherFromTheEar()
    {
        var left = VoiceBarLayout.GetColumn(VoiceEar.Left, 20f, 30f, Width);
        var right = VoiceBarLayout.GetColumn(VoiceEar.Right, 20f, 30f, Width);
        var both = VoiceBarLayout.GetColumn(VoiceEar.Both, 20f, 30f, Width);
        Assert.Multiple(() =>
        {
            Assert.That(left.First, Is.EqualTo(new VoiceBarLayout.Span(20f, 30f)));
            Assert.That(right.First, Is.EqualTo(new VoiceBarLayout.Span(70f, 80f)));
            Assert.That(both.First, Is.EqualTo(new VoiceBarLayout.Span(20f, 30f)));
            Assert.That(both.Second, Is.EqualTo(new VoiceBarLayout.Span(70f, 80f)));
        });
    }

    [TestCase(VoiceEar.Left)]
    [TestCase(VoiceEar.Right)]
    [TestCase(VoiceEar.Both)]
    public void BarsStayInside(VoiceEar ear)
    {
        for (var near = 0f; near < Width; near += 7f)
        {
            var (first, second) = VoiceBarLayout.GetColumn(ear, near, near + 7f, Width);
            foreach (var span in new[] { first, second })
            {
                Assert.That(span.Left, Is.InRange(0f, Width), $"{near}");
                Assert.That(span.Right, Is.InRange(0f, Width), $"{near}");
            }
        }

        var (outside, other) = VoiceBarLayout.GetColumn(ear, Width, Width + 7f, Width);
        Assert.That(outside.Empty && other.Empty, Is.True, "A bar that has run out is still drawn.");
    }
}
