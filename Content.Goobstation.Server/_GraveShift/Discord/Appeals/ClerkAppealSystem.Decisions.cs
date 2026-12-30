// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Database;

namespace Content.Goobstation.Server._GraveShift.Discord.Appeals;

// Part C: accepting, shortening, denying, allowing another appeal, and closing the posts.
public sealed partial class ClerkAppealSystem
{
    private const string AcceptRoute = "appeal-do-accept";
    private const string ShortenRoute = "appeal-do-shorten";
    private const string DenyRoute = "appeal-do-deny";
    private const string AgainRoute = "appeal-do-again";

    private const string DecisionReasonField = "reason";
    private const string DecisionEndField = "end";

    /// <summary>
    /// Cleaning can double it, and it has to fit into one message with the rest.
    /// </summary>
    private const int MaxDecisionReason = 700;
    private const int MaxDecisionEnd = 40;

    /// <summary>
    /// The kind of <see cref="DiscordMessageInfo"/> for answers that were posted, so that none is posted twice.
    /// </summary>
    private const string AnswerKind = "appeal";

    /// <summary>
    /// Appeals that a click is deciding right now. <see cref="FollowBan"/> leaves them alone.
    /// </summary>
    private readonly HashSet<int> _deciding = new();

    private void InitializeDecisions()
    {
        AddDecision(AcceptRoute, call => Decide(call, BanAppealStatus.Accepted), true);
        AddDecision(ShortenRoute,
            call => Decide(call, BanAppealStatus.Shortened),
            true,
            new ClerkFormField(DecisionEndField, Loc.GetString("clerk-appeal-decision-end"))
            {
                MaxLength = MaxDecisionEnd,
                Placeholder = Loc.GetString("clerk-appeal-decision-end-hint"),
            });
        AddDecision(DenyRoute, call => Decide(call, BanAppealStatus.Denied), true);
        AddDecision(AgainRoute, AllowAnother, false);
    }

    private void ShutdownDecisions()
    {
        _deciding.Clear();
    }

    /// <summary>
    /// A button that opens a form, and the form with a reason that must be filled in. The form is the second step, so there is no further click.
    /// </summary>
    private void AddDecision(string route, ClerkHandler handler, bool forPlayer, params ClerkFormField[] before)
    {
        var reason = new ClerkFormField(DecisionReasonField, Loc.GetString("clerk-appeal-decision-reason", ("player", forPlayer)))
        {
            Long = true,
            MaxLength = MaxDecisionReason,
            Placeholder = Loc.GetString("clerk-appeal-decision-reason-hint", ("player", forPlayer)),
        };
        _clerk.AddForm(route,
            new ClerkForm(string.Empty, Loc.GetString($"clerk-{route}-form"), [..before, reason]),
            handler,
            new ClerkRoute { Need = AdminFlags.Ban, StaffAction = true });
        _clerk.AddButton(route, null, new ClerkRoute { Form = route });
    }

    /// <summary>
    /// The buttons with which staff decide, for the message in the staff channel: those that make sense in the present state of the row.
    /// </summary>
    private IReadOnlyList<ClerkButton> DecisionButtons(BanAppealInfo appeal)
    {
        if (appeal.IsOpen)
        {
            return
            [
                Button(AcceptRoute, ClerkButtonStyle.Green),
                Button(ShortenRoute, ClerkButtonStyle.Blue),
                Button(DenyRoute, ClerkButtonStyle.Red),
            ];
        }

        return appeal.AppliedAt != null && StandsInTheWay(appeal) ? [Button(AgainRoute, ClerkButtonStyle.Grey)] : [];

        ClerkButton Button(string route, ClerkButtonStyle style)
        {
            return new ClerkButton(IdOf(route, appeal.Id), Loc.GetString($"clerk-{route}"), style);
        }
    }

    private bool StandsInTheWay(BanAppealInfo appeal) => appeal.IsLast || appeal.NextAt > _clerk.Clock.GetUtcNow();

    #region Clicks

