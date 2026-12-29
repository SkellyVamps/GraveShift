// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// A message with buttons that always stands in a channel.
/// </summary>
/// <param name="Name">Unique, small letters. The database remembers the message under it.</param>
/// <param name="Channel">The setting of the channel, which must be registered with <see cref="ClerkSystem.AddChannel"/> too.</param>
/// <param name="Wanted">Whether it is needed now. Null for always.</param>
public sealed record ClerkPanel(string Name, CVarDef<string> Channel, Func<ClerkPost> Build, Func<bool>? Wanted = null);

/// <summary>
/// A role that the bot makes and hands out.
/// </summary>
/// <param name="Key">Unique, such as "linked". The database remembers the role under it.</param>
/// <param name="Name">What it is called on Discord when it is made.</param>
/// <param name="Color">0xRRGGBB, or 0 for no colour.</param>
public sealed record ClerkRoleUse(string Key, string Name, uint Color, bool Mentionable);

/// <summary>
/// A line in the answer to "/clerk check".
/// </summary>
/// <param name="Fine">Whether all is right. A feature that is switched off on purpose is no fault.</param>
/// <param name="Text">Finished for Discord.</param>
public sealed record ClerkCheckLine(bool Fine, string Text);

// Setting up the bot: the check of channels and roles, the messages with buttons, and "/clerk".
public sealed partial class ClerkSystem
{
    private static readonly TimeSpan CheckRetry = TimeSpan.FromMinutes(1);

    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    private readonly List<ClerkPanel> _panels = new();
    private readonly List<ClerkRoleUse> _roles = new();
    private readonly List<(CVarDef<string> Setting, string Feature)> _roleSettings = new();
    private readonly List<Func<Task<IReadOnlyList<ClerkCheckLine>>>> _checkLines = new();

    /// <summary>
    /// What Discord said about each channel last. Channels that were not checked yet are missing.
    /// </summary>
    private readonly Dictionary<ulong, ClerkChannelCheck> _checks = new();

    /// <summary>
    /// Since when Discord has been asked about a channel, for those that are missing in <see cref="_checks"/>.
    /// </summary>
    private readonly Dictionary<ulong, DateTimeOffset> _askedSince = new();

    /// <summary>
    /// For roles that are not always needed: whether they are now. By their key.
    /// </summary>
    private readonly Dictionary<string, Func<bool>> _rolesWanted = new();

    /// <summary>
    /// The faults that staff have been told about.
    /// </summary>
    private readonly Dictionary<ClerkChannelUse, string> _faults = new();

    /// <summary>
    /// How it stands with each panel since the last login.
    /// </summary>
    private readonly Dictionary<string, PanelState> _panelStates = new();

    private readonly SemaphoreSlim _hangingPanels = new(1, 1);
    private readonly SemaphoreSlim _makingRoles = new(1, 1);
    private DateTimeOffset _nextCheck;

    private sealed class PanelState(ClerkSystem clerk)
    {
        /// <summary>
        /// The channel in which it hangs, or null if that is not known.
        /// </summary>
        public ulong? Channel;

        public readonly ClerkRetry Retry = new(clerk);
    }

    /// <summary>
    /// The number of the round now.
    /// </summary>
    internal int Round => _ticker.RoundId;

    #region For features

    /// <summary>
    /// Registers a message with buttons. It is posted as soon as its channel works and renewed at each login, which also makes it again if
    /// somebody has deleted it. Call it in Initialize.
    /// </summary>
    /// <param name="wanted">
    /// Whether it is needed now, if that depends on more than its channel. As long as it is not, none is posted; one that hangs already stays.
    /// </param>
    public void AddPanel(string name, CVarDef<string> channel, Func<ClerkPost> build, Func<bool>? wanted = null)
    {
        _panels.Add(new ClerkPanel(name, channel, build, wanted));
    }

    /// <summary>
    /// Registers a role that "/clerk roles" makes. Call it in Initialize.
    /// </summary>
    /// <param name="wanted">Whether it is needed now. As long as it is not, nobody is asked to make it.</param>
    public void AddRole(string key, string name, uint color = 0, bool mentionable = false, Func<bool>? wanted = null)
    {
        _roles.Add(new ClerkRoleUse(key, name, color, mentionable));
        if (wanted != null)
            _rolesWanted[key] = wanted;
    }

