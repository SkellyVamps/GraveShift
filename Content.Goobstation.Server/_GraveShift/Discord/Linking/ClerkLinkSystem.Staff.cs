// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Linking;

// What staff do: look at links and change them, remove somebody's data, and hear about bans of people who link anew.
public sealed partial class ClerkLinkSystem
{
    private const string MenuRoute = "staff-links";
    private const string UserOption = "user";
    private const string PlayerOption = "player";
    private const string ReasonOption = "reason";
    private const int MaxReasonLength = 300;

    private void InitializeStaff()
    {
        var look = new ClerkRoute { Need = AdminFlags.Ban, StaffChannelOnly = true };
        var change = look with { StaffAction = true };

        var user = new ClerkOption(UserOption, Loc.GetString("clerk-option-user"), ClerkOptionKind.User) { Required = true };
        var player = new ClerkOption(PlayerOption, Loc.GetString("clerk-option-player")) { Required = true, Suggests = true, Max = MaxNameLength };
        var reason = new ClerkOption(ReasonOption, Loc.GetString("clerk-option-reason")) { Required = true, Max = MaxReasonLength };

        Add("links show", Show, look, player with { Required = false }, user with { Required = false });
        Add("links add", AskToAdd, change, user, player, reason);
        Add("links main", AskForMain, change, user, player);
        Add("links remove", AskToRemove, change, player, reason);
        Add("links erase", AskToErase, change, user);

        _menu.AddPlayerButton(new ClerkPlayerButton(MenuRoute, look.Need, Loc.GetString("clerk-staff-links"), 120));
        _clerk.AddButton(MenuRoute, ClerkStaffMenu.ForPlayer(Show), ClerkStaffMenu.LookBelow(look.Need));
        return;

        void Add(string name, ClerkHandler handler, ClerkRoute route, params ClerkOption[] options)
        {
            _clerk.AddCommand(new ClerkCommand(name, Loc.GetString($"clerk-command-{name.Replace(' ', '-')}"))
                {
                    Access = ClerkCommandAccess.Staff,
                    Options = options,
                },
                handler,
                route);
            if (options.Any(o => o.Name == PlayerOption))
                _clerk.AddSuggestions(name, PlayerOption, (_, typed) => _clerk.Players.Suggest(typed));
        }
    }

    #region Looking

    private async Task Show(ClerkCall call)
    {
        var discord = call.Person(UserOption);
        ClerkPlayer? player = null;
        if (discord == null)
        {
            if (call.Text(PlayerOption) == null)
            {
                await call.Answer(Loc.GetString("clerk-links-show-whom"));
                return;
            }

            if (await FindPlayer(call) is not { } found)
                return;

            player = found;
            discord = (await _db.GetDiscordLinkAsync(found.Account))?.Discord;
        }

        if (player != null)
            _clerk.StaffLog.Before(call, Loc.GetString("clerk-links-log-show", ("who", player.Name)));
        else
            _clerk.StaffLog.Before(call, Loc.GetString("clerk-links-log-show", ("who", ClerkText.Person(discord!.Value))), discord.Value);

        var links = discord is { } person ? await _db.GetDiscordLinksAsync(person) : [];
        var history = discord is { } former ? await _db.GetDiscordLinkHistoryAsync(former) : [];
        if (player != null)
            history = history.Union(await _db.GetDiscordLinkHistoryAsync(player.Account)).ToList();

        var lines = new List<string>
        {
            discord is { } linked
                ? Loc.GetString("clerk-links-show-person", ("discord", ClerkText.Person(linked)), ("count", links.Count))
                : Loc.GetString("clerk-links-show-nobody", ("name", ClerkText.ToDiscord(player!.Name))),
        };

        foreach (var link in links)
        {
            lines.Add("- " + Loc.GetString("clerk-links-show-link",
                ("name", ClerkText.ToDiscord(link.PlayerName)),
                ("main", link.IsMain),
                ("date", Date(link.LinkedAt)),
                ("staff", link.LinkedBy != null),
                ("by", await NameOf(link.LinkedBy)),
                ("explained", link.Reason != null),
                ("reason", Reason(link.Reason)),
                ("rights", await DescribeRights(link))));
        }

        var ended = history.Where(l => l.UnlinkedAt != null).OrderByDescending(l => l.UnlinkedAt).ToList();
        if (ended.Count > 0)
            lines.Add(Loc.GetString("clerk-links-show-before"));
        foreach (var link in ended)
        {
            lines.Add("- " + Loc.GetString("clerk-links-show-ended",
                ("name", ClerkText.ToDiscord(link.PlayerName)),
                ("discord", ClerkText.Person(link.Discord)),
                ("date", Date(link.LinkedAt)),
                ("end", Date(link.EndIsKnown ? link.UnlinkedAt : null)),
                ("ended", !link.EndIsKnown ? "unknown" : link.UnlinkedBy == null ? "player" : "game"),
                ("by", link.EndIsKnown ? await NameOf(link.UnlinkedBy) : string.Empty),
                ("explained", link.UnlinkReason != null),
                ("reason", Reason(link.UnlinkReason))));
        }

        var pieces = ClerkText.Split(string.Join('\n', lines));
        await call.Answer(pieces[0]);
        foreach (var piece in pieces.Skip(1))
        {
            await call.Interaction.FollowUp(new ClerkPost(piece), true);
        }
    }

