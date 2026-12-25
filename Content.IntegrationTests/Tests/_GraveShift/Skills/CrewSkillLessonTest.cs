// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Server.Possession;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Polymorph.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Paper;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientPopupSystem = Content.Client.Popups.PopupSystem;
using CrewLessonWindow = Content.Goobstation.Client._GraveShift.Skills.CrewLessonWindow;
using TimedAction = Content.Shared.DoAfter.DoAfter;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// Learning from handbooks and teachers: what it brings, what it costs, and what a teacher must never find out.
/// </summary>
[TestOf(typeof(CrewSkillsSystem))]
public sealed class CrewSkillLessonTest : CrewSkillGameTest
{
    private const string Librarian = "Librarian";
    private const string Monkey = "MobMonkey";

    private static readonly ProtoId<EntityTablePrototype> HandbookTable = "CrewSkillHandbookTable";
    private static readonly ProtoId<EntityTablePrototype> ShelfTable = "BookshelfEntityTable";

    [SidedDependency(Side.Server)] private SharedVerbSystem _verbs = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private SharedCuffableSystem _cuffs = default!;
    [SidedDependency(Side.Server)] private DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private EntityTableSystem _tables = default!;
    [SidedDependency(Side.Server)] private PolymorphSystem _polymorph = default!;
    [SidedDependency(Side.Server)] private PossessionSystem _possession = default!;
    [SidedDependency(Side.Server)] private SharedPopupSystem _popups = default!;

