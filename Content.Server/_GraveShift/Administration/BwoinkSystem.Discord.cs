// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common.CCVar;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Administration.Systems;

/// <summary>
/// Whether the Discord bot carries admin help to Discord.
/// </summary>
public enum BwoinkBotRelay : byte
{
    /// <summary>
    /// There is no bot, or it is away. The webhooks do it, as far as they are set.
    /// </summary>
    Off,

    /// <summary>
    /// The bot has only just lost its connection, or the server has just started. It keeps the lines itself for now, so the webhooks stay
    /// silent, but nobody on Discord can read them yet.
    /// </summary>
    Waiting,

    /// <summary>
    /// The bot is there. The webhooks are silent.
    /// </summary>
    On,
}

/// <summary>
/// Raised once for each line of admin help after everybody in the game got it, also for lines that come from Discord.
/// </summary>
/// <param name="Line">The line as it came in. <see cref="BwoinkParams.FromBot"/> tells whether the bot itself passed it on.</param>
/// <param name="Received">Whether the player was in the game. An admin-only line is never shown to them, wherever they are.</param>
/// <param name="ActiveStaff">How many staff who can answer are in the game and not away from the keyboard.</param>
/// <param name="Color">The colour of a staff member's name, as it is written in markup.</param>
/// <param name="ByWebhook">Whether the webhook takes this line to Discord. Then the bot must not.</param>
public sealed class AHelpMessageEvent(BwoinkParams line, bool received, int activeStaff, string color, bool byWebhook) : EntityEventArgs
{
    public readonly BwoinkParams Line = line;
    public readonly bool Received = received;
    public readonly int ActiveStaff = activeStaff;
    public readonly string Color = color;
    public readonly bool ByWebhook = byWebhook;

    /// <summary>
    /// Whose conversation it is.
    /// </summary>
    public NetUserId Player => Line.Message.UserId;

    /// <summary>
    /// Whether staff wrote it, in the game or on Discord. Staff who ask for help themselves are players here.
    /// </summary>
    public bool FromStaff => Line.SenderId != Player;
}

/// <summary>
/// Raised when staff are told that a player with a conversation came back, left or was banned. It is never an answer to the player.
/// </summary>
/// <param name="Text">What happened, without the name, such as "has disconnected.".</param>
/// <param name="ByWebhook">Whether the webhook takes it to Discord. Then the bot must not.</param>
public sealed class AHelpNoticeEvent(NetUserId player, string name, string text, PlayerStatusType kind, bool byWebhook) : EntityEventArgs
{
    public readonly NetUserId Player = player;
    public readonly string Name = name;
    public readonly string Text = text;
    public readonly PlayerStatusType Kind = kind;
    public readonly bool ByWebhook = byWebhook;
}

// Admin help between the game and the Discord bot.
public sealed partial class BwoinkSystem
{
    /// <summary>
    /// What <see cref="PassToWebhook"/> puts into one embed at most. It leaves room for the link at its beginning.
    /// </summary>
    private const int MaxPassedLength = DescriptionMax - 300;

    private BwoinkBotRelay _botRelay;

    /// <summary>
    /// Set by the bot. As long as nobody sets it, everything is as without a bot.
    /// </summary>
    [ViewVariables]
    public BwoinkBotRelay BotRelay
    {
        get => _botRelay;
        set
        {
            var before = HasDiscordRelay;
            _botRelay = value;
            if (before != HasDiscordRelay)
                RaiseNetworkEvent(new BwoinkDiscordRelayUpdated(HasDiscordRelay));
        }
    }

    /// <summary>
    /// Whether staff on Discord see what players write, through the bot or a webhook. Players are told so.
    /// </summary>
    public bool HasDiscordRelay => _botRelay == BwoinkBotRelay.On || !string.IsNullOrWhiteSpace(_webhookUrl);

    /// <summary>
    /// Whether the webhook for admin help takes lines now. The one for unanswered admin help goes with it.
    /// </summary>
    public bool WebhookAllowed => _botRelay == BwoinkBotRelay.Off && _webhookUrl != string.Empty;

