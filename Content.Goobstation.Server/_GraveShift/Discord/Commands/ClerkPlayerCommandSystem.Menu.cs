// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Content.Shared.Database;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

// The same actions from the card of a player in the staff menu. The fields of the forms are called like the options of the slash commands,
// so the handlers of the commands read them, and everything after that is the same.
//
// What was chosen on the way stands in the ids behind the account: the severity of a note, the number of a ban, or the length of a ban and
// the key of a role. A list never opens a form by itself: Discord does not send the same choice twice, so whoever closes the form would be stuck.
public sealed partial class ClerkPlayerCommandSystem
{
    private const string WarnRoute = "staff-warn";
    private const string NoteRoute = "staff-note";
    private const string NoteSeverityRoute = "staff-note-severity";
    private const string NoteTextRoute = "staff-note-text";
    private const string KickRoute = "staff-kick";
    private const string BanRoute = "staff-ban";
    private const string BanLengthRoute = "staff-ban-length";
    private const string BanReasonRoute = "staff-ban-reason";
    private const string BanOtherRoute = "staff-ban-other";
    private const string RoleBanRoute = "staff-roleban";
    private const string RoleBanPickRoute = "staff-roleban-pick";
    private const string RoleBanFindRoute = "staff-roleban-find";
    private const string UnbanRoute = "staff-unban";
    private const string UnbanPickRoute = "staff-unban-pick";
    private const string UnbanReasonRoute = "staff-unban-reason";

    private const string OtherLength = "other";
    private const int MaxTypedLength = 30;
    private const int DaysInMonth = 30;

    /// <summary>
    /// The lengths in the list: a number and its unit, as in the options of "/ban", or one of the two words.
    /// </summary>
    private static readonly string[] Lengths =
        ["1-hours", "1-days", "3-days", "1-weeks", "2-weeks", $"{DaysInMonth}-days", Permanent, OtherLength];

    private void InitializeMenu()
    {
        AddPlayerButton(WarnRoute, AdminFlags.EditNotes, "clerk-staff-warn", 10);
        AddMenuForm(WarnRoute,
            AdminFlags.EditNotes,
            "clerk-staff-warn-title",
            AskToWarn,
            LongField(TextOption, "clerk-staff-warn-text", "clerk-staff-warn-hint", MaxTextLength));

        AddPlayerButton(NoteRoute, AdminFlags.EditNotes, "clerk-staff-note", 20);
        _clerk.AddButton(NoteRoute, ShowNote, ClerkStaffMenu.LookAtPlayer(AdminFlags.EditNotes));
        _clerk.AddMenu(NoteSeverityRoute, ShowNote, ClerkStaffMenu.LookAtPlayer(AdminFlags.EditNotes));
        AddMenuForm(NoteTextRoute,
            AdminFlags.EditNotes,
            "clerk-staff-note-title",
            SendNote,
            LongField(TextOption, "clerk-staff-note-text", "clerk-staff-note-hint", MaxTextLength));

        AddPlayerButton(KickRoute, AdminFlags.Moderator, "clerk-staff-kick", 30, here: true);
        AddMenuForm(KickRoute, AdminFlags.Moderator, "clerk-staff-kick", AskToKick, ReasonField("clerk-staff-kick-reason-hint"));

        var look = ClerkStaffMenu.LookAtPlayer(AdminFlags.Ban);
        AddPlayerButton(BanRoute, AdminFlags.Ban, "clerk-staff-ban", 40, ClerkButtonStyle.Red);
        _clerk.AddButton(BanRoute, ShowBan, look);
        _clerk.AddMenu(BanLengthRoute, ShowBan, look);
        AddMenuForm(BanReasonRoute, AdminFlags.Ban, "clerk-staff-ban-title", SendBan, ReasonField("clerk-staff-ban-reason-hint"));
        AddMenuForm(BanOtherRoute,
            AdminFlags.Ban,
            "clerk-staff-ban-title",
            SendBan,
            new ClerkFormField(LengthOption, Loc.GetString("clerk-staff-ban-length"))
            {
                MaxLength = MaxTypedLength,
                Placeholder = Loc.GetString("clerk-staff-ban-length-hint"),
            },
            ReasonField("clerk-staff-ban-reason-hint"));

        AddPlayerButton(RoleBanRoute, AdminFlags.Ban, "clerk-staff-roleban", 50, ClerkButtonStyle.Red);
        _clerk.AddButton(RoleBanRoute, ShowRoles, look);
        _clerk.AddMenu(RoleBanPickRoute, ShowPickedRole, look);
        AddForm(RoleBanFindRoute,
            look,
            "clerk-staff-roleban-find",
            FindRoles,
            new ClerkFormField(RoleOption, Loc.GetString("clerk-staff-roleban-find-field"))
            {
                MaxLength = MaxRoleLength,
                Placeholder = Loc.GetString("clerk-staff-roleban-find-hint"),
            });

        AddPlayerButton(UnbanRoute, AdminFlags.Ban, "clerk-staff-unban", 100);
        _clerk.AddButton(UnbanRoute, ShowBans, look);
        _clerk.AddMenu(UnbanPickRoute, ShowBans, look);
        AddMenuForm(UnbanReasonRoute, AdminFlags.Ban, "clerk-staff-unban-title", SendUnban, ReasonField("clerk-staff-unban-reason-hint"));
    }

