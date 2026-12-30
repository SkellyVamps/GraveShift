// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Server._GraveShift.Discord.Rounds;

/// <summary>
/// The rounds on Discord: one message for each, kept up to date, with a thread for out-of-character chat, a summary, and a ping for
/// those who want to know about a new lobby.
/// </summary>
/// <remarks>
/// It compares the state of the round with what stands on Discord (<see cref="RoundPlan"/>) and acts on the difference. Events only call it
/// early. The database remembers the message as a <see cref="Content.Server.Database.DiscordMessageInfo"/> of the kind <see cref="Kind"/>
/// with the number of the round as its key. "Pinged" there means the ping for the lobby, and "LastHandled" is the summary, so a round
/// without one has not really ended.
/// </remarks>
public sealed partial class ClerkRoundSystem : EntitySystem
{
    /// <summary>
    /// The kind of the messages in the database.
    /// </summary>
    public const string Kind = "round";

    /// <summary>
    /// The key of the role for a new lobby, see <see cref="ClerkSystem.GetRole"/>.
    /// </summary>
    public const string LobbyRole = "lobby";

    /// <summary>
    /// The button with which players give themselves this role or take it back, and the name of the panel it is on.
    /// </summary>
    public const string LobbyButton = "lobby-ping";

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    /// <summary>
    /// How a round ended.
    /// </summary>
    /// <param name="Mode">The mode in words. Null if the game gave no results.</param>
    private sealed record RoundEnd(int Round, TimeSpan Length, string? Mode = null, ClerkPost? Summary = null);

    /// <summary>
    /// The connection that everything from <see cref="_sent"/> to <see cref="_lastPing"/> is about.
    /// </summary>
    private IClerkDiscord? _discord;

    private RoundSent _sent = RoundSent.Nothing;

    /// <summary>
    /// Where the message in <see cref="_sent"/> is. The thread is null if there is none or if somebody has deleted it.
    /// </summary>
    private DiscordMessageInfo? _row;

    /// <summary>
    /// Whether there may be messages of rounds before the last restart that are still open.
    /// </summary>
    private bool _leftovers;

    private DateTimeOffset? _lastPing;

    /// <summary>
    /// The last round that got a message. If that has to be made again, it is no news.
    /// </summary>
    private int _postedRound;

    /// <summary>
    /// The last round for whose lobby the role was pinged.
    /// </summary>
    private int _pingedRound;

    /// <summary>
    /// The rounds that have really begun. A failed start uses up a number too.
    /// </summary>
    private readonly HashSet<int> _started = new();

    private RoundEnd? _end;
    private ClerkRetry _retry = default!;
    private bool _updating;
    private bool _again;

    /// <summary>
    /// The thread that is connected with out-of-character chat now. Null while a round is running, and while there is no thread.
    /// It ends at once when the round starts, before the thread is locked on Discord.
    /// </summary>
    public ulong? OpenThread
    {
        get
        {
            if (_discord != _clerk.Discord || _row?.Thread is not { } thread || _sent.Locked)
                return null;

            return _ticker.RunLevel switch
            {
                // Not the thread of the last round, which stays for a moment after the next lobby has opened.
                GameRunLevel.PreRoundLobby when !IsOldLobby && _sent.Shown is { } shown && !_started.Contains(shown.Round) => thread,
                // The summary comes first.
                GameRunLevel.PostRound when _sent.Summary && _sent.Shown?.Round == _ticker.RoundId => thread,
                _ => null,
            };
        }
    }

    /// <summary>
    /// Whether a new lobby is opening that has no number of its own yet.
    /// </summary>
    private bool IsOldLobby => _ticker.RunLevel == GameRunLevel.PreRoundLobby && _started.Contains(_ticker.RoundId);

