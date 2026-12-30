// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Lookup;

// What staff see of anybody: the record, all bans, linked accounts, and notes if they may read those in the game. Every page and every
// click asks for the rights anew. The staff log says who was looked up, never what came of it.
public sealed partial class ClerkLookupSystem
{
    private const string LookupCommand = "lookup";
    private const string LookupRoute = "lookup";
    private const string LookupBansRoute = "lookup-bans";
    private const string LookupNotesRoute = "lookup-notes";
    private const string MenuRoute = "staff-lookup";
    private const string PlayerOption = "player";
    private const string UserOption = "user";
    private const int MaxNameLength = 64;

    private void InitializeStaff()
    {
        var look = new ClerkRoute { Need = AdminFlags.Admin, StaffChannelOnly = true };
        var click = look with { Acknowledge = ClerkAck.Update };

        _clerk.AddCommand(new ClerkCommand(LookupCommand, Loc.GetString("clerk-command-lookup"))
            {
                Access = ClerkCommandAccess.Staff,
                Options =
                [
                    new ClerkOption(PlayerOption, Loc.GetString("clerk-option-player")) { Suggests = true, Max = MaxNameLength },
                    new ClerkOption(UserOption, Loc.GetString("clerk-option-user"), ClerkOptionKind.User),
                ],
            },
            Lookup,
            look);
        _clerk.AddSuggestions(LookupCommand, PlayerOption, (_, typed) => _clerk.Players.Suggest(typed));
        _clerk.AddButton(LookupRoute, LookupAgain, click);
        _clerk.AddButton(LookupBansRoute, LookupBans, click);
        _clerk.AddButton(LookupNotesRoute, LookupNotes, click with { Need = AdminFlags.Admin | AdminFlags.ViewNotes });

        _menu.AddPlayerButton(new ClerkPlayerButton(MenuRoute, look.Need, Loc.GetString("clerk-staff-lookup"), 110));
        _clerk.AddButton(MenuRoute, ClerkStaffMenu.ForPlayer(Lookup), ClerkStaffMenu.LookBelow(look.Need));
    }

    private async Task Lookup(ClerkCall call)
    {
        ClerkPlayer? player;
        if (call.Person(UserOption) is { } user)
        {
            var person = ClerkText.Person(user);
            _clerk.StaffLog.Before(call, Loc.GetString("clerk-lookup-log", ("who", person)), user);
            var link = await _db.GetMainDiscordLinkAsync(user);
            player = link == null ? null : await _clerk.Players.Find(link.Player.ToString());
            if (player == null)
            {
                await call.Answer(Loc.GetString("clerk-lookup-not-linked", ("discord", person)));
                return;
            }
        }
        else if (call.Text(PlayerOption) is { } name)
        {
            player = await _clerk.Players.Find(name);
            if (player == null)
            {
                await call.Answer(ClerkText.Cut(Loc.GetString("clerk-lookup-unknown", ("name", ClerkText.ToDiscord(name)))));
                return;
            }

            _clerk.StaffLog.Before(call, Loc.GetString("clerk-lookup-log", ("who", $"{player.Name} ({player.Account})")));
        }
        else
        {
            await call.Answer(Loc.GetString("clerk-lookup-whom"));
            return;
        }

        await call.Answer(await StaffRecord(player, call.Actor!));
    }

    /// <summary>
    /// From a page back to the first card.
    /// </summary>
    private async Task LookupAgain(ClerkCall call)
    {
        if (await FindClicked(call) is var (player, _))
            await call.Answer(await StaffRecord(player, call.Actor!));
    }

    /// <summary>
    /// The account and the page that a button names, "account:page". If there is no such account, the person has been told.
    /// </summary>
    private async Task<(ClerkPlayer Player, int Page)?> FindClicked(ClerkCall call)
    {
        var parts = call.Argument.Split(':', 2);
        if (Guid.TryParse(parts[0], out var account) && await _clerk.Players.Find(account.ToString()) is { } player)
            return (player, ReadPage(parts.Length == 2 ? parts[1] : string.Empty));

        await Tell(call, "clerk-unknown");
        return null;
    }