    #region Helpers

    private void AddPlayerButton(
        string route,
        AdminFlags need,
        string label,
        int order,
        ClerkButtonStyle style = ClerkButtonStyle.Grey,
        bool here = false)
    {
        _menu.AddPlayerButton(new ClerkPlayerButton(route, need, Loc.GetString(label), order) { Style = style, OnlyIfHere = here });
    }

    /// <summary>
    /// A form that ends in the handler of a slash command, and the button that opens it. The account stands at the start of the id.
    /// </summary>
    private void AddMenuForm(string route, AdminFlags need, string title, ClerkHandler command, params ClerkFormField[] fields)
    {
        AddForm(route, ClerkStaffMenu.ActOnPlayer(need), title, ClerkStaffMenu.ForPlayer(command), fields);
    }

    private void AddForm(string route, ClerkRoute checks, string title, ClerkHandler handler, params ClerkFormField[] fields)
    {
        // Discord wants the form at once, so the right is only checked when it comes back. Until then nothing has been shown or done.
        _clerk.AddButton(route, null, new ClerkRoute { Form = route });
        _clerk.AddForm(route, new ClerkForm(string.Empty, Loc.GetString(title), fields), handler, checks);
    }

    private ClerkFormField ReasonField(string hint) => LongField(ReasonOption, "clerk-staff-reason", hint, MaxReasonLength);

    private ClerkFormField LongField(string id, string label, string hint, int maxLength)
    {
        return new ClerkFormField(id, Loc.GetString(label))
        {
            Long = true,
            MaxLength = maxLength,
            Placeholder = Loc.GetString(hint),
        };
    }

    /// <summary>
    /// The player whom a page is about, and what else stands in the id. If there is none, the staff member is told and the result is null.
    /// </summary>
    private async Task<(ClerkPlayer Player, string More)?> FindShown(ClerkCall call)
    {
        if (ClerkStaffMenu.TryReadPlayer(call, out var account, out var more)
            && await _clerk.Players.Find(account.Value.ToString()) is { } player)
        {
            return (player, more);
        }

        await call.Answer(Loc.GetString("clerk-unknown"));
        return null;
    }

    /// <summary>
    /// What was chosen in the list that led here. Null if it was a button.
    /// </summary>
    private static string? Chosen(ClerkCall call) => call.Interaction.Selected.FirstOrDefault();

    /// <summary>
    /// The buttons of a page, with the way back in a row below them.
    /// </summary>
    private static List<ClerkButton> WithBack(ClerkCall call, params ClerkButton[] buttons)
    {
        var back = ClerkStaffMenu.BackToPlayer(call).ToList();
        back[0] = back[0] with { StartsRow = true };
        return [.. buttons, .. back];
    }

    #endregion

    #region Notes