    /// <summary>
    /// Names a setting with the number of a role that the owner chooses, such as the one that is pinged for something, so that
    /// "/clerk check" can say whether there is such a role. Call it in Initialize.
    /// </summary>
    /// <param name="feature">What it is for, in plain words.</param>
    public void AddRoleSetting(CVarDef<string> setting, string feature)
    {
        _roleSettings.Add((setting, feature));
    }

    /// <summary>
    /// Adds lines to the answer to "/clerk check", for what the channels and roles do not say. Call it in Initialize.
    /// </summary>
    /// <param name="lines">Called on the main thread at each check.</param>
    public void AddCheck(Func<Task<IReadOnlyList<ClerkCheckLine>>> lines)
    {
        _checkLines.Add(lines);
    }

    /// <summary>
    /// The number of a role that the bot has made on this Discord server, or null if there is none. It may have been deleted there.
    /// </summary>
    public async Task<ulong?> GetRole(string key)
    {
        var roles = await _db.GetDiscordRolesAsync(Discord.GuildId);
        return roles.TryGetValue(key, out var role) ? role : null;
    }

    /// <summary>
    /// Whether the bot is connected and can do in this channel all that it was registered for. The rest of the bot goes on without it.
    /// </summary>
    public bool ChannelWorks(CVarDef<string> setting)
    {
        return State == ClerkState.Ready
            && Number(setting) is { } number
            && _checks.ContainsKey(number)
            && HasNoFault(setting);
    }

    /// <summary>
    /// Whether the bot does the work in this channel, or will in a moment. As long as it does, others such as the webhooks stay silent.
    /// Also true during the first <see cref="AwayAfter"/> after the start and after a lost connection, and as long while
    /// Discord does not say whether the channel can be used. Ask again with each
    /// <see cref="Heartbeat"/>.
    /// </summary>
    public bool Covers(CVarDef<string> setting)
    {
        if (Number(setting) is not { } number || !HasNoFault(setting))
            return false;

        return State switch
        {
            ClerkState.Ready => !_askedSince.TryGetValue(number, out var since) || Clock.GetUtcNow() - since < AwayAfter,
            ClerkState.Refused => false,
            // Off with a token: the server is just starting, or a setting is wrong.
            _ => IsUsed && Clock.GetUtcNow() - _notReadySince < AwayAfter,
        };
    }

    private bool HasNoFault(CVarDef<string> setting)
    {
        return _channels.All(use => use.Setting.Name != setting.Name || FindFault(use) == null);
    }

    #endregion

    private void InitializeSetup()
    {
        AddChannel(ClerkCVars.StaffLogChannel,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages,
            Loc.GetString("clerk-feature-log"));

        // Checking and stopping must work before anything is set up, and also if the staff channels are wrong. None of this touches the
        // game or shows anything about players, so it also works while the stop switch is on.
        var anywhere = new ClerkRoute { Need = AdminFlags.Host, OrDiscordAdministrator = true, WhileStopped = true };
        var inStaffChannel = anywhere with { StaffChannelOnly = true };
        AddCommand(MakeCommand("clerk check"), ShowCheck, anywhere);
        AddCommand(MakeCommand("clerk stop"), StopFromDiscord, anywhere);
        AddCommand(MakeCommand("clerk panels"), PostPanels, inStaffChannel);
        AddCommand(MakeCommand("clerk roles"), AskForRoles, inStaffChannel);

        Heartbeat += CheckAgain;
        BecameReady += TellOldStop;
        Heartbeat += TellOldStop;
        ReadStopFile();

        if (_cfg.GetCVar(CCVars.DiscordToken) != string.Empty && _cfg.GetCVar(CCVars.OocDiscordChannelId) != string.Empty)
            Log.Warning($"{CCVars.OocDiscordChannelId.Name} is set. It passes on chat without looking at who writes, so it should be empty.");
    }

