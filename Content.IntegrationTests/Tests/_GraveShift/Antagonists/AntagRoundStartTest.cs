// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.CCVar;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// How antags are drawn when a round starts from the lobby, which jobs the chosen players get, and how the nuke round counts them at the end.
/// </summary>
[TestOf(typeof(AntagSelectionSystem))]
public sealed class AntagRoundStartTest : GameTest
{
    private const string Dynamic = "AntagRoundStartTestDynamic";
    private const string NoPlace = "AntagRoundStartTestNoPlace";
    private const string Map = "AntagRoundStartTestMap";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: DynamicRule
  id: {Dynamic}
  components:
  - type: DynamicRule
    table: !type:AllSelector
      children:
      - id: Traitor
      - id: Thief
      - id: Changeling

- type: antagSpecifier
  parent: RestrictedAntag
  id: {NoPlace}
  prefRoles:
  - Traitor

- type: entity
  parent: BaseGameRule
  id: {NoPlace}
  components:
  - type: AntagSelection
    selectionTime: PrePlayerSpawn
    antags:
    - !type:FixedAntagCount
      proto: {NoPlace}

- type: gameMap
  id: {Map}
  mapName: {Map}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
      - type: StationNameSetup
        mapNameTemplate: ""Empty""
      - type: StationJobs
        availableJobs:
          Passenger: [ -1, -1 ]
          MedicalIntern: [ -1, -1 ]
          Chaplain: [ -1, -1 ]
";

    private static readonly string[] DynamicAntags = { "Traitor", "Thief", "Changeling" };

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly AntagSelectionSystem _antag = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly SharedJobSystem _jobs = default!;
    [SidedDependency(Side.Server)] private readonly IServerPreferencesManager _preferences = default!;