    private static string MakeId(string route, NetUserId account, int page = 0)
    {
        return ClerkId.Make(route, $"{account}:{page.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>
    /// Everything about an account on one card. Longer lists have pages of their own.
    /// </summary>
    private async Task<ClerkPost> StaffRecord(ClerkPlayer player, ClerkActor staff)
    {
        var fields = new List<ClerkField>();
        await AddPlaytime(fields, player.Account);
        if (await ReadStanding(player.Account) is { } standing)
        {
            AddPoints(fields, standing.Rules, standing.Points);
            AddJobs(fields, standing);
        }

        await AddLinks(fields, player.Account);

        var bans = await ReadBans(player.Account, onlyActive: false);
        var active = bans.Where(IsActive).ToList();
        var lines = Loc.GetString("clerk-lookup-bans-count", ("active", active.Count), ("all", bans.Count));
        if (active.Count > 0)
        {
            var shown = new List<string>();
            foreach (var ban in active.Take(ShownBans))
            {
                shown.Add(await DescribeBan(ban));
            }

            lines += "\n" + Shorten(shown, active.Count);
        }

        AddField(fields, "bans", lines);

        var buttons = new List<ClerkButton>();
        if (bans.Count > 0)
            buttons.Add(new ClerkButton(MakeId(LookupBansRoute, player.Account), Loc.GetString("clerk-lookup-bans", ("count", bans.Count))));

        // Whoever may not read notes does not hear whether there are any.
        if (staff.Has(AdminFlags.ViewNotes))
        {
            var notes = await ReadNotes(player.Account);
            buttons.Add(new ClerkButton(MakeId(LookupNotesRoute, player.Account), Loc.GetString("clerk-lookup-notes", ("count", notes.Count)))
            {
                Disabled = notes.Count == 0,
            });
        }

        var text = Loc.GetString("clerk-lookup-text",
            ("account", player.Account.ToString()),
            ("first", ClerkText.Time(player.FirstSeen, 'D')),
            ("last", ClerkText.Time(player.LastSeen)));
        return Card(text, player.Name, fields, buttons);
    }

    private async Task AddLinks(List<ClerkField> fields, NetUserId account)
    {
        if (await _db.GetDiscordLinkAsync(account) is not { } link)
        {
            AddField(fields, "links", Loc.GetString("clerk-lookup-links-none"));
            return;
        }

        var lines = new List<string> { ClerkText.Person(link.Discord) };
        lines.AddRange((await _db.GetDiscordLinksAsync(link.Discord))
            .OrderByDescending(l => l.IsMain)
            .Select(l => "- " + Loc.GetString("clerk-lookup-link", ("name", ClerkText.ToDiscord(l.PlayerName)), ("main", l.IsMain))));
        AddField(fields, "links", Fit(lines, MaxShortField));
    }

    #region Bans

    private async Task LookupBans(ClerkCall call)
    {
        if (await FindClicked(call) is not var (player, number))
            return;

        var bans = await ReadBans(player.Account, onlyActive: false);
        var page = new ClerkPage(number, bans.Count);
        var lines = new List<string>();
        foreach (var ban in page.Of(bans))
        {
            lines.Add(await DescribeBan(ban));
        }

        await call.Answer(MakePage(
            Loc.GetString("clerk-lookup-bans-title", ("name", ClerkText.ToDiscord(player.Name))),
            Loc.GetString("clerk-lookup-bans-none"),
            lines,
            page,
            other => MakeId(LookupBansRoute, player.Account, other),
            MakeId(LookupRoute, player.Account)));
    }

    /// <summary>
    /// One ban in the words for staff, with names, and also when it was lifted.
    /// </summary>
    private async Task<string> DescribeBan(BanDef ban)
    {
        var note = ban.Id is { } id ? await _db.GetBanAsNoteAsync(id) : null;
        var state = ban.Unban != null ? "lifted" : IsActive(ban) ? "active" : "over";
        return Loc.GetString("clerk-lookup-ban",
            ("ban", BanName(ban)),
            ("state", state),
            ("since", ClerkText.Time(ban.BanTime, 'D')),
            ("named", ban.BanningAdmin != null),
            ("by", StaffName(note?.CreatedBy, ban.BanningAdmin)),
            ("ends", ban.ExpirationTime != null),
            ("end", ban.ExpirationTime is { } end ? ClerkText.Time(end) : string.Empty),
            ("lifted", ban.Unban is { } unban ? ClerkText.Time(unban.UnbanTime, 'D') : string.Empty),
            ("lifter", ban.Unban?.UnbanningAdmin != null),
            ("liftedby", StaffName(note?.UnbanningAdmin, ban.Unban?.UnbanningAdmin)),
            ("hidden", note?.Deleted == true),
            ("reason", Typed(ban.Reason)));
    }

    /// <summary>
    /// The name of staff, or the number of an account that has never been here.
    /// </summary>
    private static string StaffName(PlayerRecord? record, NetUserId? account)
    {
        return ClerkText.ToDiscord(record?.LastSeenUserName ?? account?.ToString() ?? string.Empty);
    }

    #endregion

    #region Notes

    private async Task LookupNotes(ClerkCall call)
    {
        if (await FindClicked(call) is not var (player, number))
            return;

        var notes = await ReadNotes(player.Account);
        var page = new ClerkPage(number, notes.Count);
        await call.Answer(MakePage(
            Loc.GetString("clerk-lookup-notes-title", ("name", ClerkText.ToDiscord(player.Name))),
            Loc.GetString("clerk-lookup-notes-none"),
            page.Of(notes).Select(DescribeNote),
            page,
            other => MakeId(LookupNotesRoute, player.Account, other),
            MakeId(LookupRoute, player.Account)));
    }

    /// <summary>
    /// Notes, watchlist entries and messages, the newest first. Bans are on their own pages.
    /// </summary>
    private async Task<List<IAdminRemarksRecord>> ReadNotes(NetUserId account)
    {
        return (await _db.GetAllAdminRemarks(account))
            .Where(remark => remark is not BanNoteRecord)
            .OrderByDescending(remark => remark.CreatedAt)
            .ThenByDescending(remark => remark.Id)
            .ToList();
    }

    private string DescribeNote(IAdminRemarksRecord remark)
    {
        var number = ("number", (object) remark.Id.ToString(CultureInfo.InvariantCulture));
        var kind = remark switch
        {
            AdminNoteRecord note => Loc.GetString("clerk-lookup-note-note",
                number,
                ("severity", note.Severity.ToString().ToLowerInvariant()),
                ("secret", note.Secret)),
            AdminMessageRecord message => Loc.GetString("clerk-lookup-note-message", number, ("read", message.Dismissed)),
            _ => Loc.GetString("clerk-lookup-note-watchlist", number),
        };

        return Loc.GetString("clerk-lookup-note",
            ("kind", kind),
            ("since", ClerkText.Time(remark.CreatedAt, 'D')),
            ("named", remark.CreatedBy != null),
            ("by", StaffName(remark.CreatedBy, null)),
            ("ends", remark.ExpirationTime != null),
            ("end", remark.ExpirationTime is { } end ? ClerkText.Time(end) : string.Empty),
            ("text", Typed(remark.Message)));
    }

    #endregion
}
