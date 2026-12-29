// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Chat.Managers;
using Content.Server.Discord.DiscordLink;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Discord.AdminChat;

/// <summary>
/// Admin chat on Discord, both ways. On Discord it takes a confirmed link and the right for admin chat.
/// </summary>
public sealed partial class ClerkAdminChatSystem : EntitySystem
{
    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private DiscordChatLink _chatLink = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>
    /// Lines from Discord go one after another, so that none overtakes another while the database is asked.
    /// </summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    public override void Initialize()
    {
        base.Initialize();

        _clerk.AddChannel(CCVars.AdminChatDiscordChannelId,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages,
            Loc.GetString("clerk-feature-admin-chat"));

        UpdateLink();
        _clerk.StateChanged += OnStateChanged;
        _clerk.MessageReceived += OnDiscordMessage;
        _chatLink.OnGameMessage += OnGameMessage;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.StateChanged -= OnStateChanged;
        _clerk.MessageReceived -= OnDiscordMessage;
        _chatLink.OnGameMessage -= OnGameMessage;
    }

    /// <summary>
    /// The game's own way does not check who writes. With a bot it stays closed, also while the bot is away or has a fault.
    /// </summary>
    private void UpdateLink() => _chatLink.AdminChatByBot = _clerk.IsUsed;

    private void OnStateChanged(ClerkState state) => UpdateLink();

    /// <summary>
    /// Called inside the chat. An error here would reach the game, so the work belongs into <see cref="ClerkSystem.Hand"/>.
    /// </summary>
    private void OnGameMessage(string text, string name, ChatChannel channel)
    {
        // What is said while the bot is away is not sent later.
        if (channel != ChatChannel.AdminChat || !_clerk.ChannelWorks(CCVars.AdminChatDiscordChannelId))
            return;

        _clerk.Hand(() =>
        {
            if (_clerk.Number(CCVars.AdminChatDiscordChannelId) is not { } number)
                return Task.CompletedTask;

            foreach (var line in ClerkChat.FromGame(name, text))
            {
                _clerk.Outbox.Send(number, new ClerkPost(line), ClerkPatience.DropWhileOffline);
            }

            return Task.CompletedTask;
        });
    }

    private async Task OnDiscordMessage(ClerkMessage message)
    {
        if (message.Channel != _clerk.Number(CCVars.AdminChatDiscordChannelId))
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
        // Read anew for each line: a right that was taken away counts at once.
        if (await _clerk.Rights.Get(message.User) is not { } actor)
        {
            ClerkChat.Hint(_clerk, message, "clerk-chat-need-link");
            return;
        }

        if (!actor.Has(AdminFlags.Adminchat))
        {
            if (actor.Unconfirmed)
                ClerkChat.Hint(_clerk, message, "clerk-admin-chat-need-confirm");
            else if (actor.Banned)
                ClerkChat.Hint(_clerk, message, "clerk-banned");
            else
                ClerkChat.Hint(_clerk, message, "clerk-denied", ("right", AdminFlags.Adminchat.ToString()));
            return;
        }

        // The game escapes the text, but not the name. It also writes the line into the admin log.
        var text = ClerkText.ToGame(message.Text, message.Names, _cfg.GetCVar(CCVars.ChatMaxMessageLength));
        if (text != string.Empty)
            _chat.SendHookAdmin(FormattedMessage.EscapeText(actor.Name), text);
        ClerkChat.HintAtRest(_clerk, message, text);
    }
}
