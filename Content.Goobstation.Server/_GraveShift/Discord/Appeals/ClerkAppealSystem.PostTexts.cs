// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Appeals;

// What stands in the public post, on the card for staff and in their thread. All of it is plain text without frames, so the bot needs no
// further right for it. Whatever somebody typed is a quote, so that nobody can write lines that look like those of the bot.
public sealed partial class ClerkAppealSystem
{
    private const int MaxPostTitle = 100;
    private const int MaxPostName = 60;

    // Cut after cleaning, which can make a text twice as long.
    private const int MaxShownPublicReason = 1200;
    private const int MaxCardReason = 400;
    private const int MaxCardList = 250;
    private const int MaxDetailList = 700;
    private const int MaxDetailLine = 400;
    private const int MaxOldBans = 15;

    /// <summary>
    /// So long is one piece of a quote before the signs in front of its lines, which can almost double it.
    /// </summary>
    private const int MaxQuotePiece = 900;

    #region Shared

    /// <summary>
    /// The beginning of the title, by which the bot finds a post again.
    /// </summary>
    private string PostTitleStart(BanAppealInfo appeal)
    {
        return Loc.GetString("clerk-appeal-title", ("number", PostNumber(appeal.Id)), ("name", string.Empty)).TrimEnd();
    }

    /// <summary>
    /// The title of both threads. Discord shows it as it is, without formatting.
    /// </summary>
    private string PostTitle(BanAppealInfo appeal)
    {
        var name = ClerkText.Cut(ClerkText.OneLine(appeal.PlayerName), MaxPostName);
        return ClerkText.Cut(Loc.GetString("clerk-appeal-title", ("number", PostNumber(appeal.Id)), ("name", name)), MaxPostTitle);
    }

    private static string PostShown(string name) => ClerkText.ToDiscord(ClerkText.OneLine(name));

    /// <summary>
    /// How long a ban lasts, in the biggest unit that fits.
    /// </summary>
    private string PostLength(TimeSpan time)
    {
        var (unit, count) = time.TotalDays >= 2 ? ("days", time.TotalDays)
            : time.TotalHours >= 2 ? ("hours", time.TotalHours)
            : ("minutes", time.TotalMinutes);
        return Loc.GetString("clerk-appeal-length", ("unit", unit), ("count", (int) Math.Max(Math.Round(count), 1)));
    }

    /// <summary>
    /// When a ban began, and how long it is or was before it was shortened because of this appeal.
    /// </summary>
    private string PostBanTimes(BanAppealInfo appeal, BanDef ban)
    {
        var end = appeal.Status == BanAppealStatus.Shortened ? appeal.OldExpiration : ban.ExpirationTime;
        return Loc.GetString("clerk-appeal-ban-times",
            ("since", ClerkText.Time(ban.BanTime, 'D')),
            ("ends", end != null),
            ("length", end is { } known ? PostLength(known - ban.BanTime) : string.Empty),
            ("end", end is { } time ? ClerkText.Time(time) : string.Empty));
    }

    /// <summary>
    /// What somebody typed, as quotes that each fit into one message.
    /// </summary>
    private IEnumerable<string> PostQuote(string typed)
    {
        // Without empty lines, so that nobody can push the rest out of sight.
        var lines = ClerkText.ToDiscord(typed).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var pieces = ClerkText.Split(string.Join('\n', lines), MaxQuotePiece);
        if (pieces.Count == 0)
            pieces.Add(Loc.GetString("clerk-appeal-nothing"));
        return pieces.Select(piece => "> " + piece.TrimEnd('\n').Replace("\n", "\n> "));
    }

    /// <summary>
    /// A heading with a quote below it.
    /// </summary>
    private List<string> PostAnswer(string heading, string typed)
    {
        var blocks = PostQuote(typed).ToList();
        blocks[0] = Loc.GetString(heading) + "\n" + blocks[0];
        return blocks;
    }

    /// <summary>
    /// Puts blocks into as few messages as possible. None of them is torn apart.
    /// </summary>
    private static List<string> PostPack(IEnumerable<string> blocks)
    {
        var messages = new List<string>();
        foreach (var block in blocks)
        {
            if (messages.Count > 0 && messages[^1].Length + 1 + block.Length <= ClerkText.MaxLength)
                messages[^1] += "\n" + block;
            else
                messages.Add(ClerkText.Cut(block));
        }

        return messages;
    }

    #endregion

    #region In public

