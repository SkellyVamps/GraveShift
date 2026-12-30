#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Utility;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Shuttles.Components;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.GameRules;

public sealed class AllGamePresetsStartTest : AntagTest
{
    // GraveShift: the round-start xenomorphs start at a vent and the default test map has none.
    private const string MapWithVent = "AllGamePresetsStartTestMap";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: gameMap
  id: {MapWithVent}
  mapName: {MapWithVent}
  mapPath: /Maps/test-map.yml
  minPlayers: 0
  stations:
    TestMap:
      stationProto: StandardNanotrasenStation
      components:
      - type: StationNameSetup
        mapNameTemplate: ""Test""
      - type: StationJobs
        availableJobs:
          Passenger: [ -1, -1 ]
";

    /// <summary>
    /// A list of blacklisted <see cref="GamePresetPrototype"/> for this test. Some down streams might make changes which nuke upstream game modes they don't use.
    /// This prevents them from being tested. If you use this to silence valid test fails and your game fails to start. Skill issue. Do 100 push-ups.
    /// </summary>
    /// <remarks>
    /// Using <see langword="string"/> to prevent the YAML linter from failing if this is empty.
    /// </remarks>
    private static readonly HashSet<string> IgnoredPresets =
    [

    ];

    private static readonly string[] GamePresets = GameDataScrounger.PrototypesOfKind<GamePresetPrototype>().Where(p => !IgnoredPresets.Contains(p)).ToArray();

    // Tests that all game modes can start given ideal circumstances.
    [Test]
    [TestOf(typeof(ServerGameTicker)), TestOf(typeof(AntagSelectionSystem)), TestOf(typeof(AntagSelectionComponent))]
    [TestCaseSource(nameof(GamePresets))]
    [Description("Ensures all Game Presets are able to start and assign all antags correctly without spawning anyone in nullspace.")]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GameTickerIgnoredPresets), GameTicker.DummyGameRule)]
    [EnsureCVar(Side.Server, typeof(GoobCVars), nameof(GoobCVars.AchievementsEnabled), false)] // GraveShift: the dummy players are not in the database.
    public async Task TestAllGamemodesCanStart(string presetId)
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, MapWithVent); // GraveShift

        // Initially in the lobby
        await Server.WaitAssertion(() =>
        {
            Assert.That(STicker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(Client.AttachedEntity, Is.Null);
            Assert.That(STicker.PlayerGameStatuses[Client.User!.Value], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
        });

        var preset = SProtoMan.Index<GamePresetPrototype>(presetId);

        // Spawn the minimum number of players.
        List<ICommonSession> players = [Client.Session!];
        var min = 0;
        await Server.WaitPost(() =>
        {
            min = STicker.GetMinimumPlayerCount(preset);
        });

        // We should already have one client connected, and we need to check the min

        // If we have antags, make sure that those with the correct preferences can spawn with them!
        List<(AntagSpecifierPrototype, int)> rules = [];

        var antags = 0;
        await Server.WaitPost(() =>
        {
            foreach (var ruleId in preset.Rules)
            {
                if (STicker.IsIgnored(ruleId))
                    continue;

                if (!SProtoMan.Resolve(ruleId, out var rule))
                    continue; // Bruh moment

                // Ignore non-antag game-rules.
                if (!rule.TryComp<AntagSelectionComponent>(out var antag, SEntMan.ComponentFactory))
                    continue;

                var runningCount = 0;

                foreach (var selector in antag.Antags)
                {
                    // Throw on invalid prototypes, skip roundstart ghost roles.
                    if (!SProtoMan.Resolve(selector.Proto, out var definition) || definition.PrefRoles.Count == 0)
                        continue;

                    var count = AntagSys.GetTargetAntagCount(selector, min, ref runningCount);
                    antags += count;
                    rules.Add((definition, count));
                }
            }
        });

        // No preset should ever try to spawn more antags roundstart than it can spawn players.
        Assert.That(antags, Is.LessThanOrEqualTo(min));
        if (min > 1)
        {
            var dummies = await Server.AddDummySessions(min - 1);
            // Put our client at the front of the list.
            players = players.Union(dummies).ToList();
        }

        await Pair.RunUntilSynced();

        // This also ensures that admin commands work properly :P
        await Server.WaitPost(() =>
        {
            STicker.ToggleReadyAll(true);
        });

        // GraveShift: some of Goob's species cannot be some antags (a plasmaman is immune to zombies), so everyone is human.
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        await Server.WaitPost(() =>
        {
            foreach (var user in players.Select(player => player.UserId))
            {
                var profile = (HumanoidCharacterProfile) prefs.GetPreferences(user).SelectedCharacter;
                prefs.SetProfile(user, 0, profile.WithSpecies(SharedHumanoidAppearanceSystem.DefaultSpecies)).Wait();
            }
        });

        var i = 0;
        foreach (var (antag, amount) in rules)
        {
            for (var count = 0; count < amount; count++)
            {
                await Pair.SetAntagPreference(antag.PrefRoles.FirstOrDefault(), true, players[i++].UserId);
                Assert.That(i, Is.LessThan(min), $"Tried to assign more antags than there were players");
            }
        }

        await Pair.RunUntilSynced();
        await Pair.WaitCommand($"setgamepreset {presetId}");
        await Pair.WaitCommand("startround");
        await Pair.RunUntilSynced();

        // Game should have started
        await Server.WaitAssertion(() =>
        {
            Assert.That(STicker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(STicker.PlayerGameStatuses.Values.All(x => x == PlayerGameStatus.JoinedGame));
            Assert.That(STicker.PlayerGameStatuses, Has.Count.EqualTo(players.Count));
        });
        Assert.That(CEntMan.EntityExists(Client.AttachedEntity));

        var player = Pair.Player!.AttachedEntity!.Value;
        Assert.That(SEntMan.EntityExists(player));

        // Start all game presets so antags spawn!
        await Server.WaitPost(STicker.StartGamePresetRules);
        await Pair.RunUntilSynced();

        await Server.WaitAssertion(() =>
        {
            var j = 0;
            foreach (var (antag, amount) in rules)
            {
                for (var count = 0; count < amount; count++)
                {
                    SAssertAntagInitialized(antag, players[j++]);
                }
            }
        });

        using (Assert.EnterMultipleScope())
        {
            // Maps now exist
            Assert.That(SEntMan.Count<MapComponent>(), Is.GreaterThan(0));
            Assert.That(SEntMan.Count<MapGridComponent>(), Is.GreaterThan(0));
            Assert.That(SEntMan.Count<StationCentcommComponent>(), Is.EqualTo(1));
        }

        // Clear game preset and return to lobby
        await Pair.WaitCommand("golobby");
        STicker.SetGamePreset((GamePresetPrototype)null!);
        await Pair.RunUntilSynced();
    }
}
