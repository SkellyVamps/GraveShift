// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Connection;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Appeals;

// Part A: the button "Appeal", codes from the ban screen, the choice of a ban, the form and the last answer.
public sealed partial class ClerkAppealSystem
{
    /// <summary>
    /// So many appeals one person can send in within 24 hours.
    /// </summary>
    public const int MyMaxPerDay = 3;

    private const string MyRoute = "appeal";
    private const string MyCodeRoute = "appeal-my-code";
    private const string MyBanRoute = "appeal-my-ban";
    private const string MyWriteRoute = "appeal-my-write";
    private const string MyFormRoute = "appeal-my-form";

    private const string MyCodeField = "code";
    private const string MyHappenedField = "happened";
    private const string MyWhyField = "why";
    private const string MyChangesField = "changes";
    private const string MyOthersField = "others";

    /// <summary>
    /// Longer than a code, as people also copy what stands around it.
    /// </summary>
    private const int MyMaxCode = 1000;

    private const int MyMaxAnswer = 1000;
    private const int MyMaxOthers = 500;

    // Together they stay below the 2000 characters of a message, with the text around them.
    private const int MyMaxReason = 700;
    private const int MyMaxRoles = 150;

    /// <summary>
    /// Discord allows 6000 characters for all cards of a message together.
    /// </summary>
    private const int MyMaxShownAnswer = 1900;

    /// <summary>
    /// So many answers about bans that no longer count are shown.
    /// </summary>
    private const int MyMaxOldAnswers = 2;

    private const int MyMaxChoices = 25;
    private const int MyMaxChoiceText = 100;

    /// <summary>
    /// So long somebody can take to write.
    /// </summary>
    private static readonly TimeSpan MyDraftTime = TimeSpan.FromMinutes(30);

    /// <summary>
    /// The appeals that people have begun, by the random word in the id of the button and the form.
    /// </summary>
    private readonly Dictionary<string, MyDraft> _myDrafts = new();

    /// <summary>
    /// The code that each person has typed last. Whether it still counts, only <see cref="AppealCodeManager"/> knows.
    /// </summary>
    private readonly Dictionary<ulong, string> _myCodes = new();

    /// <summary>
    /// Codes with which an appeal is being written down now. Each is good for one only.
    /// </summary>
    private readonly HashSet<string> _myCodesInUse = new();

    private enum MyState : byte
    {
        Possible,

        /// <summary>There is an open appeal.</summary>
        Open,

        /// <summary>Staff lifted or shortened the ban, but it has not happened yet.</summary>
        Decided,

        TooSoon,
        Never,

        /// <summary>The person has sent in too many today.</summary>
        TooMany,

        /// <summary>The ban is gone.</summary>
        Over,
    }

    /// <param name="Named">Whether the form was offered as one that becomes public.</param>
    private sealed record MyDraft(ulong User, int Ban, bool Named, DateTimeOffset Until);

    /// <summary>
    /// An active ban that somebody can have something against.
    /// </summary>
    /// <param name="Account">The account that is proved.</param>
    /// <param name="Named">Whether the ban names this account. If not, nothing about the ban may be told.</param>
    /// <param name="Code">The code that proves it, or null for a link.</param>
    private sealed record MyBan(BanDef Ban, NetUserId Account, string Name, bool Named, AppealCode? Code)
    {
        public int Number => Ban.Id!.Value;
        public MyState State { get; init; }
        public DateTimeOffset? NextAt { get; init; }

        /// <summary>
        /// The appeal that decides about the next one.
        /// </summary>
        public BanAppealInfo? Last { get; init; }

        /// <summary>
        /// The same one, if it is closed and this person may read the answer.
        /// </summary>
        public BanAppealInfo? Answered { get; init; }
    }

    /// <param name="Names">All accounts that are proved, also those without a ban.</param>
    /// <param name="Old">Closed appeals of this person against bans that no longer count, the newest first.</param>
    private sealed record MyCase(IReadOnlyList<string> Names, IReadOnlyList<MyBan> Bans, IReadOnlyList<BanAppealInfo> Old);

