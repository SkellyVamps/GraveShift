// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// The releases of our repository on GitHub. Asks without a key and with a neutral name, see Docs/Designs/auto-update-technical.md, 3.1.
/// </summary>
/// <param name="handler">Null: the real network. Tests give another one.</param>
/// <param name="clock">Null: the real time.</param>
public sealed class GitHubReleases(HttpMessageHandler? handler = null, TimeProvider? clock = null) : IReleaseSource
{
    private const string ListAddress = $"https://api.github.com/repos/{SignedRelease.Repository}/releases?per_page=20";

    private const int MaxBytes = 1024 * 1024;

    // One signature has at most 72 bytes.
    private const int MaxSignatureBytes = 1024;

    // GitHub counts by the hour. A longer time would only come from a wrong answer.
    private static readonly TimeSpan MinWait = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxWait = TimeSpan.FromHours(1);

    private static readonly string[] Files = [SignedRelease.ZipFile, SignedRelease.InfoFile, SignedRelease.SignatureFile];

    private readonly HttpClient _http = new(handler ?? MakeHandler()) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // Until when the list is not asked for, in milliseconds since 1970.
    private long _limitedUntil;

    /// <summary>
    /// How long one answer may take, from the question to its last byte.
    /// </summary>
    public TimeSpan Limit { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// For the real network. Files of a release are handed out by another host, so it follows to other addresses, but never to one without
    /// encryption.
    /// </summary>
    public static SocketsHttpHandler MakeHandler() => new()
    {
        MaxAutomaticRedirections = 5,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    public Task<IReadOnlyList<UpdateVersion>> List(CancellationToken cancel = default)
    {
        return Task.Run(async () =>
        {
            var until = DateTimeOffset.FromUnixTimeMilliseconds(Interlocked.Read(ref _limitedUntil));
            if (_clock.GetUtcNow() < until)
                throw new ReleaseSourceException(ReleaseSourceError.RateLimited, until);

            try
            {
                return ReadList(await Get(ListAddress, MaxBytes, cancel));
            }
            catch (ReleaseSourceException e) when (e.RetryAt is { } retry)
            {
                Interlocked.Exchange(ref _limitedUntil, retry.ToUnixTimeMilliseconds());
                throw;
            }
        }, cancel);
    }

    public Task<ReleaseFiles> Read(UpdateVersion version, CancellationToken cancel = default)
    {
        return Task.Run(async () => new ReleaseFiles(
            await Get(SignedRelease.AddressOf(version, SignedRelease.InfoFile), MaxBytes, cancel),
            await Get(SignedRelease.AddressOf(version, SignedRelease.SignatureFile), MaxSignatureBytes, cancel)), cancel);
    }

    private async Task<byte[]> Get(string address, int max, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Limit);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            // GitHub wants a name. This one says nothing about us.
            request.Headers.TryAddWithoutValidation("User-Agent", "game-server");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.StatusCode != HttpStatusCode.OK)
                throw Refused(response);

            // What the answer says about its length is not believed.
            await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            var buffer = new byte[max + 1];
            var length = await body.ReadAtLeastAsync(buffer, buffer.Length, false, limit.Token);
            return length <= max ? buffer[..length] : throw new ReleaseSourceException(ReleaseSourceError.Unreadable);
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !cancel.IsCancellationRequested)
        {
            throw new ReleaseSourceException(ReleaseSourceError.Unreachable, inner: e);
        }
    }

    private ReleaseSourceException Refused(HttpResponseMessage response)
    {
        return response.StatusCode switch
        {
            HttpStatusCode.NotFound or HttpStatusCode.Gone => new ReleaseSourceException(ReleaseSourceError.Gone),
            HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests => new ReleaseSourceException(ReleaseSourceError.RateLimited, RetryAt(response)),
            _ => new ReleaseSourceException(ReleaseSourceError.Unreachable),
        };
    }

    private DateTimeOffset? RetryAt(HttpResponseMessage response)
    {
        // Counted from GitHub's own clock, because ours can be wrong.
        var now = _clock.GetUtcNow();
        var date = response.Headers.Date ?? now;
        TimeSpan? wait = null;
        if (response.Headers.RetryAfter is { } after)
            wait = after.Delta ?? after.Date - date;
        else if ((Header("x-ratelimit-remaining") ?? "0") == "0"
            && long.TryParse(Header("x-ratelimit-reset"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            wait = DateTimeOffset.FromUnixTimeSeconds(seconds) - date;

        if (wait is not { } time)
            return null;

        return now + (time < MinWait ? MinWait : time > MaxWait ? MaxWait : time);

        string? Header(string name) => response.Headers.TryGetValues(name, out var values) ? values.First() : null;
    }

    private static IReadOnlyList<UpdateVersion> ReadList(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new ReleaseSourceException(ReleaseSourceError.Unreadable);

            return document.RootElement.EnumerateArray().Select(ReadRelease).OfType<UpdateVersion>().Distinct().OrderDescending().ToList();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new ReleaseSourceException(ReleaseSourceError.Unreadable, inner: e);
        }
    }

    /// <summary>
    /// Null if it is not one of ours, or not complete. Such a release must not hide the others.
    /// </summary>
    private static UpdateVersion? ReadRelease(JsonElement release)
    {
        if (Property(release, "draft") is not { ValueKind: JsonValueKind.False }
            || Property(release, "prerelease") is not { ValueKind: JsonValueKind.False }
            || UpdateVersion.Read(Text(release, "tag_name")) is not { } version
            || Property(release, "assets") is not { ValueKind: JsonValueKind.Array } assets)
            return null;

        var uploaded = assets.EnumerateArray().Where(file => Text(file, "state") == "uploaded").Select(file => Text(file, "name")).ToHashSet();
        return Files.All(uploaded.Contains) ? version : null;
    }

    private static JsonElement? Property(JsonElement parent, string name)
    {
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) ? value : null;
    }

    private static string? Text(JsonElement parent, string name)
    {
        return Property(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    }
}
