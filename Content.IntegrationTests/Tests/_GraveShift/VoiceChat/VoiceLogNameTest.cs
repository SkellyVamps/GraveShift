// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Client._GraveShift.VoiceChat;
using Content.Goobstation.Client.VoiceChat.Logs;
using Content.Goobstation.Shared._GraveShift.NanoChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Radio;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The admins' voice log names voice-only channels as it names radio channels.
/// </summary>
[TestOf(typeof(VoiceLogLane))]
public sealed class VoiceLogNameTest : GameTest
{
    private const string Speaker = "Urist McSpeaker";
    private static readonly ProtoId<RadioChannelPrototype> Engineering = "Engineering";

    [TestCase("Engineering")]
    [TestCase("VoiceEngineering1")]
    public async Task AChannelHasItsNameAndColour(string id)
    {
        await Client.WaitAssertion(() =>
        {
            var name = VoiceChannels.GetInfo(CProtoMan, id).Name;
            Assert.That(name, Is.Not.EqualTo("VoiceEngineering1"));

            foreach (var partner in new[] { null, "Urist McPartner" })
            {
                var segment = new VoiceLogSegment(0, VoiceLogFlags.Radio, Speaker, NanoChatCallLog.Join(id, partner), Array.Empty<byte>());
                var label = VoiceLogLane.SegmentLabel(CProtoMan, segment);
                Assert.Multiple(() =>
                {
                    Assert.That(label, Does.Contain(Speaker));
                    Assert.That(label, Does.EndWith(name));
                    if (partner != null)
                        Assert.That(label, Does.Contain(partner));
                    Assert.That(VoiceLogLane.SegmentColor(CProtoMan, segment),
                        Is.EqualTo(CProtoMan.Index(Engineering).Color));
                });
            }
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ADisguisedVoiceHasBothNames(bool byDisguiser)
    {
        const string shown = "Olga Madeup";
        await Client.WaitAssertion(() =>
        {
            var plain = new VoiceLogSegment(0, VoiceLogFlags.None, Speaker, string.Empty, Array.Empty<byte>());
            Assert.That(VoiceLogLane.SegmentLabel(CProtoMan, plain), Is.EqualTo(Speaker));

            var segment = plain with { Disguised = true, ByDisguiser = byDisguiser, ShownName = shown, ShownVoice = VoiceEffect.Deep };
            var label = VoiceLogLane.SegmentLabel(CProtoMan, segment);
            Assert.That(label, Does.Contain(Speaker).And.Contain(shown).And.Contain(VoiceDisguiseControl.GetVoiceName(VoiceEffect.Deep)));
            Assert.That(VoiceLogLane.SegmentLabel(CProtoMan, segment with { ByDisguiser = !byDisguiser }), Is.Not.EqualTo(label));
        });
    }

    [Test]
    public async Task TwoChannelsAtOnceAreBothNamed()
    {
        await Client.WaitAssertion(() =>
        {
            var channels = VoiceChannels.Join(["Engineering", "VoiceSecurity1"]);
            var segment = new VoiceLogSegment(0, VoiceLogFlags.Radio, Speaker, channels, Array.Empty<byte>());
            var label = VoiceLogLane.SegmentLabel(CProtoMan, segment);
            Assert.Multiple(() =>
            {
                Assert.That(label, Does.Contain(VoiceChannels.GetInfo(CProtoMan, "Engineering").Name));
                Assert.That(label, Does.Contain(VoiceChannels.GetInfo(CProtoMan, "VoiceSecurity1").Name));
                Assert.That(VoiceLogLane.SegmentColor(CProtoMan, segment), Is.EqualTo(CProtoMan.Index(Engineering).Color));
            });
        });
    }
}