    private void InitializeForms()
    {
        _clerk.AddPanel("appeals", ClerkCVars.AppealChannel, BuildMyPanel, () => IsOn);
        _clerk.AddCommand(new ClerkCommand("appeal", Loc.GetString("clerk-command-appeal")), ShowMyBans);
        _clerk.AddButton(MyRoute, ShowMyBans);
        _clerk.AddMenu(MyBanRoute, ShowMyBan);

        _clerk.AddButton(MyCodeRoute, null, new ClerkRoute { Form = MyCodeRoute });
        _clerk.AddForm(MyCodeRoute,
            new ClerkForm(string.Empty,
                Loc.GetString("clerk-appeal-my-code-form"),
                [
                    new ClerkFormField(MyCodeField, Loc.GetString("clerk-appeal-my-code-field"))
                    {
                        MaxLength = MyMaxCode,
                        Placeholder = Loc.GetString("clerk-appeal-my-code-hint"),
                    },
                ]),
            TakeMyCode);

        _clerk.AddButton(MyWriteRoute, null, new ClerkRoute { Form = MyFormRoute });
        _clerk.AddForm(MyFormRoute,
            new ClerkForm(string.Empty,
                Loc.GetString("clerk-appeal-my-form"),
                [
                    MyField(MyHappenedField, MyMaxAnswer),
                    MyField(MyWhyField, MyMaxAnswer),
                    MyField(MyChangesField, MyMaxAnswer),
                    MyField(MyOthersField, MyMaxOthers) with { Required = false },
                ]),
            SendMyAppeal);
    }

    private void ShutdownForms()
    {
        _myDrafts.Clear();
        _myCodes.Clear();
        _myCodesInUse.Clear();
    }

    private ClerkFormField MyField(string id, int max)
    {
        return new ClerkFormField(id, Loc.GetString($"clerk-appeal-my-field-{id}"))
        {
            Long = true,
            MaxLength = max,
            Placeholder = Loc.GetString($"clerk-appeal-my-hint-{id}"),
        };
    }

    private ClerkPost BuildMyPanel()
    {
        return new ClerkPost(Loc.GetString("clerk-appeal-my-panel"))
        {
            Buttons = [new ClerkButton(ClerkId.Make(MyRoute), Loc.GetString("clerk-appeal-my-button"), ClerkButtonStyle.Green)],
        };
    }

    #region Whose ban it is

    /// <summary>
    /// The code that this person has typed, if it can still be used.
    /// </summary>
    private AppealCode? MyCode(ulong user) => _myCodes.TryGetValue(user, out var typed) ? _codes.Find(typed) : null;

    /// <summary>
    /// Reads everything anew: the accounts that this person has proved, the bans that keep them out, and how it stands with each.
    /// </summary>
    private async Task<MyCase> ReadMyCase(ulong user)
    {
        // A link comes first, because a code is used up.
        var links = await _db.GetDiscordLinksAsync(user);
        var code = MyCode(user);
        var accounts = links.Select(l => (Account: l.Player, Name: l.PlayerName, Code: (AppealCode?) null)).ToList();
        if (code != null && accounts.All(a => a.Account != code.Account))
            accounts.Add((code.Account, code.Name, code));

        var found = new Dictionary<int, MyBan>();
        foreach (var (account, name, proof) in accounts)
        {
            foreach (var type in new[] { BanType.Server, BanType.Role })
            {
                foreach (var ban in await _db.GetBansAsync(null, account, null, null, includeUnbanned: false, type))
                {
                    if (ban.Id is { } number && ban.UserIds.Contains(account))
                        found.TryAdd(number, new MyBan(ban, account, name, true, proof));
                }
            }
        }

        // Only the ban screen knows about bans that merely match a connection or computer.
        foreach (var number in code?.Bans ?? [])
        {
            if (!found.ContainsKey(number) && await _db.GetBanAsync(number) is { } ban && IsActive(ban))
                found.Add(number, new MyBan(ban, code!.Account, code.Name, ban.UserIds.Contains(code.Account), code));
        }

        var appeals = await _db.GetBanAppealsAsync(found.Keys.ToList());
        var own = await _db.GetBanAppealsOfAsync(user);
        var now = _clerk.Clock.GetUtcNow();
        var limit = own.Where(a => a.CreatedAt > now.AddDays(-1)).Skip(MyMaxPerDay - 1).Select(a => (DateTimeOffset?) a.CreatedAt.AddDays(1)).FirstOrDefault();
        var known = accounts.Select(a => a.Account).ToHashSet();
        var bans = found.Values
            .Select(ban => Judge(ban, appeals.Where(a => a.Ban == ban.Number).ToList(), user, known, limit, now))
            .OrderByDescending(ban => ban.Ban.BanTime)
            .ThenByDescending(ban => ban.Number)
            .ToList();
        var old = own.Where(a => !a.IsOpen && !found.ContainsKey(a.Ban)).ToList();
        return new MyCase(accounts.Select(a => a.Name).ToList(), bans, old);
    }