    private ClerkCommand MakeCommand(string name)
    {
        return new ClerkCommand(name, Loc.GetString($"clerk-command-{name.Replace(' ', '-')}"))
        {
            Access = ClerkCommandAccess.Administrators,
        };
    }

    /// <summary>
    /// What was found out about one Discord server says nothing about another one.
    /// </summary>
    private void ForgetSetup()
    {
        _checks.Clear();
        _askedSince.Clear();
        _faults.Clear();
        ForgetPanels();
        _nextCheck = default;
    }

    /// <summary>
    /// After a login each panel is looked at anew. Work that is still under way keeps the old state and changes nothing here.
    /// </summary>
    private void ForgetPanels() => _panelStates.Clear();

    #region Channels

    /// <summary>
    /// Discord refused something, or it was gone. Any thread.
    /// </summary>
    internal void OnSendFailed(ulong? channel, ClerkException error)
    {
        Log.Warning($"Something could not be sent to Discord (channel {channel?.ToString() ?? "none"}, {error.Kind}): {error.Message}");
        if (channel is { } number && error.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Forbidden)
        {
            Hand(() => _channels.Any(use => Number(use.Setting) == number) ? CheckChannels() : Task.CompletedTask);
        }
    }

    private void CheckChannelsSoon()
    {
        if (State == ClerkState.Ready)
            Hand(CheckChannels);
    }

    /// <summary>
    /// Tries again what did not work at the login.
    /// </summary>
    private async Task CheckAgain()
    {
        if (State != ClerkState.Ready)
            return;

        if (_commandRetry.IsTime)
            await Guard(RegisterCommands);

        // Only what Discord did not answer yet.
        var now = Clock.GetUtcNow();
        if (now >= _nextCheck && _channels.Any(use => Number(use.Setting) is { } number && !_checks.ContainsKey(number)))
        {
            _nextCheck = now + CheckRetry;
            await CheckChannels();
            return;
        }

        if (_panelStates.Values.Any(state => state.Retry.IsTime))
            await HangPanels();
    }

    /// <summary>
    /// Looks at every channel in use, reports what has changed since the last time, and posts the messages that are missing.
    /// </summary>
    private async Task CheckChannels()
    {
        var discord = Discord;
        foreach (var number in _channels.Select(use => Number(use.Setting)).OfType<ulong>().ToHashSet())
        {
            if (!_checks.ContainsKey(number))
                _askedSince.TryAdd(number, Clock.GetUtcNow());

            try
            {
                var check = await discord.CheckChannel(number);
                if (discord != Discord)
                    return;

                _checks[number] = check;
                _askedSince.Remove(number);
            }
            catch (ClerkException e)
            {
                // What was known before still counts. If nothing was, the heartbeat asks again.
                Log.Warning($"The channel {number} could not be checked on Discord ({e.Kind}): {e.Message}");
            }
        }

        foreach (var use in _channels)
        {
            var fault = FindFault(use);
            _faults.TryGetValue(use, out var known);
            if (fault == known)
                continue;

            if (fault == null)
            {
                _faults.Remove(use);
                var text = Loc.GetString("clerk-channel-works", ("feature", use.Feature));
                Log.Info(text);
                StaffLog.Notice(text);
            }
            else
            {
                _faults[use] = fault;
                var text = Loc.GetString("clerk-channel-fault", ("feature", use.Feature), ("fault", fault));
                Log.Warning(text);
                StaffLog.Notice(text);
            }
        }

        await HangPanels();
    }

    /// <summary>
    /// What is wrong with a channel, or null if it is fine, not set or not checked yet.
    /// </summary>
    private string? FindFault(ClerkChannelUse use)
    {
        if (string.IsNullOrWhiteSpace(_cfg.GetCVar(use.Setting)))
            return null;

        if (Number(use.Setting) is not { } number)
            return Loc.GetString("clerk-fault-number", ("setting", use.Setting.Name));

        if (!_checks.TryGetValue(number, out var check))
            return null;

        if (!check.Exists)
            return Loc.GetString("clerk-fault-missing", ("setting", use.Setting.Name));

        if (check.Kind != use.Kind)
            return Loc.GetString("clerk-fault-kind", ("setting", use.Setting.Name), ("kind", use.Kind.ToString()));

        var missing = use.Needs & ~check.Rights;
        return missing == ClerkPermissions.None
            ? null
            : Loc.GetString("clerk-fault-rights", ("rights", Names(missing)));
    }

