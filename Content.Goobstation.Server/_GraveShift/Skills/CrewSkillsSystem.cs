// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared.Antag;
using Content.Shared.Body.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.Skills;

/// <summary>
/// Keeps the skill record of every character on its mind, and puts the finished numbers on the body the mind
/// is in.
/// </summary>
/// <remarks>
/// The visible level is the best of the starting (or admin-set) level, what was learned and what a job move
/// lends. The level that counts for effects is also raised by the hidden training of a chosen antagonist.
/// Anything another player could notice must use the visible level.
/// </remarks>
public sealed partial class CrewSkillsSystem : SharedCrewSkillsSystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>
    /// The shortest time between two messages to one player about the penalty of one skill.
    /// </summary>
    public static readonly TimeSpan NoticeInterval = TimeSpan.FromSeconds(30);

    private bool _enabled;
    private bool _penalties;
    private float _strength;
    private int _lessons;

    // Read once from the prototypes: every refresh goes through all of them.
    private List<CrewSkillPrototype> _skills = new();
    private List<CrewSkillEffectPrototype> _effects = new();
    // Skills in which being Unfamiliar costs anything. Surgery has no penalty, so nothing is ever lifted there.
    private readonly HashSet<ProtoId<CrewSkillPrototype>> _penalised = new();
    private readonly Dictionary<ProtoId<JobPrototype>, CrewSkillJobEntry> _entries = new();
    private CrewSkillLevel _antagonistLevel;
    private readonly HashSet<string> _ignoredAntagRoles = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoleAddedEvent>(OnRoleAdded);
        SubscribeLocalEvent<RoleRemovedEvent>(OnRoleRemoved);
        SubscribeLocalEvent<AfterAntagEntitySelectedEvent>(OnAntagSelected);
        SubscribeLocalEvent<MeritJobMovedEvent>(OnJobMoved);
        SubscribeLocalEvent<CrewSkillRecordComponent, MindGotAddedEvent>(OnMindGotAdded);
        SubscribeLocalEvent<CrewSkillRecordComponent, MindGotRemovedEvent>(OnMindGotRemoved);
        SubscribeLocalEvent<CrewSkillsComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        InitializeCrew();
        InitializeMishaps();
        InitializeLessons();
        LoadPrototypes();

        Subs.CVar(_cfg, CrewSkillCVars.Enabled, value => Set(ref _enabled, value), true);
        Subs.CVar(_cfg, CrewSkillCVars.Penalties, value => Set(ref _penalties, value), true);
        Subs.CVar(_cfg, CrewSkillCVars.Strength, value => Set(ref _strength, float.IsFinite(value) ? Math.Max(value, 0f) : 1f), true);
        Subs.CVar(_cfg, CrewSkillCVars.Lessons, value => Set(ref _lessons, Math.Max(value, 0)), true);
    }

    /// <summary>
    /// Takes over a setting and puts it into effect at once.
    /// </summary>
    private void Set<T>(ref T field, T value)
    {
        field = value;
        RefreshAll();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<CrewSkillPrototype>()
            && !args.WasModified<CrewSkillEffectPrototype>()
            && !args.WasModified<CrewSkillJobsPrototype>())
            return;

        LoadPrototypes();
        RefreshAll();
    }

    private void LoadPrototypes()
    {
        _skills = CrewSkillMath.Ordered(ProtoMan);
        _effects = ProtoMan.EnumeratePrototypes<CrewSkillEffectPrototype>().ToList();
        _entries.Clear();
        _ignoredAntagRoles.Clear();
        _apprenticeSkills.Clear();
        _apprenticeSkills.UnionWith(_effects.Where(effect => effect.Apprentices).Select(effect => effect.Skill));
        _penalised.Clear();
        _penalised.UnionWith(_effects
            .Where(effect => !MathHelper.CloseTo(CrewSkillMath.Listed(effect, CrewSkillLevel.Unfamiliar), CrewSkillMath.Today(effect)))
            .Select(effect => effect.Skill));

        if (!ProtoMan.TryIndex(CrewSkillMath.JobsId, out var jobs))
            return;

        _antagonistLevel = jobs.AntagonistLevel;
        _ignoredAntagRoles.UnionWith(jobs.IgnoredAntagRoles.Select(role => role.Id));

        foreach (var entry in jobs.Jobs)
        {
            _entries.TryAdd(entry.Job, entry);
        }
    }

    #region Giving and taking levels

    private void OnRoleAdded(RoleAddedEvent ev)
    {
        // Every kind of role comes through here: a job may bring the starting set, an antagonist role may
        // bring the hidden training of someone who was chosen before.
        if (_jobs.MindTryGetJobId(ev.MindId, out var job) && job is { } id)
            GiveStartingSet(ev.MindId, id, ev.Silent);

        Refresh(ev.MindId);
    }

    private void OnRoleRemoved(RoleRemovedEvent ev)
    {
        if (!TryComp<CrewSkillRecordComponent>(ev.MindId, out var record))
            return;

        // The hidden training ends with the last antagonist role. Someone converted later was not chosen.
        if (record.Chosen && !HoldsAntagRole(ev.Mind))
        {
            record.Chosen = false;
            AddLog(ev.MindId, LogImpact.Medium, "lost the hidden training of a chosen antagonist");
            AddHistory(record, Loc.GetString("crew-skills-history-hidden-lost"));
        }

        Refresh(ev.MindId);
    }

    /// <summary>
    /// Gives a mind the starting set of a job, once: a job it gets later changes nothing.
    /// </summary>
    private void GiveStartingSet(EntityUid mindId, ProtoId<JobPrototype> job, bool silent)
    {
        if (!_entries.TryGetValue(job, out var entry) || entry.Unaffected)
            return;

        var record = EnsureComp<CrewSkillRecordComponent>(mindId);
        if (record.Job != null)
            return;

        record.Job = job;
        SetStartingLevels(record, entry);
        AddHistory(record, Loc.GetString("crew-skills-history-start", ("job", JobName(job)), ("skills", Summary(record))));
        AddLog(mindId, LogImpact.Low, $"started with the skills of {job}: {Summary(record)}");

        if (_enabled && !silent)
            Greet(mindId, record);
    }

    private void SetStartingLevels(CrewSkillRecordComponent record, CrewSkillJobEntry entry)
    {
        record.Own.Clear();
        foreach (var skill in _skills)
        {
            record.Own[skill.ID] = CrewSkillMath.StartingLevel(entry, skill);
        }
    }

    /// <summary>
    /// The one chat line about the starting set.
    /// </summary>
    private void Greet(EntityUid mindId, CrewSkillRecordComponent record)
    {
        if (!TryComp<MindComponent>(mindId, out var mind) || !_player.TryGetSessionById(mind.UserId, out var session))
            return;

        var expert = Names(record, CrewSkillLevel.Expert);
        var skilled = Names(record, CrewSkillLevel.Skilled);

        var text = (expert.Count, skilled.Count) switch
        {
            (0, 0) => Loc.GetString("crew-skills-greeting-none"),
            (_, 0) => Loc.GetString("crew-skills-greeting-expert", ("expert", string.Join(", ", expert))),
            (0, _) when skilled.Count == _skills.Count => Loc.GetString("crew-skills-greeting-all"),
            (0, _) => Loc.GetString("crew-skills-greeting-skilled", ("skilled", string.Join(", ", skilled))),
            _ => Loc.GetString("crew-skills-greeting-both",
                ("expert", string.Join(", ", expert)),
                ("skilled", string.Join(", ", skilled))),
        };

        _chat.DispatchServerMessage(session, text, true);
        GreetingSentForTest?.Invoke(session, text);
    }

    /// <summary>
    /// Test hook: raised with every chat line about a starting set.
    /// </summary>
    public event Action<ICommonSession, string>? GreetingSentForTest;

    private void OnAntagSelected(ref AfterAntagEntitySelectedEvent args)
    {
        // A selection that hands out only roles that do not count (an abductee, a neutral visitor) chooses no
        // antagonist. Some rules name no role here and add their own in a handler of this same event.
        if (args.Def.MindRoles is { Count: > 0 } roles && !roles.Any(role => IsAntagRole(role)))
            return;

        if (!_mind.TryGetMind(args.EntityUid, out var mindId, out _))
            return;

        var record = EnsureComp<CrewSkillRecordComponent>(mindId);
        if (record.Chosen)
            return;

        record.Chosen = true;
        AddHistory(record, Loc.GetString("crew-skills-history-hidden"));
        AddLog(mindId, LogImpact.Medium, "was chosen as an antagonist and has hidden training while holding an antagonist role");
        Refresh(mindId);
    }

    private bool IsAntagRole(EntProtoId role)
    {
        return !_ignoredAntagRoles.Contains(role.Id)
               && ProtoMan.TryIndex(role, out var proto)
               && proto.TryComp<MindRoleComponent>(out var comp, EntityManager.ComponentFactory)
               && (comp.Antag || comp.ExclusiveAntag);
    }

    private bool HoldsAntagRole(MindComponent mind)
    {
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (TryComp<MindRoleComponent>(role, out var comp)
                && (comp.Antag || comp.ExclusiveAntag)
                && (MetaData(role).EntityPrototype is not { } proto || !_ignoredAntagRoles.Contains(proto.ID)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Someone who is moved to another job is Familiar in that job's skills while they hold it. The next move
    /// replaces that, and moving back to the job they joined as takes it away.
    /// </summary>
    private void OnJobMoved(ref MeritJobMovedEvent args)
    {
        if (!TryComp<CrewSkillRecordComponent>(args.Mind, out var record) || record.Job == null)
            return;

        record.Borrowed.Clear();
        record.MovedTo = null;

        if (args.To != record.Job)
        {
            record.MovedTo = args.To;

            if (_entries.TryGetValue(args.To, out var entry) && !entry.Unaffected)
                record.Borrowed.UnionWith(_skills.Where(skill => CrewSkillMath.Lists(entry, skill.ID)).Select(skill => new ProtoId<CrewSkillPrototype>(skill.ID)));
        }

        var gained = record.Borrowed.Where(skill => OwnLevel(record, skill) < CrewSkillLevel.Familiar).Select(SkillName).ToList();
        var text = gained.Count > 0 ? string.Join(", ", gained) : Loc.GetString("crew-skills-nothing");
        AddHistory(record, Loc.GetString("crew-skills-history-moved", ("job", JobName(args.To)), ("skills", text)));
        AddLog(args.Mind, LogImpact.Low, $"was moved from {args.From} to {args.To}; borrowed skills now: {text}");
        Refresh(args.Mind);
    }

    #endregion

    #region Levels

    /// <summary>
    /// The level a character has by itself: the starting (or admin-set) level or what it learned.
    /// </summary>
    private CrewSkillLevel OwnLevel(CrewSkillRecordComponent record, ProtoId<CrewSkillPrototype> skill)
    {
        // Without a starting set (an operative, an abductor) nothing but the hidden training sets them apart.
        var own = record.Own.TryGetValue(skill, out var level) ? level : CrewSkillLevel.Familiar;
        return CrewSkillMath.Best(own, record.Learned.GetValueOrDefault(skill));
    }

    private CrewSkillLevel VisibleLevel(CrewSkillRecordComponent record, ProtoId<CrewSkillPrototype> skill)
    {
        var own = OwnLevel(record, skill);
        return record.Borrowed.Contains(skill) ? CrewSkillMath.Best(own, CrewSkillLevel.Familiar) : own;
    }

    /// <summary>
    /// The visible level of a mind in a skill. Null for a mind without a record.
    /// </summary>
    public CrewSkillLevel? GetVisibleLevel(EntityUid mindId, ProtoId<CrewSkillPrototype> skill)
    {
        return TryComp<CrewSkillRecordComponent>(mindId, out var record) ? VisibleLevel(record, skill) : null;
    }

    /// <summary>
    /// The level that counts for effects: the visible one, or the hidden training when that is better. Never
    /// let another player learn it. Null for a mind without a record.
    /// </summary>
    public CrewSkillLevel? GetEffectiveLevel(EntityUid mindId, ProtoId<CrewSkillPrototype> skill)
    {
        if (!TryComp<CrewSkillRecordComponent>(mindId, out var record))
            return null;

        var visible = VisibleLevel(record, skill);
        return HasHiddenTraining((mindId, record)) ? CrewSkillMath.Best(visible, _antagonistLevel) : visible;
    }

    /// <summary>
    /// Whether a mind was chosen as an antagonist and still is one.
    /// </summary>
    public bool HasHiddenTraining(Entity<CrewSkillRecordComponent?> mind)
    {
        return Resolve(mind, ref mind.Comp, false)
               && mind.Comp.Chosen
               && TryComp<MindComponent>(mind, out var comp)
               && HoldsAntagRole(comp);
    }

    /// <summary>
    /// The lessons a mind can still take this round. 0 for a mind without a record.
    /// </summary>
    public int GetLessonsLeft(Entity<CrewSkillRecordComponent?> mind)
    {
        return Resolve(mind, ref mind.Comp, false) ? Math.Max(LessonTotal(mind.Comp) - mind.Comp.LessonsUsed, 0) : 0;
    }

    private int LessonTotal(CrewSkillRecordComponent record)
    {
        var extra = record.Job is { } job && _entries.TryGetValue(job, out var entry) ? entry.ExtraLessons : 0;
        return _lessons + extra;
    }

    #endregion

    #region The numbers on the body

    private void OnMindGotAdded(Entity<CrewSkillRecordComponent> ent, ref MindGotAddedEvent args)
    {
        Refresh(ent);
    }

    private void OnMindGotRemoved(Entity<CrewSkillRecordComponent> ent, ref MindGotRemovedEvent args)
    {
        RemoveNumbers(args.Container);
    }

    /// <summary>
    /// The numbers go to the player in the body only, so one who comes back from a visit to another body has
    /// missed every change since they left.
    /// </summary>
    private void OnPlayerAttached(Entity<CrewSkillsComponent> ent, ref PlayerAttachedEvent args)
    {
        Dirty(ent);
    }

    private void RemoveNumbers(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !RemComp<CrewSkillsComponent>(body))
            return;

        var ev = new CrewSkillsChangedEvent();
        RaiseLocalEvent(body, ref ev);
    }

    /// <summary>
    /// Works out the numbers of every character again.
    /// </summary>
    private void RefreshAll()
    {
        var query = EntityQueryEnumerator<CrewSkillRecordComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            Refresh(uid);
        }
    }

    /// <summary>
    /// Works out the numbers of a mind again and puts them on the body it owns. Nothing is sent when nothing
    /// changed.
    /// </summary>
    private void Refresh(EntityUid mindId)
    {
        if (!TryComp<CrewSkillRecordComponent>(mindId, out var record)
            || !TryComp<MindComponent>(mindId, out var mind)
            || mind.OwnedEntity is not { } body
            || TerminatingOrDeleted(body))
            return;

        var hidden = HasHiddenTraining((mindId, record));

        if (!_enabled || !hidden && record.Own.Count == 0 || !HasSkills(body))
        {
            RemoveNumbers(body);
            return;
        }

        var levels = new Dictionary<ProtoId<CrewSkillPrototype>, CrewSkillLevel>();
        var penalties = new Dictionary<ProtoId<CrewSkillPrototype>, CrewSkillPenalty>();
        var factors = new Dictionary<ProtoId<CrewSkillEffectPrototype>, float>();
        var helped = new HashSet<ProtoId<CrewSkillPrototype>>();

        foreach (var skill in _skills)
        {
            var level = VisibleLevel(record, skill.ID);
            levels[skill.ID] = level;

            if (hidden)
                level = CrewSkillMath.Best(level, _antagonistLevel);

            if (level == CrewSkillLevel.Unfamiliar && _penalised.Contains(skill.ID))
                penalties[skill.ID] = PenaltyOf(skill.ID);

            if (penalties.GetValueOrDefault(skill.ID) == CrewSkillPenalty.Applies
                && _apprenticeSkills.Contains(skill.ID)
                && record.Helped.Contains(skill.ID))
                helped.Add(skill.ID);
        }

        foreach (var effect in _effects)
        {
            if (!levels.TryGetValue(effect.Skill, out var level))
                continue;

            if (hidden)
                level = CrewSkillMath.Best(level, _antagonistLevel);

            var penalty = penalties.GetValueOrDefault(effect.Skill) == CrewSkillPenalty.Applies
                          && !(effect.Apprentices && helped.Contains(effect.Skill));
            var factor = CrewSkillMath.Factor(effect, level, penalty, _strength);
            if (!MathHelper.CloseTo(factor, CrewSkillMath.Today(effect)))
                factors[effect.ID] = factor;
        }

        var left = GetLessonsLeft((mindId, record));
        var added = !TryComp<CrewSkillsComponent>(body, out var comp);
        comp ??= AddComp<CrewSkillsComponent>(body);

        if (!added
            && comp.LessonsLeft == left
            && comp.HiddenTraining == hidden
            && Same(comp.Levels, levels)
            && Same(comp.Penalties, penalties)
            && Same(comp.Factors, factors)
            && comp.Helped.SetEquals(helped))
            return;

        comp.Levels = levels;
        comp.Penalties = penalties;
        comp.Factors = factors;
        comp.Helped = helped;
        comp.LessonsLeft = left;
        comp.HiddenTraining = hidden;
        Dirty(body, comp);

        var ev = new CrewSkillsChangedEvent();
        RaiseLocalEvent(body, ref ev);
    }

    private static bool Same<TKey, TValue>(Dictionary<TKey, TValue> a, Dictionary<TKey, TValue> b)
        where TKey : notnull
        where TValue : notnull
    {
        return a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other) && pair.Value.Equals(other));
    }

    /// <summary>
    /// Whether a body can have skills at all. Ghosts, cyborgs, the station AI and loose brains play as they
    /// always did; the record waits on the mind for a body that can.
    /// </summary>
    private bool HasSkills(EntityUid body)
    {
        return !HasComp<GhostComponent>(body)
               && !HasComp<BorgChassisComponent>(body)
               && !HasComp<BorgBrainComponent>(body)
               && !HasComp<MMIComponent>(body)
               && !HasComp<StationAiHeldComponent>(body)
               && !HasComp<BrainComponent>(body);
    }

    #endregion

    /// <summary>
    /// Tells a player that a penalty just mattered, in the words of the skill's notice. It does nothing when the penalty
    /// does not apply, and tells a player at most once in <see cref="NoticeInterval"/> for each skill.
    /// </summary>
    /// <returns>Whether the player was told.</returns>
    public bool NotifyPenalty(EntityUid user, ProtoId<CrewSkillPrototype> skill)
    {
        if (!HasPenalty(user, skill)
            || !ProtoMan.TryIndex(skill, out var proto)
            || proto.Notice is not { } notice
            || !_mind.TryGetMind(user, out var mindId, out _)
            || !TryComp<CrewSkillRecordComponent>(mindId, out var record)
            || record.NextNotice.TryGetValue(skill, out var next) && _timing.CurTime < next)
            return false;

        record.NextNotice[skill] = _timing.CurTime + NoticeInterval;
        _popup.PopupEntity(Loc.GetString(notice), user, user);
        return true;
    }

    protected override void OnPenaltyFelt(EntityUid user, ProtoId<CrewSkillPrototype> skill)
    {
        NotifyPenalty(user, skill);
    }

    #region Texts and logs

    private string JobName(ProtoId<JobPrototype> job)
    {
        return ProtoMan.TryIndex(job, out var proto) ? proto.LocalizedName : job.Id;
    }

    public string SkillName(ProtoId<CrewSkillPrototype> skill)
    {
        return ProtoMan.TryIndex(skill, out var proto) ? Loc.GetString(proto.Name) : skill.Id;
    }

    private List<string> Names(CrewSkillRecordComponent record, CrewSkillLevel level)
    {
        return _skills.Where(skill => VisibleLevel(record, skill.ID) == level).Select(skill => Loc.GetString(skill.Name)).ToList();
    }

    /// <summary>
    /// The levels of a record that are not Familiar, for the admins.
    /// </summary>
    private string Summary(CrewSkillRecordComponent record)
    {
        var parts = _skills
            .Where(skill => VisibleLevel(record, skill.ID) != CrewSkillLevel.Familiar)
            .Select(skill => $"{Loc.GetString(skill.Name)} {CrewSkillText.Level(Loc, VisibleLevel(record, skill.ID))}")
            .ToList();

        return parts.Count > 0 ? string.Join(", ", parts) : Loc.GetString("crew-skills-all-familiar");
    }

    private void AddHistory(CrewSkillRecordComponent record, string text)
    {
        record.History.Add((_ticker.RoundDuration(), text));
    }

    private void AddLog(EntityUid mindId, LogImpact impact, string text)
    {
        // The body is named so that the line is found under the player in the log viewer.
        if (TryComp<MindComponent>(mindId, out var mind) && mind.OwnedEntity is { } body && Exists(body))
            _adminLog.Add(LogType.GraveShiftSkills, impact, $"{ToPrettyString(body):player} {text}");
        else
            _adminLog.Add(LogType.GraveShiftSkills, impact, $"{ToPrettyString(mindId):mind} {text}");
    }

    #endregion
}
