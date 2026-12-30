// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Standing;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Database;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Discord.Lookup;

/// <summary>
/// One page of a long list. A number that is too small or too big becomes the first or the last page.
/// </summary>
/// <param name="asked">The first page is 0.</param>
/// <param name="entries">How many there are on all pages together.</param>
public readonly struct ClerkPage(int asked, int entries)
{
    public const int Size = 10;

    public int Count { get; } = Math.Max(1, (entries + Size - 1) / Size);

    public int Number => Math.Clamp(asked, 0, Count - 1);

    public IEnumerable<T> Of<T>(IEnumerable<T> all) => all.Skip(Number * Size).Take(Size);
}

// Reads the parts of a record and puts them on a card, for players and for staff.
public sealed partial class ClerkLookupSystem
{
    /// <summary>
    /// So many active bans stand on the first card.
    /// </summary>
    private const int ShownBans = 3;

    // Discord allows 1024 characters for a field, 4096 for a text and 6000 for a whole card.
    private const int MaxField = 1000;
    private const int MaxShortField = 600;
    private const int MaxShownBan = 280;
    private const int MaxLine = 400;
    private const int MaxRoles = 120;

    /// <summary>
    /// Points for each tracked department, and the exams that were passed.
    /// </summary>
    private sealed record StandingSheet(MeritRulesPrototype Rules, Dictionary<string, int> Points, List<string> Exams);

    #region Reading