    private string Names(ClerkPermissions rights)
    {
        return string.Join(", ", Enum.GetValues<ClerkPermissions>()
            .Where(right => right != ClerkPermissions.None && rights.HasFlag(right))
            .Select(right => Loc.GetString($"clerk-permission-{right}")));
    }

    #endregion

    #region Messages with buttons

    /// <summary>
    /// Posts the panels that do not hang in their channel yet, as far as that is known.
    /// </summary>
    private async Task HangPanels()
    {
        foreach (var panel in _panels.ToList())
        {
            await Guard(() => HangPanel(panel, false));
        }
    }

    /// <param name="again">Whether to post it anew even if it is still there, and without waiting for the pause after a failure.</param>
    /// <returns>Whether it hangs in its channel now.</returns>
    private async Task<bool> HangPanel(ClerkPanel panel, bool again)
    {
        // Two at once would leave a panel that nobody knows. The second one sees what the first one did.
        await _hangingPanels.WaitAsync();
        try
        {
            if (Number(panel.Channel) is not { } channel || !ChannelWorks(panel.Channel) || panel.Wanted?.Invoke() == false)
                return false;

            if (!_panelStates.TryGetValue(panel.Name, out var state))
                _panelStates[panel.Name] = state = new PanelState(this);
            if (!again && (state.Channel == channel || state.Retry.IsPause))
                return state.Channel == channel;

            var hangs = false;
            try
            {
                hangs = await TryPostPanel(panel, channel, again);
            }
            finally
            {
                if (hangs)
                {
                    state.Channel = channel;
                    state.Retry.Worked();
                }
                else
                {
                    state.Retry.Failed();
                }
            }

            return hangs;
        }
        finally
        {
            _hangingPanels.Release();
        }
    }

    /// <param name="again">Whether to post it anew even if it is still there.</param>
    private async Task<bool> TryPostPanel(ClerkPanel panel, ulong channel, bool again)
    {
        const string kind = "panel";
        try
        {
            var guild = Discord.GuildId;
            var old = await _db.GetDiscordMessageAsync(guild, kind, panel.Name);
            if (!again && old is { Message: { } present } && old.Channel == channel)
            {
                try
                {
                    await Outbox.Edit(channel, present, panel.Build());
                    return true;
                }
                catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
                {
                    // Somebody has deleted it.
                    old = null;
                }
                catch (ClerkException e) when (e.Kind == ClerkErrorKind.Forbidden)
                {
                    // It belongs to another bot, which had this place before. That one can't be changed, only replaced.
                }
            }

            var message = await Outbox.Send(channel, panel.Build());
            await _db.SaveDiscordMessageAsync(new DiscordMessageInfo(guild, kind, panel.Name)
            {
                Channel = channel,
                Message = message,
                State = DiscordMessageState.Open,
            }, Clock.GetUtcNow());

            // Only now, so that there is always one. If it stays, that is no reason to post another one.
            if (old is { Message: { } outdated })
                _ = Outbox.Delete(old.Channel, outdated);
            return true;
        }
        catch (ClerkException)
        {
            // The outbox has written it into the log.
            return false;
        }
    }

    private async Task PostPanels(ClerkCall call)
    {
        await CheckChannels();

        var lines = new List<string>();
        foreach (var panel in _panels.ToList())
        {
            if (Number(panel.Channel) is not { } channel)
            {
                lines.Add(Loc.GetString("clerk-panels-off", ("panel", panel.Name), ("setting", panel.Channel.Name)));
                continue;
            }

            var works = await HangPanel(panel, true);
            lines.Add(Loc.GetString(works ? "clerk-panels-posted" : "clerk-panels-failed",
                ("panel", panel.Name),
                ("channel", ClerkText.Channel(channel))));
        }

        await call.Answer(lines.Count == 0 ? Loc.GetString("clerk-panels-none") : string.Join('\n', lines));
    }