    /// <summary>
    /// Whether the bot keeps answers of staff for players who are not in the game yet, and hands them over when they are. Set by the bot.
    /// </summary>
    [ViewVariables]
    public bool BotKeepsAnswers { get; set; }

    /// <summary>
    /// Passes on what staff wrote on Discord, to the player and to the staff in the game. The caller has checked who it is and their right.
    /// </summary>
    /// <param name="player">Whose conversation it is.</param>
    /// <param name="text">As it was written. It is escaped here.</param>
    /// <param name="sender">The linked game account.</param>
    /// <param name="name">Its name, not escaped.</param>
    /// <param name="admin">Its rights and title. Somebody who stepped down in the game counts like anybody else.</param>
    /// <param name="color">From <see cref="GetStaffColor"/>.</param>
    /// <param name="adminOnly">Whether only staff may see it.</param>
    /// <remarks>The <see cref="AHelpMessageEvent"/> that this raises tells whether the player got it.</remarks>
    public void SendFromDiscord(NetUserId player, string text, NetUserId sender, string name, AdminData admin, string color, bool adminOnly)
    {
        var active = new AdminData
        {
            Active = true,
            Stealth = admin.Stealth,
            Title = admin.Title,
            Flags = admin.Flags,
        };

        // It is on Discord already, so no webhook.
        OnBwoinkInternal(new BwoinkParams(
            new BwoinkTextMessage(player, sender, text, adminOnly: adminOnly),
            sender,
            active,
            name,
            null,
            userOnly: false,
            sendWebhook: false,
            fromWebhook: true,
            roleColor: color)
        {
            FromBot = true,
        });
    }

    /// <summary>
    /// The colour that the name of this account has in admin help, as it is written in markup.
    /// </summary>
    public async Task<string> GetStaffColor(NetUserId user, CancellationToken cancel = default)
    {
        if (!_config.GetCVar(GoobCVars.UseAdminOOCColorInBwoinks))
            return _config.GetCVar(GoobCVars.AdminBwoinkColor);

        var preferences = _preferencesManager.GetPreferencesOrNull(user) ?? await _dbManager.GetPlayerPreferencesAsync(user, cancel);
        return preferences?.AdminOOCColor.ToHex() ?? _config.GetCVar(GoobCVars.AdminBwoinkColor);
    }

    /// <summary>
    /// Gives a player an answer that was written while they were away. Nobody else gets it, and no event is raised.
    /// </summary>
    /// <param name="player">Who gets it.</param>
    /// <param name="answer">Never one that only staff may see.</param>
    /// <param name="now">The time of the bot. The player is told how long ago it was written.</param>
    /// <returns>False if the player is not in the game. Then nothing was sent.</returns>
    public bool DeliverLater(NetUserId player, LateAhelpAnswer answer, DateTimeOffset now)
    {
        if (!_playerManager.TryGetSessionById(player, out var session) || session.Status != SessionStatus.InGame)
            return false;

        var name = FormattedMessage.EscapeText(answer.Name);
        if (_overrideClientName != string.Empty)
            name = _overrideClientName;
        if (answer.Title is { } title)
            name = $"[bold]\\[{FormattedMessage.EscapeText(title)}\\][/bold] {name}";

        var prefix = answer.FromDiscord ? DiscordPrefix : string.Empty;
        var age = FormattedMessage.EscapeText(GetAge(now - answer.SentAt));
        var text = $" {prefix}[color={answer.Color}]{name}[/color] [color=gray]{age}[/color]: {FormattedMessage.EscapeText(answer.Text)}";
        RaiseNetworkEvent(new BwoinkTextMessage(player, answer.Sender, text), session.Channel);
        return true;
    }

    /// <summary>
    /// Whether a message of this player is on its way to the webhook now. Then <see cref="PassToWebhook"/> takes nothing.
    /// </summary>
    public bool IsRelaying(NetUserId player) => _processingChannels.Contains(player);