    /// <summary>
    /// Writes a line of the server into the thread of the round, also while it is locked because the round is running. Pings nobody.
    /// Without a bot or a thread nothing happens. If the line does not get through, it stands in the log and nothing else fails.
    /// </summary>
    /// <param name="line">Our own text from the locale files. What others have written must have gone through <see cref="ClerkText.ToDiscord"/>.</param>
    public void AddLine(string line)
    {
        if (_discord != _clerk.Discord || _clerk.State != ClerkState.Ready || _row?.Thread is not { } thread)
            return;

        // Posts that still wait when the round starts are dropped, because they are chat of the lobby. This is not.
        _ = _clerk.Outbox.Send(thread, new ClerkPost(ClerkText.Cut(line)), keep: true);
    }

    public override void Initialize()
    {
        base.Initialize();

        _retry = new ClerkRetry(_clerk);
        _clerk.AddChannel(ClerkCVars.RoundChannel,
            ClerkPermissions.ViewChannel
            | ClerkPermissions.SendMessages
            | ClerkPermissions.CreateThreads
            | ClerkPermissions.SendInThreads
            | ClerkPermissions.ManageThreads
            | ClerkPermissions.EmbedLinks,
            Loc.GetString("clerk-feature-rounds"),
            // To ping the role for a new lobby. Members can't mention it, or anybody could ring for all others as often as they like.
            wants: ClerkPermissions.MentionEveryone);
        _clerk.AddRole(LobbyRole, Loc.GetString("clerk-lobby-role"));
        _clerk.AddRoleSetting(CCVars.DiscordRoundEndRoleWebhook, Loc.GetString("clerk-feature-lobby-ping"));
        _clerk.AddPanel(LobbyButton, ClerkCVars.RoundChannel, BuildLobbyPanel);
        _clerk.AddButton(LobbyButton, SwitchLobbyRole);

        UpdateWebhook();
        _clerk.StateChanged += OnStateChanged;
        _clerk.BecameReady += OnReady;
        _clerk.Heartbeat += OnHeartbeat;
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundEndMessageEvent>(OnRoundEnd);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.StateChanged -= OnStateChanged;
        _clerk.BecameReady -= OnReady;
        _clerk.Heartbeat -= OnHeartbeat;
    }

    /// <summary>
    /// The webhook is silent while the bot does its work, also at the first lobby after the start, before the bot can be connected.
    /// </summary>
    private void UpdateWebhook() => _ticker.RoundMessagesByBot = _clerk.Covers(ClerkCVars.RoundChannel);

    private void OnStateChanged(ClerkState state) => UpdateWebhook();

    private Task OnReady()
    {
        UpdateWebhook();
        _retry.Worked();
        return Update();
    }

    private Task OnHeartbeat()
    {
        UpdateWebhook();
        return Update();
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        // Noted without a bot too, because it can come at any time.
        if (args.New == GameRunLevel.InRound)
            _started.Add(_ticker.RoundId);
        else if (args is { New: GameRunLevel.PostRound, Old: GameRunLevel.InRound })
            _end = new RoundEnd(_ticker.RoundId, _ticker.RoundDuration());

        // Chat that has not arrived yet must not come later. This is before the lock, which gets its place in the same queue.
        if (args.New == GameRunLevel.InRound && _sent.Shown?.Level == GameRunLevel.PreRoundLobby && _row?.Thread is { } thread)
            _clerk.Outbox.DropPosts(thread);

        if (_clerk.State != ClerkState.Ready)
            return;

        // What failed in the last phase does not hold up the next one.
        _retry.Worked();

        // Later, because the ticker is in the middle of its work. A new lobby has no number of its own even then, so the heartbeat finds it.
        _clerk.Hand(Update);
    }

    /// <summary>
    /// The command "throwscoreboard" raises this at any time. It only counts after the round, and once for each number.
    /// </summary>
    private void OnRoundEnd(RoundEndMessageEvent args)
    {
        if (!_clerk.IsUsed
            || _ticker.RunLevel != GameRunLevel.PostRound
            || args.RoundId != _ticker.RoundId
            || _end is { Summary: not null } && _end.Round == args.RoundId)
            return;

        // An error here must not keep the others from hearing about the end of the round.
        try
        {
            var mode = GetMode(args);
            _end = new RoundEnd(args.RoundId, args.RoundDuration);
            _end = _end with { Mode = mode, Summary = BuildSummary(mode, TakeSnapshot()) };
        }
        catch (Exception e)
        {
            Log.Error($"Error while making the summary of a round for Discord:\n{e}");
        }
    }