    /// <summary>
    /// The first message of the public post. It never says who banned, who decided or which other accounts there are.
    /// </summary>
    private string MakePublicText(BanAppealInfo appeal, BanDef ban)
    {
        var lines = new List<string>
        {
            Loc.GetString("clerk-appeal-post",
                ("number", PostNumber(appeal.Id)),
                ("name", PostShown(ClerkText.Cut(appeal.PlayerName, MaxPostName))),
                ("role", ban.Type == BanType.Role)),
            PostBanTimes(appeal, ban),
        };

        if (appeal.PublicReason is { } reason)
        {
            lines.Add(Loc.GetString("clerk-appeal-post-reason"));
            lines.Add("> " + PostTyped(reason, MaxShownPublicReason));
        }
        else
            lines.Add(Loc.GetString("clerk-appeal-post-no-reason"));

        lines.Add(string.Empty);
        lines.Add(Loc.GetString("clerk-appeal-post-note"));
        return ClerkText.Cut(string.Join('\n', lines));
    }

    /// <summary>
    /// The messages below it: the answers of the player, except the one about other accounts.
    /// </summary>
    private List<string> MakePublicAnswers(BanAppealInfo appeal)
    {
        return PostPack(
        [
            ..PostAnswer("clerk-appeal-wrote-happened", appeal.WhatHappened),
            ..PostAnswer("clerk-appeal-wrote-why", appeal.WhyLift),
            ..PostAnswer("clerk-appeal-wrote-changes", appeal.WhatChanges),
        ]);
    }

    #endregion

    #region For staff

    /// <summary>
    /// The message in the staff channel: the short version, the state and all buttons.
    /// </summary>
    private async Task<ClerkPost> MakeStaffCard(BanAppealInfo appeal)
    {
        var buttons = ReasonButtons(appeal).Concat(DecisionButtons(appeal)).ToList();
        var lines = new List<string>();
        if (appeal.ByConnection)
            lines.Add(Loc.GetString("clerk-appeal-card-connection"));

        lines.Add(Loc.GetString("clerk-appeal-card",
            ("number", PostNumber(appeal.Id)),
            ("name", PostShown(appeal.PlayerName)),
            ("account", appeal.Player.ToString()),
            ("known", appeal.Discord != null),
            ("discord", appeal.Discord is { } user ? ClerkText.Person(user) : string.Empty),
            ("time", ClerkText.Time(appeal.CreatedAt))));

        if (await _db.GetBanAsync(appeal.Ban) is { } ban)
        {
            lines.Add(await DescribeBanForStaff(ban, appeal, MaxCardList));
            lines.Add(Loc.GetString("clerk-appeal-card-reason", ("reason", PostTyped(ban.Reason, MaxCardReason))));

            // With a mere match it is always somebody else, which the first line says.
            if (!appeal.ByConnection && ban.UserIds.Length > 1)
            {
                var others = await PostNamesOf(ban.UserIds.Where(account => account != appeal.Player));
                lines.Add(Loc.GetString("clerk-appeal-card-others", ("names", ClerkText.Cut(others, MaxCardList))));
            }
        }

        lines.Add(DescribePostPlace(appeal));

        // Usually the thread hangs on this very message.
        if (appeal.StaffThread is { } thread && thread != appeal.StaffMessage)
            lines.Add(Loc.GetString("clerk-appeal-card-thread", ("thread", ClerkText.Channel(thread))));

        lines.Add(await DescribePostState(appeal));
        return new ClerkPost(ClerkText.Cut(string.Join('\n', lines))) { Buttons = buttons };
    }

    private async Task<string> DescribeBanForStaff(BanDef ban, BanAppealInfo? appeal, int maxRoles)
    {
        var end = appeal is { Status: BanAppealStatus.Shortened } ? appeal.OldExpiration : ban.ExpirationTime;
        var roles = ban.Roles is { } banned ? string.Join(", ", banned.Select(PostRoleName)) : string.Empty;
        return Loc.GetString("clerk-appeal-ban",
            ("role", ban.Type == BanType.Role),
            ("number", PostNumber(ban.Id ?? 0)),
            ("roles", ClerkText.Cut(PostShown(roles), maxRoles)),
            ("since", ClerkText.Time(ban.BanTime, 'D')),
            ("named", ban.BanningAdmin != null),
            ("by", ban.BanningAdmin is { } admin ? PostShown(await NameOf(admin)) : string.Empty),
            ("ends", end != null),
            ("length", end is { } known ? PostLength(known - ban.BanTime) : string.Empty),
            ("end", end is { } time ? ClerkText.Time(time) : string.Empty));
    }

