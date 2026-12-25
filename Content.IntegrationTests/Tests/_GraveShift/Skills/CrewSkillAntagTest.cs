// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Server._Shitmed.GameTicking.Rules.Components;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// The hidden training of chosen antagonists: it counts for effects and shows nowhere else.
/// </summary>
[TestOf(typeof(CrewSkillsSystem))]
public sealed class CrewSkillAntagTest : CrewSkillGameTest
{
    private const string Traitor = "Traitor";

    [SidedDependency(Side.Server)] private ServerAntagSelectionSystem _antag = default!;

    [Test]
    [Description("A chosen traitor counts as Skilled in everything; the visible level and the specialist rule do not change. It ends with the last antagonist role.")]
    public async Task ChosenTraitor()
    {
        await IgnoreSmallCrew();
        await JoinAs(ServerSession!, Passenger);
        var (session, mind) = await Join(Passenger);
        var (_, bystander) = await Join(Passenger);

        await Server.WaitPost(() => _antag.ForceMakeAntag<TraitorRuleComponent>(session, Traitor));
        await RunTicksSync(5);
        await Look(true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Effective(mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Skilled));
            Assert.That(await Visible(mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Unfamiliar), "The hidden training shows.");
            Assert.That(await Factor(mind, PanelTime), Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(await Penalty(bystander, Wirecraft), Is.EqualTo(CrewSkillPenalty.NoSpecialist),
                "The penalty rule gave the hidden training away.");
        }

        await Server.WaitAssertion(() =>
        {
            var numbers = NumbersOf(mind)!;
            Assert.That(numbers.HiddenTraining, Is.True, "The antagonist is not told.");
            Assert.That(numbers.Levels[Wirecraft], Is.EqualTo(CrewSkillLevel.Unfamiliar));
            Assert.That(numbers.Penalties, Is.Empty);
            Roles.MindRemoveRole<TraitorRoleComponent>(mind);
        });

        Assert.That(await Effective(mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Unfamiliar));

        // Converted afterwards: not chosen any more.
        await Server.WaitPost(() => Roles.MindAddRole(mind, "MindRoleRevolutionary"));
        Assert.That(await Effective(mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Unfamiliar));
    }

    [Test]
    [Description("A late joiner chosen while still spawning has the job's visible levels and the hidden training.")]
    public async Task LateJoinTraitor()
    {
        var session = await Server.AddDummySession();
        await RunTicksSync(5);
        await Pair.SetAntagPreference(Traitor, true, session.UserId);

        // The rule takes every late joiner: one antagonist for each player instead of for every ten.
        await Server.WaitPost(() =>
        {
            var rule = _antag.ForceGetGameRuleEnt<TraitorRuleComponent>(Traitor);
            var definition = rule.Comp.Definitions[0];
            definition.PlayerRatio = 1;
            rule.Comp.Definitions[0] = definition;
            // The rule waits for some minutes. Starting it a second time ends the wait.
            Ticker.StartGameRule(rule.Owner);
        });

        var mind = await JoinAs(session, Janitor);

        await Server.WaitAssertion(() => Assert.That(Roles.MindIsAntagonist(mind), Is.True, "The late joiner was not chosen, so this proves nothing."));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Visible(mind, "Workmanship"), Is.EqualTo(CrewSkillLevel.Skilled));
            Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));
            Assert.That(await Effective(mind, Helm), Is.EqualTo(CrewSkillLevel.Skilled));
            Assert.That(await Factor(mind, "ShuttleHandling"), Is.EqualTo(1.1f).Within(0.0001f));
        }
    }

    [Test]
    [Description("A rule that adds its antagonist role only after the selection still gives the hidden training.")]
    public async Task RoleAddedAfterTheSelection()
    {
        var (session, mind) = await Join(Passenger);

        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.Spawn(null);
            var selection = SEntMan.AddComponent<AntagSelectionComponent>(rule);
            var chosen = new AfterAntagEntitySelectedEvent(session, Body(mind), (rule, selection), new AntagSelectionDefinition());
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref chosen);

            Assert.That(Skills.GetEffectiveLevel(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar), "Trained without an antagonist role.");
            Roles.MindAddRole(mind, TraitorRole);
            Assert.That(Skills.GetEffectiveLevel(mind, Helm), Is.EqualTo(CrewSkillLevel.Skilled));
            Assert.That(NumbersOf(mind)!.HiddenTraining, Is.True);
            SEntMan.DeleteEntity(rule);
        });
    }

    [Test]
    [Description("A converted passenger and an abductee keep what they had. An abductee chosen by the game is a victim too.")]
    public async Task ConvertsAndAbductees()
    {
        var (_, convert) = await Join(Passenger);
        var (session, abductee) = await Join(Passenger);

        await Server.WaitAssertion(() =>
        {
            Roles.MindAddRole(convert, "MindRoleRevolutionary");
            Assert.That(Roles.MindIsAntagonist(convert), Is.True, "The convert is no antagonist, so this proves nothing.");
            _antag.ForceMakeAntag<AbductorVictimRuleComponent>(session, "AbductorVictim");
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() => Assert.That(Roles.MindIsAntagonist(abductee), Is.True, "The abductee has no role, so this proves nothing."));
        foreach (var mind in new[] { convert, abductee })
        {
            Assert.That(await Effective(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));
            await Server.WaitAssertion(() => Assert.That(NumbersOf(mind)!.HiddenTraining, Is.False));
        }

        // Converted after the abduction: still not chosen.
        await Server.WaitPost(() => Roles.MindAddRole(abductee, "MindRoleRevolutionary"));
        Assert.That(await Effective(abductee, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));
    }

    [Test]
    [Description("A chosen antagonist without a job, such as an operative, is trained too, and has nothing left when that ends.")]
    public async Task ChosenWithoutAJob()
    {
        await Server.WaitAssertion(() =>
        {
            var mind = MakeLooseMind("Operative");
            var rule = SEntMan.Spawn(null);
            var selection = SEntMan.AddComponent<AntagSelectionComponent>(rule);
            Roles.MindAddRole(mind, "MindRoleNukeops");
            var chosen = new AfterAntagEntitySelectedEvent(null, Body(mind), (rule, selection), new AntagSelectionDefinition());
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref chosen);

            Assert.That(Skills.GetEffectiveLevel(mind, Helm), Is.EqualTo(CrewSkillLevel.Skilled));
            Assert.That(Skills.GetFactor(Body(mind), PanelTime), Is.EqualTo(0.8f).Within(0.0001f));

            Roles.MindRemoveRole<NukeopsRoleComponent>(mind);
            Assert.That(NumbersOf(mind), Is.Null);
            SEntMan.DeleteEntity(rule);
        });
    }
}