    #region Keeping Discord up to date

    /// <summary>
    /// Brings Discord up to date. Whoever calls while it is at work makes it look once more.
    /// </summary>
    private async Task Update()
    {
        if (_updating)
        {
            _again = true;
            return;
        }

        _updating = true;
        try
        {
            do
            {
                _again = false;
                await UpdateNow();
            } while (_again);
        }
        finally
        {
            _updating = false;
        }
    }

    private async Task UpdateNow()
    {
        if (_discord != _clerk.Discord)
        {
            // Numbers of one connection mean nothing on another.
            _discord = null;
            _sent = RoundSent.Nothing;
            _row = null;
            _postedRound = 0;
            _pingedRound = 0;
            _clerk.SetGoodbye(Kind, null);
        }

        if (_clerk.State != ClerkState.Ready || _retry.IsPause)
            return;

        try
        {
            // The owner chose another channel, or none.
            if (_row is { } old && old.Channel != _clerk.Number(ClerkCVars.RoundChannel))
            {
                await Finish(old, null);
                _sent = RoundSent.Nothing;
                _row = null;
            }

            if (!_clerk.ChannelWorks(ClerkCVars.RoundChannel))
                return;

            if (_discord == null)
            {
                var discord = _clerk.Discord;
                _lastPing = (await _db.GetLatestDiscordMessageAsync(discord.GuildId, Kind, pinged: true))?.CreatedAt;
                _leftovers = true;
                _discord = discord;
            }

            if (_leftovers)
                await CloseLeftovers();

            while (_discord == _clerk.Discord && _clerk.ChannelWorks(ClerkCVars.RoundChannel) && !IsOldLobby)
            {
                // Only the first step, then a new look: the round can have gone on while Discord was working.
                var now = TakeSnapshot();
                var sent = _sent with { Started = _sent.Shown is { } shown && _started.Contains(shown.Round) };
                var pause = TimeSpan.FromMinutes(Math.Max(0, _cfg.GetCVar(ClerkCVars.LobbyPingMinutes)));
                var steps = RoundPlan.Next(now, sent, _clerk.Clock.GetUtcNow(), _lastPing, pause);
                if (steps.Count == 0)
                    break;

                await Do(steps[0], now, steps.Contains(RoundStep.Ping));
            }

            _retry.Worked();
        }
        catch (ClerkException)
        {
            // The outbox has written it into the log.
            _retry.Failed();
        }
        finally
        {
            PrepareGoodbye();
        }
    }

