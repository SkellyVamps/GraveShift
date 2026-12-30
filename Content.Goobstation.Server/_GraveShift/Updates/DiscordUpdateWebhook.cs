// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// Talks to the real webhook on Discord.
/// </summary>
/// <param name="handler">Null: the real network. Tests give another one.</param>
public sealed class DiscordUpdateWebhook(HttpMessageHandler? handler = null) : IUpdateWebhook
{
    private readonly HttpClient _http = new(handler ?? MakeHandler()) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>
    /// How long one answer may take.
    /// </summary>
    public TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// For the real network. The address is a secret, so nothing follows to another one.
    /// </summary>
    public static SocketsHttpHandler MakeHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    public Task<WebhookState> Check(WebhookAddress address, CancellationToken cancel = default)
    {
        return Ask(new HttpRequestMessage(HttpMethod.Get, address.Secret), cancel);
    }

    public Task<WebhookState> Send(WebhookAddress address, string text, CancellationToken cancel = default)
    {
        if (text.Length > ClerkText.MaxLength)
            text = text[..(char.IsHighSurrogate(text[ClerkText.MaxLength - 1]) ? ClerkText.MaxLength - 1 : ClerkText.MaxLength)];

        var message = new JsonObject
        {
            ["content"] = text,
            ["allowed_mentions"] = new JsonObject { ["parse"] = new JsonArray() },
        };
        return Ask(new HttpRequestMessage(HttpMethod.Post, address.Secret)
        {
            Content = new StringContent(message.ToJsonString(), Encoding.UTF8, "application/json"),
        }, cancel);
    }

    private Task<WebhookState> Ask(HttpRequestMessage request, CancellationToken cancel)
    {
        return Task.Run(async () =>
        {
            using var question = request;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(Limit);
            try
            {
                using var response = await _http.SendAsync(question, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                return response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.NotFound => WebhookState.Gone,
                    _ => response.IsSuccessStatusCode ? WebhookState.Works : WebhookState.NoAnswer,
                };
            }
            catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !cancel.IsCancellationRequested)
            {
                return WebhookState.NoAnswer;
            }
        }, cancel);
    }
}
