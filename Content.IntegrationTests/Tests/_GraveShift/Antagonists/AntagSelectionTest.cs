// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Goobstation.Shared.MisandryBox.Thunderdome;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Goobstation.Antag;
using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.NukeOps;
using Content.Shared.Players;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// What was kept from Goob, or decided by the owner, when official's antag selection was taken over.
/// </summary>
[TestOf(typeof(ServerAntagSelectionSystem))]
public sealed class AntagSelectionTest : GameTest
{
    private const string Traitor = "Traitor";
    private static readonly EntProtoId DragonSpawn = "DragonSpawn";
    private static readonly ProtoId<AntagSpecifierPrototype> Heretic = "Heretic";

    /// <summary>
    /// How many of each antag a rule gives, from which player count on. Rules that are not here give one of each antag.
    /// </summary>
    private static readonly Dictionary<string, string[]> Counts = new()
    {
        ["CalmHeretic"] = new[] { "0:1 40:2" },
        ["CalmLing"] = new[] { "0:1 30:2" },
        ["CalmTraitor"] = new[] { "0:1 30:2 45:3" },
        ["Calmops"] = new[] { "0:1", "0:1", "0:1 50:2 60:3 80:4 100:5 120:6 140:7 160:8 180:9" },
        ["Changeling"] = new[] { "0:1 24:2 36:3 48:4" },
        ["CorporateAgent"] = new[] { "0:1 50:2" },
        ["CosmicCult"] = new[] { "0:2 30:3 40:4 50:5 60:6" },
        ["DummyNonAntag"] = new[] { "0:1 60:2" },
        ["Gangwars"] = new[] { "0:1 30:2 45:3 60:4" },
        ["Heretic"] = new[] { "0:1 30:2 45:3" },
        ["Honkops"] = new[] { "0:1", "0:1", "0:1 36:2 48:3 64:4 80:5 96:6 112:7 128:8 144:9 160:10" },
        ["Nukeops"] = new[] { "0:1", "0:1", "0:1 36:2 48:3 64:4 80:5 96:6 112:7 128:8 144:9 160:10" },
        ["OopsAllThieves"] = new[] { "0:1 14:2 21:3 28:4 35:5 42:6 49:7 56:8 63:9 70:10" },
        ["PiratesSpawn"] = new[] { "0:5" },
        ["Revolutionary"] = new[] { "0:1 30:2 45:3" },
        ["SingulothKnightsMidround"] = new[] { "0:3" },
        ["SleeperAgents"] = new[] { "0:1 20:2" },
        ["SleeperAgentsWizard"] = new[] { "0:4 50:5 60:6" },
        ["SubXenoborgs"] = new[] { "0:1", "0:4" },
        ["SubgamemodeTraitor"] = new[] { "0:1 20:2 30:3" },
        ["Thief"] = new[] { "0:1 30:2 45:3" },
        ["Traitor"] = new[] { "0:1 20:2 30:3 40:4 50:5 60:6 70:7 80:8" },
        ["TraitorMidround"] = new[] { "0:1 20:2" },
        ["VoxRaidersMidround"] = new[] { "0:3 40:4" },
        ["Xenoborgs"] = new[] { "0:1", "0:4" },
        ["XenomorphsInfestation"] = new[] { "0:2 30:3 40:4" },
        ["XenomorphsInfestationRoundstart"] = new[] { "0:2 45:3 60:4" },
        ["Zombie"] = new[] { "0:1 30:2 45:3 60:4" },
        ["ZombieOutbreak"] = new[] { "0:1 20:2 30:3" },
    };

    /// <summary>
    /// Heads of staff can only be these antags.
    /// </summary>
    private static readonly Dictionary<string, string[]> HeadsAllowed = new()
    {
        ["CorporateAgent"] = new[] { "HeadOfPersonnel", "HeadOfSecurity", "ChiefMedicalOfficer", "ChiefEngineer", "Quartermaster", "ResearchDirector" },
        ["GangLeader"] = new[] { "Quartermaster" },
    };