    private readonly List<(EntityUid Body, string Text)> _notices = new();
    private Action<EntityUid, string> _listener;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        _notices.Clear();
        _listener = (body, text) => _notices.Add((body, text));
        await Server.WaitPost(() => Skills.LessonNoticeSentForTest += _listener);
    }

    public override async Task DoTeardown()
    {
        await Server.WaitPost(() => Skills.LessonNoticeSentForTest -= _listener);
        await base.DoTeardown();
    }

    #region Helpers

    private Entity<CrewSkillHandbookComponent> Book(string skill, EntityUid near)
    {
        var book = SSpawnAtPosition($"CrewSkillHandbook{skill}", SEntMan.GetComponent<TransformComponent>(near).Coordinates);
        return (book, SEntMan.GetComponent<CrewSkillHandbookComponent>(book));
    }

    /// <summary>
    /// The one timed action someone is busy with.
    /// </summary>
    private TimedAction Running(EntityUid user)
    {
        return SEntMan.GetComponent<DoAfterComponent>(user).DoAfters.Values.Single(doAfter => !doAfter.Cancelled && !doAfter.Completed);
    }

    private bool IsBusy(EntityUid user)
    {
        return SEntMan.GetComponent<DoAfterComponent>(user).DoAfters.Values.Any(doAfter => !doAfter.Cancelled && !doAfter.Completed);
    }

    /// <summary>
    /// Checks how long the running lesson takes and lets that time pass, by moving its start back.
    /// </summary>
    private async Task Finish(EntityUid user, TimeSpan expected)
    {
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var running = Running(user);
            Assert.That(running.Args.Delay, Is.EqualTo(expected));
            var start = typeof(TimedAction).GetField(nameof(TimedAction.StartTime));
            Assert.That(start, Is.Not.Null);
            start!.SetValue(running, running.StartTime - expected);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(IsBusy(user), Is.False, "The lesson did not end."));
    }

    private async Task Study(EntityUid body, string skill)
    {
        await Server.WaitAssertion(() => Assert.That(Skills.TryStudy(body, Book(skill, body)), Is.True, $"{skill} was not studied."));
        await Finish(body, TimeSpan.FromMinutes(2));
    }

    /// <summary>
    /// Offers a lesson and has the pupil answer.
    /// </summary>
    private async Task Offer(EntityUid teacher, EntityUid pupil, string skill, CrewLessonAnswer answer)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Skills.TryOfferLesson(teacher, pupil, skill), Is.True, $"{skill} was not offered.");
            Skills.AnswerLesson(pupil, answer);
        });
    }

    private async Task<int> LessonsLeft(EntityUid mind)
    {
        var left = 0;
        await Server.WaitPost(() => left = Skills.GetLessonsLeft(mind));
        return left;
    }

    private Task EndWaits()
    {
        return Server.WaitPost(() => Skills.EndLessonWaitsForTest());
    }

    private List<string> Told(EntityUid body)
    {
        return _notices.Where(notice => notice.Body == body).Select(notice => notice.Text).ToList();
    }

    private List<Verb> TeachVerbs(EntityUid teacher, EntityUid pupil)
    {
        var category = SLoc.GetString("crew-skills-verb-teach");
        return _verbs.GetLocalVerbs(pupil, teacher, typeof(InnateVerb))
            .Where(verb => verb.Category?.Text == category)
            .ToList();
    }

    /// <summary>
    /// The subjects a teacher's menu lists for someone. Must run on the server thread.
    /// </summary>
    private List<string> Menu(EntityUid teacher, EntityUid pupil)
    {
        return TeachVerbs(teacher, pupil)
            .Select(verb => $"{verb.Text}|{verb.Disabled}|{verb.Message}")
            .ToList();
    }

    private string Problem(string problem)
    {
        return SLoc.GetString($"crew-skills-lesson-problem-{problem}", ("minutes", 3));
    }

    private void StepAway(EntityUid body)
    {
        _transform.SetCoordinates(body, SEntMan.GetComponent<TransformComponent>(body).Coordinates.Offset(new System.Numerics.Vector2(3, 0)));
    }

    #endregion

    #region Handbooks

    [Test]
    [Description("A handbook takes two minutes, brings someone from Unfamiliar to Familiar and no further, costs one lesson and can be read again.")]
    public async Task HandbookTeachesTheBasics()
    {
        var (mind, body) = await Person(Passenger);

        await Study(body, Helm);
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Familiar));
        Assert.That(await LessonsLeft(mind), Is.EqualTo(3));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CrewSkillRecordComponent>(mind).NextLesson - STiming(),
                Is.EqualTo(TimeSpan.FromMinutes(3)).Within(TimeSpan.FromSeconds(2)));

            Assert.That(Skills.TryStudy(body, Book(Wirecraft, body)), Is.False, "Studied during the waiting time.");
            Assert.That(Told(body).Last(), Is.EqualTo(Problem("MustWait")));

            Skills.EndLessonWaitsForTest();
            Assert.That(Skills.TryStudy(body, Book(Helm, body)), Is.False, "A book taught more than the basics.");
            Assert.That(Told(body).Last(), Is.EqualTo(Problem("AlreadyKnown")));
        });
        Assert.That(await LessonsLeft(mind), Is.EqualTo(3));
    }

    [Test]
    [Description("Four lessons for a passenger and three for others, whatever the source.")]
    public async Task LessonCap()
    {
        foreach (var (job, count) in new[] { (Passenger, 4), (Warden, 3) })
        {
            var (mind, body) = await Person(job);
            var subjects = new[] { Helm, StationSystems, Compounding, LabWork };

            foreach (var skill in subjects.Take(count))
            {
                await Study(body, skill);
                await EndWaits();
                Assert.That(await Visible(mind, skill), Is.EqualTo(CrewSkillLevel.Familiar));
            }

            Assert.That(await LessonsLeft(mind), Is.Zero);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Skills.TryStudy(body, Book(ScalpelWork, body)), Is.False, $"{job} took a lesson too many.");
                Assert.That(Told(body).Last(), Is.EqualTo(Problem("NoLessons")));
            });
        }
    }

    [Test]
    [Description("Moving or being hurt interrupts studying, and that costs nothing. A second book does not start beside the first.")]
    public async Task InterruptedStudyCostsNothing()
    {
        var (mind, body) = await Person(Passenger);

        await AssertInterrupted(Helm, 4, () => StepAway(body));

        // No waiting time either. Back beside the others, because three tiles away may be outside.
        await Server.WaitPost(() => _transform.SetCoordinates(body, SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates));
        await Study(body, Helm);
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Familiar));
        await EndWaits();

        await AssertInterrupted(LabWork, 3, () => Hurt(body));

        return;

        async Task AssertInterrupted(string skill, int lessons, Action interrupt)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(Skills.TryStudy(body, Book(skill, body)), Is.True);
                Assert.That(Skills.TryStudy(body, Book(Wirecraft, body)), Is.False, "Two books at once.");
            });
            await RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(IsBusy(body), Is.True, "The study stopped by itself.");
                interrupt();
            });
            await RunTicksSync(3);

            await Server.WaitAssertion(() =>
            {
                Assert.That(IsBusy(body), Is.False, "Nothing interrupted the study.");
                Assert.That(Told(body).Last(), Is.EqualTo(SLoc.GetString("crew-skills-lesson-interrupted")));
            });
            Assert.That(await Visible(mind, skill), Is.EqualTo(CrewSkillLevel.Unfamiliar));
            Assert.That(await LessonsLeft(mind), Is.EqualTo(lessons));
        }
    }

    [Test]
    [Description("Studying belongs to the mind that began it: whoever takes over the body does not learn from the time already spent.")]
    public async Task StudyStaysWithTheMind()
    {
        var (mind, body) = await Person(Passenger);
        var (otherMind, other) = await Person(Passenger);

        await Server.WaitAssertion(() => Assert.That(Skills.TryStudy(body, Book(Helm, body)), Is.True));
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBusy(body), Is.True, "The study stopped by itself.");
            Assert.That(_possession.TryPossessTarget(body, other, TimeSpan.FromMinutes(5), false, polymorphPossessor: false), Is.True);
            Assert.That(Body(otherMind), Is.EqualTo(body), "Nobody took over the body.");
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(IsBusy(body), Is.False, "The study went on for someone else."));

        foreach (var each in new[] { mind, otherMind })
        {
            Assert.That(await Visible(each, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));
            Assert.That(await LessonsLeft(each), Is.EqualTo(4));
        }

        // The new owner can begin a study of their own.
        await Study(body, Helm);
        Assert.That(await Visible(otherMind, Helm), Is.EqualTo(CrewSkillLevel.Familiar));
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar));

        // Both go back to their own body, or the clean-up after the test would send them to a deleted one.
        await Server.WaitPost(() => SEntMan.RemoveComponent<PossessedComponent>(body));
        await RunTicksSync(3);
    }

    [Test]
    [Description("The right-click menu of a handbook offers to study it, to people with skills only.")]
    public async Task StudyVerb()
    {
        var (_, body) = await Person(Passenger);
        await Server.WaitAssertion(() =>
        {
            var text = SLoc.GetString("crew-skills-verb-study");
            var book = Book(Helm, body);
            var verb = _verbs.GetLocalVerbs(book, body, typeof(Verb)).Single(entry => entry.Text == text);
            _verbs.ExecuteVerb(verb, body, book);
            Assert.That(IsBusy(body), Is.True);

            var nobody = SpawnBody(Human);
            Assert.That(_verbs.GetLocalVerbs(book, nobody, typeof(Verb)).Any(other => other.Text == text), Is.False);
        });
    }

    [Test]
    [Description("A level borrowed from a job is no step already taken: a lesson raises the own level and stays after the job.")]
    public async Task BorrowedLevelIsNoStep()
    {
        var (mind, body) = await Person(Passenger);
        await Server.WaitPost(() => MoveJob(mind, Passenger, Chemist));
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar));

        await Study(body, Compounding);
        await Server.WaitPost(() => MoveJob(mind, Chemist, Passenger));

        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar), "What was learned went with the job.");
        Assert.That(await Visible(mind, ScalpelWork), Is.EqualTo(CrewSkillLevel.Unfamiliar), "The borrowed level stayed.");
    }

    [Test]
    [Description("A chain of jobs lends only the skills of the last one, in any body, and what was learned on the way stays. A cyborg's job lends nothing. An admin reset takes the lessons and keeps the job.")]
    public async Task LearnedLevelsOutlastMoves()
    {
        var (mind, body) = await Person(Passenger);

        await Server.WaitPost(() => MoveJob(mind, Passenger, Chemist));
        await Study(body, Compounding);
        await Server.WaitPost(() => MoveJob(mind, Chemist, StationEngineer));
        await AssertFamiliar("the second move", Compounding, Wirecraft, StationSystems);

        await Server.WaitAssertion(() =>
        {
            var other = SpawnBody(Human);
            Minds.TransferTo(mind, other);
            Assert.That(NumbersOf(mind)!.Levels[Wirecraft], Is.EqualTo(CrewSkillLevel.Familiar), "The job's skills did not follow the mind.");
            MoveJob(mind, StationEngineer, Scientist);
        });
        await AssertFamiliar("the third move", Compounding, Wirecraft, LabWork);

        await Server.WaitPost(() => MoveJob(mind, Scientist, Borg));
        await AssertFamiliar("a cyborg's job", Compounding);

        await Server.WaitPost(() => MoveJob(mind, Borg, Passenger));
        await AssertFamiliar("moving back", Compounding);
        Assert.That(await LessonsLeft(mind), Is.EqualTo(3), "Moves changed the number of lessons.");

        await Server.WaitPost(() =>
        {
            MoveJob(mind, Passenger, StationEngineer);
            Skills.AdminReset(mind, "Test");
        });
        await AssertFamiliar("the reset", Wirecraft, StationSystems);
        await Server.WaitPost(() => MoveJob(mind, StationEngineer, Passenger));
        await AssertFamiliar("moving back after the reset");

        return;

        // Of the specialist skills; a passenger starts with none.
        async Task AssertFamiliar(string when, params string[] expected)
        {
            await Server.WaitAssertion(() =>
            {
                var familiar = SProtoMan.EnumeratePrototypes<CrewSkillPrototype>()
                    .Where(skill => !skill.Everyday && Skills.GetVisibleLevel(mind, skill.ID) == CrewSkillLevel.Familiar)
                    .Select(skill => skill.ID);
                Assert.That(familiar, Is.EquivalentTo(expected), $"After {when}.");
            });
        }
    }

    [Test]
    [Description("There is one handbook for each skill, with pages. The table of the shelves and the crate hold all of them.")]
    public async Task HandbookSupply()
    {
        await Server.WaitAssertion(() =>
        {
            var skills = SProtoMan.EnumeratePrototypes<CrewSkillPrototype>().Select(skill => skill.ID).ToList();
            var books = new Dictionary<string, string>();
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.Abstract && proto.TryComp<CrewSkillHandbookComponent>(out var book, SEntMan.ComponentFactory))
                    books.Add(proto.ID, book.Skill);
            }

            Assert.That(books.Values, Is.EquivalentTo(skills));

            foreach (var id in books.Keys)
            {
                var book = SpawnBody(id);
                Assert.That(SEntMan.GetComponent<PaperComponent>(book).Content, Does.Not.Contain("crew-skills").And.Not.Empty, $"{id} has no pages.");
            }

            var table = SProtoMan.Index(HandbookTable);
            Assert.That(_tables.ListSpawns(table).Select(entry => entry.spawn.Id), Is.EquivalentTo(books.Keys));

            var shelf = SProtoMan.Index(ShelfTable);
            Assert.That(_tables.ListSpawns(shelf).Select(entry => entry.spawn.Id), Is.SupersetOf(books.Keys));

            var crate = SpawnBody("CrateCrewSkillHandbooks");
            Assert.That(HandbooksIn(crate), Is.EquivalentTo(skills));
        });
    }

    #endregion

    #region Teachers

    [Test]
    [Description("A trained person teaches the basics in 45 seconds and the next step in two minutes, and never to Expert.")]
    public async Task TeacherBringsAPupilToSkilled()
    {
        var (teacherMind, teacher) = await Person(Chemist);
        var (mind, pupil) = await Person(Janitor);

        await Offer(teacher, pupil, Compounding, CrewLessonAnswer.Accept);
        await Finish(teacher, TimeSpan.FromSeconds(45));
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar));

        await EndWaits();
        await Offer(teacher, pupil, Compounding, CrewLessonAnswer.Accept);
        await Finish(teacher, TimeSpan.FromMinutes(2));
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Skilled));
        Assert.That(await LessonsLeft(mind), Is.EqualTo(1));

        await EndWaits();
        await Offer(teacher, pupil, Compounding, CrewLessonAnswer.Accept);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBusy(teacher), Is.False, "Someone is taught to Expert.");
            Assert.That(Told(pupil).Last(), Is.EqualTo(Problem("AlreadyKnown")));
            Assert.That(SEntMan.GetComponent<CrewSkillRecordComponent>(teacherMind).LessonsTaught, Is.EqualTo(2));

            // The round end names the teacher and the number, not the subject.
            MindOf(teacherMind).CharacterName = "Ada [bold]Pestle";
            var ev = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            var line = ev.Text.Split('\n').Single(text => text.Contains("Pestle"));
            Assert.That(line, Does.Contain("2"));
            Assert.That(line, Does.Contain("\\[bold"), "The name is read as markup.");
            Assert.That(line, Does.Not.Contain(SLoc.GetString("crew-skill-compounding-name")));

            // Whoever was taught to Skilled may teach.
            Assert.That(Menu(pupil, teacher), Has.Count.EqualTo(2), "Workmanship and Compounding were expected.");
        });
    }

    [Test]
    [Description("Stepping apart, falling asleep, a teacher whose player leaves the body, collapsing or switching skills off ends a lesson, which then costs nothing.")]
    public async Task InterruptedLessonCostsNothing()
    {
        await AssertInterrupted((_, pupil) => StepAway(pupil));
        await AssertInterrupted((teacher, _) => SEntMan.EnsureComponent<SleepingComponent>(teacher));
        await AssertInterrupted((teacher, _) =>
        {
            Assert.That(Minds.TryGetMind(teacher, out var mind, out var _), Is.True);
            Minds.Visit(mind, SpawnBody(Human));
        });
        await AssertInterrupted((_, pupil) => MobStates.ChangeMobState(pupil, MobState.Critical));

        var (_, last) = await Person(Chemist);
        var (_, learner) = await Person(Passenger);
        await Offer(last, learner, Compounding, CrewLessonAnswer.Accept);
        await OverrideCVar(Side.Server, CrewSkillCVars.Enabled, false);
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBusy(last), Is.False, "The lesson went on without skills.");
            Assert.That(Menu(last, learner), Is.Empty);
            Assert.That(Skills.TryOfferLesson(last, learner, Compounding), Is.False);
        });

        return;

        async Task AssertInterrupted(Action<EntityUid, EntityUid> interrupt)
        {
            var (teacherMind, teacher) = await Person(Chemist);
            var (mind, pupil) = await Person(Passenger);
            await Offer(teacher, pupil, Compounding, CrewLessonAnswer.Accept);
            await RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(IsBusy(teacher), Is.True, "The lesson stopped by itself.");
                interrupt(teacher, pupil);
            });
            await RunTicksSync(3);

            await Server.WaitAssertion(() =>
            {
                Assert.That(IsBusy(teacher), Is.False, "Nothing interrupted the lesson.");
                Assert.That(Told(teacher).Last(), Is.EqualTo(SLoc.GetString("crew-skills-teach-nothing")));
                Assert.That(SEntMan.GetComponent<CrewSkillRecordComponent>(teacherMind).LessonsTaught, Is.Zero);
                Assert.That(SEntMan.GetComponent<CrewSkillRecordComponent>(mind).NextLesson, Is.EqualTo(TimeSpan.Zero));
            });
            Assert.That(await LessonsLeft(mind), Is.EqualTo(4));
            Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Unfamiliar));
        }
    }

    [Test]
    [Description("A teacher who is deleted or turned into something else ends the lesson at once: the pupil is told and free for another teacher. Turning back does not resume it.")]
    public async Task LostTeacherFreesThePupil()
    {
        var (_, second) = await Person(Chemist);
        var animal = EntityUid.Invalid;
        var (mind, pupil) = await Person(Passenger);

        await AssertFreed(teacher => SEntMan.DeleteEntity(teacher));
        var turned = await AssertFreed(teacher =>
        {
            var changed = _polymorph.PolymorphEntity(teacher, new PolymorphConfiguration { Entity = Monkey });
            Assert.That(changed, Is.Not.Null);
            animal = changed!.Value;
        });

        await Server.WaitAssertion(() => Assert.That(_polymorph.Revert(animal), Is.EqualTo(turned)));
        await RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(IsBusy(turned), Is.False, "The old lesson went on."));
        Assert.That(await LessonsLeft(mind), Is.EqualTo(4));
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Unfamiliar));

        return;

        async Task<EntityUid> AssertFreed(Action<EntityUid> lose)
        {
            var (_, teacher) = await Person(Chemist);
            await Offer(teacher, pupil, Compounding, CrewLessonAnswer.Accept);
            await RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(IsBusy(teacher), Is.True, "The lesson stopped by itself.");
                lose(teacher);
            });
            await RunTicksSync(3);

            await Server.WaitAssertion(() =>
            {
                Assert.That(Told(pupil).Last(), Is.EqualTo(SLoc.GetString("crew-skills-lesson-interrupted")));
                Assert.That(Skills.TryOfferLesson(second, pupil, Compounding), Is.True, "The pupil is still taken.");
                Skills.AnswerLesson(pupil, CrewLessonAnswer.Refuse);
            });
            await EndWaits();
            return teacher;
        }
    }

    [Test]
    [Description("Every entry of the teaching menu offers its own subject to the person clicked on.")]
    public async Task TeachVerb()
    {
        var (_, teacher) = await Person(ChiefMedicalOfficer);
        var (mind, pupil) = await Person(Passenger);

        await Server.WaitAssertion(() =>
        {
            var subjects = Menu(teacher, pupil).Count;
            Assert.That(subjects, Is.EqualTo(3));
            for (var i = 0; i < subjects; i++)
            {
                var verb = TeachVerbs(teacher, pupil)[i];
                _verbs.ExecuteVerb(verb, teacher, pupil);
                Assert.That(Told(teacher).Last(), Is.EqualTo(SLoc.GetString("crew-skills-teach-offered",
                    ("pupil", Identity.Entity(pupil, SEntMan, teacher)),
                    ("skill", verb.Text))));
                Skills.AnswerLesson(pupil, CrewLessonAnswer.Refuse);
                Skills.EndLessonWaitsForTest();
            }

            var name = SLoc.GetString("crew-skill-compounding-name");
            _verbs.ExecuteVerb(TeachVerbs(teacher, pupil).Single(verb => verb.Text == name), teacher, pupil);
            Skills.AnswerLesson(pupil, CrewLessonAnswer.Accept);
        });
        await Finish(teacher, TimeSpan.FromSeconds(45));
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar));
    }

    [Test]
    [Description("An animal with a player inside gives a teacher the same menu and the same answer as one without: a changeling among monkeys is not found that way.")]
    public async Task AnimalsDoNotShowTheirPlayer()
    {
        var (_, teacher) = await Person(Chemist);
        var (mind, _) = await Person(Passenger);

        await Server.WaitAssertion(() =>
        {
            var empty = SpawnBody(Monkey);
            var played = SpawnBody(Monkey);
            Minds.TransferTo(mind, played);
            Assert.That(SEntMan.HasComponent<Robust.Shared.Player.ActorComponent>(played), Is.True);

            Assert.That(Menu(teacher, played), Is.EqualTo(Menu(teacher, empty)));

            _notices.Clear();
            foreach (var animal in new[] { empty, played })
            {
                Assert.That(Skills.TryOfferLesson(teacher, animal, Compounding), Is.False);
            }

            Assert.That(Told(teacher), Has.Count.EqualTo(2));
            Assert.That(Told(teacher).Distinct().Count(), Is.EqualTo(1));
            Assert.That(Told(played), Is.Empty);
        });
    }

    [Test]
    [Description("Every species a player can start as can be taught: examining it shows whether its player is there.")]
    public async Task EverySpeciesCanBeTaught()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
                {
                    Assert.That(SProtoMan.Index(species.Prototype).HasComp<MindExaminableComponent>(SEntMan.ComponentFactory), Is.True, species.ID);
                }
            }
        });
    }

    [Test]
    [Description("Someone who stands beside teacher and pupil sees none of the lines about the lesson. The person meant does.")]
    public async Task BystandersReadNothing()
    {
        const string control = "Crew skill popup control";

        // The test client is the bystander.
        var (_, teacher) = await Person(Chemist);
        var (mind, pupil) = await Person(Passenger);
        await Server.WaitPost(() => Skills.AdminSetLessons(mind, 0, "Test"));
        await Offer(teacher, pupil, Compounding, CrewLessonAnswer.Accept);
        await Server.WaitPost(() => _popups.PopupEntity(control, pupil));
        await RunTicksSync(10);

        Assert.That(Told(pupil), Is.EqualTo(new[] { Problem("NoLessons") }));
        Assert.That(Told(teacher), Is.Not.Empty);
        await AssertPopups(seen =>
        {
            Assert.That(seen, Has.Some.EqualTo(control), "The client sees no popups of the pupil, so this proves nothing.");
            Assert.That(seen.Intersect(_notices.Select(notice => notice.Text)), Is.Empty);
        });

        // Now the test client is the one who is told.
        var own = await JoinAs(ServerSession!, Passenger);
        await Server.WaitAssertion(() =>
        {
            Skills.AdminSetLessons(own, 0, "Test");
            var body = Body(own);
            Assert.That(Skills.TryStudy(body, Book(Helm, body)), Is.False);
        });
        await RunTicksSync(10);
        await AssertPopups(seen => Assert.That(seen, Has.Some.EqualTo(Problem("NoLessons"))));

        return;

        Task AssertPopups(Action<List<string>> check)
        {
            return Client.WaitAssertion(() => check(CEntMan.System<ClientPopupSystem>().WorldLabels.Select(label => label.Text).ToList()));
        }
    }

    [Test]
    [Description("The menu and every line the teacher reads are the same for a pupil who lacks the skill, has it, has no lessons left, refuses everything or is a chosen antagonist.")]
    public async Task TeacherLearnsNothingAboutThePupil()
    {
        var (_, teacher) = await Person(ChiefMedicalOfficer);
        var (_, lacks) = await Person(Passenger);
        var (_, knows) = await Person(Chemist);
        var (spentMind, spent) = await Person(Passenger);
        var (_, refuses) = await Person(Passenger);
        var (traitorMind, traitor) = await Person(Passenger, true);

        await Server.WaitPost(() => Skills.AdminSetLessons(spentMind, 0, "Test"));
        Assert.That(await Effective(traitorMind, Compounding), Is.EqualTo(CrewSkillLevel.Skilled), "No antagonist, so this proves nothing.");

        // One lesson refused for good first, so that the later offer is answered without asking.
        await Offer(teacher, refuses, Compounding, CrewLessonAnswer.RefuseAll);
        await EndWaits();

        List<string> menu = null;
        var pupils = new[]
        {
            (lacks, CrewLessonAnswer.Refuse),
            (knows, CrewLessonAnswer.Accept),
            (spent, CrewLessonAnswer.Accept),
            (refuses, CrewLessonAnswer.Accept),
            (traitor, CrewLessonAnswer.Refuse),
        };

        foreach (var (pupil, answer) in pupils)
        {
            _notices.Clear();
            var offered = string.Empty;
            await Server.WaitAssertion(() =>
            {
                var seen = Menu(teacher, pupil);
                Assert.That(seen, Has.Count.EqualTo(3));
                menu ??= seen;
                Assert.That(seen, Is.EqualTo(menu), "The menu depends on the pupil.");

                offered = SLoc.GetString("crew-skills-teach-offered",
                    ("pupil", Identity.Entity(pupil, SEntMan, teacher)),
                    ("skill", Skills.SkillName(Compounding)));
                Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.True);
                if (pupil != refuses)
                    Skills.AnswerLesson(pupil, answer);
            });

            if (pupil == refuses)
                await RunSeconds(9);

            Assert.That(Told(teacher), Is.EqualTo(new[] { offered, SLoc.GetString("crew-skills-teach-nothing") }));
        }

        // A lesson for the traitor goes as for anyone who lacks the skill.
        await EndWaits();
        _notices.Clear();
        await Offer(teacher, traitor, Compounding, CrewLessonAnswer.Accept);
        await Finish(teacher, TimeSpan.FromSeconds(45));
        Assert.That(await Visible(traitorMind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar));
        Assert.That(Told(teacher).Last(), Is.EqualTo(SLoc.GetString("crew-skills-teach-done")));
    }

    [Test]
    [Description("A chosen antagonist cannot teach from hidden training.")]
    public async Task HiddenTrainingTeachesNobody()
    {
        var (mind, traitor) = await Person(Passenger, true);
        var (_, pupil) = await Person(Passenger);
        Assert.That(await Effective(mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Skilled), "No antagonist, so this proves nothing.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(Menu(traitor, pupil), Is.Empty);
            Assert.That(Skills.TryOfferLesson(traitor, pupil, Wirecraft), Is.False);
        });
    }

    [Test]
    [Description("The Librarian teaches any subject up to Familiar while holding its handbook. The ability belongs to the job held now. Nobody else can.")]
    public async Task LibrarianTeachesFromBooks()
    {
        var (librarianMind, librarian) = await Person(Librarian);
        var (otherMind, other) = await Person(Janitor);
        var (mind, pupil) = await Person(Passenger);
        var held = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            Assert.That(Menu(librarian, pupil), Is.Empty, "Taught without a book.");

            held = Book(Wirecraft, librarian);
            Assert.That(_hands.TryPickupAnyHand(librarian, held), Is.True);
            Assert.That(Menu(librarian, pupil), Has.Count.EqualTo(1));
            Assert.That(Skills.TryOfferLesson(librarian, pupil, Helm), Is.False, "Taught another subject than the book's.");
        });

        // Putting the book away ends the lesson.
        await Offer(librarian, pupil, Wirecraft, CrewLessonAnswer.Accept);
        await RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(_hands.TryDrop(librarian, held), Is.True));
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBusy(librarian), Is.False, "The lesson went on without the book.");
            Assert.That(_hands.TryPickupAnyHand(librarian, held), Is.True);
        });

        await EndWaits();
        await Offer(librarian, pupil, Wirecraft, CrewLessonAnswer.Accept);
        await Finish(librarian, TimeSpan.FromSeconds(45));
        Assert.That(await Visible(mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Familiar));

        await EndWaits();
        await Offer(librarian, pupil, Wirecraft, CrewLessonAnswer.Accept);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsBusy(librarian), Is.False, "A book taught more than the basics.");
            Assert.That(Told(pupil).Last(), Is.EqualTo(Problem("AlreadyKnown")));

            var workmanship = SLoc.GetString("crew-skill-workmanship-name");
            Assert.That(_hands.TryPickupAnyHand(other, Book(Helm, other)), Is.True);
            Assert.That(Menu(other, pupil), Has.All.StartWith(workmanship), "A janitor taught from a book.");

            MoveJob(librarianMind, Librarian, Janitor);
            MoveJob(otherMind, Janitor, Librarian);
            Assert.That(Menu(librarian, pupil), Is.Empty, "The ability stayed after the job.");
            Assert.That(Menu(other, pupil), Has.Count.EqualTo(2), "The ability did not come with the job.");
        });
    }

    [Test]
    [Description("The Librarian starts with three different handbooks.")]
    public async Task LibrarianStartsWithHandbooks()
    {
        var (_, mind) = await Join(Librarian);
        await Server.WaitAssertion(() =>
        {
            var books = HandbooksIn(Body(mind));
            Assert.That(books, Has.Count.EqualTo(3));
            Assert.That(books, Is.Unique);
        });
    }

    [Test]
    [Description("One offer a minute to the same person and one open offer for each pupil. None to people who are cuffed, asleep, critical, dead or too far away.")]
    public async Task OfferLimits()
    {
        var (_, teacher) = await Person(Chemist);
        var (_, second) = await Person(Chemist);
        var (mind, pupil) = await Person(Passenger);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.True);
            Assert.That(Skills.TryOfferLesson(second, pupil, Compounding), Is.False, "Two open offers at once.");
            Skills.AnswerLesson(pupil, CrewLessonAnswer.Refuse);
            Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.False, "Two offers within a minute.");
            Assert.That(Skills.TryOfferLesson(second, pupil, Compounding), Is.True, "One teacher used up the minute of another.");
        });

        // Nobody answers.
        await RunSeconds((float) CrewSkillsSystem.OfferTime.TotalSeconds + 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Told(second).Last(), Is.EqualTo(SLoc.GetString("crew-skills-teach-nothing")));
            Skills.AnswerLesson(pupil, CrewLessonAnswer.Accept);
            Assert.That(IsBusy(second), Is.False, "An offer was accepted after its end.");
            Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.False, "The minute was over too early.");
        });

        await EndWaits();
        await Server.WaitAssertion(() =>
        {
            StepAway(pupil);
            Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.False, "Offered from three tiles away.");
            _transform.SetCoordinates(pupil, SEntMan.GetComponent<TransformComponent>(teacher).Coordinates);

            SEntMan.EnsureComponent<SleepingComponent>(pupil);
            AssertNoOffer("asleep");
            SEntMan.RemoveComponent<SleepingComponent>(pupil);

            var cuffs = SSpawnAtPosition("Handcuffs", SEntMan.GetComponent<TransformComponent>(pupil).Coordinates);
            var cuffable = SEntMan.GetComponent<Content.Shared.Cuffs.Components.CuffableComponent>(pupil);
            Assert.That(_cuffs.TryAddNewCuffs(pupil, teacher, cuffs, cuffable), Is.True);
            Assert.That(_cuffs.IsCuffed(pupil, false), Is.True);
            AssertNoOffer("cuffed");
        });

        var (_, critical) = await Person(Passenger);
        await Server.WaitAssertion(() =>
        {
            pupil = critical;
            Assert.That(Menu(teacher, pupil), Is.Not.Empty);
            MobStates.ChangeMobState(pupil, MobState.Critical);
            AssertNoOffer("critical");
            MobStates.ChangeMobState(pupil, MobState.Dead);
            AssertNoOffer("dead");
        });
        Assert.That(await LessonsLeft(mind), Is.EqualTo(4));

        return;

        void AssertNoOffer(string state)
        {
            Assert.That(Menu(teacher, pupil), Is.Empty, state);
            Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.False, state);
        }
    }

    [Test]
    [Description("Whoever refuses all lessons is not asked again this round, can still read a book, and an admin reset clears it.")]
    public async Task RefuseAll()
    {
        var (_, teacher) = await Person(Chemist);
        var (mind, pupil) = await Person(Passenger);

        await Offer(teacher, pupil, Compounding, CrewLessonAnswer.RefuseAll);
        await EndWaits();
        await Server.WaitAssertion(() => Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.True, "The teacher can tell the difference."));
        await RunSeconds(9);
        await Server.WaitAssertion(() =>
        {
            Skills.AnswerLesson(pupil, CrewLessonAnswer.Accept);
            Assert.That(IsBusy(teacher), Is.False, "The pupil was asked although they refuse everything.");
        });

        await Study(pupil, Helm);
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Familiar));

        await Server.WaitAssertion(() =>
        {
            Skills.AdminReset(mind, "Test");
            var record = SEntMan.GetComponent<CrewSkillRecordComponent>(mind);
            Assert.That(record.RefusesLessons, Is.False);
            Assert.That(record.NextLesson, Is.EqualTo(TimeSpan.Zero));
        });
        Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Unfamiliar), "The reset kept what was learned.");
    }

    [Test]
    [Description("Adjacent means the same tile or one that touches it, corners included.")]
    public async Task Adjacency()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var grid = map.Grid;
            var maps = SEntMan.System<SharedMapSystem>();
            var tile = maps.GetTileRef(grid.Owner, grid.Comp, Vector2i.Zero).Tile;
            for (var x = 0; x < 4; x++)
            {
                for (var y = 0; y < 4; y++)
                {
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), tile);
                }
            }

            var one = SSpawnAtPosition(null, new EntityCoordinates(grid.Owner, 0.1f, 0.1f));
            foreach (var (x, y, adjacent) in new[] { (0.9f, 0.9f, true), (1.9f, 0.5f, true), (1.9f, 1.9f, true), (2.1f, 0.5f, false), (1.5f, 2.1f, false) })
            {
                var two = SSpawnAtPosition(null, new EntityCoordinates(grid.Owner, x, y));
                Assert.That(Skills.AreAdjacent(one, two), Is.EqualTo(adjacent), $"{x}, {y}");
                Assert.That(Skills.AreAdjacent(two, one), Is.EqualTo(adjacent), $"{x}, {y} the other way");
            }
        });
    }

    [Test]
    [Description("The client shows the offer. Accept starts the lesson, closing the window refuses, and a useless lesson cannot be accepted.")]
    public async Task OfferWindow()
    {
        var mind = await JoinAs(ServerSession!, Passenger);
        var pupil = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            pupil = SpawnBody(Human);
            Minds.TransferTo(mind, pupil);
        });
        var (_, teacher) = await Person(Chemist);

        await Server.WaitAssertion(() => Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.True));
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var window = OpenWindow();
            Assert.That(window, Is.Not.Null, "The pupil was not asked.");
            Assert.That(window.Accept.Disabled, Is.False);
            window.Close();
        });
        await RunTicksSync(10);
        Assert.That(Told(teacher).Last(), Is.EqualTo(SLoc.GetString("crew-skills-teach-nothing")), "Closing the window did not refuse.");

        await EndWaits();
        await Server.WaitAssertion(() => Assert.That(Skills.TryOfferLesson(teacher, pupil, Compounding), Is.True));
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Press(OpenWindow().Accept);
            Assert.That(OpenWindow(), Is.Null);
        });
        await RunTicksSync(10);
        await Finish(teacher, TimeSpan.FromSeconds(45));
        Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar));

        // Still waiting after that lesson: the window says so.
        await Server.WaitAssertion(() =>
        {
            var record = SEntMan.GetComponent<CrewSkillRecordComponent>(mind);
            Assert.That(record.NextLesson, Is.GreaterThan(STiming()));
        });
        var (_, second) = await Person(Chemist);
        await Server.WaitAssertion(() => Assert.That(Skills.TryOfferLesson(second, pupil, Compounding), Is.True));
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(OpenWindow().Accept.Disabled, Is.True, "A useless lesson can be accepted.");
            Press(OpenWindow().RefuseAll);
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<CrewSkillRecordComponent>(mind).RefusesLessons, Is.True));

        return;

        CrewLessonWindow OpenWindow()
        {
            return Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<CrewLessonWindow>().SingleOrDefault();
        }

        static void Press(Button button)
        {
            var press = typeof(BaseButton).GetField("OnPressed", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(press, Is.Not.Null);
            ((Action<BaseButton.ButtonEventArgs>) press!.GetValue(button))!.Invoke(new BaseButton.ButtonEventArgs(button, null!));
        }
    }

    #endregion

    private TimeSpan STiming()
    {
        return Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
    }

    private void Hurt(EntityUid body)
    {
        _damageable.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } }, true, targetPart: TargetBodyPart.All, canMiss: false);
    }

    /// <summary>
    /// The skills of the handbooks somewhere inside an entity. Must run on the server thread.
    /// </summary>
    private List<string> HandbooksIn(EntityUid holder)
    {
        var found = new List<string>();
        var query = SEntMan.EntityQueryEnumerator<CrewSkillHandbookComponent>();
        while (query.MoveNext(out var uid, out var book))
        {
            if (_transform.ContainsEntity(holder, uid))
                found.Add(book.Skill);
        }

        return found;
    }
}
