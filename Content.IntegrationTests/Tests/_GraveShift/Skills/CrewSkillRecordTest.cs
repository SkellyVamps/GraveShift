// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Players;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using ClientSkillsSystem = Content.Goobstation.Client._GraveShift.Skills.CrewSkillsSystem;
using CrewSkillsControl = Content.Goobstation.Client._GraveShift.Skills.CrewSkillsControl;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// The record on the mind and the numbers on the body: who gets a starting set, what follows the mind, who is
/// told, and what administrators can do.
/// </summary>
[TestOf(typeof(CrewSkillsSystem))]
public sealed class CrewSkillRecordTest : CrewSkillGameTest
{
    private static readonly string ErtSpawner = "RandomHumanoidSpawnerERTLeader";

    [SidedDependency(Side.Server)] private IConsoleHost _console = default!;
    [SidedDependency(Side.Server)] private GhostRoleSystem _ghostRoles = default!;

    [Test]
    [Description("A late joiner gets the starting set of the job with one chat line. A second job changes nothing.")]
    public async Task LateJoinerGetsTheJobsSkills()
    {
        var lines = new List<(ICommonSession Session, string Text)>();
        Action<ICommonSession, string> listener = (session, text) => lines.Add((session, text));
        await Server.WaitPost(() => Skills.GreetingSentForTest += listener);

        try
        {
            var (session, mind) = await Join(Chemist);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Expert));
                Assert.That(await Visible(mind, ScalpelWork), Is.EqualTo(CrewSkillLevel.Familiar));
                Assert.That(await Visible(mind, PatientCare), Is.EqualTo(CrewSkillLevel.Familiar));
                Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));
                Assert.That(await Factor(mind, "HandMixTime"), Is.EqualTo(0.7f).Within(0.0001f));
                Assert.That(await Factor(mind, "SurgerySpeed"), Is.EqualTo(1.25f).Within(0.0001f));
                Assert.That(lines.Count(line => line.Session == session && line.Text.Contains(SLoc.GetString("crew-skill-compounding-name"))),
                    Is.EqualTo(1), "The player was not told once.");
            }

            var before = lines.Count;
            await Server.WaitPost(() => Roles.MindAddJobRole(mind, jobPrototype: Warden));
            await RunTicksSync(2);

            Assert.That(await Visible(mind, Marksmanship), Is.EqualTo(CrewSkillLevel.Unfamiliar), "A second job gave its skills.");
            Assert.That(lines, Has.Count.EqualTo(before));
        }
        finally
        {
            await Server.WaitPost(() => Skills.GreetingSentForTest -= listener);
        }
    }

    [Test]
    [Description("Three lessons for each character, four for a passenger, and the setting works at once.")]
    public async Task Lessons()
    {
        var (_, chemist) = await Join(Chemist);
        var (_, passenger) = await Join(Passenger);

        await Server.WaitAssertion(() =>
        {
            Assert.That(NumbersOf(chemist)!.LessonsLeft, Is.EqualTo(3));
            Assert.That(NumbersOf(passenger)!.LessonsLeft, Is.EqualTo(4));
        });

        await OverrideCVar(Side.Server, CrewSkillCVars.Lessons, 5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(NumbersOf(chemist)!.LessonsLeft, Is.EqualTo(5));
            Assert.That(NumbersOf(passenger)!.LessonsLeft, Is.EqualTo(6));
        });
    }

    [Test]
    [Description("A ghost role with a job (an emergency response team leader) gets that job's skills and is not crew.")]
    public async Task GhostRoleWithAJob()
    {
        var crewBefore = 0;
        var spawned = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            var known = Roles().ToHashSet();
            SpawnBody(ErtSpawner);
            spawned = Roles().Single(uid => !known.Contains(uid));
        });
        await RunTicksSync(5);

        var session = await Server.AddDummySession();
        await RunTicksSync(5);
        await Look(true);

        await Server.WaitAssertion(() =>
        {
            // The dummy's first character leaves the crew when its player takes the role.
            crewBefore = Skills.LookAtCrew().Count;
            Assert.That(_ghostRoles.Takeover(session, SEntMan.GetComponent<GhostRoleComponent>(spawned).Identifier), Is.True);
        });
        await RunTicksSync(5);

        var mind = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            mind = session.GetMind()!.Value;
            Assert.That(Body(mind), Is.EqualTo(spawned));
            Assert.That(Skills.LookAtCrew().Count, Is.EqualTo(crewBefore - 1), "The response team counts as crew.");
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Visible(mind, Marksmanship), Is.EqualTo(CrewSkillLevel.Expert));
            Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Skilled));
            Assert.That(await Visible(mind, LabWork), Is.EqualTo(CrewSkillLevel.Familiar));
            Assert.That(await Factor(mind, "ShuttleHandling"), Is.EqualTo(1.1f).Within(0.0001f));
        }

        return;

        IEnumerable<EntityUid> Roles()
        {
            var query = SEntMan.EntityQueryEnumerator<GhostRoleComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                yield return uid;
            }
        }
    }

    [Test]
    [Description("Skills follow the mind into a new body and leave the old one. A cyborg body has none, and they come back with a body that can have them.")]
    public async Task SkillsFollowTheMind()
    {
        var (_, mind) = await Join(Chemist);

        await Server.WaitAssertion(() =>
        {
            var old = Body(mind);
            var human = SpawnBody(Human);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(human), Is.False);

            Minds.TransferTo(mind, human, mind: MindOf(mind));
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(old), Is.False, "The old body kept the skills.");
            Assert.That(SEntMan.GetComponent<CrewSkillsComponent>(human).Levels[Compounding], Is.EqualTo(CrewSkillLevel.Expert));

            var borg = SpawnBody("PlayerBorgBattery");
            Minds.TransferTo(mind, borg, mind: MindOf(mind));
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(borg), Is.False, "A cyborg got skills.");
            Assert.That(Skills.GetFactor(borg, "HandMixTime"), Is.EqualTo(1f));

            Minds.TransferTo(mind, human, mind: MindOf(mind));
            Assert.That(SEntMan.GetComponent<CrewSkillsComponent>(human).Levels[Compounding], Is.EqualTo(CrewSkillLevel.Expert));
        });
    }

    [Test]
    [Description("A visited body plays without skills while the own body keeps them. A mind without a job has none.")]
    public async Task VisitsAndJoblessMinds()
    {
        var (_, mind) = await Join(Chemist);

        await Server.WaitAssertion(() =>
        {
            var own = Body(mind);
            var visited = SpawnBody(Human);
            Minds.Visit(mind, visited);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(visited), Is.False);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(own), Is.True);
            Minds.UnVisit(mind);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(own), Is.True);

            var loose = MakeLooseMind("Nobody");
            Assert.That(NumbersOf(loose), Is.Null);
            Assert.That(Skills.GetVisibleLevel(loose, Helm), Is.Null);
            Assert.That(Skills.GetFactor(Body(loose), "GunSpread"), Is.EqualTo(1f));
            Assert.That(Skills.GetFactor(Body(loose), "WireCutBolt"), Is.Zero);
            Assert.That(Skills.HasPenalty(Body(loose), Wirecraft), Is.False);
        });
    }

    [Test]
    [Description("Cyborgs and the station AI join without a record.")]
    public async Task SyntheticsAreUnaffected()
    {
        var (_, borg) = await Join(Borg);
        var ai = await MakeRealAi();

        await Server.WaitAssertion(() =>
        {
            foreach (var mind in new[] { borg, ai.Mind })
            {
                Assert.That(SEntMan.HasComponent<CrewSkillRecordComponent>(mind), Is.False);
                Assert.That(NumbersOf(mind), Is.Null);
            }
        });
    }

    [Test]
    [Description("The client gets the numbers of its own body and never those of someone else beside it. After a visit it has what changed meanwhile.")]
    public async Task OnlyTheOwnerReceivesTheNumbers()
    {
        await IgnoreSmallCrew();
        var mine = await JoinAs(ServerSession!, Chemist);
        var (_, other) = await Join(Warden);

        NetEntity own = default, seen = default;
        var visited = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            // Beside each other, so that the other body is certainly sent.
            SEntMan.System<SharedTransformSystem>().SetCoordinates(Body(other), SEntMan.GetComponent<TransformComponent>(Body(mine)).Coordinates);
            own = SEntMan.GetNetEntity(Body(mine));
            seen = SEntMan.GetNetEntity(Body(other));
            Assert.That(NumbersOf(other), Is.Not.Null);
        });
        await RunTicksSync(15);

        await AssertClient(CrewSkillLevel.Expert);

        // A change on the other body is not sent either.
        await Server.WaitPost(() => Skills.AdminSetLevel(other, LabWork, CrewSkillLevel.Expert, "Test"));
        await RunTicksSync(10);
        await AssertClient(CrewSkillLevel.Expert);

        await Server.WaitPost(() =>
        {
            visited = SpawnBody(Human);
            Minds.Visit(mine, visited);
        });
        await RunTicksSync(10);
        await Server.WaitPost(() => Skills.AdminSetLevel(mine, Compounding, CrewSkillLevel.Skilled, "Test"));
        await RunTicksSync(10);
        await Server.WaitPost(() => Minds.UnVisit(mine));
        await RunTicksSync(10);
        await AssertClient(CrewSkillLevel.Skilled);

        return;

        async Task AssertClient(CrewSkillLevel compounding)
        {
            var expected = await Factor(mine, "HandMixTime");
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.TryGetEntity(seen, out var theirs), Is.True, "The client does not see the other body, so this proves nothing.");
                Assert.That(CEntMan.HasComponent<CrewSkillsComponent>(theirs), Is.False, "The client was sent someone else's skills.");

                var body = CEntMan.GetEntity(own);
                Assert.That(CEntMan.GetComponent<CrewSkillsComponent>(body).Levels[Compounding], Is.EqualTo(compounding));
                Assert.That(CEntMan.System<ClientSkillsSystem>().GetFactor(body, "HandMixTime"),
                    Is.EqualTo(expected), "Client and server disagree.");
            });
        }
    }

    [Test]
    [Description("The character window section lists what differs from Familiar, opens the rest on request and follows changes.")]
    public async Task CharacterWindowSection()
    {
        var mind = await JoinAs(ServerSession!, Chemist);
        await RunTicksSync(10);

        CrewSkillsControl control = null!;
        await Client.WaitAssertion(() =>
        {
            var controls = CEntMan.System<Content.Client.CharacterInfo.CharacterInfoSystem>().GetCharacterInfoControls(Client.AttachedEntity!.Value);
            control = controls.OfType<CrewSkillsControl>().Single();
            Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.AddChild(control);

            Assert.That(control.Shown.Select(skill => skill.Id),
                Is.EqualTo(new[] { Marksmanship, Helm, Wirecraft, StationSystems, Compounding, LabWork }));
            Assert.That(control.Lines[0],
                Is.EqualTo(Client.ResolveDependency<ILocalizationManager>().GetString("crew-skills-window-lessons", ("count", 3))));
        });

        await Server.WaitPost(() => Skills.AdminSetLevel(mind, Helm, CrewSkillLevel.Familiar, "Test"));
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            Assert.That(control.Shown.Select(skill => skill.Id), Does.Not.Contain(Helm), "The open window did not follow a change.");

            control.ShowAll.Pressed = true;
            control.Orphan();
            Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.AddChild(control);
            Assert.That(control.Shown, Has.Count.EqualTo(11));
            Assert.That(control.Lines, Has.None.Contains("crew-skill"), "A text is missing.");

            // A skill says whether all, some or none of its work uses it.
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var effects = CProtoMan.EnumeratePrototypes<CrewSkillEffectPrototype>().ToLookup(effect => effect.Skill.Id, effect => effect.InUse);
            var none = control.Shown.Count(skill => effects[skill.Id].All(used => !used));
            var some = control.Shown.Count(skill => effects[skill.Id].Any(used => used) && effects[skill.Id].Any(used => !used));
            Assert.That(control.Lines.Count(line => line == loc.GetString("crew-skills-window-not-in-use")), Is.EqualTo(none));
            Assert.That(control.Lines.Count(line => line == loc.GetString("crew-skills-window-partly-in-use")), Is.EqualTo(some));
            control.Orphan();
        });
    }

    [Test]
    [Description("A player is told about a penalty that applies, once in half a minute for each skill, and never about one that is off.")]
    public async Task PenaltyMessage()
    {
        var (_, mind) = await Join(Passenger);
        var (_, _) = await Join(StationEngineer);
        var (_, _) = await Join(Warden);

        await Look(true);
        await Server.WaitAssertion(() => Assert.That(Skills.NotifyPenalty(Body(mind), Wirecraft), Is.False, "Told on a quiet round."));

        await IgnoreSmallCrew();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Skills.NotifyPenalty(Body(mind), Wirecraft), Is.True);
            Assert.That(Skills.NotifyPenalty(Body(mind), Wirecraft), Is.False, "Told twice.");
            Assert.That(Skills.NotifyPenalty(Body(mind), Marksmanship), Is.True, "One skill silenced another.");
            Assert.That(Skills.NotifyPenalty(Body(mind), LabWork), Is.False, "Told although nobody aboard is trained.");
        });
    }

    #region Commands

    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public readonly List<string> Errors = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }

    private async Task<RecordingShell> Run(string command, params string[] args)
    {
        var shell = new RecordingShell(_console);
        await Server.WaitPost(() =>
        {
            Assert.That(_console.AvailableCommands, Does.ContainKey(command));
            _console.AvailableCommands[command].Execute(shell, $"{command} {string.Join(' ', args)}", args);
        });
        await RunTicksSync(2);
        return shell;
    }

    [Test]
    [Description("The admin commands show, set and reset levels and lessons, and refuse nonsense.")]
    public async Task Commands()
    {
        var (session, mind) = await Join(Chemist);

        var shell = await Run("skills_set", session.Name, "helm", "expert");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Expert));
        Assert.That(await Factor(mind, "ShuttleHandling"), Is.EqualTo(1.2f).Within(0.0001f));

        // Down too.
        await Run("skills_set", session.Name, Compounding, "Familiar");
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar));
        Assert.That(await Factor(mind, "HandMixTime"), Is.EqualTo(1f));

        shell = await Run("skills_lessons", session.Name, "9");
        Assert.That(shell.Errors, Is.Empty);
        await Server.WaitAssertion(() => Assert.That(NumbersOf(mind)!.LessonsLeft, Is.EqualTo(9)));

        shell = await Run("skills_show", session.Name);
        var text = string.Join('\n', shell.Lines);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(text, Does.Contain(SLoc.GetString("cmd-skills-show-not-hidden")));
            Assert.That(text, Does.Contain(SLoc.GetString("crew-skill-helm-name")));
            Assert.That(text, Does.Contain("Server"), "The history does not say who changed it.");
            Assert.That(text, Does.Not.Contain("crew-skill"), "A text is missing.");
        }

        shell = await Run("skills_reset", session.Name);
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Expert));
        await Server.WaitAssertion(() => Assert.That(NumbersOf(mind)!.LessonsLeft, Is.EqualTo(3)));

        Assert.That((await Run("skills_set", session.Name, "Juggling", "Expert")).Errors, Is.Not.Empty);
        Assert.That((await Run("skills_set", session.Name, Helm, "3")).Errors, Is.Not.Empty, "A number was taken for a level.");
        Assert.That((await Run("skills_lessons", session.Name, "-1")).Errors, Is.Not.Empty);
        Assert.That((await Run("skills_show", "nobody_by_this_name")).Errors, Is.Not.Empty);
        Assert.That((await Run("skills_show")).Errors, Is.Not.Empty);
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));
    }

    #endregion
}