    /// <summary>
    /// Does one step. Afterwards <see cref="_sent"/> or <see cref="_row"/> is another one, so that the same step does not come again.
    /// </summary>
    private async Task Do(RoundStep step, RoundSnapshot now, bool ping)
    {
        switch (step)
        {
            case RoundStep.Post:
                await Post(now, ping);
                break;

            case RoundStep.Edit:
                await Edit(now);
                break;

            case RoundStep.OpenThread:
                await MakeThread(now);
                break;

            case RoundStep.Lock:
                await SetThread(true, null);
                _sent = _sent with { Locked = true };
                break;

            case RoundStep.Unlock:
                await SetThread(false, false);
                _sent = _sent with { Locked = false };
                break;

            case RoundStep.Summary:
                await PostSummary(now);
                break;

            case RoundStep.Close:
                var last = _sent.Shown!;
                var ended = last.Level == GameRunLevel.PostRound || _end?.Round == last.Round;
                if (ended && _end?.Round == last.Round)
                    last = last with { Time = _end.Length };
                await Finish(_row!, BuildClosedMessage(last.Round, last, !ended));
                _sent = RoundSent.Nothing;
                _row = null;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(step), step, "This step never comes first.");
        }
    }

    private async Task Post(RoundSnapshot now, bool ping)
    {
        ulong? role = null;
        if (ping && _postedRound != now.Round)
        {
            role = await GetPingRole();

            // Look again if the round went on meanwhile.
            if (_ticker.RoundId != now.Round || _ticker.RunLevel != now.Level)
                return;
        }

        // The setting can have changed in the meantime.
        if (_clerk.Number(ClerkCVars.RoundChannel) is not { } channel)
            return;

        var post = BuildMessage(now) with { PingRole = role };
        var message = await _clerk.Outbox.Send(channel, post, ClerkPatience.DropWhileOffline);

        var time = _clerk.Clock.GetUtcNow();
        if (role != null)
        {
            _pingedRound = now.Round;
            _lastPing = time;
        }

        _sent = RoundSent.Nothing with { Shown = now, ShownAt = time };
        _row = new DiscordMessageInfo(_clerk.Discord.GuildId, Kind, now.Round.ToString())
        {
            Channel = channel,
            Message = message,
            Round = now.Round,
            // Also if the message had to be made again.
            Pinged = _pingedRound == now.Round,
        };
        _postedRound = now.Round;
        await Save(_row);
    }

    private async Task<ulong?> GetPingRole()
    {
        return _clerk.Number(CCVars.DiscordRoundEndRoleWebhook) ?? await _clerk.GetRole(LobbyRole);
    }

    private async Task Edit(RoundSnapshot now)
    {
        var row = _row!;
        try
        {
            await _clerk.Outbox.Edit(row.Channel, row.Message!.Value, BuildMessage(now), ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            // Somebody has deleted it. A new one comes, with a thread of its own.
            await Finish(row, null);
            _sent = RoundSent.Nothing;
            _row = null;
            return;
        }

        _sent = _sent with { Shown = now, ShownAt = _clerk.Clock.GetUtcNow() };
        if (row.Round == now.Round)
            return;

        // The last start failed, and the message goes on with the next number. The ping stays with the old one, for its time.
        _postedRound = now.Round;
        _row = row with { Key = now.Round.ToString(), Round = now.Round, Pinged = false };
        await Save(_row);
        await Save(row with { State = DiscordMessageState.Closed });
    }

    private async Task MakeThread(RoundSnapshot now)
    {
        var row = _row!;
        var message = row.Message!.Value;
        var name = Loc.GetString("clerk-round-thread", ("round", now.Round.ToString()));
        ulong? thread;
        try
        {
            thread = await _clerk.Outbox.Run(row.Channel,
                discord => discord.OpenThread(row.Channel, name, message),
                ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Rejected)
        {
            // There is one already, if the answer to an earlier try got lost. It has the number of the message.
            // If there is none, the next step finds out.
            thread = message;
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            // The message was deleted.
            _sent = RoundSent.Nothing;
            _row = null;
            return;
        }

        _row = row with { Thread = thread };
        _sent = _sent with { HasThread = true, Locked = false };
        await Save(_row);
    }

    /// <summary>
    /// Changes the thread, if there is one.
    /// </summary>
    private async Task SetThread(bool locked, bool? archived)
    {
        if (_row!.Thread is not { } thread)
            return;

        try
        {
            await _clerk.Outbox.Run(thread, discord => discord.SetThread(thread, locked, archived), ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            await ForgetThread();
        }
    }

    /// <summary>
    /// Somebody has deleted the thread. A message can't get a second one, so this round goes on without.
    /// </summary>
    private Task ForgetThread()
    {
        _row = _row! with { Thread = null };
        return Save(_row);
    }

    private async Task PostSummary(RoundSnapshot now)
    {
        var post = _end is { Summary: { } made } end && end.Round == now.Round ? made : BuildSummary(null, now);
        var row = _row!;
        ulong message;
        try
        {
            message = await _clerk.Outbox.Send(row.Thread ?? row.Channel, post, ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone && row.Thread != null)
        {
            // The next try goes into the channel.
            await ForgetThread();
            return;
        }

        _sent = _sent with { Summary = true };
        _row = row with { LastHandled = message };
        await Save(_row);
    }

    /// <summary>
    /// Ends messages and threads from before a restart, or from a crash.
    /// </summary>
    private async Task CloseLeftovers()
    {
        foreach (var row in await _db.GetOpenDiscordMessagesAsync(_clerk.Discord.GuildId, Kind))
        {
            if (row.Key == _row?.Key)
                continue;

            // With a summary it ended as it should, and the message says so already.
            await Finish(row, row.LastHandled == null && row.Round is { } round ? BuildClosedMessage(round, null, true) : null);
        }

        _leftovers = false;
    }

    /// <summary>
    /// Ends a message and its thread for good. What is gone or forbidden is left as it is, because nobody could do more about it.
    /// </summary>
    /// <param name="last">What the message says from now on. Null leaves it alone.</param>
    private async Task Finish(DiscordMessageInfo row, ClerkPost? last)
    {
        var outbox = _clerk.Outbox;
        if (last != null && row.Message is { } message)
            await Try(() => outbox.Edit(row.Channel, message, last, ClerkPatience.DropWhileOffline));
        if (row.Thread is { } thread)
            await Try(() => outbox.Run(thread, discord => discord.SetThread(thread, true, true), ClerkPatience.DropWhileOffline));

        await Save(row with { State = DiscordMessageState.Closed });
        return;

        async Task Try(Func<Task> work)
        {
            try
            {
                await work();
            }
            catch (ClerkException e) when (e.Kind is not (ClerkErrorKind.Unreachable or ClerkErrorKind.RateLimited))
            {
                // The outbox has written it into the log.
            }
        }
    }

    private Task Save(DiscordMessageInfo row) => _db.SaveDiscordMessageAsync(row, _clerk.Clock.GetUtcNow());

    /// <summary>
    /// If the server stops now, the message must not say for hours that the round is running.
    /// </summary>
    private void PrepareGoodbye()
    {
        if (_row is not { Message: { } message } row || _sent.Shown is not { } shown)
        {
            _clerk.SetGoodbye(Kind, null);
            return;
        }

        var post = BuildClosedMessage(shown.Round, shown, _end?.Round != shown.Round);
        _clerk.SetGoodbye(Kind, async discord =>
        {
            await discord.Edit(row.Channel, message, post);
            if (row.Thread is { } thread)
                await discord.SetThread(thread, true, true);
        });
    }

    #endregion

    /// <summary>
    /// Gives the role for a new lobby to whoever clicked, or takes it back.
    /// </summary>
    private async Task SwitchLobbyRole(ClerkCall call)
    {
        // The button can be older than the setting, see BuildLobbyPanel.
        if (_clerk.Number(CCVars.DiscordRoundEndRoleWebhook) != null)
        {
            await call.Answer(Loc.GetString("clerk-lobby-panel-staff"));
            return;
        }

        if (await _clerk.GetRole(LobbyRole) is not { } role)
        {
            await call.Answer(Loc.GetString("clerk-lobby-role-missing"));
            return;
        }

        var give = !call.Interaction.Roles.Contains(role);
        try
        {
            await _clerk.Outbox.SetRole(call.User, role, give, Loc.GetString("clerk-lobby-role-reason"));
        }
        catch (ClerkException e) when (e.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Forbidden)
        {
            await call.Answer(Loc.GetString("clerk-lobby-role-missing"));
            return;
        }
        catch (Exception e) when (e is ClerkException or OperationCanceledException)
        {
            // Discord did not answer, or the connection was lost.
            await call.Answer(Loc.GetString("clerk-lobby-role-later"));
            return;
        }

        await call.Answer(Loc.GetString(give ? "clerk-lobby-role-given" : "clerk-lobby-role-taken"));
    }
}