    /// <summary>
    /// Finds out whether an appeal is possible now. The database looks at it once more when it is sent.
    /// </summary>
    /// <param name="appeals">All appeals against this ban, the newest first.</param>
    /// <param name="known">The accounts of this person.</param>
    /// <param name="limit">When the person may send in the next one, if they have sent in too many.</param>
    private static MyBan Judge(
        MyBan ban,
        List<BanAppealInfo> appeals,
        ulong user,
        HashSet<NetUserId> known,
        DateTimeOffset? limit,
        DateTimeOffset now)
    {
        var last = appeals.FirstOrDefault(a => a.ByConnection == !ban.Named);
        var (state, next) = Judge(last, now);

        // Whoever was denied on the account that the ban names can't begin again with a new account on the same computer. The other way
        // round it never counts: nobody can spoil it for the person whom the ban names.
        if (state == MyState.Possible && !ban.Named)
        {
            var before = appeals.FirstOrDefault(a => !a.ByConnection);
            if (before != null && IsMine(before))
                (state, next) = Judge(before, now);
            if (state != MyState.Possible)
                last = before;
        }

        if (state == MyState.Possible && limit != null)
            (state, next) = (MyState.TooMany, limit);

        return ban with
        {
            State = state,
            NextAt = next,
            Last = last,
            Answered = last is { IsOpen: false } && IsMine(last) ? last : null,
        };

        bool IsMine(BanAppealInfo appeal) => appeal.Discord == user || known.Contains(appeal.Player);
    }

    private static (MyState State, DateTimeOffset? Next) Judge(BanAppealInfo? last, DateTimeOffset now)
    {
        if (last == null)
            return (MyState.Possible, null);
        if (last.IsOpen)
            return (MyState.Open, null);
        if (last.AppliedAt == null)
            return (MyState.Decided, null);
        if (last.IsLast)
            return (MyState.Never, null);
        return last.NextAt > now ? (MyState.TooSoon, last.NextAt) : (MyState.Possible, null);
    }

    #endregion

    #region Looking

    /// <summary>
    /// Tells people that appeals are not open here, as long as the channels are missing.
    /// </summary>
    private async Task<bool> IsClosed(ClerkCall call)
    {
        if (IsOn)
            return false;

        await call.Answer(Loc.GetString("clerk-appeal-my-closed"));
        return true;
    }

    private async Task ShowMyBans(ClerkCall call)
    {
        if (await IsClosed(call))
            return;

        var mine = await ReadMyCase(call.User);
        var old = mine.Old.Take(MyMaxOldAnswers).Select(appeal => DescribeAnswer(appeal, false));
        var post = mine.Bans switch
        {
            [] => new ClerkPost(DescribeNoBan(mine)),
            [var ban] => await DescribeMyBan(call, ban),
            _ => new ClerkPost(Loc.GetString("clerk-appeal-my-several",
                ("count", mine.Bans.Count),
                ("more", mine.Bans.Count > MyMaxChoices),
                ("shown", MyMaxChoices)))
            {
                Menus =
                [
                    new ClerkMenu(ClerkId.Make(MyBanRoute),
                        Loc.GetString("clerk-appeal-my-menu"),
                        mine.Bans.Take(MyMaxChoices).Select(ban => MakeMyChoice(ban, mine.Names.Count > 1)).ToList()),
                ],
            },
        };

        // Always, because somebody who is linked can also be kept out by a ban that only matches their computer.
        var code = new ClerkButton(ClerkId.Make(MyCodeRoute), Loc.GetString("clerk-appeal-my-code-button"));
        await call.Answer(post with { Embeds = [.. post.Embeds, .. old], Buttons = [.. post.Buttons, code] });
    }

