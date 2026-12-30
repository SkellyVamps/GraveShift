// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Goobstation.Shared.DarkLord;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Goobstation.Antag;
using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.CCVar;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// Who becomes an antag during a round, and when the time of their last antag is saved.
/// </summary>
[TestOf(typeof(ServerAntagSelectionSystem))]
public sealed class AntagDrawTest : GameTest
{
    private const string LateJoinRule = "AntagDrawTestLateJoin";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: antagSpecifier
  parent: RestrictedAntag
  id: {LateJoinRule}
  prefRoles:
  - Traitor

- type: entity
  parent: BaseGameRule
  id: {LateJoinRule}
  components:
  - type: AntagSelection
    selectionTime: RuleStarted
    lateJoinAdditional: true
    antags:
    - !type:LinearAntagCount
      proto: {LateJoinRule}
      playerRatio: 4
      range:
        min: 1
        max: 1
";

    private static readonly EntProtoId DragonSpawn = "DragonSpawn";
    private static readonly EntProtoId CorporateAgent = "CorporateAgent";
    private static readonly EntProtoId WizardRule = "Wizard";
    private static readonly ProtoId<AntagPrototype> WizardRole = "Wizard";
    private static readonly EntProtoId TraitorRule = "Traitor";
    private static readonly ProtoId<AntagSpecifierPrototype> Traitor = "Traitor";

    public override PoolSettings PoolSettings => new() { DummyTicker = false, Connected = true, Dirty = true, Map = PoolManager.TestStation };

    [SidedDependency(Side.Server)] private readonly ServerAntagSelectionSystem _antag = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly GhostRoleSystem _ghostRoles = default!;
    [SidedDependency(Side.Server)] private readonly FollowerSystem _follower = default!;
    [SidedDependency(Side.Server)] private readonly PlayTimeTrackingManager _playTime = default!;
    [SidedDependency(Side.Server)] private readonly PlayTimeTrackingSystem _requirements = default!;
    [SidedDependency(Side.Server)] private readonly LastRolledAntagManager _lastRolled = default!;

