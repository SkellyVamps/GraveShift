// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._GraveShift.Discord;
using Content.Shared.CCVar;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// A channel from the settings that a feature uses.
/// </summary>
/// <param name="Setting">Holds the number of the channel. Empty switches the feature off.</param>
/// <param name="Needs">What the bot must be allowed to do there.</param>
/// <param name="Feature">What it is for, in plain words for the check, such as "linking".</param>
/// <param name="Wants">What the feature also uses there but can do without. "/clerk check" names what is missing.</param>
/// <param name="Several">The setting holds several numbers with commas between them. Each channel is checked by itself.</param>
public sealed record ClerkChannelUse(
    CVarDef<string> Setting,
    ClerkPermissions Needs,
    string Feature,
    ClerkChannelKind Kind = ClerkChannelKind.Text,
    ClerkPermissions Wants = ClerkPermissions.None,
    bool Several = false);

/// <summary>
/// The core of the Night Clerk, the Discord bot. Every feature is a system of its own, which registers here in its Initialize what it
/// handles. Features never see the Discord library.
/// </summary>
/// <remarks>
/// <para>All handlers and events of this system run on the main thread, also while an empty server is paused. Never use Update or
/// Timer.Spawn in the bot: both stand still then. An error in a handler is logged and does not reach the game.</para>
/// <para>Without a token there is no timer and no command, and nothing in the game behaves differently.</para>
/// </remarks>
public sealed partial class ClerkSystem : EntitySystem
{
    private static readonly TimeSpan BeatInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long the bot may be without a connection until others, such as the webhooks, step in for it.
    /// </summary>
    public static readonly TimeSpan AwayAfter = TimeSpan.FromSeconds(60);

    [Dependency] private IClerkDiscord _realDiscord = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ITaskManager _tasks = default!;

    private readonly Dictionary<string, Func<IClerkDiscord, Task>> _goodbyes = new();
    private readonly HashSet<Func<Task>> _beating = new();
    private ImmutableList<ClerkChannelUse> _channels = [];
    private System.Threading.Timer? _timer;
    private DateTimeOffset _notReadySince;
    private bool _commandsRegistered;
    private ClerkRetry _commandRetry = default!;
    private int _stateChanges;
    private int _busy;

    #region For features

    /// <summary>
    /// The connection. What the bot sends by itself goes through <see cref="Outbox"/>; use this directly only to ask for something.
    /// </summary>
    public IClerkDiscord Discord { get; private set; } = default!;

    public ClerkOutbox Outbox { get; private set; } = default!;
    public ClerkRights Rights { get; private set; } = default!;
    public ClerkConfirm Confirm { get; private set; } = default!;
    public ClerkLog StaffLog { get; private set; } = default!;
    public ClerkFlood Flood { get; private set; } = default!;
    public ClerkPlayers Players { get; private set; } = default!;
    public ClerkActions Actions { get; private set; } = default!;

    /// <summary>
    /// The clock of the whole bot. Tests replace it.
    /// </summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>
    /// The state that the features have been told about last.
    /// </summary>
    public ClerkState State { get; private set; } = ClerkState.Off;

    /// <summary>
    /// Whether others should do the bot's work: there is no bot, Discord refused it, or it has been without a connection for
    /// <see cref="AwayAfter"/>. False during a short gap and during the first seconds after the start.
    /// </summary>
    public bool IsAway => State switch
    {
        ClerkState.Ready => false,
        ClerkState.Connecting => Clock.GetUtcNow() - _notReadySince >= AwayAfter,
        _ => true,
    };

    /// <summary>
    /// Whether there is a bot at all, also one that has a fault or is away.
    /// </summary>
    public bool IsUsed => State != ClerkState.Off || _cfg.GetCVar(CCVars.DiscordToken) != string.Empty;

    /// <summary>
    /// Every 5 seconds while a token is set, also on an empty server. Whoever is not done yet is left out until they are.
    /// </summary>
    public event Func<Task>? Heartbeat;

    /// <summary>
    /// After each new login and each resumed connection, when the commands are registered. Features catch up here on what they missed.
    /// They are called one after another.
    /// </summary>
    public event Func<Task>? BecameReady;

    /// <summary>
    /// After "/clerk roles" has made roles. Features hand them out here to those who should have them already.
    /// </summary>
    public event Func<Task>? RolesMade;

    /// <summary>
    /// At once after each change of <see cref="State"/>.
    /// </summary>
    public event Action<ClerkState>? StateChanged;

    /// <summary>
    /// What people write on our Discord server, in the order in which it came.
    /// </summary>
    public event Func<ClerkMessage, Task>? MessageReceived;

    /// <summary>
    /// Somebody joined or left our Discord server, or has other roles now.
    /// </summary>
    public event Func<ClerkMemberChange, Task>? MemberChanged;

