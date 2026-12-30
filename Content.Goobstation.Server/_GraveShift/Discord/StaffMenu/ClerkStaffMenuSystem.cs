// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Robust.Server.Player;

namespace Content.Goobstation.Server._GraveShift.Discord.StaffMenu;

/// <summary>
/// The staff menu: a message with buttons in each staff command channel, and "/staff". What a click opens can only be seen by whoever
/// clicked, and only has the buttons for which they have the right.
/// </summary>
/// <remarks>
/// The buttons do nothing by themselves. Each of them ends in the handler of the slash command that does the same, so checks, limits, the
/// second click and the staff log are those of the command. Whoever adds a page or a button registers its routes with
/// <see cref="ClerkSystem"/>, see <see cref="ClerkStaffMenu"/>.
/// </remarks>
public sealed partial class ClerkStaffMenuSystem : EntitySystem
{
    /// <summary>
    /// A page that has a button on the message in the channel and on the first page.
    /// </summary>
    private sealed record Page(string Name, AdminFlags NeedOne, string Label, int Order);

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly List<Page> _pages = new();

    public override void Initialize()
    {
        base.Initialize();

        var start = ClerkStaffMenu.Look(AdminFlags.None) with { NeedOne = ClerkStaffMenu.AllRights };
        _clerk.AddCommand(new ClerkCommand("staff", Loc.GetString("clerk-command-staff")) { Access = ClerkCommandAccess.Staff },
            ShowStart,
            new ClerkRoute { NeedOne = ClerkStaffMenu.AllRights, StaffChannelOnly = true });
        _clerk.AddButton(ClerkStaffMenu.StartRoute, ShowStart, start);
        _clerk.AddChannel(ClerkCVars.StaffCommandChannels,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages,
            Loc.GetString("clerk-feature-staff-menu"),
            several: true);
        _clerk.AddPanel("staff-menu", ClerkCVars.StaffCommandChannels, BuildPanel, several: true);

        InitializePlayers();
    }

    /// <summary>
    /// Adds a page. Call it in Initialize.
    /// </summary>
    /// <param name="name">Small letters. The page is shown by a button with the route <see cref="ClerkStaffMenu.PageRoute"/>.</param>
    /// <param name="needOne">Whoever has one of these rights can open it. The page itself leaves out what else the person may not do.</param>
    /// <param name="label">What stands on its button.</param>
    /// <param name="order">Small numbers come first.</param>
    /// <param name="show">Answers with the page. Its last button should be <see cref="ClerkStaffMenu.StartButton"/>.</param>
    public void AddPage(string name, AdminFlags needOne, string label, int order, ClerkHandler show)
    {
        if (needOne == AdminFlags.None || (needOne & ~ClerkStaffMenu.AllRights) != AdminFlags.None)
            throw new ArgumentException($"Not everybody who may open the page {name} can open the menu.");

        _pages.Add(new Page(name, needOne, label, order));

        // The message in the channel stays as it is for the others, and the page opens below it.
        var turn = ClerkStaffMenu.Look(AdminFlags.None) with { NeedOne = needOne };
        _clerk.AddButton(ClerkStaffMenu.PageRoute(name), show, turn);
        _clerk.AddButton(OpenRoute(name), show, turn with { Acknowledge = ClerkAck.Private });
    }

    private static string OpenRoute(string page) => $"staff-open-{page}";

    private IEnumerable<ClerkButton> PageButtons(Func<string, string> route, Func<Page, bool> shown)
    {
        return _pages
            .Where(shown)
            .OrderBy(page => page.Order)
            .Select(page => new ClerkButton(ClerkId.Make(route(page.Name)), page.Label, ClerkButtonStyle.Blue));
    }

    /// <summary>
    /// Everybody in the channel sees the same buttons here. Whoever lacks the right is told so at the click.
    /// </summary>
    private ClerkPost BuildPanel()
    {
        return new ClerkPost(Loc.GetString("clerk-staff-panel")) { Buttons = PageButtons(OpenRoute, _ => true).ToList() };
    }

    private Task ShowStart(ClerkCall call)
    {
        return call.Answer(new ClerkPost(Loc.GetString("clerk-staff-start"))
        {
            Buttons = PageButtons(ClerkStaffMenu.PageRoute, page => call.Actor!.HasOne(page.NeedOne)).ToList(),
        });
    }
}