    /// <summary>
    /// Whether the link gives staff rights: "none" if there are none to give, "open" if they were not confirmed, else "given".
    /// </summary>
    private async Task<string> DescribeRights(DiscordLinkInfo link)
    {
        if (!link.IsMain || !await _clerk.Rights.IsStaff(link.Player))
            return "none";

        return link.RightsConfirmedAt == null ? "open" : "given";
    }

    /// <summary>
    /// The name of whoever did something in the game, or empty if the player did it from Discord.
    /// </summary>
    private async Task<string> NameOf(NetUserId? staff)
    {
        if (staff is not { } account)
            return string.Empty;

        var record = await _db.GetPlayerRecordByUserId(account);
        return ClerkText.ToDiscord(record?.LastSeenUserName ?? account.ToString());
    }

    private string Date(DateTimeOffset? date)
    {
        return date is { } time ? ClerkText.Time(time, 'D') : Loc.GetString("clerk-links-date-unknown");
    }

    private static string Reason(string? reason) => ClerkText.ToDiscord(reason ?? string.Empty);

    #endregion

    #region Changing links

    /// <summary>
    /// The typed reason on one line, or null if there is nothing to read in it.
    /// </summary>
    private static string? ReadReason(ClerkCall call)
    {
        return ClerkText.OneLine(call.Text(ReasonOption) ?? string.Empty) is { Length: > 0 } reason ? reason : null;
    }

    private async Task AskToAdd(ClerkCall call)
    {
        if (call.Person(UserOption) is not { } user || ReadReason(call) is not { } reason)
        {
            await call.Answer(Loc.GetString("clerk-links-incomplete"));
            return;
        }

        if (await FindPlayer(call) is not { } player)
            return;

        var links = await _db.GetDiscordLinksAsync(user);
        if (!await MayTouch(call, links.Select(l => l.Player).Append(player.Account)))
            return;

        if (await _clerk.Discord.GetMember(user) is { IsBot: true })
        {
            await call.Answer(Loc.GetString("clerk-links-bot"));
            return;
        }

        if (await _db.GetDiscordLinkAsync(player.Account) is { } old)
        {
            var status = old.Discord == user ? ChangeDiscordLinkStatus.NoChange : ChangeDiscordLinkStatus.AlreadyTaken;
            await call.Answer(Describe(status, player, user));
            return;
        }

        await Ask(call,
            Loc.GetString("clerk-links-add-card",
                ("name", ClerkText.ToDiscord(player.Name)),
                ("discord", ClerkText.Person(user)),
                ("first", links.Count == 0),
                ("main", ClerkText.ToDiscord(links.FirstOrDefault()?.PlayerName ?? string.Empty))),
            player,
            reason,
            click => Add(click, user, player, reason));
    }

    private async Task Add(ClerkCall call, ulong user, ClerkPlayer player, string reason)
    {
        var links = await _db.GetDiscordLinksAsync(user);
        if (!await MayTouch(call, links.Select(l => l.Player).Append(player.Account)))
            return;

        _clerk.StaffLog.Before(call, Loc.GetString("clerk-links-log-add",
            ("name", Account(player)),
            ("discord", ClerkText.Person(user)),
            ("reason", reason)), user);
        var status = await _db.AddDiscordLinkAsync(user, player.Account, call.Actor!.Account, reason, _clerk.Clock.GetUtcNow());
        if (status is ChangeDiscordLinkStatus.Done or ChangeDiscordLinkStatus.DoneAsMain)
        {
            await Try(() => PayCoins(player.Account));
            await AfterLink(user, player.Account, player.Name);
        }

        await Finish(call, status, player, user);
    }

