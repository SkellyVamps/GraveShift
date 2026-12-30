// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.Goobstation.Server._GraveShift.Roleplay;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

// The page "Round and server" of the staff menu. Its buttons end in the handlers of the slash commands, so the checks, the card, the limits
// and the staff log are the same.
public sealed partial class ClerkServerCommandSystem
{
    private const string ServerPage = "server";
    private const string OnlineRoute = "staff-online";
    private const string AnnounceRoute = "staff-announce";
    private const string StartRoundRoute = "staff-round-start";
    private const string EndRoundRoute = "staff-round-end";
    private const string RestartRoundRoute = "staff-round-restart";
    private const string ModesRoute = "staff-modes";
    private const string PickModeRoute = "staff-mode";
    private const string BunkerRoute = "staff-bunker";
    private const string LevelsRoute = "staff-levels";
    private const string PickLevelRoute = "staff-level";

    [Dependency] private ClerkStaffMenuSystem _menu = default!;

    private void InitializeMenu()
    {
        _menu.AddPage(ServerPage,
            AdminFlags.Admin | AdminFlags.Round | AdminFlags.Server,
            Loc.GetString("clerk-staff-server"),
            20,
            ShowServerPage);

        _clerk.AddButton(OnlineRoute, ShowOnline, ClerkStaffMenu.LookBelow(AdminFlags.Admin));

        // Discord wants the form at once, so the right is only checked when it comes back. Until then nothing has been shown or done.
        _clerk.AddButton(AnnounceRoute, null, new ClerkRoute { Form = AnnounceRoute });
        _clerk.AddForm(AnnounceRoute,
            new ClerkForm(string.Empty,
                Loc.GetString("clerk-staff-announce"),
                [
                    new ClerkFormField(TextOption, Loc.GetString("clerk-staff-announce-field"))
                    {
                        Long = true,
                        MaxLength = MaxAnnouncementLength,
                        Placeholder = Loc.GetString("clerk-staff-announce-hint"),
                    },
                ]),
            AskToAnnounce,
            Act(AdminFlags.Admin));

        _clerk.AddButton(StartRoundRoute, AskToStart, Act(AdminFlags.Round));
        _clerk.AddButton(EndRoundRoute, AskToEnd, Act(AdminFlags.Round));
        _clerk.AddButton(RestartRoundRoute, AskToRestart, Act(AdminFlags.Round));
        _clerk.AddButton(ModesRoute, ShowModes, Look(AdminFlags.Round));
        _clerk.AddMenu(PickModeRoute,
            call => AskForMode(call.Give(ModeOption, call.Interaction.Selected.FirstOrDefault())),
            Act(AdminFlags.Round));

        _clerk.AddButton(BunkerRoute, call => AskForBunker(call.Give(OnOption, call.Argument)), Act(AdminFlags.Server));
        _clerk.AddButton(LevelsRoute, ShowLevels, Look(AdminFlags.Server));
        _clerk.AddButton(PickLevelRoute, call => AskForLevel(call.Give(LevelOption, call.Argument)), Act(AdminFlags.Server));
        return;

        ClerkRoute Look(AdminFlags need) => ClerkStaffMenu.Look(need) with { Back = _ => BackToServerPage() };
        ClerkRoute Act(AdminFlags need) => ClerkStaffMenu.Act(need) with { Back = _ => BackToServerPage() };
    }

    private IReadOnlyList<ClerkButton> BackToServerPage()
    {
        return
        [
            new ClerkButton(ClerkId.Make(ClerkStaffMenu.PageRoute(ServerPage)), Loc.GetString("clerk-staff-back-server")),
            ClerkStaffMenu.StartButton(),
        ];
    }