    /// <summary>
    /// The severity first, then a button for each of the two kinds. Both open the form for the text.
    /// </summary>
    private async Task ShowNote(ClerkCall call)
    {
        if (await FindShown(call) is not var (player, _))
            return;

        var severities = Enum.GetValues<NoteSeverity>();
        NoteSeverity? chosen = Enum.TryParse<NoteSeverity>(Chosen(call), out var read) && severities.Contains(read) ? read : null;
        ClerkButton[] buttons = chosen is { } severity ? [WriteButton(severity, true), WriteButton(severity, false)] : [];
        await call.Answer(ClerkStaffMenu.WithList(
            new ClerkPost(Loc.GetString("clerk-staff-note-page", ("player", ClerkActions.About(player)), ("chosen", chosen != null)))
            {
                Buttons = WithBack(call, buttons),
            },
            ClerkStaffMenu.IdOf(NoteSeverityRoute, player.Account),
            Loc.GetString("clerk-staff-note-severity"),
            severities.Select(s => ClerkStaffMenu.Option(SeverityName(s), s.ToString()) with { Chosen = s == chosen }).ToList(),
            0,
            _ => string.Empty));
        return;

        ClerkButton WriteButton(NoteSeverity severity, bool secret)
        {
            return new ClerkButton(ClerkStaffMenu.IdOf(NoteTextRoute, player.Account, $"{severity}-{secret}"),
                Loc.GetString(secret ? "clerk-staff-note-secret" : "clerk-staff-note-open"),
                ClerkButtonStyle.Blue);
        }
    }

    private Task SendNote(ClerkCall call)
    {
        ClerkStaffMenu.TryReadPlayer(call, out _, out var more);
        var parts = more.Split('-');

        // The command would take its defaults here, and what somebody has not chosen must not be written.
        if (parts.Length != 2 || !Enum.GetNames<NoteSeverity>().Contains(parts[0]) || !bool.TryParse(parts[1], out _))
            return call.Answer(Loc.GetString("clerk-unknown"));

        return AskToNote(call.Give(SeverityOption, parts[0]).Give(SecretOption, parts[1]));
    }

    #endregion

    #region Bans

    /// <summary>
    /// The length of a ban from the server, or from the role of which the key stands in the id. Then a button opens the form.
    /// </summary>
    private async Task ShowBan(ClerkCall call)
    {
        if (await FindShown(call) is not var (player, key))
            return;

        BanRole? role = null;
        if (key != string.Empty && !TryFindKey(key, out role))
            await call.Answer(Loc.GetString("clerk-roleban-unknown-role"));
        else
            await ShowLengths(call, player, role, Lengths.FirstOrDefault(length => length == Chosen(call)));
    }

    private Task ShowLengths(ClerkCall call, ClerkPlayer player, BanRole? role, string? chosen = null)
    {
        var key = role == null ? string.Empty : KeyOf(role);
        var buttons = new List<ClerkButton>();
        if (chosen != null)
        {
            var other = chosen == OtherLength;
            buttons.Add(new ClerkButton(
                ClerkStaffMenu.IdOf(other ? BanOtherRoute : BanReasonRoute, player.Account, key == string.Empty ? chosen : $"{chosen}:{key}"),
                Loc.GetString(other ? "clerk-staff-ban-write-both" : "clerk-staff-write-reason"),
                ClerkButtonStyle.Blue));
        }

        if (role != null)
            buttons.Add(new ClerkButton(ClerkStaffMenu.IdOf(RoleBanRoute, player.Account), Loc.GetString("clerk-staff-roleban-another")));

        return call.Answer(ClerkStaffMenu.WithList(
            new ClerkPost(Loc.GetString("clerk-staff-ban-page",
                ("player", ClerkActions.About(player)),
                ("from", role == null ? Loc.GetString("clerk-ban-server") : ClerkText.ToDiscord(role.Label)),
                ("chosen", chosen != null)))
            {
                Buttons = WithBack(call, [.. buttons]),
            },
            ClerkStaffMenu.IdOf(BanLengthRoute, player.Account, key),
            Loc.GetString("clerk-staff-ban-length"),
            Lengths.Select(l => ClerkStaffMenu.Option(Loc.GetString($"clerk-staff-length-{l}"), l) with { Chosen = l == chosen }).ToList(),
            0,
            _ => string.Empty));
    }

