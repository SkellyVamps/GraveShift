// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.Discord.Ahelp;

/// <summary>
/// Admin help on Discord: one thread for each conversation. What staff write there goes to the player.
/// </summary>
/// <remarks>
/// A conversation belongs to one player and one round number, so it goes on from the lobby into the round. The database remembers it as a
/// <see cref="DiscordMessageInfo"/> of the kind <see cref="Kind"/> with the key from <see cref="MakeKey"/>.
/// <para>Lines of the game wait in the database until Discord or a webhook has them. Lines from Discord don't, because the original only
/// goes when the bot has posted it anew.</para>
/// </remarks>
public sealed partial class ClerkAhelpSystem : EntitySystem
{
    /// <summary>
    /// The kind of the threads in the database.
    /// </summary>
    public const string Kind = "ahelp";

    /// <summary>
    /// The button that closes a conversation. Its argument is the key from <see cref="MakeKey"/>.
    /// </summary>
    public const string CloseButton = "ahelp-close";

    /// <summary>
    /// Lines that nobody could take for so long are given up.
    /// </summary>
    private static readonly TimeSpan OldestLine = TimeSpan.FromDays(3);

    private static readonly TimeSpan CleanInterval = TimeSpan.FromHours(1);

    [Dependency] private BwoinkSystem _bwoink = default!;
    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    /// <summary>
    /// The conversations of this round, and older ones until they are closed.
    /// </summary>
    private readonly Dictionary<string, Conversation> _talks = new();

    /// <summary>
    /// Which conversation a channel or thread belongs to. Null for those that have nothing to do with admin help.
    /// </summary>
    private readonly Dictionary<ulong, Task<Conversation?>> _byThread = new();

    /// <summary>
    /// The last piece of work with the database. They run one after another, so that lines keep their order.
    /// </summary>
    private Task _store = Task.CompletedTask;

    /// <summary>
    /// Whether everything that was left from before the start has been read.
    /// </summary>
    private bool _loaded;

    /// <summary>
    /// Lines that were stored before that, but are not from before the start.
    /// </summary>
    private readonly HashSet<int> _own = new();

    /// <summary>
    /// Late answers that the player got, but which are still in the database.
    /// </summary>
    private readonly HashSet<int> _delivered = new();

    private DateTimeOffset _nextClean;
    private DateTimeOffset? _roundEnded;

    /// <summary>
    /// A conversation between a player and staff.
    /// </summary>
    private sealed class Conversation(ClerkSystem clerk, NetUserId player, int round)
    {
        public readonly NetUserId Player = player;
        public readonly int Round = round;
        public readonly string Key = MakeKey(player, round);

        /// <summary>
        /// Name of the player, if it is known yet.
        /// </summary>
        public string? Name;

        /// <summary>
        /// What the database knows about it. Null if there is nothing, or if nobody has looked yet.
        /// </summary>
        public DiscordMessageInfo? Info;

        public bool Looked;

        /// <summary>
        /// What Discord does not have yet, in order.
        /// </summary>
        public readonly List<Line> Waiting = new();

        /// <summary>
        /// Whether somebody is bringing the lines to Discord.
        /// </summary>
        public bool Busy;

        /// <summary>
        /// Always one minute, because a player may be waiting.
        /// </summary>
        public readonly ClerkRetry Retry = new(clerk, ClerkRetry.FirstPause);

        /// <summary>
        /// The lines that are being posted now, or were last.
        /// </summary>
        public IReadOnlyCollection<Line> Posting = [];

        /// <summary>
        /// How many posts of the player were left out at the end, if staff don't know it yet.
        /// </summary>
        public int LeftOut;

        /// <summary>
        /// Whether the lines are on their way to the webhook now.
        /// </summary>
        public bool WithWebhook;

        public readonly ClerkRetry WebhookRetry = new(clerk, ClerkRetry.FirstPause);

        /// <summary>
        /// Set while the thread was already made anew or opened again because it did not take a line.
        /// </summary>
        public bool Repaired;

        /// <summary>
        /// Whether the ping for staff is on its way, but has not arrived yet.
        /// </summary>
        public bool Pinging;

        /// <summary>
        /// The last words, if it is to be closed.
        /// </summary>
        public string? Closing;

        /// <summary>
        /// When it was opened, or opened again.
        /// </summary>
        public DateTimeOffset Opened;

