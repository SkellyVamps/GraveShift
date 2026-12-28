// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Info;
using Content.Shared._GraveShift.Roleplay;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.Roleplay;

/// <summary>
/// Decides the roleplay level of each round when its lobby opens. The level then stays until the round is over.
/// </summary>
public sealed partial class RoleplayLevelSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private RulesManager _rules = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    /// <summary>
    /// The settings as they were when the current round's lobby opened.
    /// </summary>
    private RoleplaySchedule? _roundSchedule;

    /// <summary>
    /// True from when a lobby opens on an empty server until its first player comes in.
    /// </summary>
    private bool _awaitingFirstPlayer;

    /// <summary>
    /// Where the date comes from. Tests replace it.
    /// </summary>
    public TimeProvider Clock = TimeProvider.System;

    public RoleplayLevelInfo Current => _rules.RoleplayLevel;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        InitializeServerList();
        InitializeDiscord();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        ShutdownServerList();
        ShutdownDiscord();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _roundSchedule = ReadSettings();
        _awaitingFirstPlayer = _players.PlayerCount == 0;
        SetLevel(_roundSchedule.At(Clock.GetUtcNow()));
        Log.Info($"The roleplay level of the new round is {Current.Level}.");
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound || _roundSchedule == null)
            return;

        _chat.DispatchServerAnnouncement(RoleplayLevelText.RoundStart(Current.Level));
    }

    /// <summary>
    /// A lobby that opened on an empty server can wait for days. Its date counts from when its first player comes in.
    /// After that the level stays, also when everyone leaves and comes back.
    /// </summary>
    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Connected
            || !_awaitingFirstPlayer
            || _roundSchedule == null)
        {
            return;
        }

        _awaitingFirstPlayer = false;
        if (_ticker.RunLevel != GameRunLevel.PreRoundLobby)
            return;

        SetLevel(_roundSchedule.At(Clock.GetUtcNow()));
    }

    /// <summary>
    /// Reads the settings as they are now. What cannot be used is logged and replaced.
    /// </summary>
    public RoleplaySchedule ReadSettings()
    {
        var modeText = _cfg.GetCVar(RoleplayLevelCVars.Mode);
        if (!RoleplaySchedule.TryParseMode(modeText, out var mode))
        {
            Log.Error($"{RoleplayLevelCVars.Mode.Name} is \"{modeText}\", but it has to be light, medium or schedule. Using schedule.");
            mode = RoleplayLevelMode.Schedule;
        }

        var days = RoleplaySchedule.ParseDays(_cfg.GetCVar(RoleplayLevelCVars.MediumDays), out var unknown);
        if (unknown.Count > 0)
        {
            Log.Error($"{RoleplayLevelCVars.MediumDays.Name} has words that are not days: {string.Join(", ", unknown)}. " +
                      "Write full English names, for example \"Saturday,Sunday\". Leaving them out.");
        }

        var zoneName = _cfg.GetCVar(RoleplayLevelCVars.TimeZone);
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneName, out var zone))
        {
            Log.Error($"{RoleplayLevelCVars.TimeZone.Name} is \"{zoneName}\", which this machine does not know as a time zone. " +
                      "Write a name such as \"America/New_York\". Using UTC.");
            zone = TimeZoneInfo.Utc;
        }

        return new RoleplaySchedule(mode, days, zone);
    }
}