    private static readonly string[] BarredJobs =
    {
        // Command
        "Captain", "BlueshieldOfficer", "NanotrasenRepresentative",
        "HeadOfPersonnel", "HeadOfSecurity", "ChiefMedicalOfficer", "ChiefEngineer", "Quartermaster", "ResearchDirector",
        // Security
        "Warden", "SecurityOfficer", "SecurityCadet", "SecurityClown", "Detective", "Brigmedic",
        // Trainees and the like
        "MedicalIntern", "ResearchAssistant", "TechnicalAssistant", "TramDriver", "Visitor",
        // Silicons
        "Borg", "StationAi",
        // Central Command and special forces
        "CBURN", "CentralCommandOfficial", "Conquest", "DeathSquad", "Diplomat", "ERTChaplain", "ERTEngineer", "ERTJanitor",
        "ERTLeader", "ERTMedical", "ERTSecurity", "GovernmentMan", "HecuOperative", "Inspector", "NanotrasenCareerTrainer",
        "NavyCaptain", "NavyOfficer", "NavyOfficerUndercover", "OuterCommander", "SpecialOperationsOfficer",
    };

    public override PoolSettings PoolSettings => new() { DummyTicker = false, Connected = true, Dirty = true };

    [SidedDependency(Side.Server)] private readonly ServerAntagSelectionSystem _antag = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly PlayTimeTrackingManager _playTime = default!;
    [SidedDependency(Side.Server)] private readonly LastRolledAntagManager _lastRolled = default!;

    [Test]
    [Description("Every rule gives the number of antags it gave before official's selection was taken over, from 0 to 199 players.")]
    public async Task NumberOfAntags()
    {
        await Server.WaitAssertion(() =>
        {
            var checkedRules = new List<string>();
            using (Assert.EnterMultipleScope())
            {
                foreach (var rule in SProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (rule.Abstract || Pair.IsTestPrototype(rule)
                        || !rule.TryComp<AntagSelectionComponent>(out var selection, SEntMan.ComponentFactory))
                        continue;

                    checkedRules.Add(rule.ID);
                    var expected = Counts.GetValueOrDefault(rule.ID) ?? selection.Antags.Select(_ => "0:1").ToArray();
                    for (var players = 0; players < 200; players++)
                    {
                        Assert.That(_antag.GetAntagCounts(selection, players), Is.EqualTo(expected.Select(steps => At(steps, players))),
                            $"{rule.ID} at {players} players");
                    }
                }

                Assert.That(Counts.Keys.Except(checkedRules), Is.Empty, "These rules are gone.");
            }
        });

        static int At(string steps, int players)
        {
            var step = steps.Split(' ').Select(text => text.Split(':')).Last(parts => int.Parse(parts[0]) <= players);
            return int.Parse(step[1]);
        }
    }