        /// <summary>
        /// The time in which the webhook had it, if the thread does not say so yet.
        /// </summary>
        public (DateTimeOffset From, DateTimeOffset To)? Elsewhere;

        /// <summary>
        /// Whether staff know that the player has left.
        /// </summary>
        public bool ToldAbsent;

        /// <summary>
        /// Whether staff may have written something that the bot did not hear.
        /// </summary>
        public bool Behind;

        public readonly ClerkRetry BehindRetry = new(clerk);

        /// <summary>
        /// The last message from Discord that is or was worked on. They are handled one after another.
        /// </summary>
        public Task Inbox = Task.CompletedTask;

        /// <summary>
        /// Set when the feature was switched off or got another channel. Then nothing more happens here.
        /// </summary>
        public bool Forgotten;
    }

    /// <summary>
    /// A line on its way to Discord.
    /// </summary>
    /// <param name="text">Finished for Discord.</param>
    private sealed class Line(string text, DateTimeOffset time)
    {
        public readonly string Text = text;
        public readonly DateTimeOffset Time = time;

        /// <summary>
        /// Whether nobody in the game could answer it.
        /// </summary>
        public bool Unanswered { get; set; }

        /// <summary>
        /// Whether the player wrote it since the start of the server. Of these, some can be left out if there are too many.
        /// </summary>
        public bool FromPlayer { get; init; }

        /// <summary>
        /// Whether it is kept in the database, and goes to the webhook if the bot is away.
        /// </summary>
        public bool Stored { get; init; }

        /// <summary>
        /// Its number there, once it has one.
        /// </summary>
        public int? Id { get; set; }

        /// <summary>
        /// The message from Discord that this line replaces.
        /// </summary>
        public ulong? Original { get; set; }
    }

    public override void Initialize()
    {
        base.Initialize();

        _clerk.AddChannel(ClerkCVars.AhelpChannel,
            ClerkPermissions.ViewChannel
            | ClerkPermissions.SendMessages
            | ClerkPermissions.CreateThreads
            | ClerkPermissions.SendInThreads
            | ClerkPermissions.ManageThreads
            | ClerkPermissions.ReadHistory,
            Loc.GetString("clerk-feature-ahelp"),
            // To delete the staff's own lines after posting them again under the name in the game, and to ping the staff role.
            wants: ClerkPermissions.ManageMessages | ClerkPermissions.MentionEveryone);
        _clerk.AddRoleSetting(CCVars.DiscordAhelpMention, Loc.GetString("clerk-feature-ahelp-ping"));

        // Admin help goes on while the stop switch is on.
        _clerk.AddButton(CloseButton, OnCloseClick, new ClerkRoute { Need = AdminFlags.Adminhelp, WhileStopped = true });

        _clerk.StateChanged += OnStateChanged;
        _clerk.BecameReady += OnReady;
        _clerk.Heartbeat += OnHeartbeat;
        _clerk.MessageReceived += OnDiscordMessage;
        _players.PlayerStatusChanged += OnPlayerStatus;
        Subs.CVar(_cfg, ClerkCVars.AhelpChannel, _ => Forget());
        SubscribeLocalEvent<AHelpMessageEvent>(OnGameMessage);
        SubscribeLocalEvent<AHelpNoticeEvent>(OnGameNotice);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        UpdateRelay();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.StateChanged -= OnStateChanged;
        _clerk.BecameReady -= OnReady;
        _clerk.Heartbeat -= OnHeartbeat;
        _clerk.MessageReceived -= OnDiscordMessage;
        _players.PlayerStatusChanged -= OnPlayerStatus;
    }

    /// <summary>
    /// The key of a conversation in the database.
    /// </summary>
    public static string MakeKey(NetUserId player, int round) => $"{MakeKeyStart(player)}{round}";

    /// <summary>
    /// What the keys of all conversations of a player start with, to find the last one.
    /// </summary>
    public static string MakeKeyStart(NetUserId player) => $"{player.UserId:N}/";

