// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Server.EUI;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Skills;

// Learning from a handbook or from another person. A lesson raises the character's own level by one step.
//
// What a teacher sees must be the same whoever the pupil is: a pupil who knows the subject, lacks it, has no
// lessons left or is a chosen antagonist. Only the pupil is ever told why a lesson makes no sense.
public sealed partial class CrewSkillsSystem
{
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    /// How long a handbook takes, from Unfamiliar to Familiar.
    /// </summary>
    public static readonly TimeSpan StudyTime = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long a teacher takes from Unfamiliar to Familiar.
    /// </summary>
    public static readonly TimeSpan BasicLessonTime = TimeSpan.FromSeconds(45);

    /// <summary>
    /// How long a teacher takes from Familiar to Skilled.
    /// </summary>
    public static readonly TimeSpan AdvancedLessonTime = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The wait after a lesson before the next one.
    /// </summary>
    public static readonly TimeSpan LessonWait = TimeSpan.FromMinutes(3);

    /// <summary>
    /// The shortest time between two offers of one teacher to one pupil.
    /// </summary>
    public static readonly TimeSpan OfferInterval = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long a pupil has to answer.
    /// </summary>
    public static readonly TimeSpan OfferTime = TimeSpan.FromSeconds(30);

    private VerbCategory _teachCategory = default!;

    /// <summary>
    /// The open offers and running lessons, by the body of the pupil: one for each.
    /// </summary>
    private readonly Dictionary<EntityUid, Lesson> _openLessons = new();

    /// <summary>
    /// When a teacher may ask a pupil again. Both are minds.
    /// </summary>
    private readonly Dictionary<(EntityUid Teacher, EntityUid Pupil), TimeSpan> _nextOffer = new();

    private sealed class Lesson
    {
        public required EntityUid Teacher;
        public required EntityUid TeacherMind;
        public required EntityUid Pupil;
        public required EntityUid PupilMind;
        public required ProtoId<CrewSkillPrototype> Skill;

        /// <summary>
        /// When an unanswered offer ends. For a running lesson, a time well after it must be over.
        /// </summary>
        public required TimeSpan Expires;

        /// <summary>
        /// Null once it is answered, and for a pupil who refuses all lessons.
        /// </summary>
        public CrewLessonEui? Window;

        /// <summary>
        /// The level the running lesson leads to. Null while it is only an offer.
        /// </summary>
        public CrewSkillLevel? Level;

        /// <summary>
        /// The timed action of the running lesson, on the teacher.
        /// </summary>
        public DoAfterId? Action;
    }

    /// <summary>
    /// Why someone cannot learn a skill now.
    /// </summary>
    private enum LessonProblem : byte
    {
        None,
        NoRecord,
        AlreadyKnown,
        NoLessons,
        MustWait,
    }