    private async Task Decide(ClerkCall call, BanAppealStatus status)
    {
        if (await FindForStaff(call) is not { } appeal || await ReadDecisionReason(call) is not { } reason)
            return;

        DateTimeOffset? end = null;
        if (status == BanAppealStatus.Shortened)
        {
            end = ReadNewEnd(call.Text(DecisionEndField) ?? string.Empty, DateTimeOffset.UtcNow);
            if (end == null)
            {
                await call.Answer(Loc.GetString("clerk-appeal-decision-end-unknown"));
                return;
            }
        }

        BanDef? ban = null;
        var gaveBan = false;
        await _clerk.Actions.DoNow(call,
            new ClerkAction(string.Empty,
                Loc.GetString("clerk-appeal-decision-log",
                    ("status", status.ToString()),
                    ("appeal", PlainNumber(appeal.Id)),
                    ("ban", PlainNumber(appeal.Ban)),
                    ("player", $"{appeal.PlayerName} ({appeal.Player})"),
                    ("end", PlainEnd(end)),
                    ("reason", reason)),
                click => DecideNow(click, appeal, ban!, gaveBan, new BanAppealDecision(status, click.Actor!.Account, reason) { NewExpiration = end }))
            {
                Target = appeal.Player,
                // Shortening counts too: a ban that ends in a minute is as good as lifted.
                Counts = status == BanAppealStatus.Denied ? null : DiscordActionKind.Unban,
                Check = async asked =>
                {
                    if (await _db.GetBanAppealAsync(appeal.Id) is not { IsOpen: true })
                        return Loc.GetString("clerk-appeal-decided-already");

                    (ban, var refusal) = await CheckBanOfAppeal(asked.Actor!, appeal);
                    if (refusal != null)
                        return refusal;

                    // Owners may deny too, so for them it is a ban like any other.
                    gaveBan = !asked.Actor!.IsOwner && ban!.BanningAdmin is { } admin && await _clerk.Rights.IsOwn(asked.Actor!, admin);
                    if (gaveBan && status == BanAppealStatus.Denied)
                        return Loc.GetString("clerk-appeal-deny-own-ban");

                    return end != null && (end <= DateTimeOffset.UtcNow || ban!.ExpirationTime <= end)
                        ? Loc.GetString("clerk-appeal-decision-end-bad")
                        : null;
                },
            });
    }

    /// <summary>
    /// Decides first and changes the ban after that. If something goes wrong in between, <see cref="FollowBan"/> finishes it.
    /// </summary>
    /// <param name="gaveBan">Whether whoever decides gave the ban.</param>
    private async Task<ClerkOutcome> DecideNow(ClerkCall call, BanAppealInfo appeal, BanDef ban, bool gaveBan, BanAppealDecision decision)
    {
        var now = _clerk.Clock.GetUtcNow();
        var never = decision.Status == BanAppealStatus.Denied && ban is { Type: BanType.Server, ExpirationTime: null };

        // Whoever gave the ban may not deny. An end one minute earlier with the waiting time of a denial would be the same, so there is none:
        // the player can appeal again at once, and somebody else can decide.
        var atOnce = gaveBan && decision.Status == BanAppealStatus.Shortened;
        decision = decision with
        {
            OldExpiration = ban.ExpirationTime,
            NeverAgain = never,
            RetryAt = never || atOnce || decision.Status == BanAppealStatus.Accepted
                ? null
                : now + TimeSpan.FromDays(Math.Max(_cfg.GetCVar(ClerkCVars.AppealWaitDays), 0)),
        };

        _deciding.Add(appeal.Id);
        try
        {
            if (!await _db.DecideBanAppealAsync(appeal.Id, decision, now))
                return new ClerkOutcome(Loc.GetString("clerk-appeal-decided-already"), false);

            if (decision.Status != BanAppealStatus.Denied)
                await ChangeBan(appeal.Id, appeal.Ban, decision);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Nobody knows how far it got. The row does.
            Log.Error($"Error while appeal {appeal.Id} was decided:\n{e}");
            return new ClerkOutcome(Loc.GetString("clerk-appeal-decision-error"));
        }
        finally
        {
            _deciding.Remove(appeal.Id);
            WorkSoon(appeal.Id);
        }

        return new ClerkOutcome(Result(decision.NewExpiration is { } end ? ClerkText.Time(end) : string.Empty),
            Log: Result(PlainEnd(decision.NewExpiration)));

        string Result(string shown)
        {
            return Loc.GetString("clerk-appeal-decision-done",
                ("status", decision.Status.ToString()),
                ("ban", PlainNumber(appeal.Ban)),
                ("end", shown),
                ("never", never),
                ("atOnce", atOnce));
        }
    }