    private static (NetUserId Player, int Round)? ReadKey(string key)
    {
        var parts = key.Split('/');
        return parts.Length == 2
            && Guid.TryParseExact(parts[0], "N", out var player)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var round)
                ? (new NetUserId(player), round)
                : null;
    }

    /// <summary>
    /// Whether admin help on Discord is switched on, also while the bot is away.
    /// </summary>
    private bool IsOn => _clerk.IsUsed && _clerk.Number(ClerkCVars.AhelpChannel) != null;

    private DateTimeOffset Now => _clerk.Clock.GetUtcNow();

    /// <summary>
    /// Tells admin help who brings its lines to Discord: the bot, soon the bot, or the webhooks.
    /// </summary>
    private void UpdateRelay()
    {
        _bwoink.BotKeepsAnswers = IsOn;
        if (_clerk.ChannelWorks(ClerkCVars.AhelpChannel))
            _bwoink.BotRelay = BwoinkBotRelay.On;
        else
            _bwoink.BotRelay = _clerk.Covers(ClerkCVars.AhelpChannel) ? BwoinkBotRelay.Waiting : BwoinkBotRelay.Off;
    }

    private void OnStateChanged(ClerkState state)
    {
        UpdateRelay();

        // Already now, so that a line which comes in before the bot has caught up does not hide the ones before it.
        foreach (var talk in _talks.Values)
        {
            talk.Behind = true;
        }
    }

    private async Task OnReady()
    {
        UpdateRelay();
        if (!IsOn)
            return;

        _mayDelete = true;
        await LoadRest();
        foreach (var talk in _talks.Values)
        {
            talk.Retry.Worked();
            talk.BehindRetry.Worked();
            talk.WebhookRetry.Worked();
        }

        await Tend();
    }

    private async Task OnHeartbeat()
    {
        UpdateRelay();
        if (!IsOn)
            return;

        await LoadRest();
        if (Now >= _nextClean)
        {
            _nextClean = Now + CleanInterval;
            await GiveUpOldLines();
        }

        if (_bwoink.WebhookAllowed)
            PassToWebhook();
        else
            await Tend();
    }

    /// <summary>
    /// Looks after every conversation: what staff wrote while the bot was away, lines that wait, and the end of the round.
    /// </summary>
    private async Task Tend()
    {
        foreach (var talk in _talks.Values.ToList())
        {
            if (!_clerk.ChannelWorks(ClerkCVars.AhelpChannel))
                return;

            // First, since staff may have answered in a round that is over by now.
            if (talk.Behind && !talk.BehindRetry.IsPause)
                await Queue(talk, () => CatchUp(talk));

            var closed = talk.Info is not { State: DiscordMessageState.Open };
            if (!closed && !talk.Behind && talk.Closing == null && IsOver(talk))
                talk.Closing = Loc.GetString("clerk-ahelp-closed-round");

            Send(talk);
            if (closed && talk.Round != _ticker.RoundId && talk is { Busy: false, WithWebhook: false, Waiting.Count: 0, LeftOut: 0, Inbox.IsCompleted: true })
                Remove(talk);
        }
    }

    private bool IsOver(Conversation talk)
    {
        if (talk.Round != _ticker.RoundId)
            return true;

        if (_ticker.RunLevel != GameRunLevel.PostRound || _roundEnded is not { } ended)
            return false;

        // Whoever wrote again after that gets the same time once more.
        var since = talk.Opened > ended ? talk.Opened : ended;
        return Now - since >= TimeSpan.FromMinutes(Math.Max(0, _cfg.GetCVar(ClerkCVars.AhelpCloseMinutes)));
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        _roundEnded = args.New == GameRunLevel.PostRound ? Now : null;
    }

    #region Conversations

    private Conversation GetTalk(NetUserId player, int round)
    {
        var key = MakeKey(player, round);
        if (!_talks.TryGetValue(key, out var talk))
            _talks[key] = talk = new Conversation(_clerk, player, round) { Opened = Now };
        return talk;
    }

    /// <summary>
    /// A conversation that the database knows.
    /// </summary>
    private Conversation? GetTalk(DiscordMessageInfo info)
    {
        if (info.Kind != Kind || ReadKey(info.Key) is not var (player, round))
            return null;

        var talk = GetTalk(player, round);
        if (!talk.Looked)
        {
            talk.Looked = true;
            talk.Info = info;

            // What was written in a closed one while nobody listened is too old to be passed on.
            talk.Behind = info.State == DiscordMessageState.Open;
            Register(talk);
        }

        return talk;
    }

    private void Register(Conversation talk)
    {
        if (!talk.Forgotten && (talk.Info?.Thread ?? talk.Info?.Message) is { } thread)
            _byThread[thread] = Task.FromResult<Conversation?>(talk);
    }

    private void Unregister(Conversation talk)
    {
        if (talk.Info?.Thread is { } thread)
            _byThread.Remove(thread);
    }

    private void Remove(Conversation talk)
    {
        Unregister(talk);
        _talks.Remove(talk.Key);
    }

    /// <summary>
    /// The conversation of a thread, or null if it is something else. The database is asked once for each channel.
    /// </summary>
    private Task<Conversation?> FindTalk(ulong thread)
    {
        if (!_byThread.TryGetValue(thread, out var found) || found.IsFaulted || found.IsCanceled)
            _byThread[thread] = found = Look();
        return found;

        async Task<Conversation?> Look()
        {
            var info = await _db.GetDiscordMessageByThreadAsync(_clerk.Discord.GuildId, thread);
            return info == null ? null : GetTalk(info);
        }
    }

    /// <summary>
    /// Looks once whether the database knows this conversation.
    /// </summary>
    private async Task Look(Conversation talk)
    {
        if (talk.Looked)
            return;

        var info = await _db.GetDiscordMessageAsync(_clerk.Discord.GuildId, Kind, talk.Key);
        if (talk.Looked)
            return;

        talk.Looked = true;
        talk.Info = info;
        talk.Behind |= info?.State == DiscordMessageState.Open;
        Register(talk);
    }

    private Task Change(Conversation talk, Func<DiscordMessageInfo, DiscordMessageInfo> change)
    {
        talk.Info = change(talk.Info!);

        // The newest state, whatever has changed until it is its turn.
        return Store(() => _db.SaveDiscordMessageAsync(talk.Info!, Now));
    }

    private async Task<string> GetName(Conversation talk)
    {
        if (talk.Name is { } known)
            return known;

        if (_players.TryGetSessionById(talk.Player, out var session))
            talk.Name = session.Name;
        else if (await _db.GetPlayerRecordByUserId(talk.Player) is { } record)
            talk.Name ??= record.LastSeenUserName;

        return talk.Name ?? talk.Player.ToString();
    }

    private static string Clean(string name) => ClerkText.Cut(ClerkText.ToDiscord(ClerkText.OneLine(name)), 100);

    #endregion

    #region Database

    /// <summary>
    /// Does work with the database after all that was handed in before. An error is logged and does not reach the caller.
    /// </summary>
    private Task Store(Func<Task> work)
    {
        return _store = Run(_store);

        async Task Run(Task before)
        {
            await before;
            try
            {
                await work();
            }
            catch (Exception e)
            {
                Log.Error($"The database did not keep something of admin help on Discord:\n{e}");
            }
        }
    }

    /// <summary>
    /// Reads once what was left when the server stopped: open conversations, and lines that Discord does not have yet.
    /// </summary>
    private async Task LoadRest()
    {
        if (_loaded)
            return;

        await Store(async () =>
        {
            if (_loaded)
                return;

            var open = await _db.GetOpenDiscordMessagesAsync(_clerk.Discord.GuildId, Kind);
            var lines = await _db.GetAhelpOutboxAsync();
            foreach (var info in open)
            {
                GetTalk(info);
            }

            // Before those that came in since the start.
            foreach (var line in lines.Where(l => l.ThreadKind == Kind && !_own.Contains(l.Id)).Reverse())
            {
                GetTalk(line.Player, line.Round).Waiting.Insert(0, new Line(line.Text, line.CreatedAt)
                {
                    Unanswered = line.Unanswered,
                    Stored = true,
                    Id = line.Id,
                });
            }

            _own.Clear();
            _loaded = true;
        });
    }

    /// <summary>
    /// Starts afresh when the setting changes. Everything that counts is in the database.
    /// </summary>
    private void Forget()
    {
        foreach (var talk in _talks.Values)
        {
            talk.Forgotten = true;
        }

        _talks.Clear();
        _byThread.Clear();
        _own.Clear();
        _loaded = false;
        UpdateRelay();
    }

    private async Task GiveUpOldLines()
    {
        var before = Now - OldestLine;
        var count = 0;
        await Store(async () => count = await _db.DeleteOldAhelpOutboxAsync(before));
        foreach (var talk in _talks.Values)
        {
            talk.Waiting.RemoveAll(line => line.Time < before);
        }

        if (count > 0)
            Log.Warning($"{count} lines of admin help could not be brought to Discord for {OldestLine.TotalDays} days. They were deleted.");
    }

    #endregion
}
