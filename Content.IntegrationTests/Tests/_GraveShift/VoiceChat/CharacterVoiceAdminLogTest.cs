// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Logs;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Admins can look up who joined with a changed voice.
/// </summary>
[TestOf(typeof(CharacterVoiceSystem))]
public sealed class CharacterVoiceAdminLogTest : CharacterVoiceGameTest
{
    public override PoolSettings PoolSettings => new()
    {
        AdminLogsEnabled = true,
        DummyTicker = false,
        Connected = true,
    };

    private static readonly EntProtoId DeathMatch = "DeathMatch31";

    [SidedDependency(Side.Server)] private IAdminLogManager _logs = default!;
    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private ServerStationSystem _stations = default!;

    [Test]
    public async Task OnlyAChangedVoiceIsLogged()
    {
        // Other tests may have logged something in the same round.
        var id = Guid.NewGuid().ToString()[..8];
        await Join($"Real {id}", default);
        await Join($"Changed {id}", Low);

        var logs = await Find(id);
        Assert.That(logs, Has.Count.EqualTo(1));
        Assert.That(logs[0], Does.Contain($"Changed {id}").And.Contain(Low.ToString()));

        async Task Join(string name, VoiceProfile voice)
        {
            var (session, body) = await AddPlayer(0f, prototype: Lizard);
            await Server.WaitPost(() =>
            {
                Metadata.SetEntityName(body, name);
                Bodies.Set(body, voice, true);
                var profile = HumanoidCharacterProfile.DefaultWithSpecies("Reptilian").WithCharacterVoice(voice);
                SEntMan.EventBus.RaiseLocalEvent(body, new PlayerSpawnCompleteEvent(body, session, null, true, true, 1, body, profile), true);
            });
        }
    }

    /// <summary>
    /// This mode puts players into their bodies by itself.
    /// </summary>
    [Test]
    public async Task ADeathmatchIsLoggedToo()
    {
        var session = await Server.AddDummySession();
        await RunTicksSync(5);
        var name = $"Fighter {Guid.NewGuid().ToString()[..8]}";
        var rule = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            Players.JoinGame(session);
            Assert.That(_ticker.StartGameRule(DeathMatch, out var started), Is.True);
            rule = started!.Value.Owner;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Reptilian").WithName(name).WithCharacterVoice(Low);
            var ev = new PlayerBeforeSpawnEvent(session, profile, null, true, _stations.GetStations().First());
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(SEntMan.GetComponent<VoiceCharacterComponent>(session.AttachedEntity!.Value).ChosenBy, Is.EqualTo(session.UserId));
        });
        try
        {
            var logs = (await Find(name)).Where(log => log.Contains("character voice")).ToList();
            Assert.That(logs, Has.Count.EqualTo(1));
            Assert.That(logs[0], Does.Contain(Low.ToString()));
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                _ticker.EndGameRule(rule);
                SEntMan.DeleteEntity(rule);
            });
        }
    }

    private async Task<List<string>> Find(string text)
    {
        var filter = new LogFilter { Search = text, Types = new HashSet<LogType> { LogType.Action } };
        await PoolManager.WaitUntil(Server, async () => (await _logs.CurrentRoundLogs(filter)).Count >= 1);
        await RunTicksSync(30);
        return (await _logs.CurrentRoundLogs(filter)).Select(log => log.Message).ToList();
    }
}