    private async Task AskForMain(ClerkCall call)
    {
        if (call.Person(UserOption) is not { } user)
        {
            await call.Answer(Loc.GetString("clerk-links-incomplete"));
            return;
        }

        if (await FindPlayer(call) is not { } player)
            return;

        var links = await _db.GetDiscordLinksAsync(user);
        if (!await MayTouch(call, links.Select(l => l.Player).Append(player.Account)))
            return;

        if (links.Find(l => l.Player == player.Account) is not { IsMain: false })
        {
            var status = links.Any(l => l.Player == player.Account) ? ChangeDiscordLinkStatus.NoChange : ChangeDiscordLinkStatus.NotLinked;
            await call.Answer(Describe(status, player, user, main: true));
            return;
        }

        await Ask(call,
            Loc.GetString("clerk-links-main-card",
                ("name", ClerkText.ToDiscord(player.Name)),
                ("discord", ClerkText.Person(user)),
                ("old", ClerkText.ToDiscord(links.First(l => l.IsMain).PlayerName))),
            player,
            null,
            click => SetMain(click, user, player));
    }

    private async Task SetMain(ClerkCall call, ulong user, ClerkPlayer player)
    {
        var links = await _db.GetDiscordLinksAsync(user);
        var accounts = links.Select(l => l.Player).Append(player.Account).ToHashSet();
        if (!await MayTouch(call, accounts))
            return;

        _clerk.StaffLog.Before(call, Loc.GetString("clerk-links-log-main", ("name", Account(player)), ("discord", ClerkText.Person(user))), user);
        var status = await _db.SetMainDiscordLinkAsync(user, player.Account);
        if (status == ChangeDiscordLinkStatus.Done)
        {
            // Rights that were confirmed before do not count any more, for no account.
            foreach (var account in accounts)
            {
                _waiting.Remove(account);
                _asked.Remove(account);
            }

            await Try(async () =>
            {
                foreach (var account in accounts)
                {
                    if (!await _clerk.Rights.IsStaff(account))
                        continue;

                    TellStaff("clerk-staff-main", user, ("name", player.Name));
                    return;
                }
            });
            await RaiseLinksChanged(new ClerkLinkChange(user, ClerkLinkChangeKind.MainChanged, [player.Account]));
            await Try(() => PayCoins(player.Account));
            await Try(() => AskToConfirm(player.Account));
        }

        await Finish(call, status, player, user, main: true);
    }

    private async Task AskToRemove(ClerkCall call)
    {
        if (ReadReason(call) is not { } reason)
        {
            await call.Answer(Loc.GetString("clerk-links-incomplete"));
            return;
        }

        if (await FindPlayer(call) is not { } player || await FindLinkToRemove(call, player) is not { } link)
            return;

        if (link.IsMain && (await _db.GetDiscordLinksAsync(link.Discord)).Count > 1)
        {
            await call.Answer(Describe(ChangeDiscordLinkStatus.OtherLinksLeft, player, link.Discord));
            return;
        }

        await Ask(call,
            Loc.GetString("clerk-links-remove-card", ("name", ClerkText.ToDiscord(player.Name)), ("discord", ClerkText.Person(link.Discord))),
            player,
            reason,
            click => Remove(click, player, link.Discord, reason));
    }

    /// <summary>
    /// The link of an account, if this staff member may end it. Otherwise they have been told why not.
    /// </summary>
    private async Task<DiscordLinkInfo?> FindLinkToRemove(ClerkCall call, ClerkPlayer player)
    {
        var link = await _db.GetDiscordLinkAsync(player.Account);
        var others = link == null ? [] : await _db.GetDiscordLinksAsync(link.Discord);
        if (!await MayTouch(call, others.Select(l => l.Player).Append(player.Account)))
            return null;

        if (link == null)
            await call.Answer(Loc.GetString("clerk-links-not-linked", ("name", ClerkText.ToDiscord(player.Name))));
        return link;
    }