    /// <summary>
    /// Says how the round stands, but never which game mode is played or set, because whoever reads it can be playing.
    /// </summary>
    private Task ShowServerPage(ClerkCall call)
    {
        var level = _ticker.RunLevel;
        var closed = _cfg.GetCVar(CCVars.PanicBunkerEnabled);
        var text = Loc.GetString("clerk-staff-server-text",
            ("level", level.ToString()),
            ("round", RoundNumber()),
            ("time", Duration(_ticker.RoundDuration())));
        var buttons = new List<ClerkButton>();
        if (call.Actor!.Has(AdminFlags.Admin))
        {
            AddRow(new ClerkButton(ClerkId.Make(OnlineRoute), Loc.GetString("clerk-staff-online")),
                new ClerkButton(ClerkId.Make(AnnounceRoute), Loc.GetString("clerk-staff-announce")));
        }

        if (call.Actor.Has(AdminFlags.Round))
        {
            AddRow(new ClerkButton(ClerkId.Make(StartRoundRoute), Loc.GetString("clerk-staff-round-start"), ClerkButtonStyle.Green)
                {
                    Disabled = level != GameRunLevel.PreRoundLobby,
                },
                new ClerkButton(ClerkId.Make(EndRoundRoute), Loc.GetString("clerk-staff-round-end"), ClerkButtonStyle.Red)
                {
                    Disabled = level != GameRunLevel.InRound,
                },
                new ClerkButton(ClerkId.Make(RestartRoundRoute), Loc.GetString("clerk-staff-round-restart"), ClerkButtonStyle.Red),
                new ClerkButton(ClerkId.Make(ModesRoute), Loc.GetString("clerk-staff-modes")));
        }

        if (call.Actor.Has(AdminFlags.Server))
        {
            text += "\n" + Loc.GetString("clerk-staff-server-settings", ("closed", closed), ("mode", LevelMode()));
            AddRow(new ClerkButton(ClerkId.Make(BunkerRoute, "true"), Loc.GetString("clerk-staff-bunker-close")) { Disabled = closed },
                new ClerkButton(ClerkId.Make(BunkerRoute, "false"), Loc.GetString("clerk-staff-bunker-open")) { Disabled = !closed },
                new ClerkButton(ClerkId.Make(LevelsRoute), Loc.GetString("clerk-staff-levels")));
        }

        // What can't be done now is grey, and that can change while the page is open.
        AddRow(new ClerkButton(ClerkId.Make(ClerkStaffMenu.PageRoute(ServerPage)), Loc.GetString("clerk-staff-server-again")),
            ClerkStaffMenu.StartButton());
        return call.Answer(new ClerkPost(text) { Buttons = buttons });

        void AddRow(params ClerkButton[] row)
        {
            buttons.Add(row[0] with { StartsRow = true });
            buttons.AddRange(row.Skip(1));
        }
    }

    /// <summary>
    /// All modes in the order of the suggestions. Nothing says which one is set.
    /// </summary>
    private Task ShowModes(ClerkCall call)
    {
        return call.Answer(ClerkStaffMenu.WithList(
            new ClerkPost(Loc.GetString("clerk-staff-modes-text")) { Buttons = BackToServerPage() },
            ClerkId.Make(PickModeRoute),
            Loc.GetString("clerk-staff-modes-list"),
            FindModes(string.Empty).Select(mode => ClerkStaffMenu.Option(mode.Name, mode.Value)).ToList(),
            ClerkStaffMenu.ReadPage(call.Argument),
            page => ClerkId.Make(ModesRoute, page.ToString())));
    }

    private Task ShowLevels(ClerkCall call)
    {
        var now = LevelMode();
        var levels = new[] { RoleplayLevelMode.Light, RoleplayLevelMode.Medium, RoleplayLevelMode.Schedule }
            .Select(mode => mode.ToString().ToLowerInvariant())
            .Select(mode => new ClerkButton(ClerkId.Make(PickLevelRoute, mode), Loc.GetString($"clerk-option-level-{mode}"))
            {
                Disabled = mode == now,
            });
        var back = BackToServerPage();
        return call.Answer(new ClerkPost(Loc.GetString("clerk-staff-levels-text", ("mode", now)))
        {
            Buttons = [.. levels, back[0] with { StartsRow = true }, .. back.Skip(1)],
        });
    }

    private string LevelMode() => _roleplay.ReadSettings().Mode.ToString().ToLowerInvariant();
}
