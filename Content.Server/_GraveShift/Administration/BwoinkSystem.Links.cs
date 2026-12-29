// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server.Discord;
using Robust.Shared.Network;

namespace Content.Server.Administration.Systems;

// Links in the Discord relay to messages that were sent earlier.
public sealed partial class BwoinkSystem
{
    /// <summary>
    /// Finds out which Discord server and channel the relay writes to, for links to its messages. An address that does
    /// not answer as Discord does is still used, only without links.
    /// </summary>
    private async Task UpdateWebhookData(string url, bool custom)
    {
        WebhookData? data = null;
        try
        {
            data = await GetWebhookData(url, custom ? LogLevel.Warning : LogLevel.Error);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or OperationCanceledException or UriFormatException or NotSupportedException)
        {
            // The message of the exception can name the address, which is a secret.
            Log.Warning($"The admin help webhook did not answer like Discord ({e.GetType().Name}). Messages are sent without links to earlier ones.");
        }

        // It may have been changed again while waiting.
        if (_webhookUrl == url)
            _webhookData = data;
    }

    /// <summary>
    /// Relays the messages of one player. Whatever goes wrong, their next ones are relayed again.
    /// </summary>
    private async void RelayQueue(NetUserId userId, Queue<DiscordRelayedData> messages)
    {
        try
        {
            await ProcessQueue(userId, messages);
        }
        catch (Exception e)
        {
            // A new embed that got no answer stays without an id, so the player's next message sends its text again.
            LogRelayError(e);
        }
        finally
        {
            _processingChannels.Remove(userId);
        }
    }

    /// <summary>
    /// The message of the exception can name the address, which is a secret.
    /// </summary>
    private void LogRelayError(Exception e)
    {
        Log.Error($"Could not relay an admin help message to Discord ({e.GetType().Name}).\n{e.StackTrace}");
    }

    /// <summary>
    /// Called when the relay has answered. The round may have ended while waiting: then the embed belongs to the last round.
    /// After a change of the address it belongs to nothing.
    /// </summary>
    private void KeepAnswered(NetUserId userId, DiscordRelayInteraction embed, string url)
    {
        if (!_relayMessages.ContainsKey(userId) && _webhookUrl == url && embed.Id != null)
            _oldMessageIds[userId] = embed.Id;
    }

    /// <summary>
    /// The address of a message in the relay's channel, or null if anything needed for it is missing.
    /// </summary>
    internal static string? GetMessageLink(WebhookData? data, string? messageId)
    {
        if (data is not { GuildId: { Length: > 0 } guild, ChannelId: { Length: > 0 } channel } || string.IsNullOrEmpty(messageId))
            return null;

        return $"https://discord.com/channels/{guild}/{channel}/{messageId}";
    }

    /// <summary>
    /// What a new embed starts with: a link to the full one before it, or else to the one of the last round.
    /// </summary>
    internal static string GetPreviousLink(WebhookData? data, string? fullEmbed, string? lastRound)
    {
        if (GetMessageLink(data, fullEmbed) is { } previous)
            return $"**[Go to previous embed of this round]({previous})**\n";

        if (GetMessageLink(data, lastRound) is { } old)
            return $"**[Go to last round's conversation with this player]({old})**\n";

        return string.Empty;
    }

    /// <summary>
    /// The text of the ping to the on-call channel.
    /// </summary>
    internal static string GetOnCallText(string roleMention, WebhookData? data, string? messageId)
    {
        var message = new StringBuilder();
        message.AppendLine($"<@&{roleMention}>");
        message.AppendLine("Unanswered SOS");

        // The link goes to the admin help channel, so this is the data of that webhook and not of the on-call one.
        if (GetMessageLink(data, messageId) is { } link)
            message.AppendLine($"**[Go to ahelp]({link})**");

        return message.ToString();
    }

    /// <summary>
    /// Takes the webhook addresses out of an answer before it is logged: some servers repeat the address in their errors.
    /// </summary>
    private string HideAddresses(string content)
    {
        return HideAddress(HideAddress(content, _webhookUrl), _onCallUrl);
    }

    internal static string HideAddress(string content, string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return content;

        const string hidden = "[webhook]";
        content = content.Replace(url, hidden);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return content;

        if (uri.AbsolutePath.Length > 1)
            content = content.Replace(uri.AbsolutePath, hidden);

        // The last part is the secret one.
        var token = uri.Segments[^1].Trim('/');
        return token.Length > 0 ? content.Replace(token, hidden) : content;
    }
}