    private async Task Remove(ClerkCall call, ClerkPlayer player, ulong discord, string reason)
    {
        if (await FindLinkToRemove(call, player) is not { } link)
            return;

        // The card named another person.
        if (link.Discord != discord)
        {
            await call.Answer(Describe(ChangeDiscordLinkStatus.AlreadyTaken, player, discord));
            return;
        }

        _clerk.StaffLog.Before(call, Loc.GetString("clerk-links-log-remove",
            ("name", Account(player)),
            ("discord", ClerkText.Person(discord)),
            ("reason", reason)), discord);
        var status = await _db.RemoveDiscordLinkAsync(player.Account, call.Actor!.Account, reason, _clerk.Clock.GetUtcNow());
        if (status == ChangeDiscordLinkStatus.Done)
            await AfterUnlink(discord, [player.Account]);

        await Finish(call, status, player, discord, removed: true);
    }

    /// <summary>
    /// Shows who and what it is about, and waits for the second click.
    /// </summary>
    private Task Ask(ClerkCall call, string what, ClerkPlayer player, string? reason, ClerkHandler action)
    {
        var card = what + "\n" + Loc.GetString("clerk-links-card-account",
            ("account", player.Account.ToString()),
            ("first", ClerkText.Time(player.FirstSeen, 'D')),
            ("last", ClerkText.Time(player.LastSeen, 'D')));
        if (reason != null)
            card += "\n" + Loc.GetString("clerk-links-card-reason", ("reason", ClerkText.ToDiscord(reason)));

        return _clerk.Confirm.Ask(call, new ClerkConfirmation(new ClerkPost(ClerkText.Cut(card)), action));
    }

    private async Task Finish(ClerkCall call, ChangeDiscordLinkStatus status, ClerkPlayer player, ulong discord, bool main = false, bool removed = false)
    {
        _clerk.StaffLog.After(call, Loc.GetString("clerk-links-log-result", ("status", status)));
        await call.Answer(removed && status == ChangeDiscordLinkStatus.Done
            ? Loc.GetString("clerk-links-removed", ("name", ClerkText.ToDiscord(player.Name)), ("discord", ClerkText.Person(discord)))
            : Describe(status, player, discord, main));
    }

    /// <summary>
    /// What came of adding a link or, with <paramref name="main"/>, of changing the main account.
    /// </summary>
    private string Describe(ChangeDiscordLinkStatus status, ClerkPlayer player, ulong discord, bool main = false)
    {
        return Loc.GetString(status switch
            {
                ChangeDiscordLinkStatus.Done when main => "clerk-links-main-done",
                ChangeDiscordLinkStatus.Done => "clerk-links-added",
                ChangeDiscordLinkStatus.DoneAsMain => "clerk-links-added-main",
                ChangeDiscordLinkStatus.NoChange when main => "clerk-links-main-already",
                ChangeDiscordLinkStatus.NoChange => "clerk-links-already",
                ChangeDiscordLinkStatus.AlreadyTaken => "clerk-links-taken",
                ChangeDiscordLinkStatus.OtherLinksLeft => "clerk-links-others-left",
                ChangeDiscordLinkStatus.UnknownPlayer => "clerk-links-unknown",
                _ => "clerk-links-not-linked",
            },
            ("name", ClerkText.ToDiscord(player.Name)),
            ("discord", ClerkText.Person(discord)));
    }

    /// <summary>
    /// Name and number of an account, for the log.
    /// </summary>
    private static string Account(ClerkPlayer player) => $"{player.Name} ({player.Account})";

    private async Task<ClerkPlayer?> FindPlayer(ClerkCall call)
    {
        var typed = call.Text(PlayerOption) ?? string.Empty;
        var player = await _clerk.Players.Find(typed);
        if (player == null)
            await call.Answer(Loc.GetString("clerk-links-unknown", ("name", ClerkText.ToDiscord(typed))));
        return player;
    }

    /// <summary>
    /// Refuses to touch accounts of staff with rights that the clicker does not have.
    /// </summary>
    private async Task<bool> MayTouch(ClerkCall call, IEnumerable<NetUserId> accounts)
    {
        if (await _clerk.Rights.MayTouch(call.Actor!, accounts.ToHashSet()))
            return true;

        var text = Loc.GetString("clerk-links-no-touch");
        _clerk.StaffLog.Refused(call, text);
        await call.Answer(text);
        return false;
    }

    #endregion

    #region Removing data