    private string PostRoleName(BanRoleDef role)
    {
        return role.RoleType switch
        {
            BanManager.DbTypeJob when ProtoMan.TryIndex<JobPrototype>(role.RoleId, out var job) => job.LocalizedName,
            BanManager.DbTypeAntag when ProtoMan.TryIndex<AntagPrototype>(role.RoleId, out var antag) => Loc.GetString(antag.Name),
            _ => role.RoleId,
        };
    }

    /// <summary>
    /// What staff typed, on one line and ready for Discord.
    /// </summary>
    private string PostTyped(string text, int max)
    {
        return PostShown(text) is { Length: > 0 } shown ? ClerkText.Cut(shown, max) : Loc.GetString("clerk-appeal-nothing");
    }

    private async Task<string> PostNamesOf(IEnumerable<NetUserId> accounts)
    {
        var names = new List<string>();
        foreach (var account in accounts)
        {
            names.Add(PostShown(await NameOf(account)));
        }

        return string.Join(", ", names);
    }

    /// <summary>
    /// Where the public post is, or why there is none.
    /// </summary>
    private string DescribePostPlace(BanAppealInfo appeal)
    {
        if (appeal.ByConnection)
            return Loc.GetString("clerk-appeal-card-public-never");
        if (appeal.PostRemoved)
            return Loc.GetString("clerk-appeal-card-public-removed");
        if (appeal.ForumThread is { } thread)
        {
            return Loc.GetString("clerk-appeal-card-public",
                ("thread", ClerkText.Channel(thread)),
                ("reason", appeal.PublicReason != null));
        }

        return appeal.WaitForRound is { } round && !IsOver(round)
            ? Loc.GetString("clerk-appeal-card-public-round", ("round", PostNumber(round)))
            : Loc.GetString("clerk-appeal-card-public-soon");
    }

    /// <summary>
    /// What was decided, by whom, and whether another appeal is possible.
    /// </summary>
    private async Task<string> DescribePostState(BanAppealInfo appeal)
    {
        if (appeal.IsOpen)
            return Loc.GetString("clerk-appeal-card-open");
        if (appeal.Status == BanAppealStatus.Ended)
            return Loc.GetString("clerk-appeal-card-ended");

        var text = Loc.GetString("clerk-appeal-card-decided",
            ("status", appeal.Status.ToString()),
            ("by", appeal.DecidedBy is { } by ? PostShown(await NameOf(by)) : "?"),
            ("time", appeal.DecidedAt is { } decided ? ClerkText.Time(decided) : "?"),
            ("end", appeal.NewExpiration is { } end ? ClerkText.Time(end) : string.Empty),
            ("applied", appeal.AppliedAt != null),
            ("reason", PostTyped(appeal.DecisionReason ?? string.Empty, MaxCardReason)));
        if (appeal is { AllowedAt: { } allowed, AllowedBy: { } allower })
        {
            text += "\n" + Loc.GetString("clerk-appeal-card-allowed",
                ("by", PostShown(await NameOf(allower))),
                ("time", ClerkText.Time(allowed)),
                ("reason", PostTyped(appeal.AllowedReason ?? string.Empty, MaxCardList)));
        }
        else if (appeal.NeverAgain || appeal.RetryAt != null)
        {
            text += "\n" + Loc.GetString("clerk-appeal-card-next",
                ("never", appeal.NeverAgain),
                ("time", appeal.RetryAt is { } retry ? ClerkText.Time(retry) : string.Empty));
        }

        return text;
    }

    /// <summary>
    /// The messages in the thread for staff: all answers, other accounts, earlier bans and earlier appeals. They stay as they are.
    /// </summary>
    private async Task<List<string>> MakeStaffDetails(BanAppealInfo appeal)
    {
        var blocks = new List<string>();
        blocks.AddRange(PostAnswer("clerk-appeal-wrote-happened", appeal.WhatHappened));
        blocks.AddRange(PostAnswer("clerk-appeal-wrote-why", appeal.WhyLift));
        blocks.AddRange(PostAnswer("clerk-appeal-wrote-changes", appeal.WhatChanges));
        blocks.AddRange(PostAnswer("clerk-appeal-wrote-others", appeal.OtherAccounts));

        var ban = await _db.GetBanAsync(appeal.Ban);
        if (ban != null)
            blocks.AddRange(PostAnswer("clerk-appeal-details-reason", ban.Reason));

        await AddAccounts(blocks, appeal, ban);
        await AddOldBans(blocks, appeal);
        await AddOldAppeals(blocks, appeal);

        // Not everybody in this channel may read notes, so only how many there are.
        var notes = (await _db.GetAllAdminRemarks(appeal.Player)).Count(remark => remark is not BanNoteRecord);
        blocks.Add(Loc.GetString("clerk-appeal-details-notes", ("count", notes)));
        return PostPack(blocks);
    }

