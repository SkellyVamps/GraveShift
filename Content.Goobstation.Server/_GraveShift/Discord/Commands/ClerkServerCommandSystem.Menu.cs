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
using Content.Shared.GameTicking.Prototypes;
using Robust.Shared.Prototypes;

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
    private const string ModeRoute = "staff-mode";
    private const string SetModeRoute = "staff-mode-set";
    private const string BunkerRoute = "staff-bunker";
    private const string LevelsRoute = "staff-levels";
    private const string PickLevelRoute = "staff-level";

    // The writers stay well below it. If a text is too long all the same, the facts below it are still there.
    private const int MaxAboutMode = 1300;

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

        // Reading about a mode does nothing yet. Its button leads to the card of "/round mode".
        _clerk.AddMenu(ModeRoute, ShowMode, Look(AdminFlags.Round) with { Back = _ => BackToModes() });
        _clerk.AddButton(SetModeRoute, call => AskForMode(call.Give(ModeOption, call.Argument)), Act(AdminFlags.Round));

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

    private IReadOnlyList<ClerkButton> BackToModes()
    {
        return [new ClerkButton(ClerkId.Make(ModesRoute), Loc.GetString("clerk-staff-modes-other")), .. BackToServerPage()];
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
    /// All modes in one message, those that are switched off at the end of their list. Nothing says which one is set.
    /// </summary>
    /// <remarks>
    /// There were pages once. A button of such a message has the number of a page as its argument, and simply shows everything.
    /// </remarks>
    private Task ShowModes(ClerkCall call)
    {
        var modes = FindModes(string.Empty)
            .Select(mode => ClerkStaffMenu.Option(mode.Name, mode.Value, ShortDescription(mode.Value)))
            .ToList();
        var lists = ClerkGameModes.MakeLists(ModeRoute, modes);
        var text = Loc.GetString("clerk-staff-modes-text");
        var missing = modes.Count - lists.Sum(list => list.Options.Count);
        if (missing > 0)
            text += "\n" + Loc.GetString("clerk-staff-modes-missing", ("count", missing));
        return call.Answer(new ClerkPost(text) { Menus = lists, Buttons = BackToServerPage() });
    }

    /// <summary>
    /// The line that players see about a mode when they vote. Not every mode has one.
    /// </summary>
    private string? ShortDescription(ProtoId<GamePresetPrototype> mode)
    {
        return Loc.TryGetString(ProtoMan.Index(mode).Description, out var text) ? text : null;
    }

    /// <summary>
    /// Everything about one mode. It must not say whether this mode is set or played.
    /// </summary>
    private Task ShowMode(ClerkCall call)
    {
        var chosen = call.Interaction.Selected.FirstOrDefault() ?? string.Empty;
        if (_ticker.FindGamePreset(chosen) is not { } mode)
            return call.Answer(Loc.GetString("clerk-mode-unknown", ("mode", ClerkText.ToDiscord(chosen))));

        var lines = new List<string> { Loc.GetString("clerk-staff-mode-title", ("mode", ClerkText.ToDiscord(ModeName(mode)))) };
        if (_ticker.IsPresetDisabled(mode))
            lines.Add(Loc.GetString("clerk-mode-disabled"));
        lines.Add(Loc.TryGetString($"clerk-mode-about-{mode.ID.ToLowerInvariant()}", out var about)
            ? ClerkText.Cut(about, MaxAboutMode)
            : Loc.GetString("clerk-staff-mode-no-text"));
        lines.Add(DescribePlayers(mode));

        var set = new ClerkButton(ClerkId.Make(SetModeRoute, mode.ID),
            Loc.GetString("clerk-staff-mode-set", ("which", CountsForThisLobby() ? "this" : "next")),
            ClerkButtonStyle.Green);
        return call.Answer(new ClerkPost(ClerkText.Cut(string.Join('\n', lines))) { Buttons = [set, .. BackToModes()] });
    }

    private string DescribePlayers(GamePresetPrototype mode)
    {
        var needed = PlayersNeeded(mode);
        var players = _queue.ActualPlayersCount;
        var fit = players < needed ? "few" : players > mode.MaxPlayers ? "many" : "good";
        return Loc.GetString("clerk-staff-mode-players",
            ("needed", needed),
            ("limited", mode.MaxPlayers != null),
            ("most", mode.MaxPlayers ?? 0),
            ("players", players),
            ("fit", fit));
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