    [Test]
    [Description("The draw uses the playtime weights: 20 hours since the last antag against 5 comes first four times out of five.")]
    public async Task DrawIsWeighted()
    {
        var recent = (await Server.AddDummySessions(1)).Single();
        await Pair.SetAntagPreference("Traitor", true);
        await Pair.SetAntagPreference("Traitor", true, recent.UserId);
        await Server.WaitAssertion(() =>
        {
            PlayedSinceLastAntag(ServerSession!, 20);
            PlayedSinceLastAntag(recent, 5);

            var draw = typeof(AntagSelectionSystem).GetMethod("DrawPlayers", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var players = new[] { recent, ServerSession! };
            var antags = new List<AntagRule> { new(default, SProtoMan.Index(Traitor), true, 2) };
            const int draws = 500;
            var first = 0;
            for (var i = 0; i < draws; i++)
            {
                var order = new List<ICommonSession>();
                Func<ICommonSession, bool, bool> assign = (player, _) =>
                {
                    order.Add(player);
                    return true;
                };
                draw.Invoke(_antag, new object[] { players, antags, assign });
                Assert.That(order, Is.EquivalentTo(players));
                if (order[0] == ServerSession)
                    first++;
            }

            // The margin is more than five standard deviations.
            Assert.That(first / (double) draws, Is.EqualTo(0.8).Within(0.1));
        });
    }

    [Test]
    [Description("With a player ratio of 4, a quarter of the late joiners become the antag, which saves the time.")]
    public async Task LateJoinRatio()
    {
        await Server.WaitAssertion(() =>
        {
            SpawnAs(ServerSession!, "Passenger");
            _ticker.StartGameRule(LateJoinRule);
        });
        await Pair.SetAntagPreference("Traitor", true);

        await Server.WaitAssertion(() =>
        {
            var rule = Rule(LateJoinRule);
            const int tries = 400;
            var picked = 0;
            for (var i = 0; i < tries; i++)
            {
                PlayedSinceLastAntag(ServerSession!, 30);
                if (!_antag.TryMakeLateJoinAntag(ServerSession!))
                {
                    Assert.That(HoursSinceLastAntag(ServerSession!), Is.EqualTo(30).Within(0.1));
                    continue;
                }

                picked++;
                Assert.That(HoursSinceLastAntag(ServerSession!), Is.Zero.Within(0.1));

                // Open the place again.
                rule.Comp.PreSelectedSessions.Clear();
                rule.Comp.AssignedMinds.Clear();
            }

            // The margin is more than five standard deviations.
            Assert.That(picked / (double) tries, Is.EqualTo(0.25).Within(0.12));
        });
    }

    [Test]
    [Description("Taking an antag ghost role does not count as being drawn, and ghosts that watched it follow the new antag.")]
    public async Task GhostRole()
    {
        await Server.WaitAssertion(() =>
        {
            SpawnAs(ServerSession!, "Passenger");
            PlayedSinceLastAntag(ServerSession!, 30);
            _ticker.StartGameRule(DragonSpawn);

            var query = SEntMan.EntityQueryEnumerator<GhostRoleAntagSpawnerComponent, GhostRoleComponent, TransformComponent>();
            Assert.That(query.MoveNext(out var spawner, out _, out var role, out var xform));
            var ghost = SEntMan.SpawnAtPosition("MobObserver", xform!.Coordinates);
            _follower.StartFollowingEntity(ghost, spawner);

            Assert.That(_ghostRoles.Takeover(ServerSession!, role!.Identifier));
            Assert.That(_antag.GetAssignedAntagCount(Rule(DragonSpawn).Comp), Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<FollowerComponent>(ghost).Following, Is.EqualTo(ServerSession!.AttachedEntity));
            Assert.That(HoursSinceLastAntag(ServerSession!), Is.EqualTo(30).Within(0.1));
        });
    }

    [Test]
    [Description("A ghost gets an antag role without having the playtime that the lobby option of the antag asks for.")]
    public async Task GhostRoleWithoutPlaytime()
    {
        Server.CfgMan.SetCVar(CCVars.GameRoleTimers, true);
        await Server.WaitAssertion(() =>
        {
            SpawnAs(ServerSession!, "Passenger");
            Assert.That(_requirements.IsAllowed(ServerSession!, WizardRole), Is.False, "The option asks for no playtime.");
            _ticker.StartGameRule(WizardRule);

            var query = SEntMan.EntityQueryEnumerator<GhostRoleAntagSpawnerComponent, GhostRoleComponent>();
            Assert.That(query.MoveNext(out _, out var role));
            Assert.That(_ghostRoles.Takeover(ServerSession!, role!.Identifier));
            Assert.That(_antag.GetAssignedAntagCount(Rule(WizardRule).Comp), Is.EqualTo(1));
        });
    }

    [Test]
    [Description("Somebody whom an admin makes a traitor while the rule still waits for its delay keeps the slot, so nobody else is drawn for it.")]
    public async Task ForcedDuringTheDelay()
    {
        var volunteer = (await Server.AddDummySessions(1)).Single();
        await Pair.SetAntagPreference("Traitor", true, volunteer.UserId);
        await Server.WaitAssertion(() =>
        {
            SpawnAs(ServerSession!, "Passenger");
            SpawnAs(volunteer, "Passenger");

            var uid = _ticker.AddGameRule(TraitorRule)!.Value;
            var rule = Rule(TraitorRule);
            _ticker.StartGameRule(uid.AsNullable()); // The first call only queues it, because of its delay.
            Assert.That(_ticker.IsGameRuleActive(uid.AsNullable()), Is.False);
            _antag.ForceMakeAntag<TraitorRuleComponent>(ServerSession!, TraitorRule, Traitor);
            Assert.That(_antag.GetAssignedAntagCount(rule.Comp), Is.EqualTo(1));

            _ticker.StartGameRule(uid.AsNullable());
            Assert.That(_ticker.IsGameRuleActive(uid.AsNullable()));
            Assert.That(rule.Comp.PreSelectedSessions.Values.SelectMany(players => players), Is.EquivalentTo(new[] { ServerSession }));
            Assert.That(_antag.GetAssignedAntagCount(rule.Comp), Is.EqualTo(1));
        });
    }

    [Test]
    [Description("The Dark Lord brings the Chosen One's rule into the round once, and it is started.")]
    public async Task DarkLordBringsOneChosenOne()
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.AddComponent(ServerSession!.AttachedEntity!.Value, new DarkLordComponent { ChosenOneChance = 1f });

            var rules = _ticker.GetAddedGameRules()
                .Where(rule => SEntMan.GetComponent<MetaDataComponent>(rule).EntityPrototype?.ID == "ChosenOneMidround")
                .ToList();
            Assert.That(rules, Has.Count.EqualTo(1));
            Assert.That(_ticker.IsGameRuleActive(rules[0]));
        });
    }

    [Test]
    [Description("Corporate Agents are drawn from the heads who want to be one or want to be traitors. Only the Head of Personnel is taken, although there is a place for everyone.")]
    [TestCase("CorporateAgent")]
    [TestCase("Traitor")]
    public async Task CorporateAgentIsPicked(string preference)
    {
        var barred = new[] { "Captain", "BlueshieldOfficer", "NanotrasenRepresentative" };
        var dummies = await Server.AddDummySessions(barred.Length);
        foreach (var player in dummies.Append(ServerSession!))
        {
            await Pair.SetAntagPreference(preference, true, player.UserId);
        }

        await Server.WaitAssertion(() =>
        {
            SpawnAs(ServerSession!, "HeadOfPersonnel");
            for (var i = 0; i < barred.Length; i++)
            {
                SpawnAs(dummies[i], barred[i]);
            }

            var uid = _ticker.AddGameRule(CorporateAgent)!.Value;
            var rule = Rule(CorporateAgent);
            _antag.SetAntagCounts(rule, new[] { 4 });
            _ticker.StartGameRule(uid.AsNullable());
            _ticker.StartGameRule(uid.AsNullable()); // The first call only queues it, because of its delay.
            Assert.That(_ticker.IsGameRuleActive(uid.AsNullable()));

            Assert.That(rule.Comp.PreSelectedSessions.Values.SelectMany(players => players), Is.EquivalentTo(new[] { ServerSession }));
            Assert.That(_antag.GetAssignedAntagCount(rule.Comp), Is.EqualTo(1));
        });
    }

    private void SpawnAs(ICommonSession player, string job)
    {
        var station = _ticker.GetSpawnableStations().First();
        _ticker.DoSpawn(player, HumanoidCharacterProfile.DefaultWithSpecies(), station, job, true, out var body, out _, out _);
        Assert.That(player.AttachedEntity, Is.EqualTo(body));
    }

    private Entity<AntagSelectionComponent> Rule(EntProtoId id)
    {
        var query = SEntMan.EntityQueryEnumerator<AntagSelectionComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var selection, out var meta))
        {
            if (meta.EntityPrototype?.ID == id.Id)
                return (uid, selection);
        }

        throw new AssertionException($"There is no rule {id}.");
    }

    /// <summary>
    /// Sets how many hours a player has played since they were last drawn.
    /// </summary>
    private void PlayedSinceLastAntag(ICommonSession player, int hours)
    {
        _playTime.AddTimeToTracker(player, PlayTimeTrackingShared.TrackerOverall, TimeSpan.FromHours(100));
        _lastRolled.SetLastRolled(player.UserId, _playTime.GetOverallPlaytime(player) - TimeSpan.FromHours(hours));
        Assert.That(HoursSinceLastAntag(player), Is.EqualTo(hours).Within(0.1));
    }

    private double HoursSinceLastAntag(ICommonSession player)
    {
        return (_playTime.GetOverallPlaytime(player) - _lastRolled.GetLastRolled(player.UserId)).TotalHours;
    }
}