    /// <summary>
    /// Fills in what was chosen, and hands the form to "/ban", or to "/roleban" if there is a role in the id.
    /// </summary>
    private async Task SendBan(ClerkCall call)
    {
        ClerkStaffMenu.TryReadPlayer(call, out _, out var more);
        var parts = more.Split(':', 2);
        string? length = parts[0];
        if (length == OtherLength)
        {
            var typed = ClerkText.OneLine(call.Text(LengthOption) ?? string.Empty);
            length = ReadTypedLength(typed);
            if (length == null)
            {
                await AskForLengthAgain(call, typed);
                return;
            }
        }

        // Whatever is no length is refused by the command.
        var words = length.Split('-', 2);
        call.Give(LengthOption, words.Length == 2 ? words[0] : null).Give(UnitOption, words[^1]);
        if (parts.Length == 1)
            await AskToBan(call);
        else if (TryFindKey(parts[1], out var role))
            await AskToRoleBan(call.Give(RoleOption, role.Value));
        else
            await call.Answer(Loc.GetString("clerk-roleban-unknown-role"));
    }

    /// <summary>
    /// The reason is shown again, because it may have been long, and the next form is empty.
    /// </summary>
    private Task AskForLengthAgain(ClerkCall call, string typed)
    {
        var again = new ClerkButton(ClerkId.Make(BanOtherRoute, call.Argument), Loc.GetString("clerk-typed-again"), ClerkButtonStyle.Blue);
        return call.Answer(new ClerkPost(ClerkText.Cut(Loc.GetString("clerk-staff-ban-length-unclear",
            ("typed", ClerkText.ToDiscord(typed)),
            ("reason", ClerkText.ToDiscord(ClerkText.OneLine(call.Text(ReasonOption) ?? string.Empty))))))
        {
            Buttons = [again, .. ClerkStaffMenu.BackToPlayer(call)],
        });
    }

    /// <summary>
    /// Reads "3 days", "2w" or "permanent". A month has 30 days. "m" alone could be minutes or months, so it is refused.
    /// </summary>
    /// <returns>The same as in <see cref="Lengths"/>, or null if it is no length.</returns>
    private static string? ReadTypedLength(string typed)
    {
        typed = typed.ToLowerInvariant();
        if (typed == Permanent)
            return typed;

        var match = TypedLength().Match(typed);
        if (!match.Success)
            return null;

        var number = int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture);
        string unit;
        switch (match.Groups["unit"].Value)
        {
            case "min" or "mins" or "minute" or "minutes":
                unit = "minutes";
                break;
            case "h" or "hour" or "hours":
                unit = "hours";
                break;
            case "d" or "day" or "days":
                unit = "days";
                break;
            case "w" or "week" or "weeks":
                unit = "weeks";
                break;
            case "month" or "months":
                unit = "days";
                number *= DaysInMonth;
                break;
            default:
                return null;
        }

