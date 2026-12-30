// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// What the recording of someone who really speaks says about their disguise. How it is stored is tested in
/// <see cref="VoiceDisguiseRecordingTest"/>.
/// </summary>
[TestOf(typeof(VoiceLogSystem))]
public sealed class VoiceDisguiseRecordedTest : VoiceDisguiseGameTest
{
    // The recordings of this server cannot be opened a second time.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Destructive = true,
    };

    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private ILogManager _log = default!;
    [SidedDependency(Side.Server)] private VoiceLogManager _logs = default!;

    [Test]
    public async Task TheRecordingSaysWhoWasShown()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"graveshift-voice-logs-{Guid.NewGuid()}");
        Directory.CreateDirectory(directory);
        try
        {
            await EmbodyClient(2f);
            var (session, body) = await AddDisguiser(0f);
            await Server.WaitPost(() => _logs.Open(directory, _log.GetSawmill("voice.logs")));
            await OverrideCVar(Side.Server, GoobCVars.VoiceLogEnabled, true);

            await Speak(session);
            await SwitchOn(session);
            await Speak(session);

            // Nobody else hears a test, so it is not recorded.
            await Change(() => Disguise.TryTest(session, true));
            await Speak(session);
            await Change(() => Disguise.TryTest(session, false));

            await SwitchOff(session);
            await Server.WaitAssertion(() =>
            {
                var mask = SEntMan.SpawnAtPosition(Mask, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
                Assert.That(Inventory.TryEquip(body, mask, "mask", silent: true, force: true), Is.True);
            });
            await TakeOff(body);
            var (maskName, _) = await Shown(body);
            await Speak(session);

            // Writes what is left.
            var round = 0;
            await Server.WaitPost(() =>
            {
                _logs.Shutdown();
                round = _ticker.RoundId;
            });

            var track = await _logs.ReadTrack(round, session.UserId.UserId);
            Assert.That(track, Is.Not.Null);
            var segments = track!.Value.Segments;
            Assert.That(segments.Select(segment => segment.Name), Has.All.EqualTo(RealName));
            Assert.That(segments.Select(segment => (segment.Disguised, segment.ByDisguiser, segment.ShownName, segment.ShownVoice)),
                Is.EqualTo(new List<(bool, bool, string?, VoiceEffect)>
                {
                    (false, false, null, VoiceEffect.None),
                    (true, true, FakeName, VoiceEffect.Deep),
                    (true, false, maskName, VoiceEffect.None),
                }));
        }
        finally
        {
            await Server.WaitPost(() => _logs.Shutdown());
            Directory.Delete(directory, true);
        }
    }
}
