// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._GraveShift.Discord;
using NetCord;
using NetCord.Gateway;
using NetCord.Rest;
using DiscordInteraction = NetCord.Interaction; // "Interaction" alone is a namespace of the game

// ReSharper disable once CheckNamespace
namespace Content.Server.Discord.DiscordLink;

// What the Night Clerk needs from the connection: it is kept up, it is known how it stands, and more than messages comes in.
public sealed partial class DiscordLink
{
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);

    /// <summary>
    /// One try to connect may take so long.
    /// </summary>
    private static readonly TimeSpan ConnectTime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Discord answers a sign of life about every 41 seconds. After such a silence the connection is dead, even if nobody noticed.
    /// </summary>
    private static readonly TimeSpan ReadySilence = TimeSpan.FromMinutes(3);

    /// <summary>
    /// The same while the library connects again. It waits up to a minute between two tries, and one try can take a while.
    /// </summary>
    private static readonly TimeSpan OtherSilence = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(15);

    private readonly object _stateLock = new();
    private volatile ClerkState _state = ClerkState.Off;
    private long _lastSign;
    private ulong _applicationId;
    private CancellationTokenSource? _stop;

    public ClerkState State => _state;

    /// <summary>
    /// The Discord server from the settings, 0 if none is set.
    /// </summary>
    public ulong GuildId => Volatile.Read(ref _guildId);

    /// <summary>
    /// Requests to Discord, or null if there is no bot. They also work while the connection for events is down.
    /// </summary>
    internal RestClient? Rest => _client?.Rest;

    /// <summary>
    /// The number of the bot, 0 if there is none.
    /// </summary>
    internal ulong BotId => _client?.Id ?? 0;

    /// <summary>
    /// The number under which commands are registered, 0 before the first login.
    /// </summary>
    internal ulong ApplicationId => Volatile.Read(ref _applicationId);

    /// <summary>
    /// What the library knows of our Discord server. Good for names, but the list of members is never complete.
    /// </summary>
    internal Guild? Guild => _client?.Cache.Guilds.GetValueOrDefault(GuildId);

    // All of these come on threads of the network, which has to wait for whoever listens.

    /// <summary>
    /// The state after a change, and <see cref="ClerkState.Ready"/> after each login or resumed connection.
    /// </summary>
    internal event Action<ClerkState>? StateChanged;

    /// <summary>
    /// Commands, clicks, choices and forms on our Discord server.
    /// </summary>
    internal event Action<DiscordInteraction>? InteractionReceived;

    internal event Action<ClerkMemberChange>? MemberChanged;

    private void StartClerk(GatewayClient client)
    {
        client.Connecting += OnSign;
        client.Connect += OnSign;
        client.LatencyUpdate += _ => OnSign();
        client.Ready += OnReady;
        client.Resume += OnResume;
        client.Disconnect += OnDisconnect;
        client.Close += OnClose;
        client.InteractionCreate += OnInteraction;
        client.GuildUserAdd += OnMemberAdded;
        client.GuildUserUpdate += OnMemberUpdated;
        client.GuildUserRemove += OnMemberRemoved;

        SetState(ClerkState.Connecting);
        _stop = new CancellationTokenSource();
        var stop = _stop.Token;
        Task.Run(() => KeepConnected(client, stop));
    }

    private void StopClerk()
    {
        _stop?.Cancel();
        SetState(ClerkState.Off);
    }

    #region Connection

    private async Task KeepConnected(GatewayClient client, CancellationToken stop)
    {
        try
        {
            do
            {
                await Connect(client, stop);
            } while (await IsDead(client, stop));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            _sawmill.Error($"The connection to Discord is no longer watched because of an error:\n{e}");
        }
    }

    /// <summary>
    /// Tries until there is a connection. The library only connects again by itself after it worked once.
    /// </summary>
    private async Task Connect(GatewayClient client, CancellationToken stop)
    {
        for (var pause = FirstPause;; pause = pause * 2 < LongestPause ? pause * 2 : LongestPause)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(ConnectTime);
                await client.StartAsync(cancellationToken: limit.Token);
                _sawmill.Info("Connected to Discord.");
                return;
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                // It can have got half way, and then it would refuse to start again.
                client.Abort();

                // The first time as an error, then the owner knows.
                _sawmill.Log(pause == FirstPause ? LogLevel.Error : LogLevel.Warning,
                    $"Failed to connect to Discord! The next try is in {pause.TotalSeconds:0} seconds.\n{e}");
            }

            await Task.Delay(pause, stop);
        }
    }

    /// <summary>
    /// Waits until the connection has to be made anew. False if Discord does not want the bot, so that trying again is of no use.
    /// </summary>
    private async Task<bool> IsDead(GatewayClient client, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(WatchInterval);
        while (await timer.WaitForNextTickAsync(stop))
        {
            var state = State;
            if (state == ClerkState.Refused)
                return false;

            var silence = TimeSpan.FromMilliseconds(Environment.TickCount64 - Volatile.Read(ref _lastSign));
            if (silence < (state == ClerkState.Ready ? ReadySilence : OtherSilence))
                continue;

            _sawmill.Warning($"Discord has been silent for {silence.TotalSeconds:0} seconds, connecting anew.");
            client.Abort();
            SetState(ClerkState.Connecting);
            return true;
        }

        return false;
    }

    private void SetState(ClerkState state)
    {
        // The lock keeps the order: whoever listens must hear the newest state last.
        lock (_stateLock)
        {
            if (_state == state && state != ClerkState.Ready)
                return;

            // Closing the connection for good must not look like a lost one.
            if (state != ClerkState.Off && _stop?.IsCancellationRequested == true)
                return;

            _state = state;
            StateChanged?.Invoke(state);
        }
    }

    private ValueTask OnSign()
    {
        Volatile.Write(ref _lastSign, Environment.TickCount64);
        return default;
    }

    private ValueTask OnReady(ReadyEventArgs args)
    {
        OnSign();
        Volatile.Write(ref _applicationId, args.ApplicationId);
        _sawmill.Info("Discord client ready.");
        if (!args.GuildIds.Contains(GuildId))
            _sawmill.Error("The bot is not on the Discord server that \"discord.guild_id\" names. Invite it there, or correct the number.");

        SetState(ClerkState.Ready);
        return default;
    }

    private ValueTask OnResume()
    {
        OnSign();
        SetState(ClerkState.Ready);
        return default;
    }

    private ValueTask OnDisconnect(DisconnectEventArgs args)
    {
        if (args.Reconnect)
        {
            SetState(ClerkState.Connecting);
            return default;
        }

        _sawmill.Error("Discord refused the bot, and it will not try again before the server restarts. Either \"discord.token\" is wrong, "
                       + "or \"Server Members Intent\" and \"Message Content Intent\" are not both switched on for the bot in Discord's developer portal.");
        SetState(ClerkState.Refused);
        return default;
    }

    // When Discord asks for a new connection, the library only says "closed" and not "disconnected".
    private ValueTask OnClose()
    {
        SetState(ClerkState.Connecting);
        return default;
    }

    #endregion

    #region What comes in

    /// <summary>
    /// Whether a message comes from our Discord server. Others and private messages are nothing to us.
    /// </summary>
    private bool IsOurs(Message message) => message.GuildId == GuildId;

    private ValueTask OnInteraction(DiscordInteraction interaction)
    {
        if (interaction.GuildId == GuildId)
            InteractionReceived?.Invoke(interaction);
        return default;
    }

    private ValueTask OnMemberAdded(GuildUser user) => RaiseMember(user, ClerkMemberChangeKind.Joined);

    private ValueTask OnMemberUpdated(GuildUser user)
    {
        // The library still has the member as they were before. Often only the name or the picture is new.
        if (user.GuildId == GuildId
            && Guild?.Users.GetValueOrDefault(user.Id) is { } before
            && NetCordMapping.ToSet(before.RoleIds).SetEquals(user.RoleIds))
        {
            return default;
        }

        return RaiseMember(user, ClerkMemberChangeKind.Changed);
    }

    private ValueTask RaiseMember(GuildUser user, ClerkMemberChangeKind kind)
    {
        if (user.GuildId == GuildId)
            MemberChanged?.Invoke(new ClerkMemberChange(user.Id, kind, NetCordMapping.ToSet(user.RoleIds)));
        return default;
    }

    private ValueTask OnMemberRemoved(GuildUserRemoveEventArgs args)
    {
        if (args.GuildId == GuildId)
            MemberChanged?.Invoke(new ClerkMemberChange(args.User.Id, ClerkMemberChangeKind.Left, NetCordMapping.ToSet([])));
        return default;
    }

    #endregion
}