    /// <summary>
    /// After a command, click or form was dealt with. Not for one that was refused or went wrong. What is added to the answer here
    /// has to be a further answer (<see cref="IClerkInteraction.FollowUp"/>).
    /// </summary>
    public event Func<ClerkCall, Task>? Handled;

    /// <summary>
    /// The channels in use, for the check.
    /// </summary>
    public IReadOnlyList<ClerkChannelUse> Channels => _channels;

    /// <summary>
    /// Names a channel that a feature uses, so that the bot can check it and say what is wrong.
    /// </summary>
    /// <param name="feature">What it is for, in plain words, such as "linking".</param>
    /// <param name="wants">What the feature also uses there but can do without.</param>
    /// <param name="several">The setting holds several numbers. <see cref="ChannelWorks"/> and <see cref="Covers"/> are not for such a one.</param>
    public void AddChannel(
        CVarDef<string> setting,
        ClerkPermissions needs,
        string feature,
        ClerkChannelKind kind = ClerkChannelKind.Text,
        ClerkPermissions wants = ClerkPermissions.None,
        bool several = false)
    {
        _channels = _channels.Add(new ClerkChannelUse(setting, needs, feature, kind, wants, several));
        Subs.CVar(_cfg, setting, _ => CheckChannelsSoon());
    }

    /// <summary>
    /// The number of a channel or role from the settings, or null if none is set.
    /// </summary>
    public ulong? Number(CVarDef<string> setting)
    {
        return ClerkText.ReadNumber(_cfg.GetCVar(setting));
    }

    /// <summary>
    /// Sets what is done on Discord when the server stops, such as marking a message as ended. All of it together gets 3 seconds.
    /// </summary>
    /// <param name="key">Replaces what was set before under the same key.</param>
    /// <param name="work">
    /// Runs on another thread, so everything must be prepared: it may touch neither the game nor the database. Null takes it back.
    /// </param>
    public void SetGoodbye(string key, Func<IClerkDiscord, Task>? work)
    {
        if (work == null)
            _goodbyes.Remove(key);
        else
            _goodbyes[key] = work;
    }

    #endregion

    #region For tests