    #endregion

    #region Roles

    /// <summary>
    /// Which of the bot's roles do not exist, and which of them the bot can't hand out because they stand too high.
    /// </summary>
    private async Task<(List<ClerkRoleUse> Missing, List<ClerkRoleUse> TooHigh)> LookAtRoles()
    {
        var stored = await _db.GetDiscordRolesAsync(Discord.GuildId);
        var present = (await Discord.GetRoles()).ToDictionary(role => role.Id);
        var self = await Discord.GetSelf();

        var missing = new List<ClerkRoleUse>();
        var tooHigh = new List<ClerkRoleUse>();
        foreach (var role in _roles)
        {
            if (_rolesWanted.TryGetValue(role.Key, out var wanted) && !wanted())
                continue;

            if (!stored.TryGetValue(role.Key, out var number) || !present.TryGetValue(number, out var found))
                missing.Add(role);
            else if (found.Position >= self.HighestRole)
                tooHigh.Add(role);
        }

        return (missing, tooHigh);
    }

    private static string Names(IEnumerable<ClerkRoleUse> roles) => string.Join(", ", roles.Select(role => role.Name));

    private async Task AskForRoles(ClerkCall call)
    {
        var (missing, tooHigh) = await LookAtRoles();
        if (missing.Count == 0)
        {
            await call.Answer(tooHigh.Count == 0
                ? Loc.GetString("clerk-roles-complete")
                : Loc.GetString("clerk-roles-too-high", ("roles", Names(tooHigh))));
            return;
        }

        var card = Loc.GetString("clerk-roles-card", ("count", missing.Count), ("roles", Names(missing)));
        await Confirm.Ask(call, new ClerkConfirmation(new ClerkPost(ClerkText.Cut(card)), MakeRoles));
    }

    private async Task MakeRoles(ClerkCall call)
    {
        // Two people at once would make every role twice.
        await _makingRoles.WaitAsync();
        try
        {
            var (missing, _) = await LookAtRoles();
            foreach (var role in missing)
            {
                var number = await Discord.CreateRole(role.Name, role.Color, role.Mentionable);
                await _db.SetDiscordRoleAsync(Discord.GuildId, role.Key, number);
            }

            var text = Loc.GetString("clerk-roles-made", ("count", missing.Count), ("roles", Names(missing)));
            StaffLog.After(call, text);
            foreach (var handler in RolesMade?.GetInvocationList().Cast<Func<Task>>() ?? [])
            {
                Hand(handler);
            }

            await call.Answer(ClerkText.Cut(text));
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Forbidden)
        {
            StaffLog.After(call, Loc.GetString("clerk-roles-forbidden"));
            await call.Answer(Loc.GetString("clerk-roles-forbidden"));
        }
        finally
        {
            _makingRoles.Release();
        }
    }

    #endregion

