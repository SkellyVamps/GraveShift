// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Robust.Shared.Enums;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.StaffMenu;

/// <summary>
/// Something that staff can do with a player.
/// </summary>
/// <param name="Route">Its button gets the account as its argument, see <see cref="ClerkStaffMenu.IdOf"/>.</param>
/// <param name="Need">Whoever lacks it does not see the button. The route or its form has to ask for the same right.</param>
/// <param name="Order">Small numbers come first. From 100 on they stand in a row below.</param>
public sealed record ClerkPlayerButton(string Route, AdminFlags Need, string Label, int Order)
{
    public ClerkButtonStyle Style { get; init; } = ClerkButtonStyle.Grey;

    /// <summary>
    /// It can only be pressed while the player is on the server.
    /// </summary>
    public bool OnlyIfHere { get; init; }
}

// Choosing a player, from the list or by name, and the card with what can be done.
public sealed partial class ClerkStaffMenuSystem
{
    private const string PickRoute = "staff-pick";
    private const string NameRoute = "staff-name";
    private const int SecondRow = 100;
    private const int MaxNameLength = 64;

    private readonly List<ClerkPlayerButton> _playerButtons = new();

    /// <summary>
    /// Adds a button to the card of a player. Call it in Initialize, and register its route with <see cref="ClerkSystem"/>.
    /// </summary>
    public void AddPlayerButton(ClerkPlayerButton button)
    {
        if ((button.Need & ClerkStaffMenu.PlayerRights) == AdminFlags.None)
            throw new ArgumentException($"Not everybody who may use {button.Route} can open the card of a player.");

        _playerButtons.Add(button);
    }

    private void InitializePlayers()
    {
        var look = ClerkStaffMenu.Look(AdminFlags.None) with { NeedOne = ClerkStaffMenu.PlayerRights };
        AddPage(ClerkStaffMenu.PlayersPage,
            ClerkStaffMenu.PlayerRights,
            Loc.GetString("clerk-staff-players"),
            10,
            call => ShowPlayers(call));
        _clerk.AddMenu(PickRoute, ShowPicked, look);
        _clerk.AddButton(ClerkStaffMenu.PlayerRoute, ShowPlayer, look);
        _clerk.AddButton(NameRoute, null, new ClerkRoute { Form = NameRoute });
        _clerk.AddForm(NameRoute,
            new ClerkForm(string.Empty,
                Loc.GetString("clerk-staff-name"),
                [
                    new ClerkFormField(ClerkActions.PlayerOption, Loc.GetString("clerk-staff-name-field"))
                    {
                        MaxLength = MaxNameLength,
                        Placeholder = Loc.GetString("clerk-staff-name-hint"),
                    },
                ]),
            FindByName,
            look);
    }

    #region Choosing