        return number is >= 1 and <= MaxLength ? $"{Number(number)}-{unit}" : null;
    }

    // Six digits, so that no number is too big to be read.
    [GeneratedRegex("^(?<number>[0-9]{1,6}) *(?<unit>[a-z]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex TypedLength();

    #endregion

    #region Roles

    private async Task ShowRoles(ClerkCall call)
    {
        if (await FindShown(call) is var (player, page))
            await ShowRoles(call, player, null, ClerkStaffMenu.ReadPage(page));
    }

    /// <summary>
    /// There are more roles than anybody wants to turn pages for, so they can be found by a part of their name.
    /// </summary>
    private async Task FindRoles(ClerkCall call)
    {
        if (await FindShown(call) is not var (player, _))
            return;

        var typed = ClerkText.OneLine(call.Text(RoleOption) ?? string.Empty);
        var found = typed == string.Empty ? [] : SuggestRoles(typed);
        await ShowRoles(call, player, found, 0);
    }

    /// <param name="found">Only these roles, or null for all of them. If it is empty, the person is told and sees all.</param>
    private Task ShowRoles(ClerkCall call, ClerkPlayer player, IReadOnlyList<ClerkChoice>? found, int page)
    {
        var some = found is { Count: > 0 };
        var options = some
            ? found!.Select(r => ClerkStaffMenu.Option(r.Name, r.Value))
            : GetRoles().Select(r => ClerkStaffMenu.Option(r.Label, r.Value));
        var buttons = new List<ClerkButton>
        {
            new(ClerkStaffMenu.IdOf(RoleBanFindRoute, player.Account), Loc.GetString("clerk-staff-roleban-find"), ClerkButtonStyle.Blue),
        };
        if (some)
            buttons.Add(new ClerkButton(ClerkStaffMenu.IdOf(RoleBanRoute, player.Account), Loc.GetString("clerk-staff-roleban-all")));

        var text = Loc.GetString("clerk-staff-roleban-page",
            ("player", ClerkActions.About(player)),
            ("found", found == null ? "all" : some ? "some" : "none"));
        if (found != null)
            text = ClerkStaffMenu.WithMore(text, found.Count);
        return call.Answer(ClerkStaffMenu.WithList(
            new ClerkPost(text)
            {
                Buttons = WithBack(call, [.. buttons]),
            },
            ClerkStaffMenu.IdOf(RoleBanPickRoute, player.Account),
            Loc.GetString("clerk-staff-roleban-list"),
            options.ToList(),
            page,
            number => ClerkStaffMenu.IdOf(RoleBanRoute, player.Account, Number(number))));
    }

    private async Task ShowPickedRole(ClerkCall call)
    {
        if (await FindShown(call) is not var (player, _))
            return;

        if (GetRoles().Find(r => r.Value == Chosen(call)) is { } role)
            await ShowLengths(call, player, role);
        else
            await call.Answer(Loc.GetString("clerk-roleban-unknown-role"));
    }

    /// <summary>
    /// Stands for a role in an id, where there is no room for its name.
    /// </summary>
    private static string KeyOf(BanRole role) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(role.Value)), 0, 4);

    /// <summary>
    /// False also if two roles have the same key, which hardly ever happens. "/roleban" still knows them apart.
    /// </summary>
    private bool TryFindKey(string key, [NotNullWhen(true)] out BanRole? role)
    {
        var found = GetRoles().Where(r => KeyOf(r) == key).Take(2).ToList();
        role = found.Count == 1 ? found[0] : null;
        return role != null;
    }

    #endregion

    #region Lifting bans

    /// <summary>
    /// The active bans that name the player, read anew each time. A chosen one is marked, and a button opens the form.
    /// </summary>
    private async Task ShowBans(ClerkCall call)
    {
        if (await FindShown(call) is not var (player, more))
            return;

        var bans = await ReadActiveBans(player.Account);
        if (bans.Count == 0)
        {
            await call.Answer(Loc.GetString("clerk-staff-unban-none", ("player", ClerkActions.About(player))));
            return;
        }

        // Somebody else may have lifted it in the meantime.
        var chosen = Chosen(call);
        var place = bans.FindIndex(ban => ban.Value == chosen);
        ClerkButton[] buttons = place < 0
            ? []
            :
            [
                new ClerkButton(ClerkStaffMenu.IdOf(UnbanReasonRoute, player.Account, bans[place].Value),
                    Loc.GetString("clerk-staff-write-reason"),
                    ClerkButtonStyle.Blue),
            ];
        await call.Answer(ClerkStaffMenu.WithList(
            new ClerkPost(Loc.GetString("clerk-staff-unban-page",
                ("player", ClerkActions.About(player)),
                ("state", chosen == null ? "open" : place < 0 ? "gone" : "chosen")))
            {
                Buttons = WithBack(call, buttons),
            },
            ClerkStaffMenu.IdOf(UnbanPickRoute, player.Account),
            Loc.GetString("clerk-staff-unban-list"),
            bans.Select((ban, i) => ClerkStaffMenu.Option(ban.Name, ban.Value) with { Chosen = i == place }).ToList(),
            place < 0 ? ClerkStaffMenu.ReadPage(more) : place / ClerkStaffMenu.MaxChoices,
            number => ClerkStaffMenu.IdOf(UnbanRoute, player.Account, Number(number))));
    }

    private Task SendUnban(ClerkCall call)
    {
        ClerkStaffMenu.TryReadPlayer(call, out _, out var number);
        return AskToUnban(call.Give(BanOption, number));
    }

    #endregion
}