    /// <summary>
    /// So long the server waits at most when it stops, see <see cref="SetGoodbye"/>.
    /// </summary>
    public TimeSpan GoodbyeTime { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Puts another connection in the place of the present one, and returns the old one. The new one starts with its present state,
    /// as if the bot had just been started.
    /// </summary>
    public IClerkDiscord UseDiscord(IClerkDiscord discord)
    {
        var old = Discord;
        Disconnect(old);
        Flood = IoCManager.InjectDependencies(new ClerkFlood(this));
        Connect(discord);
        OnState(State);
        return old;
    }

    /// <summary>
    /// Calls <see cref="Heartbeat"/> now. The task ends when everybody is done.
    /// </summary>
    public Task Beat()
    {
        var beats = Heartbeat?.GetInvocationList().Cast<Func<Task>>() ?? [];
        return Task.WhenAll(beats.Select(BeatOne).ToList());
    }

    /// <summary>
    /// Whether nothing is under way: no handler, no event and nothing to send. What waits in the outbox for the clock or for the
    /// connection does not count. Any thread.
    /// </summary>
    public bool IsIdle => Volatile.Read(ref _busy) == 0 && Outbox.AtRest;

    #endregion

    // Before any system is initialised, so that features find the helpers in their Initialize, whatever the order.
    protected override void PostInject()
    {
        base.PostInject();

        // Features ask in their Initialize, which can come before ours.
        _notReadySince = Clock.GetUtcNow();
        _commandRetry = new ClerkRetry(this);
        Outbox = new ClerkOutbox(this);
        Rights = IoCManager.InjectDependencies(new ClerkRights(this));
        Confirm = new ClerkConfirm(this);
        StaffLog = IoCManager.InjectDependencies(new ClerkLog(this));
        Flood = IoCManager.InjectDependencies(new ClerkFlood(this));
        Players = IoCManager.InjectDependencies(new ClerkPlayers());
        Actions = IoCManager.InjectDependencies(new ClerkActions(this));
    }

    public override void Initialize()
    {
        base.Initialize();

        _unknown = new ClerkPost(Loc.GetString("clerk-unknown"));
        Confirm.Initialize();
        Players.Initialize();
        Actions.Initialize();
        InitializeSetup();
        Connect(_realDiscord);
        if (State != ClerkState.Off)
            OnState(State);

        if (_cfg.GetCVar(CCVars.DiscordToken) == string.Empty)
            return;

        // An empty server is paused and doesn't update its systems, but the bot goes on.
        _timer = new System.Threading.Timer(_ => _tasks.RunOnMainThread(OnTimer), null, BeatInterval, BeatInterval);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _timer?.Dispose();
        _timer = null;
        Players.Shutdown();
        Disconnect(Discord);
        Outbox.Stop();
        SayGoodbye();
    }

    private void Connect(IClerkDiscord discord)
    {
        Discord = discord;
        State = discord.State;
        _commandsRegistered = false;
        _commandRetry.Worked();
        _notReadySince = Clock.GetUtcNow();
        Outbox.SetState(State);
        ForgetSetup();

        discord.StateChanged += OnState;
        discord.InteractionReceived += OnInteraction;
        discord.MessageReceived += OnMessage;
        discord.MemberChanged += OnMember;
    }

    private void Disconnect(IClerkDiscord discord)
    {
        discord.StateChanged -= OnState;
        discord.InteractionReceived -= OnInteraction;
        discord.MessageReceived -= OnMessage;
        discord.MemberChanged -= OnMember;
    }

    private void OnTimer()
    {
        // The last call of the timer can arrive after the shutdown.
        if (_timer != null)
            _ = Beat();
    }

    private async Task BeatOne(Func<Task> beat)
    {
        if (!_beating.Add(beat))
            return;

        Interlocked.Increment(ref _busy);
        await Guard(beat);
        Interlocked.Decrement(ref _busy);
        _beating.Remove(beat);
    }

    // The next four can come on any thread.

    private void OnState(ClerkState state) => Hand(() => HandleState(state));

    private void OnMessage(ClerkMessage message) => Hand(() => Raise(MessageReceived, message));

    private void OnMember(ClerkMemberChange change) => Hand(() => Raise(MemberChanged, change));

    /// <summary>
    /// Hands work to the main thread. Any thread.
    /// </summary>
    internal void Hand(Func<Task> work)
    {
        Interlocked.Increment(ref _busy);
        _tasks.RunOnMainThread(() => _ = Finish());
        return;

        async Task Finish()
        {
            await Guard(work);
            Interlocked.Decrement(ref _busy);
        }
    }

    private async Task HandleState(ClerkState state)
    {
        if (State == ClerkState.Ready && state != ClerkState.Ready)
            _notReadySince = Clock.GetUtcNow();

        State = state;
        var change = ++_stateChanges;
        Outbox.SetState(state);
        foreach (var handler in StateChanged?.GetInvocationList().Cast<Action<ClerkState>>() ?? [])
        {
            await Guard(() =>
            {
                handler(state);
                return Task.CompletedTask;
            });
        }

        if (state != ClerkState.Ready)
            return;

        await Guard(RegisterCommands);

        // Before the features, so that they know which channels they can use.
        ForgetPanels();
        await Guard(CheckChannels);

        foreach (var handler in BecameReady?.GetInvocationList().Cast<Func<Task>>() ?? [])
        {
            // The connection was lost or made anew in the meantime. After the next login everybody is called again.
            if (change != _stateChanges)
                return;

            await Guard(handler);
        }
    }

    /// <summary>
    /// Tells Discord about the commands, once.
    /// </summary>
    private async Task RegisterCommands()
    {
        if (_commandsRegistered)
            return;

        _commandsRegistered = true;
        var discord = Discord;
        try
        {
            await discord.RegisterCommands(_commands.Values.Select(c => c.Command).ToList());
            if (discord == Discord)
                _commandRetry.Worked();
        }
        catch
        {
            // Once more at the next login, or by the heartbeat.
            if (discord == Discord)
            {
                _commandsRegistered = false;
                _commandRetry.Failed();
            }

            throw;
        }
    }

    private Task Raise<T>(Func<T, Task>? raised, T value)
    {
        // Everybody starts at once, so that the next message can't overtake this one.
        var handlers = raised?.GetInvocationList().Cast<Func<T, Task>>() ?? [];
        return Task.WhenAll(handlers.Select(h => Guard(() => h(value))).ToList());
    }

    /// <summary>
    /// Keeps an error away from the main loop, which would stop a server in Debug builds.
    /// </summary>
    private async Task Guard(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
            // The outbox has dropped something that this was waiting for.
        }
        catch (Exception e)
        {
            Log.Error($"Error in the Discord bot:\n{e}");
        }
    }

    private void SayGoodbye()
    {
        if (State != ClerkState.Ready || _goodbyes.Count == 0)
            return;

        var discord = Discord;
        var all = Task.WhenAll(_goodbyes.Values.Select(work => Task.Run(() => work(discord))).ToList());

        // The work never needs this thread, so a plain wait is enough. Unlike Task.Delay it also ends in time if all other threads are busy.
        Task.WaitAny([all], GoodbyeTime);
        if (all.Exception is { } error)
            Log.Warning($"Could not say goodbye on Discord:\n{error}");
    }
}
