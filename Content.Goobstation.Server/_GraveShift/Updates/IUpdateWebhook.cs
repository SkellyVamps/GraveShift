// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// The address of a Discord webhook, read with the same pattern as in start.sh. Never write it into a message or a log.
/// </summary>
public sealed partial record WebhookAddress
{
    // WEBHOOK in start.sh.
    [GeneratedRegex(@"\Ahttps://(ptb\.|canary\.)?(discord|discordapp)\.com/api/(v10/)?webhooks/[0-9]+/[A-Za-z0-9_-]+\z")]
    private static partial Regex Pattern();

    public string Secret { get; }

    private WebhookAddress(string secret)
    {
        Secret = secret;
    }

    /// <summary>
    /// Null if it is empty or not such an address. Spaces around it don't matter.
    /// </summary>
    public static WebhookAddress? Read(string text)
    {
        text = text.Trim();
        return Pattern().IsMatch(text) ? new WebhookAddress(text) : null;
    }

    public override string ToString() => "(webhook)";
}

public enum WebhookState : byte
{
    /// <summary>Nothing is set.</summary>
    Missing,

    /// <summary>What is set is not the address of a Discord webhook.</summary>
    WrongAddress,

    /// <summary>Discord says that it does not exist (any more): 401 or 404.</summary>
    Gone,

    /// <summary>Discord did not answer, or with another error. That says nothing about the webhook.</summary>
    NoAnswer,

    Works,
}

/// <summary>
/// The webhook with which the start script tells staff what became of an update. The game only looks whether it works, and can send a line to
/// try it. The real one is <see cref="DiscordUpdateWebhook"/>, tests have one of their own.
/// </summary>
/// <remarks>
/// Nothing is thrown except when cancelled, and nothing with the address in it is logged. The methods can end on any thread.
/// </remarks>
public interface IUpdateWebhook
{
    /// <summary>
    /// Asks Discord whether the webhook exists. Sends nothing.
    /// </summary>
    /// <returns><see cref="WebhookState.Works"/>, <see cref="WebhookState.Gone"/> or <see cref="WebhookState.NoAnswer"/>.</returns>
    Task<WebhookState> Check(WebhookAddress address, CancellationToken cancel = default);

    /// <summary>
    /// Sends a line. It pings nobody.
    /// </summary>
    /// <inheritdoc cref="Check"/>
    Task<WebhookState> Send(WebhookAddress address, string text, CancellationToken cancel = default);
}