    /// <summary>
    /// Everybody who is connected, also in the queue. As in "/online", hidden staff stand there like anybody else, and nobody is marked.
    /// </summary>
    /// <param name="notice">Stands above the list, finished for Discord.</param>
    private Task ShowPlayers(ClerkCall call, string? notice = null)
    {
        var options = _players.Sessions
            .Where(session => session.Status is SessionStatus.Connected or SessionStatus.InGame)
            .OrderBy(session => session.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(session => session.UserId.UserId)
            .Select(session => ClerkStaffMenu.Option(session.Name, session.UserId.ToString()))
            .ToList();
        var text = Loc.GetString("clerk-staff-players-text", ("count", options.Count));
        return Offer(call, notice == null ? text : $"{notice}\n{text}", options);
    }

    private Task Offer(ClerkCall call, string text, IReadOnlyList<ClerkMenuOption> players)
    {
        // The form has no page in its argument, and the first one is right then.
        var page = ClerkStaffMenu.ReadPage(call.Argument);
        var route = ClerkStaffMenu.PageRoute(ClerkStaffMenu.PlayersPage);
        return call.Answer(ClerkStaffMenu.WithList(
            new ClerkPost(ClerkText.Cut(text))
            {
                Buttons =
                [
                    new ClerkButton(ClerkId.Make(NameRoute), Loc.GetString("clerk-staff-name"), ClerkButtonStyle.Blue),
                    new ClerkButton(ClerkId.Make(route, $"{page}:again"), Loc.GetString("clerk-staff-players-again")),
                    ClerkStaffMenu.StartButton(),
                ],
            },
            ClerkId.Make(PickRoute, page.ToString()),
            Loc.GetString("clerk-staff-players-list"),
            players,
            page,
            number => ClerkId.Make(route, number.ToString())));
    }

    /// <summary>
    /// A name has to be exact, as in the slash commands. If it is not, those that come close and were here since the start of the server are
    /// offered, which are the suggestions of the slash commands.
    /// </summary>
    private async Task FindByName(ClerkCall call)
    {
        var typed = ClerkText.OneLine(call.Text(ClerkActions.PlayerOption) ?? string.Empty);
        if (typed == string.Empty)
        {
            await ShowPlayers(call, Loc.GetString("clerk-players-no-text"));
            return;
        }

        if (await _clerk.Players.Find(typed) is { } player)
        {
            await call.Answer(MakeCard(call, player));
            return;
        }

        var close = _clerk.Players.Suggest(typed);
        var name = ("name", (object) ClerkText.ToDiscord(typed));
        if (close.Count == 0)
            await ShowPlayers(call, Loc.GetString("clerk-action-unknown-player", name));
        else
            await Offer(call, ClerkStaffMenu.WithMore(Loc.GetString("clerk-staff-name-close", name), close.Count), close.Select(c => ClerkStaffMenu.Option(c.Name, c.Value)).ToList());
    }

    #endregion

    #region The card

    // The page of the list goes along in the ids, so that "Another player" leads back to it.
    private Task ShowPicked(ClerkCall call)
    {
        return ShowPlayer(call, call.Interaction.Selected.FirstOrDefault(), ClerkStaffMenu.ReadPage(call.Argument));
    }

    private Task ShowPlayer(ClerkCall call)
    {
        return ClerkStaffMenu.TryReadPlayer(call, out var account, out var page)
            ? ShowPlayer(call, account.Value.ToString(), ClerkStaffMenu.ReadPage(page))
            : call.Answer(Loc.GetString("clerk-unknown"));
    }

    private async Task ShowPlayer(ClerkCall call, string? number, int page)
    {
        // Only a number: a name in the id could mean somebody else by now.
        if (Guid.TryParse(number, out var account) && await _clerk.Players.Find(account.ToString()) is { } player)
            await call.Answer(MakeCard(call, player, page));
        else
            await call.Answer(Loc.GetString("clerk-unknown"));
    }

    private ClerkPost MakeCard(ClerkCall call, ClerkPlayer player, int page = 0)
    {
        var here = IsHere(player.Account);
        var shown = _playerButtons.Where(button => call.Actor!.Has(button.Need)).OrderBy(button => button.Order).ToList();
        var second = shown.FindIndex(button => button.Order >= SecondRow);
        var buttons = shown
            .Select((button, i) => new ClerkButton(ClerkStaffMenu.IdOf(button.Route, player.Account), button.Label, button.Style)
            {
                Disabled = button.OnlyIfHere && !here,
                StartsRow = i == second,
            })
            .ToList();

        // Somebody can come or go while the card is open.
        buttons.Add(new ClerkButton(ClerkStaffMenu.IdOf(ClerkStaffMenu.PlayerRoute, player.Account, page.ToString()), Loc.GetString("clerk-staff-player-again"))
        {
            StartsRow = true,
        });
        buttons.Add(new ClerkButton(ClerkId.Make(ClerkStaffMenu.PageRoute(ClerkStaffMenu.PlayersPage), page.ToString()), Loc.GetString("clerk-staff-player-other")));
        buttons.Add(ClerkStaffMenu.StartButton());
        return new ClerkPost(Loc.GetString("clerk-staff-player", ("player", ClerkActions.About(player)), ("here", here))) { Buttons = buttons };
    }

    private bool IsHere(NetUserId account)
    {
        return _players.TryGetSessionById(account, out var session) && session.Status != SessionStatus.Disconnected;
    }

    #endregion
}