    private async Task AskToErase(ClerkCall call)
    {
        if (call.Person(UserOption) is not { } user)
        {
            await call.Answer(Loc.GetString("clerk-links-incomplete"));
            return;
        }

        // Accounts that were linked once count too, since their history goes with it.
        var accounts = await GetAccountsOf(user);
        if (!await MayTouch(call, accounts.Keys))
            return;

        var card = Loc.GetString("clerk-links-erase-card",
            ("discord", ClerkText.Person(user)),
            ("count", accounts.Count),
            ("names", Names(accounts.Values)));

        // The public posts of their appeals go too.
        if ((await _db.GetBanAppealsOfAsync(user)).Count > 0)
            card += "\n" + Loc.GetString("clerk-appeal-erase");
        await _clerk.Confirm.Ask(call, new ClerkConfirmation(new ClerkPost(ClerkText.Cut(card)), click => Erase(click, user)) { Dangerous = true });
    }

    private async Task Erase(ClerkCall call, ulong user)
    {
        if (!await MayTouch(call, (await GetAccountsOf(user)).Keys))
            return;

        _clerk.StaffLog.Before(call, Loc.GetString("clerk-links-log-erase", ("discord", ClerkText.Person(user))), user);

        // A ban makes the rest wait, but not the public posts. Only this click counts for them, not the hourly look: a later appeal has its post.
        var posts = await _db.RemoveBanAppealPostsAsync(user);
        var status = await EraseNow(user);
        _clerk.StaffLog.After(call, Loc.GetString("clerk-links-log-result", ("status", status)));
        var answer = Loc.GetString(status switch
            {
                EraseDiscordStatus.Erased => "clerk-links-erased",
                EraseDiscordStatus.AfterBan => "clerk-links-erase-later",
                _ => "clerk-links-erase-nothing",
            },
            ("discord", ClerkText.Person(user)));
        if (posts && status == EraseDiscordStatus.AfterBan)
            answer += "\n" + Loc.GetString("clerk-appeal-erase-now");
        await call.Answer(answer);
    }

    private async Task<EraseDiscordStatus> EraseNow(ulong user)
    {
        var links = await _db.GetDiscordLinksAsync(user);
        var accounts = (await GetAccountsOf(user)).Keys;
        var status = await _db.EraseDiscordDataAsync(user, _clerk.Clock.GetUtcNow());
        if (status == EraseDiscordStatus.Erased)
            await AfterUnlink(user, links.Select(l => l.Player), accounts);
        return status;
    }

    /// <summary>
    /// Removes the data that had to wait for the end of a ban.
    /// </summary>
    private async Task EraseWaiting()
    {
        foreach (var user in await _db.GetWaitingDiscordErasuresAsync())
        {
            await Try(async () =>
            {
                if (await EraseNow(user) == EraseDiscordStatus.Erased)
                    _clerk.StaffLog.Notice(Loc.GetString("clerk-links-erased", ("discord", ClerkText.Person(user))), user);
            });
        }
    }

    /// <summary>
    /// Every account that is or was linked to a person, with its name.
    /// </summary>
    private async Task<Dictionary<NetUserId, string>> GetAccountsOf(ulong discord)
    {
        var accounts = new Dictionary<NetUserId, string>();
        foreach (var link in await _db.GetDiscordLinkHistoryAsync(discord))
        {
            accounts.TryAdd(link.Player, link.PlayerName);
        }

        return accounts;
    }

    #endregion

    /// <summary>
    /// After a new link: tells staff about active server bans on any account that this person ever had, or that anybody ever had who was
    /// linked to the same game account. The link itself works.
    /// </summary>
    private async Task WarnOfBans(ulong discord, NetUserId player, string name)
    {
        var people = (await _db.GetDiscordLinkHistoryAsync(player)).Select(l => l.Discord).Append(discord).ToHashSet();
        var accounts = new Dictionary<NetUserId, string> { [player] = name };
        foreach (var person in people)
        {
            foreach (var (account, accountName) in await GetAccountsOf(person))
            {
                accounts.TryAdd(account, accountName);
            }
        }

        // A ban can name several accounts.
        var told = new HashSet<int?>();
        foreach (var (account, accountName) in accounts)
        {
            foreach (var ban in await _db.GetBansAsync(null, account, null, null, includeUnbanned: false))
            {
                if (!told.Add(ban.Id))
                    continue;

                TellStaff("clerk-staff-banned",
                    discord,
                    ("name", name),
                    ("banned", accountName),
                    ("ban", (ban.Id ?? 0).ToString()),
                    ("end", ban.ExpirationTime is { } end
                        ? end.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC"
                        : Loc.GetString("clerk-staff-banned-forever")),
                    ("reason", ban.Reason));
            }
        }
    }
}
