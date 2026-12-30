// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.StaffMenu;

/// <summary>
/// What all pages of the staff menu have in common: their routes, the ids of their buttons, and long lists.
/// </summary>
/// <remarks>
/// <para>The bot remembers nothing about an open menu. Everything that a click needs stands in the id of its button, so a menu still works
/// after hours or a restart, and any number of staff can use it at the same time. An id comes back from Discord and must not be trusted, but
/// it can only say what somebody could also type into a slash command: every step is checked like one.</para>
/// <para>A page never says more than the slash commands do. It does not mark staff, since some of them hide, and it does not show in advance
/// who can't be kicked or banned because of their rank.</para>
/// </remarks>
public static class ClerkStaffMenu
{
    /// <summary>
    /// The right for something on the card of a player. One of them is enough to open the list of players.
    /// </summary>
    public const AdminFlags PlayerRights = AdminFlags.Admin | AdminFlags.Moderator | AdminFlags.Ban | AdminFlags.EditNotes;

    /// <summary>
    /// The rights for all pages. Whoever has none of them can't open the menu.
    /// </summary>
    public const AdminFlags AllRights = PlayerRights | AdminFlags.Round | AdminFlags.Server;

    /// <summary>
    /// The first page, and the command "/staff".
    /// </summary>
    public const string StartRoute = "staff-start";

    /// <summary>
    /// The card of a player.
    /// </summary>
    public const string PlayerRoute = "staff-player";

    /// <summary>
    /// The page with the list of players.
    /// </summary>
    public const string PlayersPage = "players";

    /// <summary>
    /// Discord shows up to 25 choices in a drop-down list.
    /// </summary>
    public const int MaxChoices = 25;

    private const int MaxLabel = 100;

    #region Routes

    /// <summary>
    /// A step that only shows something and takes the place of the page before.
    /// </summary>
    public static ClerkRoute Look(AdminFlags need) => new()
    {
        Need = need,
        StaffChannelOnly = true,
        MenuStep = true,
        Acknowledge = ClerkAck.Update,
        Back = BackToStart,
    };

    /// <summary>
    /// A form or button that ends in <see cref="ClerkActions.Ask"/>. It counts for the limit of the commands, not for that of the menu.
    /// </summary>
    public static ClerkRoute Act(AdminFlags need) => Look(need) with { StaffAction = true, MenuStep = false, LikeCommand = true };

    /// <summary>
    /// A button that ends in the handler of a slash command that only shows something. It opens as a message of its own, so the menu stays.
    /// </summary>
    public static ClerkRoute LookBelow(AdminFlags need) => new() { Need = need, StaffChannelOnly = true, LikeCommand = true };

    /// <summary>
    /// The same as <see cref="Look"/> for something about a player, with the account at the start of the argument, see <see cref="IdOf"/>.
    /// </summary>
    public static ClerkRoute LookAtPlayer(AdminFlags need) => Look(need) with { Back = BackToPlayer };

    /// <inheritdoc cref="LookAtPlayer"/>
    public static ClerkRoute ActOnPlayer(AdminFlags need) => Act(need) with { Back = BackToPlayer };

    #endregion

    #region Ids

    /// <summary>
    /// The route of the button that turns a menu to a page.
    /// </summary>
    public static string PageRoute(string page) => $"staff-{page}";

    /// <summary>
    /// The id of a button or list about a player.
    /// </summary>
    /// <param name="more">What else the click has to know. There is room for about 60 characters, together with the route.</param>
    public static string IdOf(string route, NetUserId account, string more = "")
    {
        // Without hyphens, because an id has only 100 characters.
        var number = account.UserId.ToString("N");
        return ClerkId.Make(route, more == string.Empty ? number : $"{number}:{more}");
    }

    /// <summary>
    /// Reads what <see cref="IdOf"/> has written.
    /// </summary>
    public static bool TryReadPlayer(ClerkCall call, [NotNullWhen(true)] out NetUserId? account, out string more)
    {
        var parts = call.Argument.Split(':', 2);
        more = parts.Length == 2 ? parts[1] : string.Empty;
        account = Guid.TryParse(parts[0], out var number) ? new NetUserId(number) : null;
        return account != null;
    }

