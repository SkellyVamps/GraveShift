// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Logs;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Admins can look up who spoke under which name.
/// </summary>
[TestOf(typeof(VoiceDisguiseSystem))]
public sealed class VoiceDisguiseAdminLogTest : VoiceDisguiseGameTest
{
    public override PoolSettings PoolSettings => new()
    {
        AdminLogsEnabled = true,
        DummyTicker = false,
        Connected = true,
    };

    [SidedDependency(Side.Server)] private IAdminLogManager _logs = default!;

    [Test]
    public async Task EachChangeIsLoggedOnce()
    {
        // Other tests may have logged something in the same round.
        var name = $"Olga {Guid.NewGuid().ToString()[..8]}";
        var (session, _) = await AddDisguiser(0f);

        await Change(() => Disguise.TrySetName(session, name));
        await AssertLogs(1);
        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Robot));
        await AssertLogs(2);
        await Change(() => Disguise.TrySwitch(session, true));
        await AssertLogs(3);
        await Change(() => Disguise.TrySetStyle(session, true, null, "JobIconCaptain"));
        Assert.That((await AssertLogs(4)).Count(log => log.Message.Contains("JobIconCaptain")), Is.EqualTo(1));

        // Nothing new.
        await Change(() => Disguise.TrySetName(session, name));
        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Robot));
        await Change(() => Disguise.TrySwitch(session, true));
        await Change(() => Disguise.TrySetStyle(session, true, null, "JobIconCaptain"));
        await AssertLogs(4);

        async Task<List<SharedAdminLog>> AssertLogs(int count)
        {
            await RunTicksSync(30);
            var filter = new LogFilter { Search = name, Types = new HashSet<LogType> { LogType.Action } };
            await PoolManager.WaitUntil(Server, async () => (await _logs.CurrentRoundLogs(filter)).Count >= count);
            var logs = await _logs.CurrentRoundLogs(filter);
            Assert.That(logs, Has.Count.EqualTo(count));
            return logs;
        }
    }
}