    private void InitializeLessons()
    {
        _teachCategory = new VerbCategory("crew-skills-verb-teach", "/Textures/Interface/character.svg.192dpi.png");

        SubscribeLocalEvent<CrewSkillsComponent, GetVerbsEvent<InnateVerb>>(OnGetTeachVerbs);
        SubscribeLocalEvent<CrewSkillHandbookComponent, GetVerbsEvent<Verb>>(OnGetStudyVerb);
        SubscribeLocalEvent<CrewSkillHandbookComponent, DoAfterAttemptEvent<CrewStudyDoAfterEvent>>(OnStudyAttempt);
        SubscribeLocalEvent<CrewSkillHandbookComponent, CrewStudyDoAfterEvent>(OnStudied);
        // On the component every teacher has for as long as the lesson runs: skills can be switched off meanwhile.
        SubscribeLocalEvent<DoAfterComponent, DoAfterAttemptEvent<CrewLessonDoAfterEvent>>(OnLessonAttempt);
        SubscribeLocalEvent<DoAfterComponent, CrewLessonDoAfterEvent>(OnLessonOver);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndText);
    }

    private void UpdateLessons()
    {
        if (_openLessons.Count == 0)
            return;

        foreach (var lesson in _openLessons.Values.ToList())
        {
            // The timed action is on the teacher and says nothing when that body is deleted or put away by a polymorph.
            if (lesson.Level != null && !LessonHolds(lesson, out _))
                Interrupt(lesson);
            else if (_timing.CurTime >= lesson.Expires)
                CallOff(lesson);
        }
    }

    private void ClearLessons()
    {
        foreach (var lesson in _openLessons.Values.ToList())
        {
            CloseWindow(lesson);
        }

        _openLessons.Clear();
        _nextOffer.Clear();
    }

    #region What someone can learn

    /// <summary>
    /// Whether a mind can go one step up in a skill now, and to which level. It goes by the own level: one that
    /// is borrowed from a job is no step already taken, and hidden training stays hidden from its owner's teacher.
    /// </summary>
    /// <param name="best">The highest level this source can bring anyone to.</param>
    private LessonProblem CheckLesson(EntityUid mindId, EntityUid body, ProtoId<CrewSkillPrototype> skill, CrewSkillLevel best, out CrewSkillLevel next)
    {
        next = default;

        // Without numbers on the body skills change nothing for this character.
        if (!TryComp<CrewSkillRecordComponent>(mindId, out var record) || !HasComp<CrewSkillsComponent>(body))
            return LessonProblem.NoRecord;

        var own = OwnLevel(record, skill);
        if (own >= best)
            return LessonProblem.AlreadyKnown;

        if (GetLessonsLeft((mindId, record)) <= 0)
            return LessonProblem.NoLessons;

        if (_timing.CurTime < record.NextLesson)
            return LessonProblem.MustWait;

        next = own + 1;
        return LessonProblem.None;
    }

    private string ProblemText(LessonProblem problem, EntityUid mindId)
    {
        var minutes = TryComp<CrewSkillRecordComponent>(mindId, out var record)
            ? Math.Max((int) Math.Ceiling((record.NextLesson - _timing.CurTime).TotalMinutes), 1)
            : 1;
        return Loc.GetString($"crew-skills-lesson-problem-{problem}", ("minutes", minutes));
    }

    /// <summary>
    /// Raises the own level of a mind and uses up one lesson.
    /// </summary>
    private void Learn(EntityUid mindId, EntityUid body, ProtoId<CrewSkillPrototype> skill, CrewSkillLevel level, string history)
    {
        var record = Comp<CrewSkillRecordComponent>(mindId);
        record.Learned[skill] = level;
        record.LessonsUsed++;
        record.NextLesson = _timing.CurTime + LessonWait;

        AddHistory(record, history);
        Refresh(mindId);
        Tell(body, Loc.GetString("crew-skills-lesson-learned",
            ("skill", SkillName(skill)),
            ("level", CrewSkillText.Level(Loc, level)),
            ("count", GetLessonsLeft((mindId, record)))));
    }

    #endregion

    #region Handbooks

    private void OnGetStudyVerb(Entity<CrewSkillHandbookComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !HasComp<CrewSkillsComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("crew-skills-verb-study"),
            Message = Loc.GetString("crew-skills-verb-study-message", ("skill", SkillName(ent.Comp.Skill))),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/information.svg.192dpi.png")),
            Act = () => TryStudy(user, ent),
        });
    }

    /// <summary>
    /// Starts studying a handbook. Moving or being hurt interrupts it, and that costs no lesson.
    /// </summary>
    public bool TryStudy(EntityUid user, Entity<CrewSkillHandbookComponent> book)
    {
        if (!TryGetOwner(user, out var mindId))
            return false;

        var problem = CheckLesson(mindId, user, book.Comp.Skill, CrewSkillLevel.Familiar, out _);
        if (problem != LessonProblem.None)
        {
            Tell(user, ProblemText(problem, mindId));
            return false;
        }

        // One book at a time: a second one does not start while the first is being read.
        var args = new DoAfterArgs(EntityManager, user, StudyTime, new CrewStudyDoAfterEvent { Mind = mindId }, book, book)
        {
            AttemptFrequency = AttemptFrequency.EveryTick,
            BreakOnMove = true,
            BreakOnDamage = true,
            MultiplyDelay = false,
            FaceTarget = false,
            DuplicateCondition = DuplicateConditions.SameEvent,
            CancelDuplicate = false,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        Tell(user, Loc.GetString("crew-skills-study-start", ("skill", SkillName(book.Comp.Skill))));
        return true;
    }

    /// <summary>
    /// The time spent studying belongs to the mind that began, not to whoever takes over the body.
    /// </summary>
    private void OnStudyAttempt(Entity<CrewSkillHandbookComponent> ent, ref DoAfterAttemptEvent<CrewStudyDoAfterEvent> args)
    {
        if (!TryGetOwner(args.DoAfter.Args.User, out var mindId) || mindId != args.Event.Mind)
            args.Cancel();
    }

    private void OnStudied(Entity<CrewSkillHandbookComponent> ent, ref CrewStudyDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (args.Cancelled)
        {
            Tell(args.User, Loc.GetString("crew-skills-lesson-interrupted"));
            return;
        }

        if (!TryGetOwner(args.User, out var mindId) || mindId != args.Mind)
            return;

        // A teacher may have been quicker.
        var problem = CheckLesson(mindId, args.User, ent.Comp.Skill, CrewSkillLevel.Familiar, out var level);
        if (problem != LessonProblem.None)
        {
            Tell(args.User, ProblemText(problem, mindId));
            return;
        }

        Learn(mindId, args.User, ent.Comp.Skill, level, Loc.GetString("crew-skills-history-studied",
            ("skill", SkillName(ent.Comp.Skill)),
            ("level", CrewSkillText.Level(Loc, level))));
        AddLog(mindId, LogImpact.Low, $"studied {ToPrettyString(ent):book} and is now {level} in {ent.Comp.Skill}");
    }

    /// <summary>
    /// Puts different random entries of a table into someone's bag, or into their hands when it is full.
    /// </summary>
    public void GiveBooks(EntityUid mob, ProtoId<EntityTablePrototype> table, int amount)
    {
        var books = _tables.ListSpawns(ProtoMan.Index(table)).Select(entry => entry.spawn).Distinct().ToList();
        _random.Shuffle(books);

        foreach (var id in books.Take(amount))
        {
            var book = SpawnNextToOrDrop(id, mob);

            if (_inventory.TryGetSlotEntity(mob, "back", out var bag)
                && TryComp<StorageComponent>(bag, out var storage)
                && _storage.Insert(bag.Value, book, out _, storageComp: storage, playSound: false))
                continue;

            _hands.PickupOrDrop(mob, book, checkActionBlocker: false, animate: false);
        }
    }

    #endregion

    #region Teaching

    /// <summary>
    /// The highest level someone can bring a pupil to in a skill, null when they cannot teach it. Hidden training
    /// does not count. The job held now decides whether the handbook in the hands is enough.
    /// </summary>
    private CrewSkillLevel? TeachesUpTo(EntityUid mindId, EntityUid body, ProtoId<CrewSkillPrototype> skill)
    {
        if (!TryComp<CrewSkillRecordComponent>(mindId, out var record))
            return null;

        if (VisibleLevel(record, skill) >= CrewSkillLevel.Skilled)
            return CrewSkillLevel.Skilled;

        return (record.MovedTo ?? record.Job) is { } job
               && _entries.TryGetValue(job, out var entry)
               && entry.TeachesFromBooks
               && _hands.EnumerateHeld(body).Any(held => TryComp<CrewSkillHandbookComponent>(held, out var book) && book.Skill == skill)
            ? CrewSkillLevel.Familiar
            : null;
    }

    /// <summary>
    /// Whether a body can follow or give a lesson: awake, unharmed enough and of a kind that has skills.
    /// </summary>
    private bool IsAwake(EntityUid body)
    {
        return !TerminatingOrDeleted(body)
               && HasSkills(body)
               && _mobState.IsAlive(body)
               && !HasComp<SleepingComponent>(body);
    }

    /// <summary>
    /// Whether someone is awake with their player in this body: not disconnected and not looking through another one.
    /// </summary>
    private bool IsPresent(EntityUid body)
    {
        return IsAwake(body) && HasComp<ActorComponent>(body);
    }

    /// <summary>
    /// Whether a lesson can be offered to someone. Everything here is plain to see for the teacher: only bodies that
    /// show a missing player when examined count, or the menu would tell a changeling from the monkeys around it.
    /// </summary>
    private bool IsReachablePupil(EntityUid body)
    {
        return IsPresent(body) && HasComp<MindExaminableComponent>(body) && !_cuffs.IsCuffed(body, false);
    }

    /// <summary>
    /// Whether two bodies are on the same tile or on tiles that touch, corners included.
    /// </summary>
    public bool AreAdjacent(EntityUid a, EntityUid b)
    {
        var first = Transform(a);
        var second = Transform(b);

        if (first.GridUid != second.GridUid)
            return false;

        if (first.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return _transform.InRange(first.Coordinates, second.Coordinates, 1.5f);

        var apart = _map.TileIndicesFor(gridUid, grid, first.Coordinates) - _map.TileIndicesFor(gridUid, grid, second.Coordinates);
        return Math.Abs(apart.X) <= 1 && Math.Abs(apart.Y) <= 1;
    }

    /// <summary>
    /// The mind that owns a body. Not that of a visitor.
    /// </summary>
    private bool TryGetOwner(EntityUid body, out EntityUid mindId)
    {
        return _mind.TryGetMind(body, out mindId, out var mind) && mind.OwnedEntity == body;
    }

    private void OnGetTeachVerbs(Entity<CrewSkillsComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanAccess
            || !args.CanInteract
            || args.User != ent.Owner
            || args.Target == args.User
            || !IsReachablePupil(args.Target)
            || !TryGetOwner(ent, out var mindId))
            return;

        // The list is about the teacher only. It must not change with what the pupil knows.
        var teacher = ent.Owner;
        var pupil = args.Target;
        foreach (var skill in _skills)
        {
            if (TeachesUpTo(mindId, teacher, skill.ID) == null)
                continue;

            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString(skill.Name),
                Category = _teachCategory,
                Act = () => TryOfferLesson(teacher, pupil, skill.ID),
            });
        }
    }

    /// <summary>
    /// Asks someone whether they want a lesson.
    /// </summary>
    /// <returns>Whether the offer was made. It says nothing about the pupil's skills.</returns>
    public bool TryOfferLesson(EntityUid teacher, EntityUid pupil, ProtoId<CrewSkillPrototype> skill)
    {
        if (!_enabled
            || teacher == pupil
            || !IsPresent(teacher)
            || !TryGetOwner(teacher, out var teacherMind)
            || TeachesUpTo(teacherMind, teacher, skill) is not { } best)
            return false;

        if (!IsReachablePupil(pupil) || !TryGetOwner(pupil, out var pupilMind))
        {
            Tell(teacher, Loc.GetString("crew-skills-teach-unable"));
            return false;
        }

        if (!AreAdjacent(teacher, pupil))
        {
            Tell(teacher, Loc.GetString("crew-skills-teach-distance"));
            return false;
        }

        if (_openLessons.ContainsKey(pupil))
        {
            Tell(teacher, Loc.GetString("crew-skills-teach-busy"));
            return false;
        }

        if (_nextOffer.TryGetValue((teacherMind, pupilMind), out var next) && _timing.CurTime < next)
        {
            Tell(teacher, Loc.GetString("crew-skills-teach-wait"));
            return false;
        }

        _nextOffer[(teacherMind, pupilMind)] = _timing.CurTime + OfferInterval;

        // Someone who refuses everything is not asked. The answer takes about as long as a person would.
        var refuses = TryComp<CrewSkillRecordComponent>(pupilMind, out var record) && record.RefusesLessons;
        var lesson = new Lesson
        {
            Teacher = teacher,
            TeacherMind = teacherMind,
            Pupil = pupil,
            PupilMind = pupilMind,
            Skill = skill,
            Expires = _timing.CurTime + (refuses ? TimeSpan.FromSeconds(_random.NextFloat(3f, 8f)) : OfferTime),
        };
        _openLessons.Add(pupil, lesson);

        if (!refuses)
        {
            lesson.Window = new CrewLessonEui(this, pupil, Question(lesson, best));
            _eui.OpenEui(lesson.Window, Comp<ActorComponent>(pupil).PlayerSession);
        }

        Tell(teacher, Loc.GetString("crew-skills-teach-offered",
            ("pupil", Identity.Entity(pupil, EntityManager, teacher)),
            ("skill", SkillName(skill))));
        AddLog(teacherMind, LogImpact.Low, $"offered {ToPrettyString(pupil):pupil} a lesson in {skill}");
        return true;
    }

    /// <summary>
    /// What the pupil reads. This is the one place that says why a lesson would be useless.
    /// </summary>
    private CrewLessonEuiState Question(Lesson lesson, CrewSkillLevel best)
    {
        var problem = CheckLesson(lesson.PupilMind, lesson.Pupil, lesson.Skill, best, out var level);
        var question = Loc.GetString("crew-skills-lesson-question",
            ("teacher", Identity.Name(lesson.Teacher, EntityManager, lesson.Pupil)),
            ("skill", SkillName(lesson.Skill)));

        if (problem != LessonProblem.None)
            return new CrewLessonEuiState(question, ProblemText(problem, lesson.PupilMind), false);

        var details = Loc.GetString("crew-skills-lesson-details",
            ("level", CrewSkillText.Level(Loc, level)),
            ("seconds", (int) LessonTime(level).TotalSeconds),
            ("count", GetLessonsLeft(lesson.PupilMind)));
        return new CrewLessonEuiState(question, details, true);
    }

    private static TimeSpan LessonTime(CrewSkillLevel level)
    {
        return level == CrewSkillLevel.Familiar ? BasicLessonTime : AdvancedLessonTime;
    }

    /// <summary>
    /// The answer of a pupil to the open offer. Does nothing without one.
    /// </summary>
    public void AnswerLesson(EntityUid pupil, CrewLessonAnswer answer)
    {
        if (!_openLessons.TryGetValue(pupil, out var lesson) || lesson.Level != null)
            return;

        CloseWindow(lesson);

        switch (answer)
        {
            case CrewLessonAnswer.Accept:
                StartLesson(lesson);
                return;

            case CrewLessonAnswer.RefuseAll:
                var record = EnsureComp<CrewSkillRecordComponent>(lesson.PupilMind);
                record.RefusesLessons = true;
                AddHistory(record, Loc.GetString("crew-skills-history-refuses"));
                AddLog(lesson.PupilMind, LogImpact.Low, "refuses all lessons this round");
                break;
        }

        CallOff(lesson);
    }

    /// <summary>
    /// The answer from the window. An old window cannot answer a newer offer.
    /// </summary>
    public void AnswerFromWindow(EntityUid pupil, CrewLessonEui window, CrewLessonAnswer answer)
    {
        if (_openLessons.TryGetValue(pupil, out var lesson) && lesson.Window == window)
            AnswerLesson(pupil, answer);
    }

    /// <summary>
    /// The pupil closed the window or left the game.
    /// </summary>
    public void WindowClosed(EntityUid pupil, CrewLessonEui window)
    {
        if (!_openLessons.TryGetValue(pupil, out var lesson) || lesson.Window != window)
            return;

        lesson.Window = null;
        CallOff(lesson);
    }

    private static void CloseWindow(Lesson lesson)
    {
        var window = lesson.Window;
        lesson.Window = null;

        if (window is { IsShutDown: false })
            window.Close();
    }

    /// <summary>
    /// Ends an offer or a lesson that led to nothing. The teacher always reads the same line.
    /// </summary>
    private void CallOff(Lesson lesson)
    {
        _openLessons.Remove(lesson.Pupil);
        CloseWindow(lesson);
        Tell(lesson.Teacher, Loc.GetString("crew-skills-teach-nothing"));
    }

    /// <summary>
    /// Ends a running lesson and tells both. The lesson is closed first, so that its timed action finds nothing to end.
    /// </summary>
    private void Interrupt(Lesson lesson)
    {
        Tell(lesson.Pupil, Loc.GetString("crew-skills-lesson-interrupted"));
        CallOff(lesson);
        _doAfter.Cancel(lesson.Action);
    }

    private void StartLesson(Lesson lesson)
    {
        if (!LessonHolds(lesson, out var best))
        {
            Tell(lesson.Pupil, Loc.GetString("crew-skills-lesson-apart"));
            CallOff(lesson);
            return;
        }

        var problem = CheckLesson(lesson.PupilMind, lesson.Pupil, lesson.Skill, best, out var level);
        if (problem != LessonProblem.None)
        {
            Tell(lesson.Pupil, ProblemText(problem, lesson.PupilMind));
            CallOff(lesson);
            return;
        }

        var time = LessonTime(level);
        lesson.Level = level;
        lesson.Expires = _timing.CurTime + time + TimeSpan.FromSeconds(5);

        // How far apart the two may be is checked in the attempt event: by tiles, not by distance.
        var args = new DoAfterArgs(EntityManager, lesson.Teacher, time, new CrewLessonDoAfterEvent(), lesson.Teacher, lesson.Pupil, showTo: lesson.Pupil)
        {
            AttemptFrequency = AttemptFrequency.EveryTick,
            DistanceThreshold = null,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args, out lesson.Action))
        {
            Tell(lesson.Pupil, Loc.GetString("crew-skills-lesson-interrupted"));
            CallOff(lesson);
            return;
        }

        Tell(lesson.Pupil, Loc.GetString("crew-skills-lesson-start", ("skill", SkillName(lesson.Skill))));
    }

    /// <summary>
    /// Whether teacher and pupil are still themselves, awake and side by side, and the teacher can still teach.
    /// </summary>
    private bool LessonHolds(Lesson lesson, out CrewSkillLevel best)
    {
        best = default;

        if (!_enabled
            || !IsPresent(lesson.Teacher)
            || !IsReachablePupil(lesson.Pupil)
            || !TryGetOwner(lesson.Teacher, out var teacher)
            || teacher != lesson.TeacherMind
            || !TryGetOwner(lesson.Pupil, out var pupil)
            || pupil != lesson.PupilMind
            || !AreAdjacent(lesson.Teacher, lesson.Pupil)
            || TeachesUpTo(teacher, lesson.Teacher, lesson.Skill) is not { } upTo)
            return false;

        best = upTo;
        return true;
    }

    private void OnLessonAttempt(Entity<DoAfterComponent> ent, ref DoAfterAttemptEvent<CrewLessonDoAfterEvent> args)
    {
        if (args.DoAfter.Args.Target is not { } pupil
            || !_openLessons.TryGetValue(pupil, out var lesson)
            || lesson.Teacher != ent.Owner
            || lesson.Level is not { } level
            || !LessonHolds(lesson, out var best)
            || best < level)
            args.Cancel();
    }

    private void OnLessonOver(Entity<DoAfterComponent> ent, ref CrewLessonDoAfterEvent args)
    {
        if (args.Handled
            || args.Target is not { } pupil
            || !_openLessons.TryGetValue(pupil, out var lesson)
            || lesson.Teacher != ent.Owner
            || lesson.Level is not { } expected)
            return;

        args.Handled = true;

        if (args.Cancelled || !LessonHolds(lesson, out var best))
        {
            Tell(pupil, Loc.GetString("crew-skills-lesson-interrupted"));
            CallOff(lesson);
            return;
        }

        // The pupil may have finished a handbook in the meantime.
        var problem = CheckLesson(lesson.PupilMind, pupil, lesson.Skill, best, out var level);
        if (problem != LessonProblem.None || level != expected)
        {
            Tell(pupil, problem == LessonProblem.None
                ? Loc.GetString("crew-skills-lesson-interrupted")
                : ProblemText(problem, lesson.PupilMind));
            CallOff(lesson);
            return;
        }

        _openLessons.Remove(pupil);
        if (TryComp<CrewSkillRecordComponent>(lesson.TeacherMind, out var record))
            record.LessonsTaught++;

        Learn(lesson.PupilMind, pupil, lesson.Skill, level, Loc.GetString("crew-skills-history-taught",
            ("teacher", MetaData(lesson.Teacher).EntityName),
            ("skill", SkillName(lesson.Skill)),
            ("level", CrewSkillText.Level(Loc, level))));
        AddLog(lesson.PupilMind, LogImpact.Low, $"was taught by {ToPrettyString(lesson.Teacher):teacher} and is now {level} in {lesson.Skill}");
        Tell(lesson.Teacher, Loc.GetString("crew-skills-teach-done"));
    }

    #endregion

    /// <summary>
    /// Names whoever taught the most, with the number of lessons and never the subject.
    /// </summary>
    private void OnRoundEndText(ref RoundEndTextAppendEvent args)
    {
        if (!_enabled)
            return;

        var most = 0;
        var names = new List<string>();
        var query = EntityQueryEnumerator<CrewSkillRecordComponent, MindComponent>();
        while (query.MoveNext(out _, out var record, out var mind))
        {
            if (record.LessonsTaught == 0 || record.LessonsTaught < most || string.IsNullOrWhiteSpace(mind.CharacterName))
                continue;

            if (record.LessonsTaught > most)
                names.Clear();

            most = record.LessonsTaught;
            names.Add(FormattedMessage.EscapeText(mind.CharacterName));
        }

        if (names.Count == 0)
            return;

        names.Sort(StringComparer.Ordinal);
        args.AddLine(Loc.GetString("crew-skills-roundend-teacher", ("names", string.Join(", ", names)), ("count", most)));
    }

    /// <summary>
    /// Tells one player something about lessons.
    /// </summary>
    private void Tell(EntityUid body, string text)
    {
        if (TerminatingOrDeleted(body))
            return;

        _popup.PopupEntity(text, body, body);
        LessonNoticeSentForTest?.Invoke(body, text);
    }

    /// <summary>
    /// Test hook: raised with every line about lessons and the body whose player gets it.
    /// </summary>
    public event Action<EntityUid, string>? LessonNoticeSentForTest;

    /// <summary>
    /// Test hook: ends the waiting time after a lesson and between offers, which last for minutes.
    /// </summary>
    public void EndLessonWaitsForTest()
    {
        _nextOffer.Clear();

        var query = EntityQueryEnumerator<CrewSkillRecordComponent>();
        while (query.MoveNext(out _, out var record))
        {
            record.NextLesson = TimeSpan.Zero;
        }
    }
}
