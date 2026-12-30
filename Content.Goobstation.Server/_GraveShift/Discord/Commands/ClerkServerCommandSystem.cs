// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common.JoinQueue;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Roleplay;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Afk;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Shared._GraveShift.Roleplay;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Prototypes;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

/// <summary>
/// "/online", "/round" and "/server", and the same on a page of the staff menu. Everything but "/online" goes through <see cref="ClerkActions.Ask"/>.
/// </summary>
public sealed partial class ClerkServerCommandSystem : EntitySystem
{
    private const string ModeOption = "mode";
    private const string TextOption = "text";
    private const string OnOption = "on";
    private const string LevelOption = "level";
    private const int MaxModeLength = 100;
    private const int MaxAnnouncementLength = 1000;

    // Discord allows 25 suggestions of 100 characters, and 4096 characters on a card. The rest of the card is for staff.
    private const int MaxChoices = 25;
    private const int MaxChoiceLength = 100;
    private const int MaxNames = 3000;
    private const int MaxCard = 4096;

    /// <summary>
    /// What players see in the place of a mode that was set from Discord.
    /// </summary>
    private static readonly ProtoId<GamePresetPrototype> Secret = "Secret";

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IJoinQueueManager _queue = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private RoleplayLevelSystem _roleplay = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    /// <summary>
    /// The round that was cleaned up last, and when, see <see cref="OnCleanup"/>.
    /// </summary>
    private (int Round, GameTick Tick)? _cleanedUp;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);

        // Only a look, so it has no second click.
        _clerk.AddCommand(new ClerkCommand("online", Loc.GetString("clerk-command-online")) { Access = ClerkCommandAccess.Staff },
            ShowOnline,
            new ClerkRoute { Need = AdminFlags.Admin, StaffChannelOnly = true });

        _clerk.Actions.AddCommand("round start", AdminFlags.Round, AskToStart);
        _clerk.Actions.AddCommand("round end", AdminFlags.Round, AskToEnd);
        _clerk.Actions.AddCommand("round restart", AdminFlags.Round, AskToRestart);
        _clerk.Actions.AddCommand("round mode",
            AdminFlags.Round,
            AskForMode,
            new ClerkOption(ModeOption, Loc.GetString("clerk-option-mode")) { Required = true, Suggests = true, Max = MaxModeLength });
        _clerk.AddSuggestions("round mode", ModeOption, (_, typed) => SuggestModes(typed));

        _clerk.Actions.AddCommand("server announce",
            AdminFlags.Admin,
            AskToAnnounce,
            new ClerkOption(TextOption, Loc.GetString("clerk-option-announcement")) { Required = true, Max = MaxAnnouncementLength });
        _clerk.Actions.AddCommand("server bunker",
            AdminFlags.Server,
            AskForBunker,
            new ClerkOption(OnOption, Loc.GetString("clerk-option-bunker"), ClerkOptionKind.YesNo) { Required = true });
        _clerk.Actions.AddCommand("server roleplay",
            AdminFlags.Server,
            AskForLevel,
            new ClerkOption(LevelOption, Loc.GetString("clerk-option-level"))
            {
                Required = true,
                Choices =
                [
                    Level(RoleplayLevelMode.Light),
                    Level(RoleplayLevelMode.Medium),
                    Level(RoleplayLevelMode.Schedule),
                ],
            });

        InitializeMenu();
        return;

        ClerkChoice Level(RoleplayLevelMode mode)
        {
            var name = mode.ToString().ToLowerInvariant();
            return new ClerkChoice(Loc.GetString($"clerk-option-level-{name}"), name);
        }
    }

    #region Who is online

    /// <summary>
    /// Names of game accounts, never characters, jobs or antagonists.
    /// </summary>
    /// <remarks>
    /// Hidden staff only show as staff for somebody with the right Stealth. For others they stand among the players, because the game tells
    /// them the same: that this person has stepped down. If they were missing here, anybody could tell from the number of players that
    /// somebody is hiding. Whoever has really stepped down stands there too.
    /// </remarks>
    public Task ShowOnline(ClerkCall call)
    {
        var seesHidden = call.Actor!.Has(AdminFlags.Stealth);
        var staff = new List<string>();
        var players = new List<string>();
        var waiting = 0;
        foreach (var session in _players.Sessions.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            // Whoever stands in the queue is connected too.
            if (session.Status is SessionStatus.Connecting or SessionStatus.Connected)
                waiting++;
            if (session.Status != SessionStatus.InGame)
                continue;

            var name = ClerkText.ToDiscord(session.Name);
            if (_admins.GetAdminData(session) is not { } admin || admin.Stealth && !seesHidden)
            {
                players.Add(name);
                continue;
            }

            staff.Add(Loc.GetString("clerk-online-staff-line",
                ("name", name),
                ("titled", string.IsNullOrWhiteSpace(admin.Title) ? "false" : "true"),
                ("title", ClerkText.ToDiscord(ClerkText.OneLine(admin.Title ?? string.Empty))),
                ("hidden", admin.Stealth ? "true" : "false"),
                ("away", _afk.IsAfk(session) ? "true" : "false")));
        }

        var none = Loc.GetString("clerk-online-none");
        var text = string.Join('\n',
            Loc.GetString("clerk-online-staff", ("count", staff.Count)),
            staff.Count == 0 ? none : string.Join('\n', staff),
            Loc.GetString("clerk-online-players", ("count", players.Count)),
            players.Count == 0 ? none : JoinNames(players));
        return call.Answer(new ClerkPost
        {
            Embeds =
            [
                new ClerkEmbed
                {
                    Title = Loc.GetString("clerk-online-title", ("count", staff.Count + players.Count)),
                    Text = ClerkText.Cut(text, MaxCard),
                    Footer = waiting == 0 ? null : Loc.GetString("clerk-online-waiting", ("count", waiting)),
                },
            ],
        });
    }

    private string JoinNames(List<string> names)
    {
        var length = 0;
        var shown = names.TakeWhile(name => (length += name.Length + 2) <= MaxNames).ToList();
        var text = string.Join(", ", shown);
        return shown.Count == names.Count
            ? text
            : Loc.GetString("clerk-online-more", ("names", text), ("count", names.Count - shown.Count));
    }

    #endregion

    #region The round

    /// <summary>
    /// While the game gives a new lobby its number, it still has the number of the round before, and lets others work in between. A click
    /// for the round before must not count then.
    /// </summary>
    /// <remarks>
    /// All of that is within one tick. If the database gives no number, the lobby keeps the old one, and staff must be able to go on with it.
    /// </remarks>
    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        _cleanedUp = (_ticker.RoundId, _timing.CurTick);
    }

    private bool IsLobbyBeingMade() => _cleanedUp is var (round, tick) && round == _ticker.RoundId && tick == _timing.CurTick;

    /// <summary>
    /// An action that only counts in the present round.
    /// </summary>
    private ClerkAction ForThisRound(string card, string log, Func<string?> ready, Func<ClerkCall, ClerkOutcome> act)
    {
        return new ClerkAction(card, log, Act)
        {
            Round = _ticker.RoundId,
            Ready = () => IsLobbyBeingMade() ? Loc.GetString("clerk-confirm-round") : ready(),
        };

        Task<ClerkOutcome> Act(ClerkCall call)
        {
            try
            {
                return Task.FromResult(act(call));
            }
            finally
            {
                // The lobby is made, or it failed. An empty server is paused, so there the tick would stay the same.
                _cleanedUp = null;
            }
        }
    }

    /// <summary>
    /// Only in the lobby.
    /// </summary>
    public Task AskToStart(ClerkCall call)
    {
        var round = RoundNumber();
        return _clerk.Actions.Ask(call,
            ForThisRound(Loc.GetString("clerk-roundstart-card",
                    ("round", round),
                    ("ready", _ticker.ReadyPlayerCount()),
                    ("players", _queue.ActualPlayersCount)),
                Loc.GetString("clerk-roundstart-log", ("round", round)),
                () => _ticker.RunLevel == GameRunLevel.PreRoundLobby ? null : Loc.GetString("clerk-roundstart-no-lobby"),
                _ =>
                {
                    // It gives no sign if it fails, but opens a new lobby then.
                    _ticker.StartRound();
                    return _ticker.RunLevel == GameRunLevel.InRound
                        ? new ClerkOutcome(Loc.GetString("clerk-roundstart-done", ("round", RoundNumber())))
                        : new ClerkOutcome(Loc.GetString("clerk-roundstart-failed"), false);
                }));
    }

    /// <summary>
    /// Only during a round. It counts as <see cref="DiscordActionKind.Restart"/>.
    /// </summary>
    public Task AskToEnd(ClerkCall call)
    {
        var round = RoundNumber();
        return _clerk.Actions.Ask(call,
            ForThisRound(Loc.GetString("clerk-roundend-card",
                    ("empty", IsStandingStill()),
                    ("round", round),
                    ("time", Duration(_ticker.RoundDuration())),
                    ("players", _queue.ActualPlayersCount)),
                Loc.GetString("clerk-roundend-log", ("round", round)),
                () => _ticker.RunLevel == GameRunLevel.InRound ? null : Loc.GetString("clerk-roundend-no-round"),
                _ =>
                {
                    // Not the one of the ticker, which never opens the next lobby.
                    _roundEnd.EndRound();
                    return _ticker.RunLevel == GameRunLevel.PostRound
                        ? new ClerkOutcome(Loc.GetString("clerk-roundend-done", ("empty", IsStandingStill()), ("round", round)))
                        : new ClerkOutcome(Loc.GetString("clerk-roundend-failed"), false);
                }) with
            {
                Counts = DiscordActionKind.Restart,
                Dangerous = true,
            });
    }

    /// <summary>
    /// An empty server is paused, so no lobby opens by itself then.
    /// </summary>
    private bool IsStandingStill() => _timing.Paused && _queue.ActualPlayersCount == 0;

    /// <summary>
    /// At any time. The card says that there are no closing scores.
    /// </summary>
    public Task AskToRestart(ClerkCall call)
    {
        var round = RoundNumber();
        return _clerk.Actions.Ask(call,
            ForThisRound(Loc.GetString("clerk-roundrestart-card",
                    ("level", _ticker.RunLevel.ToString()),
                    ("round", round),
                    ("players", _queue.ActualPlayersCount)),
                Loc.GetString("clerk-roundrestart-log", ("round", round)),
                () => null,
                _ =>
                {
                    _ticker.RestartRound();

                    // No new number: an update was waiting, and the whole server restarts.
                    return RoundNumber() == round
                        ? new ClerkOutcome(Loc.GetString("clerk-roundrestart-server"))
                        : new ClerkOutcome(Loc.GetString("clerk-roundrestart-done", ("round", RoundNumber())));
                }) with
            {
                Counts = DiscordActionKind.Restart,
                Dangerous = true,
            });
    }

    /// <summary>
    /// As text, because a number would get a comma.
    /// </summary>
    private string RoundNumber() => _ticker.RoundId.ToString();

    private string Duration(TimeSpan time)
    {
        return Loc.GetString("clerk-round-time", ("hours", (int) time.TotalHours), ("minutes", time.Minutes));
    }

    #endregion

    #region The game mode

    /// <summary>
    /// For one round, after which the usual mode comes back. Every mode can be set, as with "setgamepreset" in the game, and the card warns
    /// about those that are switched off or don't fit.
    /// </summary>
    /// <remarks>
    /// Nobody is told which mode it is before the round is over, since other staff can be playing: only who asks sees it on Discord, and
    /// for the players the secret mode stands in for it. The staff log says that one was set, and the admin log of the game names it.
    /// </remarks>
    public Task AskForMode(ClerkCall call)
    {
        var typed = call.Text(ModeOption) ?? string.Empty;
        if (_ticker.FindGamePreset(typed) is not { } mode)
            return call.Answer(Loc.GetString("clerk-mode-unknown", ("mode", ClerkText.ToDiscord(typed))));

        var name = ClerkText.ToDiscord(ModeName(mode));
        var here = CountsForThisLobby();
        var which = here ? "this" : "next";
        var card = string.Join('\n',
            DescribeProblems(mode).Prepend(Loc.GetString("clerk-mode-card", ("which", which), ("mode", name))));
        return _clerk.Actions.Ask(call,
            ForThisRound(card,
                Loc.GetString("clerk-mode-log", ("which", which)),
                () => CountsForThisLobby() == here ? null : Loc.GetString("clerk-mode-late"),
                staff =>
                {
                    _ticker.SetGamePreset(mode, false, ProtoMan.Index(Secret), 1);

                    var who = staff.Actor!.Name;
                    var account = staff.Actor.Account.ToString();
                    _adminLog.Add(LogType.AdminCommands,
                        LogImpact.Medium,
                        $"Discord bot: {who} (account {account}) set the game mode of {which} round to {mode.ID}, hidden from players");
                    return new ClerkOutcome(Loc.GetString("clerk-mode-done", ("which", which), ("mode", name)),
                        Log: Loc.GetString("clerk-mode-done-log"));
                }));
    }

    /// <summary>
    /// What speaks against a mode at this moment. None of it stops the staff member.
    /// </summary>
    private IEnumerable<string> DescribeProblems(GamePresetPrototype mode)
    {
        if (_ticker.IsPresetDisabled(mode))
            yield return Loc.GetString("clerk-mode-disabled");

        var needed = PlayersNeeded(mode);
        var players = _queue.ActualPlayersCount;
        if (players < needed)
            yield return Loc.GetString("clerk-mode-few", ("needed", needed), ("players", players));
        if (players > mode.MaxPlayers)
            yield return Loc.GetString("clerk-mode-many", ("most", mode.MaxPlayers.Value), ("players", players));
    }

    /// <summary>
    /// The rules decide at the start whether enough players are ready. The numbers of the mode itself only count for votes.
    /// </summary>
    private int PlayersNeeded(GamePresetPrototype mode)
    {
        var needed = mode.MinPlayers ?? 0;
        foreach (var id in mode.Rules)
        {
            if (ProtoMan.TryIndex(id, out var rule)
                && rule.TryComp<GameRuleComponent>(out var comp, Factory)
                && comp.CancelPresetOnTooFewPlayers)
                needed = Math.Max(needed, comp.MinPlayers);
        }

        return needed;
    }

    /// <summary>
    /// The modes that <see cref="AskForMode"/> takes, which are all of them. Those that are switched off stand at the end.
    /// </summary>
    public IReadOnlyList<ClerkChoice> SuggestModes(string typed) => FindModes(typed).Take(MaxChoices).ToList();

    /// <summary>
    /// The same without the limit of Discord.
    /// </summary>
    private IEnumerable<ClerkChoice> FindModes(string typed)
    {
        // Titles that begin like that come first.
        return ProtoMan.EnumeratePrototypes<GamePresetPrototype>()
            .Select(mode => (mode.ID, mode.Alias, Name: ModeName(mode), Disabled: _ticker.IsPresetDisabled(mode)))
            .Where(mode => mode.Alias.Append(mode.Name).Any(text => text.Contains(typed, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(mode => mode.Disabled)
            .ThenByDescending(mode => mode.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            .ThenBy(mode => mode.Name, StringComparer.OrdinalIgnoreCase)
            .Select(mode => new ClerkChoice(ClerkText.Cut(
                    mode.Disabled ? Loc.GetString("clerk-mode-choice-disabled", ("mode", mode.Name)) : mode.Name,
                    MaxChoiceLength),
                mode.ID));
    }

    /// <summary>
    /// Several modes share a title, so the id stands behind it.
    /// </summary>
    private string ModeName(GamePresetPrototype mode)
    {
        var title = Loc.TryGetString(mode.ModeTitle, out var known) ? known : mode.ModeTitle;
        return $"{title} ({mode.ID})";
    }

    /// <summary>
    /// Whether a mode that is set now is that of the round of this lobby. Some seconds before the start the game has already taken the mode
    /// for it, and from then on a change is for the round after it.
    /// </summary>
    private bool CountsForThisLobby() => _ticker.RunLevel == GameRunLevel.PreRoundLobby && _ticker.CurrentPreset == null;

    #endregion

    #region The server

    public Task AskToAnnounce(ClerkCall call)
    {
        // The chat escapes the text itself. The card shows it as the players will read it.
        var text = ClerkText.ToGame(call.Text(TextOption) ?? string.Empty,
            new Dictionary<ulong, string>(),
            _cfg.GetCVar(CCVars.ChatMaxMessageLength));
        if (text == string.Empty)
            return call.Answer(Loc.GetString("clerk-announce-empty"));

        return _clerk.Actions.Ask(call,
            new ClerkAction(Loc.GetString("clerk-announce-card", ("text", ClerkText.ToDiscord(text))),
                Loc.GetString("clerk-announce-log", ("text", text)),
                _ =>
                {
                    _chat.DispatchServerAnnouncement(text);
                    return Task.FromResult(new ClerkOutcome(Loc.GetString("clerk-announce-done", ("players", _queue.ActualPlayersCount))));
                }));
    }

    public Task AskForBunker(ClerkCall call)
    {
        if (call.YesNo(OnOption) is not { } close)
            return call.Answer(Loc.GetString("clerk-server-incomplete"));

        var state = close ? "closed" : "open";
        var card = Loc.GetString("clerk-bunker-card",
            ("state", state),
            ("age", Duration(TimeSpan.FromMinutes(_cfg.GetCVar(CCVars.PanicBunkerMinAccountAge)))),
            ("time", Duration(TimeSpan.FromMinutes(_cfg.GetCVar(CCVars.PanicBunkerMinOverallMinutes)))));

        // The game may change it back when staff come or go.
        if (_cfg.GetCVar(close ? CCVars.PanicBunkerDisableWithAdmins : CCVars.PanicBunkerEnableWithoutAdmins))
            card += "\n" + Loc.GetString("clerk-bunker-automatic", ("state", state));

        return _clerk.Actions.Ask(call,
            new ClerkAction(card,
                Loc.GetString("clerk-bunker-log", ("state", state)),
                _ =>
                {
                    _cfg.SetCVar(CCVars.PanicBunkerEnabled, close);
                    return Task.FromResult(new ClerkOutcome(Loc.GetString("clerk-bunker-done", ("state", state))));
                })
            {
                Ready = () => _cfg.GetCVar(CCVars.PanicBunkerEnabled) == close
                    ? Loc.GetString("clerk-bunker-already", ("state", state))
                    : null,
            });
    }

    /// <summary>
    /// Uses <see cref="RoleplayLevelSystem.SetMode"/>, as "setroleplaylevel" does in the game.
    /// </summary>
    public Task AskForLevel(ClerkCall call)
    {
        if (!RoleplaySchedule.TryParseMode(call.Text(LevelOption) ?? string.Empty, out var mode))
            return call.Answer(Loc.GetString("clerk-server-incomplete"));

        var name = mode.ToString().ToLowerInvariant();
        return _clerk.Actions.Ask(call,
            new ClerkAction(Loc.GetString("clerk-level-card", ("mode", name), ("current", RoleplayLevelText.Name(_roleplay.Current.Level))),
                Loc.GetString("clerk-level-log", ("mode", name)),
                _ =>
                {
                    var next = _roleplay.SetMode(mode);
                    return Task.FromResult(new ClerkOutcome(Loc.GetString("clerk-level-done",
                        ("mode", name),
                        ("level", RoleplayLevelText.Name(next)),
                        ("current", RoleplayLevelText.Name(_roleplay.Current.Level)))));
                })
            {
                Ready = () => _roleplay.ReadSettings().Mode == mode ? Loc.GetString("clerk-level-already", ("mode", name)) : null,
            });
    }

    #endregion
}