    private string DescribeNoBan(MyCase mine)
    {
        var link = _clerk.Number(ClerkCVars.LinkChannel);
        return Loc.GetString("clerk-appeal-my-none",
            ("known", mine.Names.Count > 0),
            ("names", ClerkText.Cut(ClerkText.ToDiscord(string.Join(", ", mine.Names)), MyMaxReason)),
            ("linking", link != null),
            ("channel", link is { } channel ? ClerkText.Channel(channel) : string.Empty));
    }

    /// <summary>
    /// A line in the menu. It is plain text there.
    /// </summary>
    private ClerkMenuOption MakeMyChoice(MyBan ban, bool several)
    {
        var name = Loc.GetString("clerk-appeal-my-choice",
            ("named", ban.Named),
            ("role", ban.Ban.Type == BanType.Role),
            ("number", MyNumber(ban.Number)),
            ("roles", MyRoleNames(ban.Ban)),
            ("several", several),
            ("name", ban.Name));
        var state = Loc.GetString("clerk-appeal-my-choice-state", ("state", ban.State.ToString()));
        return new ClerkMenuOption(ClerkText.Cut(name, MyMaxChoiceText), MyNumber(ban.Number), ClerkText.Cut(state, MyMaxChoiceText));
    }

    private async Task ShowMyBan(ClerkCall call)
    {
        if (await IsClosed(call))
            return;

        // The number comes back from Discord, so it only counts if it is a ban of this person.
        var mine = await ReadMyCase(call.User);
        if (mine.Bans.FirstOrDefault(b => call.Interaction.Selected.Contains(MyNumber(b.Number))) is { } ban)
            await call.Answer(await DescribeMyBan(call, ban));
        else
            await call.Answer(Loc.GetString("clerk-appeal-my-gone"));
    }

    /// <summary>
    /// A ban, how it stands with an appeal against it, and the last answer. If an appeal is possible, there is the button for it.
    /// </summary>
    private async Task<ClerkPost> DescribeMyBan(ClerkCall call, MyBan ban)
    {
        var def = ban.Ban;
        var lines = new List<string>();
        if (ban.Named)
        {
            lines.Add(Loc.GetString("clerk-appeal-my-ban",
                ("role", def.Type == BanType.Role),
                ("number", MyNumber(ban.Number)),
                ("roles", ClerkText.Cut(ClerkText.ToDiscord(MyRoleNames(def)), MyMaxRoles)),
                ("name", ClerkText.ToDiscord(ban.Name)),
                ("since", ClerkText.Time(def.BanTime, 'D')),
                ("ends", def.ExpirationTime != null),
                ("end", def.ExpirationTime is { } end ? ClerkText.Time(end) : string.Empty)));

            // The ban screen shows the reason of a server ban anyway. That of a role ban can be hidden by staff.
            if (ClerkText.OneLine(def.Reason) is { Length: > 0 } reason
                && (def.Type == BanType.Server || await _db.GetBanAsNoteAsync(ban.Number) is { Deleted: false }))
            {
                lines.Add(Loc.GetString("clerk-appeal-my-reason", ("reason", ClerkText.Cut(ClerkText.ToDiscord(reason), MyMaxReason))));
            }
        }
        else
        {
            // It is somebody else's ban.
            lines.Add(Loc.GetString("clerk-appeal-my-match", ("name", ClerkText.ToDiscord(ban.Name))));
        }

        lines.Add(string.Empty);
        lines.Add(DescribeState(ban, ban.State, ban.NextAt));
        var post = new ClerkPost
        {
            Embeds = ban.Answered is { } answered ? [DescribeAnswer(answered, !ban.Named)] : [],
        };
        if (ban.State == MyState.Possible)
        {
            // Whoever is only matched must not learn from this whether the ban has an end.
            var next = !ban.Named ? "unknown" : def.Type == BanType.Server && def.ExpirationTime == null ? "never" : "later";
            lines.Add(Loc.GetString("clerk-appeal-my-before",
                ("next", next),
                ("days", _cfg.GetCVar(ClerkCVars.AppealWaitDays)),
                ("named", ban.Named),
                ("minutes", (int) MyDraftTime.TotalMinutes)));
            post = post with
            {
                Buttons =
                [
                    new ClerkButton(ClerkId.Make(MyWriteRoute, BeginDraft(call.User, ban)),
                        Loc.GetString("clerk-appeal-my-write"),
                        ClerkButtonStyle.Green),
                ],
            };
        }

        return post with { Text = ClerkText.Cut(string.Join('\n', lines)) };
    }