    /// <summary>
    /// Hands lines to the webhook that the bot could not bring to Discord itself. It also works while an empty server is paused.
    /// </summary>
    /// <param name="player">Whose conversation it is.</param>
    /// <param name="lines">All that wait, in order, finished for Discord.</param>
    /// <param name="unanswered">Whether nobody in the game could answer one of them. Then the webhook for unanswered admin help says so.</param>
    /// <returns>
    /// How many of the lines Discord has now, counted from the first. The others were not taken: the webhook is not set or did not work, or
    /// the bot is there.
    /// </returns>
    public async Task<int> PassToWebhook(NetUserId player, IReadOnlyList<string> lines, bool unanswered)
    {
        if (!WebhookAllowed || !_processingChannels.Add(player))
            return 0;

        var taken = 0;
        try
        {
            while (taken < lines.Count && WebhookAllowed)
            {
                // Everything in one queue goes into one embed.
                var queue = new Queue<DiscordRelayedData>();
                var length = 0;
                foreach (var line in lines.Skip(taken))
                {
                    length += line.Length + 1;
                    if (queue.Count > 0 && length > MaxPassedLength)
                        break;

                    // The first ones ring, so that it is done only once.
                    queue.Enqueue(new DiscordRelayedData { Message = line, Receivers = !unanswered || taken > 0 });
                }

                var count = queue.Count;
                if (!await RelayPassedLines(player, queue))
                    break;

                taken += count;
            }
        }
        finally
        {
            _processingChannels.Remove(player);
        }

        return taken;
    }

    /// <returns>Whether Discord has the lines. If not, everything is as it was, so that they can be tried again.</returns>
    private async Task<bool> RelayPassedLines(NetUserId player, Queue<DiscordRelayedData> lines)
    {
        var before = _relayMessages.GetValueOrDefault(player);
        var (text, level) = (before?.Description, before?.LastRunLevel);
        var arrived = false;
        try
        {
            await ProcessQueue(player, lines, () => arrived = true);
        }
        catch (Exception e)
        {
            LogRelayError(e);
        }

        if (arrived)
            return true;

        if (before != null)
        {
            before.Description = text!;
            before.LastRunLevel = level!.Value;
        }

        // A new embed that got no answer still has the lines in it.
        if (_relayMessages.TryGetValue(player, out var after) && after != before)
        {
            if (before == null)
                _relayMessages.Remove(player);
            else
                _relayMessages[player] = before;
        }

        return false;
    }

    private string DiscordPrefix => $"{Loc.GetString("clerk-ahelp-flag")} ";

    /// <summary>
    /// What stands in front of a line from Discord.
    /// </summary>
    private string GetDiscordPrefix(BwoinkParams line)
    {
        return line.FromBot ? DiscordPrefix : _config.GetCVar(GoobCVars.DiscordReplyPrefix);
    }

    private string GetAge(TimeSpan age)
    {
        if (age < TimeSpan.FromHours(1))
            return Loc.GetString("clerk-ahelp-late-minutes", ("count", Math.Max(1, (int) age.TotalMinutes)));

        return age < TimeSpan.FromDays(1)
            ? Loc.GetString("clerk-ahelp-late-hours", ("count", (int) age.TotalHours))
            : Loc.GetString("clerk-ahelp-late-days", ("count", (int) age.TotalDays));
    }

    /// <summary>
    /// Whether the player gets this answer later instead of now: somebody who is still loading or waiting for a free place would read it twice.
    /// </summary>
    private bool IsKeptForLater(BwoinkParams line, ICommonSession session)
    {
        return BotKeepsAnswers && line.SenderId != line.Message.UserId && session.Status != SessionStatus.InGame;
    }

    private void RaiseMessageEvent(BwoinkParams line, ICommonSession? session, string color)
    {
        // Mentors, as in OnBwoinkInternal.
        if (line.SenderAdmin?.Flags == AdminFlags.Adminhelp)
            color = "purple";

        RaiseLocalEvent(new AHelpMessageEvent(line,
            session?.Status == SessionStatus.InGame,
            GetNonAfkAdmins().Count,
            color,
            WebhookAllowed && line.SendWebhook));
    }
}