    /// <summary>
    /// For vouchers: the player may appeal again at once, although the last answer was final or the waiting time still runs.
    /// </summary>
    private async Task AllowAnother(ClerkCall call)
    {
        if (await FindForStaff(call) is not { } appeal || await ReadDecisionReason(call) is not { } reason)
            return;

        await _clerk.Actions.DoNow(call,
            new ClerkAction(string.Empty,
                Loc.GetString("clerk-appeal-again-log",
                    ("appeal", PlainNumber(appeal.Id)),
                    ("ban", PlainNumber(appeal.Ban)),
                    ("player", $"{appeal.PlayerName} ({appeal.Player})"),
                    ("reason", reason)),
                async click =>
                {
                    if (!await _db.AllowBanAppealAsync(appeal.Id, click.Actor!.Account, reason, _clerk.Clock.GetUtcNow()))
                        return new ClerkOutcome(Loc.GetString("clerk-appeal-again-not"), false);

                    WorkSoon(appeal.Id);
                    return new ClerkOutcome(Loc.GetString("clerk-appeal-again-done", ("ban", PlainNumber(appeal.Ban))));
                })
            {
                Target = appeal.Player,
                Check = async asked =>
                {
                    if (await _db.GetBanAppealAsync(appeal.Id) is not { IsOpen: false } now || !StandsInTheWay(now))
                        return Loc.GetString("clerk-appeal-again-not");

                    return (await CheckBanOfAppeal(asked.Actor!, appeal)).Refusal;
                },
            });
    }

    /// <summary>
    /// The ban of an appeal, if it still counts and the staff member has nothing to do with it.
    /// </summary>
    private async Task<(BanDef? Ban, string? Refusal)> CheckBanOfAppeal(ClerkActor staff, BanAppealInfo appeal)
    {
        if (await _db.GetBanAsync(appeal.Ban) is not { } ban || !IsActive(ban))
        {
            // It closes by itself.
            WorkSoon(appeal.Id);
            return (null, Loc.GetString("clerk-appeal-ban-over"));
        }

        if (staff.IsOwner)
            return (ban, null);

        // Whoever was only matched is not named by the ban, but it keeps them out all the same.
        var own = appeal.Discord == staff.Discord || await _clerk.Rights.IsOwn(staff, appeal.Player);
        foreach (var account in ban.UserIds)
        {
            own = own || await _clerk.Rights.IsOwn(staff, account);
        }

        if (own)
            return (ban, Loc.GetString("clerk-action-oneself"));

        return (ban, await _clerk.Rights.HitsOwnComputer(staff, ban) ? Loc.GetString("clerk-appeal-own-computer") : null);
    }

    /// <summary>
    /// The reason from the form, with its lines. If nothing can be read in it, the staff member is told and the result is null.
    /// </summary>
    private async Task<string?> ReadDecisionReason(ClerkCall call)
    {
        if (call.Text(DecisionReasonField) is { } text && ClerkText.OneLine(text) != string.Empty)
            return ClerkText.Cut(text, MaxDecisionReason);

        await call.Answer(Loc.GetString("clerk-appeal-decision-no-reason"));
        return null;
    }