    private string DescribeState(MyBan ban, MyState state, DateTimeOffset? next)
    {
        // Only a public post may be named, and only that of the open appeal.
        var place = state == MyState.Open && ban.Last is { IsOpen: true, IsPublic: true, ForumThread: { } thread } ? thread : (ulong?) null;
        return Loc.GetString("clerk-appeal-my-state",
            ("state", state.ToString()),
            ("posted", place != null),
            ("post", place is { } post ? ClerkText.Channel(post) : string.Empty),
            ("time", next is { } time ? ClerkText.Time(time) : string.Empty));
    }

    /// <summary>
    /// The answer of staff. Who decided is never shown.
    /// </summary>
    /// <param name="hidden">Whether it is somebody else's ban, about which nothing may be told.</param>
    private ClerkEmbed DescribeAnswer(BanAppealInfo appeal, bool hidden)
    {
        hidden |= appeal.ByConnection;
        var text = Loc.GetString("clerk-appeal-my-answer",
            ("status", appeal.Status.ToString()),
            ("hidden", hidden),
            ("number", MyNumber(appeal.Ban)),
            ("end", appeal.NewExpiration is { } end && !hidden ? ClerkText.Time(end) : string.Empty));
        if (appeal.DecisionReason is { } reason && !string.IsNullOrWhiteSpace(reason))
            text += "\n\n" + Loc.GetString("clerk-appeal-my-answer-reason", ("reason", ClerkText.ToDiscord(reason)));

        return new ClerkEmbed
        {
            Title = Loc.GetString("clerk-appeal-my-answer-title"),
            Text = ClerkText.Cut(text, MyMaxShownAnswer),
            Time = appeal.DecidedAt,
        };
    }

    private static string MyNumber(int number) => number.ToString(CultureInfo.InvariantCulture);

    private string MyRoleNames(BanDef ban)
    {
        return string.Join(", ",
            ban.Roles?.Select(role => role.RoleType switch
            {
                BanManager.DbTypeJob when ProtoMan.TryIndex<JobPrototype>(role.RoleId, out var job) => job.LocalizedName,
                BanManager.DbTypeAntag when ProtoMan.TryIndex<AntagPrototype>(role.RoleId, out var antag) => Loc.GetString(antag.Name),
                _ => role.RoleId,
            }) ?? []);
    }

    #endregion

    #region The code from the ban screen

    private async Task TakeMyCode(ClerkCall call)
    {
        if (await IsClosed(call))
            return;

        // Codes for linking and for appeals count together.
        if (!_clerk.Flood.MayTryCode(call.User))
        {
            await call.Answer(Loc.GetString("clerk-appeal-my-code-many"));
            return;
        }

        if (_codes.Find(call.Text(MyCodeField) ?? string.Empty) is not { } code)
        {
            _clerk.Flood.WrongCode(call.User);
            await call.Answer(Loc.GetString("clerk-appeal-my-code-wrong"));
            return;
        }

        foreach (var old in _myCodes.Where(c => _codes.Find(c.Value) == null).Select(c => c.Key).ToList())
        {
            _myCodes.Remove(old);
        }

        _myCodes[call.User] = code.Code;
        await ShowMyBans(call);
    }

    #endregion

    #region Writing

    /// <summary>
    /// Lets somebody write an appeal against this ban for a while.
    /// </summary>
    /// <returns>What stands in the id of the button.</returns>
    private string BeginDraft(ulong user, MyBan ban)
    {
        var now = _clerk.Clock.GetUtcNow();
        foreach (var old in _myDrafts.Where(d => d.Value.Until <= now).Select(d => d.Key).ToList())
        {
            _myDrafts.Remove(old);
        }

        // Looking twice does not take away the button that is there already.
        var draft = new MyDraft(user, ban.Number, ban.Named, now + MyDraftTime);
        var token = _myDrafts.FirstOrDefault(d => d.Value with { Until = draft.Until } == draft).Key
                    ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _myDrafts[token] = draft;
        return token;
    }