    /// <summary>
    /// The number of a page from an id. A wrong one becomes the first or the last page later. What stands behind a colon only makes the id
    /// different from that of another button.
    /// </summary>
    public static int ReadPage(string text)
    {
        return int.TryParse(text.Split(':', 2)[0], NumberStyles.None, CultureInfo.InvariantCulture, out var page) ? page : 0;
    }

    /// <summary>
    /// Makes a handler of a slash command fit for the menu: the account in the id of the button is filled in as the option "player". The
    /// fields of a form have to be called like the other options.
    /// </summary>
    public static ClerkHandler ForPlayer(ClerkHandler command)
    {
        return call => TryReadPlayer(call, out var account, out _)
            ? command(call.Give(ClerkActions.PlayerOption, account.Value.ToString()))
            : call.Answer(Loc.GetString("clerk-unknown"));
    }

    #endregion

    #region Buttons and lists

    public static ClerkButton StartButton()
    {
        return new ClerkButton(ClerkId.Make(StartRoute), Loc.GetString("clerk-staff-back-start"));
    }

    private static IReadOnlyList<ClerkButton> BackToStart(ClerkCall call) => [StartButton()];

    /// <summary>
    /// Back to the card of the player whom the call is about, and to the first page.
    /// </summary>
    public static IReadOnlyList<ClerkButton> BackToPlayer(ClerkCall call)
    {
        return TryReadPlayer(call, out var account, out _)
            ? [new ClerkButton(IdOf(PlayerRoute, account.Value), Loc.GetString("clerk-staff-back-player")), StartButton()]
            : [StartButton()];
    }

    /// <summary>
    /// Makes names fit for a drop-down list, which shows them as they are, without formatting.
    /// </summary>
    /// <param name="value">What the bot gets back. It stands there if there is nothing to see in the name.</param>
    public static ClerkMenuOption Option(string name, string value, string? description = null)
    {
        var label = ClerkText.OneLine(name);
        return new ClerkMenuOption(
            ClerkText.Cut(string.IsNullOrWhiteSpace(label) ? value : label, MaxLabel),
            value,
            description == null ? null : ClerkText.Cut(ClerkText.OneLine(description), MaxLabel));
    }

    /// <summary>
    /// Says that a search may have found more. It uses the suggestions of the slash commands, which end where Discord's limit is.
    /// </summary>
    public static string WithMore(string text, int found)
    {
        return found < MaxChoices ? text : $"{text}\n{Loc.GetString("clerk-staff-list-more")}";
    }

    /// <summary>
    /// Adds a drop-down list to a post, and buttons to turn its pages if it is longer than Discord allows. They stand above the other
    /// buttons of the post. Without any options there is no list.
    /// </summary>
    /// <param name="id">The id of the list, for <see cref="ClerkSystem.AddMenu"/>. The choice is in <see cref="IClerkInteraction.Selected"/>.</param>
    /// <param name="page">The first one is 0. A number that is too big becomes the last page.</param>
    /// <param name="pageId">Makes the id of the button that shows another page.</param>
    public static ClerkPost WithList(
        ClerkPost post,
        string id,
        string placeholder,
        IReadOnlyList<ClerkMenuOption> options,
        int page,
        Func<int, string> pageId)
    {
        if (options.Count == 0)
            return post;

        var pages = (options.Count + MaxChoices - 1) / MaxChoices;
        page = Math.Clamp(page, 0, pages - 1);
        if (pages > 1)
        {
            placeholder = Loc.GetString("clerk-staff-list-page", ("list", placeholder), ("page", page + 1), ("pages", pages));
            var rest = post.Buttons.ToList();
            if (rest.Count > 0)
                rest[0] = rest[0] with { StartsRow = true };
            post = post with
            {
                Buttons =
                [
                    new ClerkButton(pageId(Math.Max(page - 1, 0)), Loc.GetString("clerk-staff-list-previous")) { Disabled = page == 0 },
                    new ClerkButton(pageId(page + 1), Loc.GetString("clerk-staff-list-next")) { Disabled = page == pages - 1 },
                    .. rest,
                ],
            };
        }

        return post with { Menus = [new ClerkMenu(id, placeholder, options.Skip(page * MaxChoices).Take(MaxChoices).ToList())] };
    }

    #endregion
}