    private async Task ShowCheck(ClerkCall call)
    {
        await CheckChannels();
        var lines = new List<string>();

        foreach (var use in _channels)
        {
            var number = Number(use.Setting);
            if (FindFault(use) is { } fault)
                Add(false, "clerk-check-channel-fault", ("feature", use.Feature), ("fault", fault));
            else if (number is not { } channel)
                Add(false, "clerk-check-channel-off", ("feature", use.Feature), ("setting", use.Setting.Name));
            else if (!_checks.ContainsKey(channel))
                Add(false, "clerk-check-channel-unknown", ("feature", use.Feature));
            else
                Add(true, "clerk-check-channel", ("feature", use.Feature), ("channel", ClerkText.Channel(channel)));

            if (number is { } known && _checks.TryGetValue(known, out var check) && check.Exists && (use.Wants & ~check.Rights) is not ClerkPermissions.None and var missing)
                Add(false, "clerk-check-channel-wants", ("feature", use.Feature), ("rights", Names(missing)));
        }

        var staffChannels = ClerkText.ReadNumbers(_cfg.GetCVar(ClerkCVars.StaffCommandChannels));
        if (staffChannels.Count == 0)
            Add(false, "clerk-check-staff-channels-off", ("setting", ClerkCVars.StaffCommandChannels.Name));
        foreach (var channel in staffChannels)
        {
            var exists = (await Discord.CheckChannel(channel)).Exists;
            Add(exists,
                exists ? "clerk-check-staff-channel" : "clerk-check-staff-channel-missing",
                ("channel", ClerkText.Channel(channel)),
                ("setting", ClerkCVars.StaffCommandChannels.Name));
        }

        if (_roleSettings.Count > 0)
        {
            var present = (await Discord.GetRoles()).Select(role => role.Id).ToHashSet();
            foreach (var (setting, feature) in _roleSettings)
            {
                // Empty is no fault: each of them says in the config file what happens then.
                if (string.IsNullOrWhiteSpace(_cfg.GetCVar(setting)))
                    Add(true, "clerk-check-role-off", ("feature", feature), ("setting", setting.Name));
                else if (Number(setting) is not { } role || !present.Contains(role))
                    Add(false, "clerk-check-role-missing", ("feature", feature), ("setting", setting.Name));
                else
                    Add(true, "clerk-check-role", ("feature", feature), ("role", $"<@&{role}>"));
            }
        }

        if (_roles.Count > 0)
        {
            var self = await Discord.GetSelf();
            var (missing, tooHigh) = await LookAtRoles();
            if ((self.Rights & ClerkPermissions.ManageRoles) == 0)
                Add(false, "clerk-fault-rights", ("rights", Names(ClerkPermissions.ManageRoles)));
            if (missing.Count > 0)
                Add(false, "clerk-check-roles-missing", ("count", missing.Count), ("roles", Names(missing)));
            if (tooHigh.Count > 0)
                Add(false, "clerk-roles-too-high", ("roles", Names(tooHigh)));
            if (missing.Count == 0 && tooHigh.Count == 0)
                Add(true, "clerk-roles-complete");
        }

        var hosts = new List<string>();
        foreach (var host in _admins.AllAdmins.ToList())
        {
            if (await _admins.GetAdminDataOffline(host.UserId) == null)
                hosts.Add(ClerkText.ToDiscord(host.Name));
        }

        if (hosts.Count > 0)
            Add(false, "clerk-check-host", ("count", hosts.Count), ("names", string.Join(", ", hosts)));

        Add(StaffActionsAllowed, StaffActionsAllowed ? "clerk-check-actions-on" : "clerk-stopped");
        if (_stopNotKept)
            Add(false, "clerk-stop-not-kept", ("file", StopFile.Filename));
        foreach (var (kinds, setting) in ClerkActions.Limits)
        {
            var limit = Math.Max(_cfg.GetCVar(setting), 0);
            Add(limit > 0, "clerk-check-limit", ("kind", kinds[0].ToString()), ("limit", limit), ("setting", setting.Name));
        }

        var owners = ClerkText.ReadNumbers(_cfg.GetCVar(ClerkCVars.OwnerIds));
        if (owners.Count > 0)
            Add(true, "clerk-check-owners", ("owners", string.Join(", ", owners.Select(owner => $"<@{owner}>"))));

        if (_cfg.GetCVar(CCVars.OocDiscordChannelId) != string.Empty)
            Add(false, "clerk-check-ooc", ("setting", CCVars.OocDiscordChannelId.Name));

        foreach (var more in _checkLines.ToList())
        {
            foreach (var line in await more())
            {
                AddLine(line.Fine, line.Text);
            }
        }

        var pieces = ClerkText.Split(string.Join('\n', lines));
        await call.Answer(pieces[0]);
        foreach (var piece in pieces.Skip(1))
        {
            await call.Interaction.FollowUp(new ClerkPost(piece), true);
        }

        return;

        void Add(bool fine, string text, params (string, object)[] args)
        {
            AddLine(fine, Loc.GetString(text, args));
        }

        void AddLine(bool fine, string text)
        {
            lines.Add($"{(fine ? '\u2713' : '\u2717')} {text}");
        }
    }
}
