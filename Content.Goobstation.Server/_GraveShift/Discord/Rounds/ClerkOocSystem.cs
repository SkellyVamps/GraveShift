// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.Discord.DiscordLink;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Discord.Rounds;

/// <summary>
/// Out-of-character chat between the game and the thread of the round, before and after the round.
/// </summary>
/// <remarks>
/// Staff can write in this chat during a round too, so both ways look at <see cref="ClerkRoundSystem.OpenThread"/> at the moment at which
/// they pass something on, and again after waiting for something.
/// </remarks>
public sealed partial class ClerkOocSystem : EntitySystem
{
    [Dependency] private ClerkRoundSystem _rounds = default!;
    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private DiscordChatLink _chatLink = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    /// <summary>
    /// A line of the game on its way to Discord.
    /// </summary>
    private sealed record Line(ulong Thread, NetUserId? Author, string Text);

    /// <summary>
    /// A message of the bot with one or more lines of the game.
    /// </summary>
    private sealed class Block(ulong thread, List<Line> lines)
    {
        public readonly ulong Thread = thread;
        public readonly List<Line> Lines = lines;

        /// <summary>
        /// Null until it is posted.
        /// </summary>
        public ulong? Message;

        /// <summary>
        /// Whether lines were taken out before it was posted.
        /// </summary>
        public bool Changed;

        public ClerkPost Post => new(string.Join('\n', Lines.Select(l => l.Text)));
    }

    private readonly List<Line> _waiting = new();
    private readonly List<Block> _posted = new();
    private bool _posting;

    /// <summary>
    /// Lines from Discord go one after another, so that none overtakes another while the database is asked.
    /// </summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    public override void Initialize()
    {
        base.Initialize();

        _clerk.MessageReceived += OnDiscordMessage;
        _chatLink.OnGameMessage += OnGameMessage;
        SubscribeLocalEvent<EraseEvent>(OnErase);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.MessageReceived -= OnDiscordMessage;
        _chatLink.OnGameMessage -= OnGameMessage;
    }

    /// <summary>
    /// Whether this is the thread of the round, and the round is not running.
    /// </summary>
    private bool IsOpen(ulong thread) => _rounds.OpenThread == thread && _ticker.RunLevel != GameRunLevel.InRound;

    #region From the game to Discord

    /// <summary>
    /// Called inside the chat. An error here would reach the game, so the work belongs into <see cref="ClerkSystem.Hand"/>.
    /// </summary>
    private void OnGameMessage(string text, string name, ChatChannel channel)
    {
        if (channel != ChatChannel.OOC || _rounds.OpenThread is not { } thread || !IsOpen(thread))
            return;

        NetUserId? author = _players.TryGetSessionByUsername(name, out var session) ? session.UserId : null;
        _clerk.Hand(() =>
        {
            _waiting.AddRange(ClerkChat.FromGame(name, text).Select(line => new Line(thread, author, line)));
            return PostWaiting();
        });
    }

    /// <summary>
    /// Posts what waits. Discord allows only about one message a second, so all that is said while one is under way goes together into
    /// the next. What is still here when the round starts is dropped, and <see cref="ClerkRoundSystem"/> does the same in the outbox.
    /// </summary>
    private async Task PostWaiting()
    {
        if (_posting)
            return;

        _posting = true;
        try
        {
            while (true)
            {
                _waiting.RemoveAll(line => !IsOpen(line.Thread));
                if (_waiting.Count == 0)
                    return;

                await PostBlock(TakeBlock());
            }
        }
        finally
        {
            _posting = false;
        }
    }

    private Block TakeBlock()
    {
        var count = 0;
        var length = -1; // The first line has no line break before it.
        while (count < _waiting.Count && length + 1 + _waiting[count].Text.Length <= ClerkText.MaxLength)
        {
            length += 1 + _waiting[count].Text.Length;
            count++;
        }

        var block = new Block(_waiting[0].Thread, _waiting.GetRange(0, count));
        _waiting.RemoveRange(0, count);
        return block;
    }