    private static int ReadPage(string text)
    {
        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var page) ? page : 0;
    }

    private bool HasStanding([NotNullWhen(true)] out MeritRulesPrototype? rules)
    {
        rules = null;
        return _cfg.GetCVar(MeritCVars.Enabled) && ProtoMan.TryIndex(MeritMath.Rules, out rules);
    }

    /// <summary>
    /// Always from the database, because the game only knows the points of connected players. Null if standing is switched off.
    /// </summary>
    private async Task<StandingSheet?> ReadStanding(NetUserId account)
    {
        if (!HasStanding(out var rules))
            return null;

        var points = await _manager.GetStandingOffline(account);
        var exams = await _manager.GetExamsOffline(account);
        return new StandingSheet(rules, points, exams.Where(e => e.Passed).Select(e => e.Exam).Order().ToList());
    }

    /// <summary>
    /// Server bans and role bans that name this account, the newest first. Bans that only name an address or a computer are left out,
    /// since they can be about somebody else.
    /// </summary>
    private async Task<List<BanDef>> ReadBans(NetUserId account, bool onlyActive)
    {
        var bans = await _db.GetBansAsync(null, account, null, null, includeUnbanned: !onlyActive, BanType.Server);
        var roleBans = await _db.GetBansAsync(null, account, null, null, includeUnbanned: !onlyActive, BanType.Role);
        return bans.Concat(roleBans).OrderByDescending(ban => ban.BanTime).ThenByDescending(ban => ban.Id).ToList();
    }

    // The database compares with the real time too, not with the clock of the bot.
    private static bool IsActive(BanDef ban)
    {
        return ban.Unban == null && (ban.ExpirationTime is not { } end || end > DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// The time of each tracker. For somebody who is connected up to this moment, since the database is some minutes behind.
    /// </summary>
    private async Task<Dictionary<string, TimeSpan>> ReadPlaytime(NetUserId account)
    {
        if (_players.TryGetSessionById(account, out var session) && _playTime.TryGetTrackerTimes(session, out var times))
        {
            _playTime.FlushTracker(session);
            return new Dictionary<string, TimeSpan>(times);
        }

        return (await _db.GetPlayTimes(account)).ToDictionary(time => time.Tracker, time => time.TimeSpent);
    }

    #endregion

    #region Fields

    private void AddField(List<ClerkField> fields, string name, string value)
    {
        fields.Add(new ClerkField(Loc.GetString($"clerk-record-field-{name}"), value));
    }

    private async Task AddPlaytime(List<ClerkField> fields, NetUserId account)
    {
        var times = await ReadPlaytime(account);
        var lines = new List<string>
        {
            Loc.GetString("clerk-record-time-all", ("time", Hours(times.GetValueOrDefault(PlayTimeTrackingShared.TrackerOverall.Id)))),
        };

        // Heads also belong to Command, which is no primary department, so every tracker counts for one department only.
        var counted = new HashSet<string>();
        var departments = new List<(string Name, TimeSpan Time)>();
        foreach (var department in ProtoMan.EnumeratePrototypes<DepartmentPrototype>()
                     .Where(d => d.Primary)
                     .Order(DepartmentUIComparer.Instance))
        {
            var sum = TimeSpan.Zero;
            foreach (var role in department.Roles)
            {
                if (ProtoMan.TryIndex(role, out var job) && counted.Add(job.PlayTimeTracker.Id))
                    sum += times.GetValueOrDefault(job.PlayTimeTracker.Id);
            }

            if (sum >= TimeSpan.FromMinutes(1))
                departments.Add((Loc.GetString(department.Name), sum));
        }

        lines.AddRange(departments
            .OrderByDescending(d => d.Time)
            .Select(d => Loc.GetString("clerk-record-time", ("department", d.Name), ("time", Hours(d.Time)))));
        AddField(fields, "time", Fit(lines, MaxShortField));
    }

    private string Hours(TimeSpan time)
    {
        // The hours as text, or a long time would get a separator.
        return Loc.GetString("clerk-record-hours",
            ("hours", ((int) time.TotalHours).ToString(CultureInfo.InvariantCulture)),
            ("minutes", time.Minutes));
    }

    private void AddPoints(List<ClerkField> fields, MeritRulesPrototype rules, IReadOnlyDictionary<string, int> standing)
    {
        AddField(fields, "standing", Fit(rules.Departments.Select(department =>
            {
                var points = standing.GetValueOrDefault(department.Id);
                var rank = StandingRoles.RankFor(points);
                return Loc.GetString("clerk-record-points",
                    ("department", DepartmentName(department.Id)),
                    ("points", points),
                    ("ranked", rank > 0),
                    ("rank", rank > 0 ? Loc.GetString($"clerk-record-rank-{rank}") : string.Empty));
            }),
            MaxField));
    }

    /// <summary>
    /// The exams, the jobs that points and exams are enough for, and what is missing for the next ones.
    /// </summary>
    private void AddJobs(List<ClerkField> fields, StandingSheet sheet)
    {
        AddField(fields, "exams", Fit([NameList(sheet.Exams.Select(ExamName))], MaxShortField));

        // Without the gate every job is open to everybody.
        if (!_cfg.GetCVar(MeritCVars.Gate))
            return;

        var ready = sheet.Rules.Gates.Where(gate => _gates.Qualifies(sheet.Points, sheet.Exams, gate));
        AddField(fields, "jobs", Fit([NameList(ready.Select(gate => JobName(gate.Job)))], MaxShortField));

        var next = NextJobs(sheet);
        if (next.Count > 0)
            AddField(fields, "next", Fit(next.Select(gate => DescribeMissing(gate, sheet)), MaxField));
    }

    /// <summary>
    /// The next job of each department, as the service record in the game names it, and every job that only lacks an exam or a few points
    /// from other departments. The nearest comes first.
    /// </summary>
    private List<MeritJobGate> NextJobs(StandingSheet sheet)
    {
        var asked = MeritMath.GateList(sheet.Rules).ToList();
        var next = sheet.Rules.Departments
            .Select(d => StandingMath.NextUnlock(asked, d.Id, sheet.Points.GetValueOrDefault(d.Id), _manager.Max).Job)
            .ToHashSet();
        return sheet.Rules.Gates
            .Where((gate, i) => !_gates.Qualifies(sheet.Points, sheet.Exams, gate)
                                && (next.Contains(gate.Job.Id) || StandingMath.MeetsGate(asked[i].Required, sheet.Points)))
            .OrderBy(gate => StandingMath.Unmet(gate.Points, sheet.Points).Sum(unmet => unmet.Need - unmet.Have))
            .ToList();
    }

    private string DescribeMissing(MeritJobGate gate, StandingSheet sheet)
    {
        var missing = StandingMath.Unmet(gate.Points, sheet.Points)
            .Select(unmet => Loc.GetString("clerk-record-missing",
                ("department", DepartmentName(unmet.Department)),
                ("have", unmet.Have),
                ("need", unmet.Need)))
            .ToList();
        if (gate.Exam is { } exam && _gates.NeedsExam(gate) && !sheet.Exams.Contains(exam.Id))
            missing.Add(ExamName(exam.Id));

        return Loc.GetString("clerk-record-next", ("job", JobName(gate.Job)), ("missing", string.Join(", ", missing)));
    }

    /// <summary>
    /// Descriptions of bans for the first card, only the first few.
    /// </summary>
    /// <param name="count">How many bans there are.</param>
    private string Shorten(IEnumerable<string> bans, int count)
    {
        var lines = bans.Take(ShownBans).Select(ban => ClerkText.Cut(ban, MaxShownBan)).ToList();
        if (count > lines.Count)
            lines.Add(Loc.GetString("clerk-record-more", ("count", count - lines.Count)));
        return string.Join('\n', lines);
    }

    #endregion

    #region Words

    private string JobName(ProtoId<JobPrototype> id) => ProtoMan.TryIndex(id, out var job) ? job.LocalizedName : id.Id;

    private string DepartmentName(ProtoId<DepartmentPrototype> id)
    {
        return ProtoMan.TryIndex(id, out var department) ? Loc.GetString(department.Name) : id.Id;
    }

    private string ExamName(string id)
    {
        return ProtoMan.TryIndex<MeritExamPrototype>(id, out var exam) && exam.Name != string.Empty ? exam.Name : ClerkText.ToDiscord(id);
    }

    /// <summary>
    /// What kind of ban it is, with its number and the roles.
    /// </summary>
    private string BanName(BanDef ban)
    {
        var roles = ban.Roles?.Select(role => ClerkText.ToDiscord(RoleName(role))) ?? [];
        return Loc.GetString("clerk-record-ban-name",
            ("role", ban.Type == BanType.Role),
            ("number", (ban.Id ?? 0).ToString(CultureInfo.InvariantCulture)),
            ("roles", ClerkText.Cut(string.Join(", ", roles), MaxRoles)));
    }

    private string RoleName(BanRoleDef role)
    {
        return role.RoleType switch
        {
            BanManager.DbTypeJob => JobName(role.RoleId),
            BanManager.DbTypeAntag when ProtoMan.TryIndex<AntagPrototype>(role.RoleId, out var antag) => Loc.GetString(antag.Name),
            _ => role.RoleId,
        };
    }

    /// <summary>
    /// What somebody has typed, on one line.
    /// </summary>
    private string Typed(string text)
    {
        return ClerkText.OneLine(text) is { Length: > 0 } line ? ClerkText.ToDiscord(line) : Loc.GetString("clerk-record-no-reason");
    }

    private string NameList(IEnumerable<string> names)
    {
        var text = string.Join(", ", names);
        return text == string.Empty ? Loc.GetString("clerk-record-none") : text;
    }

    #endregion

    #region Cards

    private static ClerkPost Card(string text, string name, List<ClerkField> fields, List<ClerkButton> buttons)
    {
        return new ClerkPost
        {
            Embeds = [new ClerkEmbed { Title = ClerkText.ToDiscord(name), Text = text, Fields = fields }],
            Buttons = buttons,
        };
    }

    /// <summary>
    /// Puts lines together as long as they fit, and says how many are left out.
    /// </summary>
    private string Fit(IEnumerable<string> all, int max)
    {
        var lines = all.Select(line => ClerkText.Cut(line, max)).ToList();
        var text = string.Join('\n', lines);
        for (var shown = lines.Count - 1; text.Length > max && shown > 0; shown--)
        {
            text = string.Join('\n', lines.Take(shown).Append(Loc.GetString("clerk-record-more", ("count", lines.Count - shown))));
        }

        return text;
    }

    /// <summary>
    /// A page of a list, with buttons to the pages beside it and back to the first card.
    /// </summary>
    /// <param name="none">What stands there if the list is empty.</param>
    /// <param name="id">Makes the id of the button to another page.</param>
    private ClerkPost MakePage(string title, string none, IEnumerable<string> entries, ClerkPage page, Func<int, string> id, string back)
    {
        var text = string.Join('\n', entries.Select(entry => ClerkText.Cut(entry, MaxLine)));
        var buttons = new List<ClerkButton>();
        if (page.Count > 1)
        {
            title = Loc.GetString("clerk-record-page", ("title", title), ("page", page.Number + 1), ("pages", page.Count));
            buttons.Add(new ClerkButton(id(page.Number - 1), Loc.GetString("clerk-record-newer")) { Disabled = page.Number == 0 });
            buttons.Add(new ClerkButton(id(page.Number + 1), Loc.GetString("clerk-record-older")) { Disabled = page.Number == page.Count - 1 });
        }

        buttons.Add(new ClerkButton(back, Loc.GetString("clerk-record-back")));
        return new ClerkPost
        {
            Embeds = [new ClerkEmbed { Title = title, Text = text == string.Empty ? none : text }],
            Buttons = buttons,
        };
    }

    #endregion
}