    /// <summary>
    /// The form came back. All that was true when it was offered is looked at again.
    /// </summary>
    private async Task SendMyAppeal(ClerkCall call)
    {
        if (await IsClosed(call))
            return;

        if (!_myDrafts.TryGetValue(call.Argument, out var draft) || draft.User != call.User || draft.Until <= _clerk.Clock.GetUtcNow())
        {
            await call.Answer(Loc.GetString("clerk-appeal-my-late"));
            return;
        }

        var happened = MyAnswer(call, MyHappenedField, MyMaxAnswer);
        var why = MyAnswer(call, MyWhyField, MyMaxAnswer);
        var changes = MyAnswer(call, MyChangesField, MyMaxAnswer);
        if (happened == string.Empty || why == string.Empty || changes == string.Empty)
        {
            await call.Answer(Loc.GetString("clerk-appeal-my-incomplete"));
            return;
        }

        // Somebody who was told that only staff will read it must not find it in public.
        var mine = await ReadMyCase(call.User);
        if (mine.Bans.FirstOrDefault(b => b.Number == draft.Ban) is not { } ban || ban.Named != draft.Named)
        {
            await call.Answer(Loc.GetString("clerk-appeal-my-gone"));
            return;
        }

        if (ban.State != MyState.Possible)
        {
            await call.Answer(DescribeState(ban, ban.State, ban.NextAt));
            return;
        }

        // A code can have been used by somebody else since it was read. Nothing may be awaited between this and the mark.
        if (ban.Code is { } code && (_codes.Find(code.Code) == null || !_myCodesInUse.Add(code.Code)))
        {
            await call.Answer(Loc.GetString("clerk-appeal-my-gone"));
            return;
        }

        AddBanAppealResult result;
        var round = ban.Named ? RoundToWaitFor(ban.Ban) : null;
        try
        {
            result = await _db.AddBanAppealAsync(new NewBanAppeal(ban.Number,
                    ban.Account,
                    ban.Name,
                    call.User,
                    _clerk.Discord.GuildId,
                    happened,
                    why,
                    changes,
                    MyAnswer(call, MyOthersField, MyMaxOthers),
                    round),
                MyMaxPerDay,
                _clerk.Clock.GetUtcNow());
            if (result.Status == AddBanAppealStatus.Added && ban.Code != null)
                _codes.UseUp(ban.Code);
        }
        finally
        {
            if (ban.Code != null)
                _myCodesInUse.Remove(ban.Code.Code);
        }

        if (result.Appeal is not { } appeal)
        {
            await call.Answer(DescribeState(ban,
                result.Status switch
                {
                    AddBanAppealStatus.AlreadyOpen => MyState.Open,
                    AddBanAppealStatus.TooSoon => MyState.TooSoon,
                    AddBanAppealStatus.NeverAgain => MyState.Never,
                    AddBanAppealStatus.TooMany => MyState.TooMany,
                    _ => MyState.Over,
                },
                result.NextAt));
            return;
        }

        _myDrafts.Remove(call.Argument);
        Log.Info($"Appeal {appeal.Id} against the ban {ban.Number} was sent in for {ban.Account}.");
        WorkSoon(appeal.Id);
        await call.Answer(Loc.GetString("clerk-appeal-my-sent",
            ("place", appeal.ByConnection ? "staff" : appeal.WaitForRound != null ? "round" : "now"),
            ("forum", _clerk.Number(ClerkCVars.AppealForum) is { } forum ? ClerkText.Channel(forum) : string.Empty)));
    }

    /// <summary>
    /// An answer in the form with its line breaks, but without control characters, some of which the database refuses.
    /// </summary>
    private static string MyAnswer(ClerkCall call, string field, int max)
    {
        var clean = new StringBuilder();
        foreach (var rune in (call.Text(field) ?? string.Empty).ReplaceLineEndings("\n").EnumerateRunes())
        {
            if (rune.Value == '\n' || Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format))
                clean.Append(rune.ToString());
        }

        // Discord keeps to the limit by itself.
        var text = clean.ToString().Trim();
        return text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];
    }

    #endregion
}