    [Test]
    [Description("The rules Dynamic starts with share one draw: every antag goes to somebody else, although all players want all of them.")]
    public async Task DynamicSharesOneDraw()
    {
        // The changeling needs 15 players. There is one place for each antag.
        var players = (await Server.AddDummySessions(14)).Append(ServerSession!).ToArray();
        await RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            foreach (var player in players)
            {
                var profile = (HumanoidCharacterProfile) _preferences.GetPreferences(player.UserId).SelectedCharacter;
                profile = profile.WithSpecies(SharedHumanoidAppearanceSystem.DefaultSpecies); // Some species cannot be a changeling.
                foreach (var antag in DynamicAntags)
                {
                    profile = profile.WithAntagPreference(antag, true);
                }

                _preferences.SetProfile(player.UserId, 0, profile).Wait();
            }

            _ticker.AddGameRule(Dynamic);
            _ticker.ToggleReadyAll(true);
            _ticker.StartRound();
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var started = SEntMan.EntityQuery<DynamicRuleComponent>().Single().Rules;
            Assert.That(started.Select(rule => SEntMan.GetComponent<MetaDataComponent>(rule).EntityPrototype?.ID), Is.EquivalentTo(DynamicAntags));

            var chosen = started.SelectMany(rule => SEntMan.GetComponent<AntagSelectionComponent>(rule).PreSelectedSessions.Values)
                .SelectMany(sessions => sessions)
                .ToList();
            Assert.That(chosen, Has.Count.EqualTo(3));
            Assert.That(chosen, Is.Unique, "A player was chosen twice.");

            // Skip the delays.
            foreach (var rule in started)
            {
                if (!_ticker.IsGameRuleActive(rule))
                    _ticker.StartGameRule(rule);
                Assert.That(_ticker.IsGameRuleActive(rule));
            }

            Assert.That(players.Where(player => AntagRoles(player) > 0), Is.EquivalentTo(chosen));
            Assert.That(players.Select(AntagRoles), Is.All.LessThanOrEqualTo(1), "A player has two antag roles.");
        });
    }

    [Test]
    [Description("Somebody chosen as an antag does not get a job that rules the antag out. In the next round, without the antag, they get it.")]
    [TestCase("Traitor", "MedicalIntern")]
    [TestCase("Heretic", "Chaplain")]
    public async Task JobOfAChosenPlayer(string antag, string barredJob)
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, Map);
        await Pair.SetJobPriorities((barredJob, JobPriority.High), ("Passenger", JobPriority.Medium));

        await Pair.SetAntagPreference(antag, true);
        await StartRoundWith(antag);
        AssertRound("Passenger", 1);

        await Server.WaitPost(() => _ticker.RestartRound());
        await RunTicksSync(5);

        await Pair.SetAntagPreference(antag, false);
        await StartRoundWith(antag);
        AssertRound(barredJob, 0);

        void AssertRound(string job, int chosen)
        {
            Assert.That(_jobs.MindTryGetJobId(ServerSession!.GetMind(), out var actual));
            Assert.That(actual?.Id, Is.EqualTo(job));

            var rule = SEntMan.EntityQuery<AntagSelectionComponent>().Single(rule => rule.Antags.Any(count => count.Proto == antag));
            Assert.That(rule.PreSelectedSessions.Values.Sum(sessions => sessions.Count), Is.EqualTo(chosen));
        }
    }

    [Test]
    [Description("If a rule whose antags do not start as crew has no place for them, the player gets an ordinary job and is no antag.")]
    [EnsureCVar(Side.Server, typeof(RTCVars), nameof(RTCVars.FailureLogLevel), LogLevel.Fatal)] // The missing place is logged as an error.
    public async Task NoPlaceForTheAntag()
    {
        await Pair.SetAntagPreference("Traitor", true);
        await StartRoundWith(NoPlace);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<AntagSelectionComponent>().Single(rule => rule.Antags.Any(count => count.Proto == NoPlace));
            Assert.That(rule.PreSelectedSessions.Values.Sum(sessions => sessions.Count), Is.Zero);
            Assert.That(rule.AssignedMinds, Is.Empty);
            Assert.That(ServerSession!.AttachedEntity, Is.Not.Null);
        });
    }

    [Test]
    [Description("The result of a nuke round says that all operatives live only if every one of them does.")]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GridFill), true)] // Gives them their shuttle. Without it they count as stranded.
    [TestCase(false, WinCondition.AllNukiesAlive)]
    [TestCase(true, WinCondition.SomeNukiesAlive)]
    public async Task NukeRoundResult(bool oneDies, WinCondition expected)
    {
        var dummies = await Server.AddDummySessions(2);
        await RunTicksSync(5);
        await Pair.SetAntagPreference("NukeopsCommander", true);
        foreach (var player in dummies)
        {
            await Pair.SetAntagPreference("Nukeops", true, player.UserId);
        }

        // Three people but only two kinds of antag, so that counting kinds gives a different result.
        await StartRoundWith("Nukeops", 1, 0, 2);

        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.AllComponents<NukeopsRuleComponent>().Single();
            Assert.That(_antag.GetAssignedAntagCount(SEntMan.GetComponent<AntagSelectionComponent>(rule.Uid)), Is.EqualTo(3));
            if (oneDies)
                _mobState.ChangeMobState(dummies[0].AttachedEntity!.Value, MobState.Dead);

            _ticker.EndRound();

            var alive = rule.Component.WinConditions
                .Where(condition => condition is WinCondition.AllNukiesAlive or WinCondition.SomeNukiesAlive or WinCondition.AllNukiesDead);
            Assert.That(alive, Is.EqualTo(new[] { expected }));
        });
    }

    private async Task StartRoundWith(EntProtoId id, params int[] counts)
    {
        await Server.WaitPost(() =>
        {
            var rule = _ticker.AddGameRule(id)!.Value;
            if (counts.Length > 0)
                _antag.SetAntagCounts((rule, SEntMan.GetComponent<AntagSelectionComponent>(rule)), counts);

            _ticker.ToggleReadyAll(true);
            _ticker.StartRound(force: true);
        });
        await RunTicksSync(5);
    }

    private int AntagRoles(ICommonSession player)
    {
        var mind = SEntMan.GetComponent<MindComponent>(player.GetMind()!.Value);
        return mind.MindRoleContainer.ContainedEntities.Count(role => SEntMan.GetComponent<MindRoleComponent>(role).Antag);
    }
}