/// <summary>
/// A round started from the lobby: skills and hidden training of people who were ready.
/// </summary>
[TestOf(typeof(CrewSkillsSystem))]
public sealed class CrewSkillRoundStartTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        InLobby = true,
    };

    private static readonly EntProtoId TraitorRule = "Traitor";

    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private SharedRoleSystem _roles = default!;
    [SidedDependency(Side.Server)] private CrewSkillsSystem _skills = default!;

    [Test]
    [Description("Everyone who starts the round has the skills of their job, the penalties of a small crew are off, and the traitor the game picked has hidden training.")]
    public async Task RoundStart()
    {
        var dummies = await Server.AddDummySessions(5);
        await RunTicksSync(5);
        await Pair.SetAntagPreference("Traitor", true);

        await Server.WaitAssertion(() =>
        {
            var rule = _ticker.AddGameRule(TraitorRule);
            _ticker.ToggleReadyAll(true);
            _ticker.StartRound();
            _ticker.StartGameRule(rule!.Value);
        });
        await RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

            var traitor = ServerSession!.GetMind()!.Value;
            Assert.That(_roles.MindIsAntagonist(traitor), Is.True, "The game picked no traitor, so this proves nothing.");

            foreach (var session in dummies.Append(ServerSession!))
            {
                var mind = session.GetMind()!.Value;
                var record = SEntMan.GetComponent<CrewSkillRecordComponent>(mind);
                Assert.That(record.Job, Is.Not.Null);

                var entry = SProtoMan.Index(CrewSkillMath.JobsId).Jobs.Single(row => row.Job == record.Job);
                foreach (var skill in CrewSkillMath.Ordered(SProtoMan))
                {
                    var start = CrewSkillMath.StartingLevel(entry, skill);
                    Assert.That(_skills.GetVisibleLevel(mind, skill.ID), Is.EqualTo(start));
                    Assert.That(_skills.GetEffectiveLevel(mind, skill.ID),
                        Is.EqualTo(mind == traitor ? CrewSkillMath.Best(start, CrewSkillLevel.Skilled) : start));
                }

                var numbers = SEntMan.GetComponent<CrewSkillsComponent>(session.AttachedEntity!.Value);
                Assert.That(numbers.Penalties.Values, Is.All.EqualTo(CrewSkillPenalty.QuietRound));
                Assert.That(numbers.HiddenTraining, Is.EqualTo(mind == traitor));
            }
        });
    }
}