    /// <summary>
    /// Accounts that the ban names, that are or were linked to the same person, and people on Discord who had this account before.
    /// </summary>
    private async Task AddAccounts(List<string> blocks, BanAppealInfo appeal, BanDef? ban)
    {
        void Add(string kind, string names)
        {
            if (names != string.Empty)
                blocks.Add(Loc.GetString("clerk-appeal-details-accounts", ("kind", kind), ("names", ClerkText.Cut(names, MaxDetailList))));
        }

        if (ban != null)
            Add("ban", await PostNamesOf(ban.UserIds.Where(account => account != appeal.Player)));

        if (appeal.Discord is { } user)
        {
            var links = await _db.GetDiscordLinksAsync(user);
            var linked = links.Select(link => link.Player).ToHashSet();
            var before = (await _db.GetDiscordLinkHistoryAsync(user)).Where(link => !linked.Contains(link.Player)).DistinctBy(link => link.Player);
            if (links.Count == 0)
                blocks.Add(Loc.GetString("clerk-appeal-details-not-linked"));
            Add("linked", string.Join(", ", links.Select(link => PostShown(link.PlayerName))));
            Add("before", string.Join(", ", before.Select(link => PostShown(link.PlayerName))));
        }

        var people = (await _db.GetDiscordLinkHistoryAsync(appeal.Player)).Select(link => link.Discord).Where(person => person != appeal.Discord);
        Add("people", string.Join(", ", people.Distinct().Select(ClerkText.Person)));
    }

    /// <summary>
    /// All other bans that name the account or the computer on which it was used last, the newest first.
    /// </summary>
    private async Task AddOldBans(List<string> blocks, BanAppealInfo appeal)
    {
        ImmutableArray<byte>? old = null;
        ImmutableArray<ImmutableArray<byte>>? modern = null;
        if (await _clerk.Rights.GetComputer(appeal.Player) is { } computer)
        {
            // As at the door of the game, which has this setting only for the old kind of numbers.
            if (computer.Type == HwidType.Modern)
                modern = [computer.Hwid];
            else if (_cfg.GetCVar(CCVars.BanHardwareIds))
                old = computer.Hwid;
        }

        var bans = (await _db.GetBansAsync(null, appeal.Player, old, modern))
            .Concat(await _db.GetBansAsync(null, appeal.Player, old, modern, type: BanType.Role))
            .Where(ban => ban.Id != appeal.Ban)
            .DistinctBy(ban => ban.Id)
            .OrderByDescending(ban => ban.BanTime)
            .ToList();
        blocks.Add(Loc.GetString("clerk-appeal-details-bans", ("count", bans.Count)));
        foreach (var ban in bans.Take(MaxOldBans))
        {
            var line = Loc.GetString("clerk-appeal-details-ban",
                ("ban", await DescribeBanForStaff(ban, null, MaxCardList)),
                ("state", ban.Unban != null ? "lifted" : IsActive(ban) ? "active" : "over"),
                ("match", !ban.UserIds.Contains(appeal.Player)),
                ("names", ClerkText.Cut(await PostNamesOf(ban.UserIds), MaxCardList)),
                ("reason", PostTyped(ban.Reason, MaxCardReason)));
            blocks.Add("- " + line);
        }

        if (bans.Count > MaxOldBans)
            blocks.Add(Loc.GetString("clerk-appeal-details-more"));
    }

    private async Task AddOldAppeals(List<string> blocks, BanAppealInfo appeal)
    {
        var earlier = (await _db.GetBanAppealsAsync([appeal.Ban])).Where(other => other.Id < appeal.Id).ToList();
        if (earlier.Count == 0)
            return;

        blocks.Add(Loc.GetString("clerk-appeal-details-appeals"));
        foreach (var other in earlier.Take(MaxOldBans))
        {
            blocks.Add("- " + ClerkText.Cut(Loc.GetString("clerk-appeal-details-appeal",
                    ("number", PostNumber(other.Id)),
                    ("name", PostShown(other.PlayerName)),
                    ("time", ClerkText.Time(other.CreatedAt, 'D')),
                    ("status", TagOf(other.Status)),
                    ("reason", PostTyped(other.DecisionReason ?? string.Empty, MaxCardList))),
                MaxDetailLine));
        }
    }

    #endregion
}
