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
/// <param name="Several">
/// The setting holds several channels, and one hangs in each of them. When a channel is taken out of the setting, its message goes. The bot
/// also looks every <see cref="ClerkSystem.LookAtPanels"/> whether somebody has deleted one.
/// </param>
public sealed record ClerkPanel(
    string Name,
    CVarDef<string> Channel,
    Func<ClerkPost> Build,
    Func<bool>? Wanted = null,
    bool Several = false);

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
    private const string PanelKind = "panel";
    private static readonly TimeSpan CheckRetry = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How often the bot looks whether a message with buttons still hangs that has to be there at all times.
    /// </summary>
    public static readonly TimeSpan LookAtPanels = TimeSpan.FromHours(1);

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
    /// The faults that staff have been told about. The number of the channel only stands there for a setting that holds several.
    /// </summary>
    private readonly Dictionary<(ClerkChannelUse Use, ulong Channel), string> _faults = new();

    /// <summary>
    /// How it stands with each panel since the last login, by its key in the database.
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

        /// <summary>
        /// When it was posted or renewed last.
        /// </summary>
        public DateTimeOffset HungAt;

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
    /// <param name="several">See <see cref="ClerkPanel"/>.</param>
    public void AddPanel(string name, CVarDef<string> channel, Func<ClerkPost> build, Func<bool>? wanted = null, bool several = false)
    {
        _panels.Add(new ClerkPanel(name, channel, build, wanted, several));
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
        return Number(setting) is { } number && Works(setting, number);
    }

    private bool Works(CVarDef<string> setting, ulong channel)
    {
        return State == ClerkState.Ready && _checks.ContainsKey(channel) && HasNoFault(setting, channel);
    }

    /// <summary>
    /// Whether the bot does the work in this channel, or will in a moment. As long as it does, others such as the webhooks stay silent.
    /// Also true during the first <see cref="AwayAfter"/> after the start and after a lost connection, and as long while
    /// Discord does not say whether the channel can be used. Ask again with each
    /// <see cref="Heartbeat"/>.
    /// </summary>
    public bool Covers(CVarDef<string> setting)
    {
        if (Number(setting) is not { } number || !HasNoFault(setting, number))
            return false;

        return State switch
        {
            ClerkState.Ready => !_askedSince.TryGetValue(number, out var since) || Clock.GetUtcNow() - since < AwayAfter,
            ClerkState.Refused => false,
            // Off with a token: the server is just starting, or a setting is wrong.
            _ => IsUsed && Clock.GetUtcNow() - _notReadySince < AwayAfter,
        };
    }

    private bool HasNoFault(CVarDef<string> setting, ulong channel)
    {
        return _channels.All(use => use.Setting.Name != setting.Name || FindFault(use, channel) == null);
    }

    /// <summary>
    /// The channels in a setting: none, one, or also more if it may hold several.
    /// </summary>
    private IReadOnlyCollection<ulong> NumbersIn(CVarDef<string> setting, bool several)
    {
        if (several)
            return ClerkText.ReadNumbers(_cfg.GetCVar(setting));

        return Number(setting) is { } number ? [number] : [];
    }

    private IReadOnlyCollection<ulong> NumbersOf(ClerkChannelUse use) => NumbersIn(use.Setting, use.Several);

    private IReadOnlyCollection<ulong> NumbersOf(ClerkPanel panel) => NumbersIn(panel.Channel, panel.Several);

    /// <summary>
    /// What a channel is for. If the setting holds several, it also says which one is meant.
    /// </summary>
    private string DescribeUse(ClerkChannelUse use, ulong? channel)
    {
        return use.Several && channel is { } number
            ? Loc.GetString("clerk-feature-in", ("feature", use.Feature), ("channel", ClerkText.Channel(number)))
            : use.Feature;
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
            Hand(() => _channels.Any(use => NumbersOf(use).Contains(number)) ? CheckChannels() : Task.CompletedTask);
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
        if (now >= _nextCheck && _channels.SelectMany(NumbersOf).Any(number => !_checks.ContainsKey(number)))
        {
            _nextCheck = now + CheckRetry;
            await CheckChannels();
            return;
        }

        if (_panelStates.Values.Any(state => state.Retry.IsTime) || _panels.Any(IsTimeToLook))
            await HangPanels();
    }

    private bool IsTimeToLook(ClerkPanel panel) => panel.Several && NumbersOf(panel).Any(channel => IsTimeToLook(panel, channel));

    private bool IsTimeToLook(ClerkPanel panel, ulong channel)
    {
        return panel.Several
            && _panelStates.TryGetValue(KeyOf(panel, channel), out var state)
            && state.Channel != null
            && !state.Retry.IsPause
            && Works(panel.Channel, channel)
            && Clock.GetUtcNow() - state.HungAt >= LookAtPanels;
    }

    /// <summary>
    /// Looks at every channel in use, reports what has changed since the last time, and posts the messages that are missing.
    /// </summary>
    private async Task CheckChannels()
    {
        var discord = Discord;
        foreach (var number in _channels.SelectMany(NumbersOf).ToHashSet())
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
            var numbers = NumbersOf(use);
            if (!use.Several)
            {
                TellFault(use, numbers.Count == 0 ? null : numbers.First(), 0);
                continue;
            }

            // A channel that is not in use any more has no faults.
            foreach (var old in _faults.Keys.Where(key => key.Use == use && !numbers.Contains(key.Channel)).ToList())
            {
                _faults.Remove(old);
            }

            foreach (var number in numbers)
            {
                TellFault(use, number, number);
            }
        }

        await HangPanels();
        foreach (var panel in _panels.Where(p => p.Several).ToList())
        {
            await Guard(() => TakeDownPanels(panel));
        }
    }

    /// <summary>
    /// Tells staff if a channel has another fault than before, or none any more.
    /// </summary>
    private void TellFault(ClerkChannelUse use, ulong? channel, ulong key)
    {
        var fault = FindFault(use, channel);
        _faults.TryGetValue((use, key), out var known);
        if (fault == known)
            return;

        var feature = DescribeUse(use, channel);
        if (fault == null)
        {
            _faults.Remove((use, key));
            var text = Loc.GetString("clerk-channel-works", ("feature", feature));
            Log.Info(text);
            StaffLog.Notice(text);
        }
        else
        {
            _faults[(use, key)] = fault;
            var text = Loc.GetString("clerk-channel-fault", ("feature", feature), ("fault", fault));
            Log.Warning(text);
            StaffLog.Notice(text);
        }
    }

    /// <summary>
    /// What is wrong with a channel, or null if it is fine, not set or not checked yet.
    /// </summary>
    /// <param name="channel">A number from the setting, or null if there is none in it.</param>
    private string? FindFault(ClerkChannelUse use, ulong? channel)
    {
        if (string.IsNullOrWhiteSpace(_cfg.GetCVar(use.Setting)))
            return null;

        if (channel is not { } number)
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
            foreach (var channel in NumbersOf(panel))
            {
                await Guard(() => HangPanel(panel, channel, false));
            }
        }
    }

    /// <summary>
    /// What the database knows the message by.
    /// </summary>
    private static string KeyOf(ClerkPanel panel, ulong channel) => panel.Several ? $"{panel.Name}:{channel}" : panel.Name;

    /// <summary>
    /// Deletes a panel that hangs in a channel which is not in its setting any more. Its buttons would do nothing there.
    /// </summary>
    private async Task TakeDownPanels(ClerkPanel panel)
    {
        await _hangingPanels.WaitAsync();
        try
        {
            if (State != ClerkState.Ready)
                return;

            foreach (var old in await _db.GetOpenDiscordMessagesAsync(Discord.GuildId, PanelKind))
            {
                if (!old.Key.StartsWith($"{panel.Name}:", StringComparison.Ordinal) || NumbersOf(panel).Contains(old.Channel))
                    continue;

                _panelStates.Remove(old.Key);
                await _db.SaveDiscordMessageAsync(old with { State = DiscordMessageState.Closed }, Clock.GetUtcNow());
                if (old.Message is { } message)
                    _ = Outbox.Delete(old.Channel, message);
            }
        }
        finally
        {
            _hangingPanels.Release();
        }
    }

    /// <param name="again">Whether to post it anew even if it is still there, and without waiting for the pause after a failure.</param>
    /// <returns>Whether it hangs in its channel now.</returns>
    private async Task<bool> HangPanel(ClerkPanel panel, ulong channel, bool again)
    {
        // Two at once would leave a panel that nobody knows. The second one sees what the first one did.
        await _hangingPanels.WaitAsync();
        try
        {
            // The setting can have changed since this was asked for.
            if (!NumbersOf(panel).Contains(channel) || !Works(panel.Channel, channel) || panel.Wanted?.Invoke() == false)
                return false;

            var key = KeyOf(panel, channel);
            if (!_panelStates.TryGetValue(key, out var state))
                _panelStates[key] = state = new PanelState(this);
            if (!again && (state.Channel == channel && !IsTimeToLook(panel, channel) || state.Retry.IsPause))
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
                    state.HungAt = Clock.GetUtcNow();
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
        try
        {
            var guild = Discord.GuildId;
            var key = KeyOf(panel, channel);
            var old = await _db.GetDiscordMessageAsync(guild, PanelKind, key);
            if (old is { State: DiscordMessageState.Closed })
                old = null; // It was taken down.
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
            await _db.SaveDiscordMessageAsync(new DiscordMessageInfo(guild, PanelKind, key)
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
            var channels = NumbersOf(panel);
            if (channels.Count == 0)
                lines.Add(Loc.GetString("clerk-panels-off", ("panel", panel.Name), ("setting", panel.Channel.Name)));

            foreach (var channel in channels)
            {
                var works = await HangPanel(panel, channel, true);
                lines.Add(Loc.GetString(works ? "clerk-panels-posted" : "clerk-panels-failed",
                    ("panel", panel.Name),
                    ("channel", ClerkText.Channel(channel))));
            }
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
            var numbers = NumbersOf(use);
            if (numbers.Count == 0)
                AddUse(use, null);
            foreach (var number in numbers)
            {
                AddUse(use, number);
            }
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

        void AddUse(ClerkChannelUse use, ulong? number)
        {
            if (FindFault(use, number) is { } fault)
                Add(false, "clerk-check-channel-fault", ("feature", DescribeUse(use, number)), ("fault", fault));
            else if (number is not { } channel)
                Add(false, "clerk-check-channel-off", ("feature", use.Feature), ("setting", use.Setting.Name));
            else if (!_checks.ContainsKey(channel))
                Add(false, "clerk-check-channel-unknown", ("feature", DescribeUse(use, number)));
            else
                Add(true, "clerk-check-channel", ("feature", use.Feature), ("channel", ClerkText.Channel(channel)));

            if (number is { } known && _checks.TryGetValue(known, out var check) && check.Exists && (use.Wants & ~check.Rights) is not ClerkPermissions.None and var missing)
                Add(false, "clerk-check-channel-wants", ("feature", DescribeUse(use, number)), ("rights", Names(missing)));
        }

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