    [Test]
    [Description("No antag picks someone in a barred job. Heads of staff can only be Corporate Agents, and the Quartermaster a gang leader.")]
    public async Task JobsThatAreNeverAntags()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var antag in SProtoMan.EnumeratePrototypes<AntagSpecifierPrototype>())
                {
                    if (!antag.PickPlayer)
                        continue;

                    var expected = BarredJobs.Except(HeadsAllowed.GetValueOrDefault(antag.ID) ?? Array.Empty<string>());
                    Assert.That(antag.JobBlacklist?.Select(job => job.Id), Is.EquivalentTo(expected), antag.ID);
                }

                foreach (var job in SProtoMan.EnumeratePrototypes<JobPrototype>())
                {
                    Assert.That(_antag.IsJobBarredFromAntag(job.ID), Is.EqualTo(BarredJobs.Contains(job.ID)), $"Currency bonus of {job.ID}");
                }
            }
        });
    }

    [Test]
    [Description("Heads of staff can be Corporate Agents but not ordinary traitors. The Captain, Blueshield and Nanotrasen Representative can be neither.")]
    [TestCase("HeadOfPersonnel", true)]
    [TestCase("HeadOfSecurity", true)]
    [TestCase("ChiefMedicalOfficer", true)]
    [TestCase("ChiefEngineer", true)]
    [TestCase("ResearchDirector", true)]
    [TestCase("Quartermaster", true)]
    [TestCase("Captain", false)]
    [TestCase("BlueshieldOfficer", false)]
    [TestCase("NanotrasenRepresentative", false)]
    [TestCase("Passenger", false)]
    public async Task CorporateAgentJobs(string job, bool allowed)
    {
        await Server.WaitAssertion(() =>
        {
            SpawnAs(job);
            Assert.That(CanBe("CorporateAgent", "CorporateAgent"), Is.EqualTo(allowed));
            Assert.That(CanBe(Traitor, Traitor), Is.EqualTo(job == "Passenger"));
        });
    }

    [Test]
    [Description("Somebody in the Thunderdome is not picked.")]
    public async Task ThunderdomePlayers()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnAs("Passenger");
            Assert.That(CanBe(Traitor, Traitor));
            SEntMan.AddComponent<ThunderdomePlayerComponent>(body);
            Assert.That(CanBe(Traitor, Traitor), Is.False);
        });
    }

    [Test]
    [Description("The chance to be drawn grows with the playtime since the last antag round, between 5 and 20 hours.")]
    [TestCase(1, 5)]
    [TestCase(10, 10)]
    [TestCase(50, 20)]
    public async Task PlaytimeWeight(int hoursSince, int hoursCounted)
    {
        await Server.WaitAssertion(() =>
        {
            PlayedSinceLastAntag(hoursSince);
            var method = typeof(ServerAntagSelectionSystem).GetMethod("GetWeight", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Assert.That(method.Invoke(_antag, new object[] { ServerSession! }), Is.EqualTo(hoursCounted * 3600f).Within(60f));
        });
    }

    [Test]
    [Description("A round-start mode that is started during a round picks living crew who want the role, and they count as drawn.")]
    public async Task StartedDuringARound()
    {
        await Pair.SetAntagPreference(Traitor, true);
        await Server.WaitAssertion(() =>
        {
            var body = SpawnAs("Passenger");
            PlayedSinceLastAntag(30);

            var rule = StartNow(Traitor);
            Assert.That(rule.Comp.PreSelectedSessions[Traitor], Does.Contain(ServerSession));
            Assert.That(_antag.GetAssignedAntagCount(rule, Traitor), Is.EqualTo(1));
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body), "The player lost their body.");
            Assert.That(HoursSinceLastAntag(), Is.EqualTo(0).Within(0.1), "The time of the last antag was not saved.");
        });
    }

    [Test]
    [Description("A mode started during a round leaves crew alone who do not want the role.")]
    public async Task StartedDuringARoundWithoutVolunteers()
    {
        await Server.WaitAssertion(() =>
        {
            SpawnAs("Passenger");
            var rule = StartNow(Traitor);
            Assert.That(_antag.GetAssignedAntagCount(rule.Comp), Is.Zero);
        });
    }

    [Test]
    [Description("Somebody who only wants a related role is taken when nobody wants the role itself.")]
    public async Task FallbackRole()
    {
        await Pair.SetAntagPreference(Traitor, true);
        await Server.WaitAssertion(() =>
        {
            SpawnAs("Passenger");
            var rule = StartNow("SleeperAgents");
            Assert.That(_antag.GetAssignedAntagCount(rule, "TraitorSleeper"), Is.EqualTo(1));
        });
    }

    [Test]
    [Description("A rule whose slots were set to zero picks nobody and makes no ghost role.")]
    public async Task NoSlots()
    {
        await Pair.SetAntagPreference(Traitor, true);
        await Server.WaitAssertion(() =>
        {
            SpawnAs("Passenger");
            foreach (var id in new[] { Traitor, DragonSpawn.Id })
            {
                var rule = StartNow(id, counts: 0);
                Assert.That(_antag.GetAssignedAntagCount(rule.Comp), Is.Zero);
                Assert.That(rule.Comp.PreSelectedSessions.Values.Sum(players => players.Count), Is.Zero);
            }

            Assert.That(SEntMan.Count<GhostRoleAntagSpawnerComponent>(), Is.Zero);
        });
    }

    [Test]
    [Description("The chance of a late joiner is one divided by the player ratio of the rule.")]
    public async Task LateJoinChance()
    {
        await Server.WaitAssertion(() =>
        {
            SpawnAs("Passenger");
            var rule = StartNow(Traitor);
            rule.Comp.Antags[0].PlayerRatio = int.MaxValue;
        });
        await Pair.SetAntagPreference(Traitor, true);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 30; i++)
            {
                Assert.That(_antag.TryMakeLateJoinAntag(ServerSession!), Is.False);
            }

            var query = SEntMan.EntityQueryEnumerator<TraitorRuleComponent, AntagSelectionComponent>();
            Assert.That(query.MoveNext(out _, out var selection));
            selection!.Antags[0].PlayerRatio = 1;
            Assert.That(_antag.TryMakeLateJoinAntag(ServerSession!));
        });
    }

    [Test]
    [Description("A living player whom an admin makes a lone operative keeps their body without the old gear, and does not count as drawn.")]
    public async Task ForcedOnALivingBody()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnAs("Passenger");
            PlayedSinceLastAntag(30);
            Assert.That(_inventory.TryGetSlotEntity(body, "jumpsuit", out var clothes));

            _antag.ForceMakeAntag<NukeopsRuleComponent>(ServerSession!, "LoneOpsSpawn", "LoneOp");

            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body), "The player lost their body.");
            Assert.That(SEntMan.HasComponent<NukeOperativeComponent>(body));
            Assert.That(_inventory.TryGetSlotEntity(body, "jumpsuit", out var uniform), "They have no uniform.");
            Assert.That(uniform, Is.Not.EqualTo(clothes), "They still wear their old clothes.");
            Assert.That(SEntMan.EntityExists(clothes), "Their old clothes are gone.");
            Assert.That(HoursSinceLastAntag(), Is.EqualTo(30).Within(0.1), "The pick reset their time.");
        });
    }

    [Test]
    [Description("A living player whom an admin makes a ninja is moved to where ninjas start.")]
    public async Task ForcedIsMoved()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnAs("Passenger");
            var before = _transform.GetMapCoordinates(body);
            _antag.ForceMakeAntag<NinjaRoleComponent>(ServerSession!, "NinjaSpawn", "SpaceNinja");

            var after = _transform.GetMapCoordinates(body);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
            Assert.That(after.MapId, Is.Not.EqualTo(MapId.Nullspace));
            Assert.That((after.Position - before.Position).Length(), Is.GreaterThan(10f), "They are still where they were.");
        });
    }

    [Test]
    [Description("If somebody chosen for a delayed rule can no longer be the antag when it starts, the place becomes a ghost role.")]
    public async Task LostPickBecomesGhostRole()
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.AddComponent<ThunderdomePlayerComponent>(SpawnAs("Passenger"));
            var rule = _ticker.AddGameRule(DragonSpawn)!.Value;
            var selection = Select(rule);
            selection.Comp.PreSelectedSessions["Dragon"] = new HashSet<ICommonSession> { ServerSession! };
            selection.Comp.PreSelectionsComplete = true;
            _ticker.StartGameRule(rule.AsNullable());

            Assert.That(_antag.GetAssignedAntagCount(selection.Comp), Is.Zero);
            Assert.That(selection.Comp.PreSelectedSessions["Dragon"], Is.Empty);
            Assert.That(SEntMan.Count<GhostRoleAntagSpawnerComponent>(), Is.EqualTo(1));
        });
    }

    [Test]
    [Description("The jobs of a player with two antags are those both allow, and asking for them does not change the antags' own lists.")]
    public async Task JobListsStayTheSame()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "Heretic", "Revolutionary" })
            {
                var rule = Select(_ticker.AddGameRule(id)!.Value);
                rule.Comp.PreSelectedSessions[rule.Comp.Antags[0].Proto] = new HashSet<ICommonSession> { ServerSession! };
            }

            var (whitelist, blacklist) = _antag.GetAntagJobs()[ServerSession!];
            Assert.That(whitelist, Is.Null);
            Assert.That(blacklist!.Select(job => job.Id), Is.EquivalentTo(BarredJobs.Append("Chaplain").Append("Mime")));
            Assert.That(SProtoMan.Index(Heretic).JobBlacklist!.Select(job => job.Id), Is.EquivalentTo(BarredJobs));
        });
    }

    [Test]
    [Description("All antags of a rule only count as alive when every one of them is.")]
    public async Task AllAlive()
    {
        var dummy = (await Server.AddDummySessions(1)).Single();
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.Spawn(null, MapCoordinates.Nullspace);
            var selection = SEntMan.AddComponent<AntagSelectionComponent>(rule);
            var bodies = new List<EntityUid>();
            var minds = new HashSet<(EntityUid, string)>();
            foreach (var session in new[] { ServerSession!, dummy })
            {
                var body = SEntMan.Spawn("MobHuman", _transform.GetMapCoordinates(ServerSession!.AttachedEntity!.Value));
                var mind = _minds.CreateMind(session.UserId);
                _minds.TransferTo(mind, body);
                bodies.Add(body);
                minds.Add((mind, "Operative"));
            }

            selection.AssignedMinds["NukeopsOperative"] = minds;
            Assert.That(_antag.AllAntagsAlive(rule));
            SEntMan.DeleteEntity(bodies[1]);
            Assert.That(_antag.AllAntagsAlive(rule), Is.False);
        });
    }

    /// <summary>
    /// Puts the client into the round as a human with this job.
    /// </summary>
    private EntityUid SpawnAs(string job)
    {
        var station = _ticker.GetSpawnableStations().First();
        _ticker.DoSpawn(ServerSession!, HumanoidCharacterProfile.DefaultWithSpecies(), station, job, true, out var body, out _, out _);
        Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
        return body;
    }

    /// <summary>
    /// Whether the client may be this antag, whatever their preferences are.
    /// </summary>
    private bool CanBe(string ruleId, string antag)
    {
        var rule = SEntMan.Spawn(ruleId, MapCoordinates.Nullspace);
        var result = _antag.CanBeAntag(ServerSession!, Select(rule), antag, checkPref: false);
        SEntMan.DeleteEntity(rule);
        return result;
    }

    private Entity<AntagSelectionComponent> Select(EntityUid rule)
    {
        return (rule, SEntMan.GetComponent<AntagSelectionComponent>(rule));
    }

    /// <summary>
    /// Starts a rule and skips its delay.
    /// </summary>
    private Entity<AntagSelectionComponent> StartNow(string id, int? counts = null)
    {
        var rule = _ticker.AddGameRule(id)!.Value;
        var selection = Select(rule);
        if (counts is { } count)
            _antag.SetAntagCounts(selection, selection.Comp.Antags.Select(_ => count).ToArray());

        _ticker.StartGameRule(rule.AsNullable());
        if (!_ticker.IsGameRuleActive(rule.AsNullable()))
            _ticker.StartGameRule(rule.AsNullable());
        Assert.That(_ticker.IsGameRuleActive(rule.AsNullable()));
        return selection;
    }

    /// <summary>
    /// Sets how many hours the client has played since they were last drawn.
    /// </summary>
    private void PlayedSinceLastAntag(int hours)
    {
        _playTime.AddTimeToTracker(ServerSession!, PlayTimeTrackingShared.TrackerOverall, TimeSpan.FromHours(100));
        _lastRolled.SetLastRolled(ServerSession!.UserId, _playTime.GetOverallPlaytime(ServerSession) - TimeSpan.FromHours(hours));
        Assert.That(HoursSinceLastAntag(), Is.EqualTo(hours).Within(0.1));
    }

    private double HoursSinceLastAntag()
    {
        return (_playTime.GetOverallPlaytime(ServerSession!) - _lastRolled.GetLastRolled(ServerSession!.UserId)).TotalHours;
    }
}
