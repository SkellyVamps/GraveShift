// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Logs;
using Content.Server.GameTicking;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Admins can look up who really spoke as an admin ghost, whatever name others got.
/// </summary>
[TestOf(typeof(VoiceLogSystem))]
public sealed class VoiceGhostRecordedTest : VoiceGhostGameTest
{
    // The recordings of this server cannot be opened a second time.
    public override PoolSettings PoolSettings => new()
    {
        AdminLogsEnabled = true,
        DummyTicker = false,
        Connected = true,
        Destructive = true,
    };

    [SidedDependency(Side.Server)] private IAdminLogManager _adminLogs = default!;
    [SidedDependency(Side.Server)] private ILogManager _log = default!;
    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private VoiceLogManager _logs = default!;

    [Test]
    public async Task TheLogsSayWhoReallySpoke()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"graveshift-voice-logs-{Guid.NewGuid()}");
        Directory.CreateDirectory(directory);
        try
        {
            // The admin log has no names for dummy sessions, so the client is the admin.
            var admin = ServerSession!;
            await EmbodyClient(0f);
            var ghost = await Haunt(admin, AdminGhost);
            await Server.WaitPost(() =>
            {
                SetAdmin(admin, true);
                Metadata.SetEntityName(ghost, RealName);
                _logs.Open(directory, _log.GetSawmill("voice.logs"));
            });
            await OverrideCVar(Side.Server, GoobCVars.VoiceLogEnabled, true);

            await AlwaysOn(admin, VoiceChannels.Dead);
            await Speak(admin);
            await SetName(admin, VoiceGhostName.CentralCommand);
            await AlwaysOn(admin, Channel);
            await Speak(admin);
            await SetName(admin, VoiceGhostName.Account);
            await Speak(admin);
            // Beside the ghost everyone sees who it is.
            await AlwaysOn(admin, null);
            await Speak(admin);

            // Writes what is left.
            var round = 0;
            await Server.WaitPost(() =>
            {
                _logs.Shutdown();
                round = _ticker.RoundId;
            });

            var track = await _logs.ReadTrack(round, admin.UserId.UserId);
            Assert.That(track, Is.Not.Null);
            Assert.That(track!.Value.Username, Is.EqualTo(admin.Name));
            Assert.That(track.Value.Segments.Select(segment => (segment.Name, segment.Channel, segment.ShownName, segment.ByAdminGhost)),
                Is.EqualTo(new List<(string, string, string?, bool)>
                {
                    (RealName, VoiceChannels.Dead, null, false),
                    (RealName, Channel, CentralCommand, true),
                    (RealName, Channel, admin.Name, true),
                    (RealName, string.Empty, null, false),
                }));

            var filter = new LogFilter { Search = CentralCommand, Types = new HashSet<LogType> { LogType.Action } };
            await PoolManager.WaitUntil(Server, async () => (await _adminLogs.CurrentRoundLogs(filter)).Count > 0);
            var logs = await _adminLogs.CurrentRoundLogs(filter);
            Assert.That(logs, Has.Count.EqualTo(1));
            Assert.That(logs[0].Message, Does.Contain(admin.Name));
        }
        finally
        {
            await Server.WaitPost(() => _logs.Shutdown());
            Directory.Delete(directory, true);
        }
    }
}