    private async Task PostBlock(Block block)
    {
        // Only the lines of this thread can still be removed.
        _posted.RemoveAll(b => b.Thread != block.Thread);
        _posted.Add(block);
        try
        {
            block.Message = await _clerk.Outbox.Send(block.Thread, block.Post, ClerkPatience.DropWhileOffline);
        }
        catch (Exception e) when (e is OperationCanceledException or ClerkException)
        {
            // The connection is gone, or the outbox has written the fault into the log. Chat is not sent later.
            _posted.Remove(block);
            return;
        }

        if (block.Changed)
            Update(block);
    }

    /// <summary>
    /// When staff erase somebody, for example together with a ban, the game removes what they wrote. Their lines on Discord go too.
    /// </summary>
    private void OnErase(ref EraseEvent args)
    {
        var account = args.PlayerNetUserId;
        _waiting.RemoveAll(line => line.Author == account);
        foreach (var block in _posted.ToList())
        {
            if (block.Lines.RemoveAll(line => line.Author == account) == 0)
                continue;

            if (block.Message == null)
                block.Changed = true;
            else
                Update(block);
        }
    }

    private void Update(Block block)
    {
        if (block.Message is not { } message)
            return;

        if (block.Lines.Count > 0)
        {
            _clerk.Outbox.Edit(block.Thread, message, block.Post);
            return;
        }

        _posted.Remove(block);
        _clerk.Outbox.Delete(block.Thread, message);
    }

    #endregion

    #region From Discord to the game

    private async Task OnDiscordMessage(ClerkMessage message)
    {
        // During the round the bot says nothing in the thread, also not to somebody who can write there although it is locked.
        if (!IsOpen(message.Channel))
            return;

        if (!_clerk.Flood.Chat(message.User))
        {
            ClerkChat.Hint(_clerk, message, "clerk-chat-too-fast");
            return;
        }

        await _turn.WaitAsync();
        try
        {
            await PassOn(message);
        }
        finally
        {
            _turn.Release();
        }
    }

    private async Task PassOn(ClerkMessage message)
    {
        var links = await _db.GetDiscordLinksAsync(message.User);
        var main = links.Find(link => link.IsMain);
        var banned = main != null && await _clerk.Rights.IsBanned(message.User);

        // The round can have started in the meantime.
        if (!IsOpen(message.Channel))
            return;

        if (main == null)
        {
            ClerkChat.Hint(_clerk, message, "clerk-chat-need-link");
            return;
        }

        if (banned)
        {
            // Everybody can read this, so it does not say why.
            ClerkChat.Hint(_clerk, message, "clerk-ooc-refused");
            return;
        }

        // The same test as in the game for lines from Discord.
        if (!_cfg.GetCVar(CCVars.OocEnabled) && _cfg.GetCVar(CCVars.DisablingOOCDisablesRelay))
        {
            ClerkChat.Hint(_clerk, message, "clerk-ooc-closed");
            return;
        }

        var text = ClerkText.ToGame(message.Text, message.Names, _cfg.GetCVar(CCVars.ChatMaxMessageLength));
        if (text != string.Empty)
            Say(main, text);
        ClerkChat.HintAtRest(_clerk, message, text);
    }

    private void Say(DiscordLinkInfo link, string text)
    {
        // Nothing is escaped by the game here. The author lets staff remove the lines together with those from the game.
        var line = Loc.GetString("clerk-ooc-line",
            ("name", FormattedMessage.EscapeText(link.PlayerName)),
            ("text", FormattedMessage.EscapeText(text)));
        _chat.ChatMessageToAll(ChatChannel.OOC, text, line, EntityUid.Invalid, hideChat: false, recordReplay: true, author: link.Player);

        var name = link.PlayerName;
        var account = link.Player.ToString();
        _adminLog.Add(LogType.Chat, LogImpact.Low, $"OOC from Discord by {name} (account {account}): {text}");
    }

    #endregion
}