    /// <summary>
    /// Reads "3 days", counted from now, or "2030-01-31" with or without a time, in UTC. Null for everything else.
    /// </summary>
    private static DateTimeOffset? ReadNewEnd(string text, DateTimeOffset now)
    {
        if (DateTimeOffset.TryParseExact(text,
                ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm 'UTC'"],
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var date))
        {
            return date;
        }

        var match = LengthPattern().Match(text);
        if (!match.Success)
            return null;

        var number = int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture);
        return match.Groups["unit"].Value.ToLowerInvariant() switch
        {
            "minute" => now.AddMinutes(number),
            "hour" => now.AddHours(number),
            "day" => now.AddDays(number),
            "week" => now.AddDays(7 * number),
            "month" => now.AddMonths(number),
            _ => null,
        };
    }

    // At most four digits, so no date can get out of range.
    [GeneratedRegex(@"^(?<number>[0-9]{1,4})\s*(?<unit>minute|hour|day|week|month)s?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LengthPattern();

    #endregion

    #region Afterwards

    /// <summary>
    /// Lifts or shortens the ban if that was decided but not done yet, and closes the appeal if the ban is over without a decision. It is called
    /// again and again.
    /// </summary>
    private async Task FollowBan(BanAppealInfo appeal)
    {
        if (appeal.IsOpen)
        {
            var ban = await _db.GetBanAsync(appeal.Ban);
            if (ban == null || !IsActive(ban))
            {
                // If staff decided in the meantime, that counts.
                await _db.DecideBanAppealAsync(appeal.Id,
                    new BanAppealDecision(BanAppealStatus.Ended, null, null) { OldExpiration = ban?.ExpirationTime },
                    _clerk.Clock.GetUtcNow());
            }

            return;
        }

        // The stop switch holds this back too. It goes on after "clerkstart".
        if (appeal.AppliedAt != null || !_clerk.StaffActionsAllowed)
            return;

        // A click may be changing the ban right now, or have done it since the row was read.
        if (await _db.GetBanAppealAsync(appeal.Id) is not { AppliedAt: null } || _deciding.Contains(appeal.Id))
            return;

        await ChangeBan(appeal.Id,
            appeal.Ban,
            new BanAppealDecision(appeal.Status, appeal.DecidedBy, appeal.DecisionReason) { NewExpiration = appeal.NewExpiration });
        _clerk.StaffLog.Notice(Loc.GetString("clerk-appeal-carried-out",
            ("status", appeal.Status.ToString()),
            ("appeal", PlainNumber(appeal.Id)),
            ("ban", PlainNumber(appeal.Ban)),
            ("staff", appeal.DecidedBy is { } by ? await NameOf(by) : "?")));
    }

    /// <summary>
    /// Brings the ban to what was decided, and notes that. A ban that is gone, over or shorter already stays as it is.
    /// </summary>
    private async Task ChangeBan(int appeal, int ban, BanAppealDecision decision)
    {
        if (decision.NewExpiration is not { } end)
        {
            await _bans.PardonBan(ban, decision.By);
        }
        else if (await _bans.ShortenBan(ban, end, decision.By!.Value) == ChangeBanStatus.BadEnd && end <= DateTimeOffset.UtcNow)
        {
            // The server was away until after the new end. No ban can end in the past, so it is lifted.
            await _bans.PardonBan(ban, decision.By);
        }

        await _db.SetBanAppealAppliedAsync(appeal, _clerk.Clock.GetUtcNow());
    }

    /// <summary>
    /// Writes the answer into the posts of a decided appeal, sets the tag, locks the public post, and then finishes the row. It is called again
    /// and again, and does nothing for an open appeal, one that is not carried out yet, or one that is finished.
    /// </summary>
    private async Task ClosePosts(BanAppealInfo appeal)
    {
        if (appeal.IsOpen || appeal.AppliedAt == null || appeal.FinishedAt != null)
            return;

        // Staff first, so that they see it even if something is wrong with the forum.
        if (appeal.StaffThread is { } staffThread)
            await TellStaff(appeal, staffThread);

        await UpdateStaffMessage(appeal);
        if (appeal is { IsPublic: true, ForumThread: { } post })
            await ClosePublicPost(appeal, post);

        // What is missing comes later: a public post waits for its round, and one that has to go is deleted first.
        if (appeal.StaffThread == null || appeal.IsPublic == (appeal.ForumThread == null))
            return;

        // Somebody may have clicked while Discord was slow. Then the posts are out of date already.
        if (await _db.GetBanAppealAsync(appeal.Id) != appeal)
        {
            WorkSoon(appeal.Id);
            return;
        }

        await _db.FinishBanAppealAsync(appeal.Id, _clerk.Clock.GetUtcNow());
    }

    private async Task TellStaff(BanAppealInfo appeal, ulong thread)
    {
        try
        {
            await PostOnce(appeal, "staff", thread, Loc.GetString("clerk-appeal-staff-decided",
                ("status", appeal.Status.ToString()),
                ("staff", ClerkText.ToDiscord(appeal.DecidedBy is { } by ? await NameOf(by) : string.Empty)),
                ("end", appeal.NewExpiration is { } end ? ClerkText.Time(end) : string.Empty),
                ("reason", QuoteReason(appeal.DecisionReason ?? string.Empty))));
            if (appeal.AllowedBy is { } allowed)
            {
                await PostOnce(appeal, "again", thread, Loc.GetString("clerk-appeal-staff-again",
                    ("staff", ClerkText.ToDiscord(await NameOf(allowed))),
                    ("reason", QuoteReason(appeal.AllowedReason ?? string.Empty))));
            }
        }
        catch (ClerkException e) when (e.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Forbidden or ClerkErrorKind.Rejected)
        {
            // Somebody deleted or closed the thread. The card and the staff log say the same.
        }
    }

    private async Task ClosePublicPost(BanAppealInfo appeal, ulong post)
    {
        try
        {
            await PostOnce(appeal, "answer", post, PublicAnswer(appeal), true);
            try
            {
                await Close(TagOf(appeal.Status));
            }
            catch (ClerkException e) when (e.Kind == ClerkErrorKind.Rejected)
            {
                // The forum does not have the tag. It has to be closed all the same.
                await Close(null);
            }
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            // Somebody deleted the post, so there is nothing to close.
        }

        Task Close(string? tag) => _clerk.Outbox.Run(post, discord => discord.SetThread(post, true, true, tag));
    }

    /// <summary>
    /// The answer that everybody can read. It must not say who decided.
    /// </summary>
    private string PublicAnswer(BanAppealInfo appeal)
    {
        var text = Loc.GetString("clerk-appeal-answer",
            ("status", appeal.Status.ToString()),
            ("end", appeal.NewExpiration is { } end ? ClerkText.Time(end) : string.Empty));
        if (appeal.DecisionReason is { } reason)
            text += "\n" + Loc.GetString("clerk-appeal-answer-reason", ("reason", QuoteReason(reason)));
        if (appeal.IsLast)
            text += "\n" + Loc.GetString("clerk-appeal-answer-final");
        else if (appeal.NextAt is { } next)
            text += "\n" + Loc.GetString("clerk-appeal-answer-next", ("next", ClerkText.Time(next)));
        else if (appeal.Status == BanAppealStatus.Shortened)
            text += "\n" + Loc.GetString("clerk-appeal-answer-now");
        return text + "\n" + Loc.GetString("clerk-appeal-answer-closed");
    }

    /// <summary>
    /// As a quote, so that a reason with several lines does not look like lines of the bot.
    /// </summary>
    private string QuoteReason(string reason) => string.Join('\n', PostQuote(reason));

    /// <summary>
    /// Posts a text in a thread, but only the first time that it is called for it. The database remembers it, and if it could not, Discord
    /// recognises the same nonce for some minutes.
    /// </summary>
    /// <param name="open">Opens a closed thread first, because nobody can write in one that is locked too.</param>
    private async Task PostOnce(BanAppealInfo appeal, string what, ulong thread, string text, bool open = false)
    {
        var key = $"{PlainNumber(appeal.Id)}-{what}";
        if (await _db.GetDiscordMessageAsync(appeal.Guild, AnswerKind, key) != null)
            return;

        var post = new ClerkPost(ClerkText.Cut(text));
        var message = await _clerk.Outbox.Run(thread,
            async discord =>
            {
                if (open)
                    await discord.SetThread(thread, null, false);
                return await discord.Send(thread, post, $"appeal-{key}");
            });
        await _db.SaveDiscordMessageAsync(new DiscordMessageInfo(appeal.Guild, AnswerKind, key)
            {
                Channel = thread,
                Message = message,
                State = DiscordMessageState.Closed,
            },
            _clerk.Clock.GetUtcNow());
    }

    #endregion

    private static string PlainNumber(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A date for the logs, where Discord's own kind of dates does not show.
    /// </summary>
    private static string PlainEnd(DateTimeOffset? end)
    {
        return end is { } time ? time.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC" : string.Empty;
    }
}
