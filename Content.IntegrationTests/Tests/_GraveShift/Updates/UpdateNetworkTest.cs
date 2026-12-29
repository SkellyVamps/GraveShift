// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using Content.Goobstation.Server._GraveShift.Updates;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// What GitHub and Discord could answer. Nothing leaves this computer.
/// </summary>
[TestOf(typeof(GitHubReleases))]
[TestOf(typeof(DiscordUpdateWebhook))]
[Parallelizable(ParallelScope.All)]
public sealed class UpdateNetworkTest
{
    private const string List = "https://api.github.com/repos/SkellyVamps/GraveShift/releases?per_page=20";
    private const string Info = "https://github.com/SkellyVamps/GraveShift/releases/download/graveshift-42/graveshift-update.json";

    private static readonly WebhookAddress Webhook = WebhookAddress.Read(FakeUpdateWebhook.Address)!;

    #region The list

    /// <summary>
    /// One release as GitHub describes it, as far as it matters.
    /// </summary>
    private static JsonObject Release(string tag, params string[] files)
    {
        return new JsonObject
        {
            ["tag_name"] = tag,
            ["name"] = "GraveShift build",
            ["draft"] = false,
            ["prerelease"] = false,
            ["body"] = "graveshift-99",
            ["assets"] = new JsonArray(files
                .Select(file => (JsonNode) new JsonObject { ["name"] = file, ["state"] = "uploaded", ["browser_download_url"] = "https://example.org/bad" })
                .ToArray()),
        };
    }

    private static JsonObject Release(int number)
    {
        return Release($"graveshift-{number}", "SS14.Client.zip", SignedRelease.ZipFile, SignedRelease.InfoFile, SignedRelease.SignatureFile);
    }

    private static async Task<int[]> Read(string json)
    {
        var answers = new Answers(_ => Answer(json));
        var list = await new GitHubReleases(answers).List();
        Assert.That(answers.Asked, Is.EqualTo(new[] { $"GET {List}" }));
        return list.Select(version => version.Number).ToArray();
    }

    [Test]
    public async Task NewestFirst()
    {
        var json = new JsonArray(Release(9), Release(41), Release(10), Release(41), Release(1));
        Assert.That(await Read(json.ToJsonString()), Is.EqualTo(new[] { 41, 10, 9, 1 }));
        Assert.That(await Read("[]"), Is.Empty);
    }

    private static IEnumerable<TestCaseData> NotOurs()
    {
        yield return Case("draft", r => r["draft"] = true);
        yield return Case("prerelease", r => r["prerelease"] = true);
        yield return Case("draft is not said", r => r.Remove("draft"));
        yield return Case("prerelease is a text", r => r["prerelease"] = "false");
        yield return Case("no tag", r => r.Remove("tag_name"));
        yield return Case("tag is a number", r => r["tag_name"] = 42);
        foreach (var tag in new[] { "latest", "graveshift-42 ", "graveshift-42\n", "graveshift-042", "graveshift-42;reboot", "../graveshift-42", "v42", "graveshift-$(id)" })
        {
            yield return Case($"tag {tag.Trim()} ({tag.Length})", r => r["tag_name"] = tag);
        }

        yield return Case("no files", r => r.Remove("assets"));
        yield return Case("files are a text", r => r["assets"] = "x");
        yield return Case("strange files", r => r["assets"] = new JsonArray(5, null, new JsonArray()));
        foreach (var index in new[] { 1, 2, 3 })
        {
            yield return Case($"without file {index}", r => r["assets"]!.AsArray().RemoveAt(index));
            yield return Case($"file {index} not uploaded yet", r => r["assets"]![index]!["state"] = "starter");
            yield return Case($"file {index} without a state", r => r["assets"]![index]!.AsObject().Remove("state"));
        }

        TestCaseData Case(string name, Action<JsonObject> change)
        {
            var release = Release(42);
            change(release);
            return new TestCaseData(release.ToJsonString()).SetName($"NotOneOfOurs({name})");
        }
    }

    // It is left out, and does not hide the others.
    [TestCaseSource(nameof(NotOurs))]
    [TestCase("5")]
    [TestCase("null")]
    [TestCase("[]")]
    public async Task NotOneOfOurs(string release)
    {
        Assert.That(await Read($"[{Release(43).ToJsonString()},{release},{Release(41).ToJsonString()}]"), Is.EqualTo(new[] { 43, 41 }));
    }

    [TestCase("")]
    [TestCase("[")]
    [TestCase("{}")]
    [TestCase("null")]
    [TestCase("<html>")]
    [TestCase("[] []")]
    public async Task ListCannotBeRead(string text)
    {
        await Fails(new GitHubReleases(new Answers(_ => Answer(text))).List(), ReleaseSourceError.Unreadable);
    }

    #endregion

    #region Failures

    private static async Task<ReleaseSourceException> Fails(Task task, ReleaseSourceError error)
    {
        try
        {
            await task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (ReleaseSourceException e)
        {
            Assert.That(e.Error, Is.EqualTo(error));
            return e;
        }

        throw new AssertionException("It should have failed.");
    }

    private static readonly DateTimeOffset Now = new UpdateClock().Now;

    // The minutes until it may be asked again. GitHub's clock is an hour ahead of ours here.
    [TestCase(403, "x-ratelimit-remaining: 0|x-ratelimit-reset: +20", 20)]
    [TestCase(429, "x-ratelimit-reset: +20", 20)]
    [TestCase(403, "x-ratelimit-remaining: 0|x-ratelimit-reset: -5", 1)]
    [TestCase(403, "x-ratelimit-remaining: 0|x-ratelimit-reset: +100000", 60)]
    [TestCase(403, "x-ratelimit-remaining: 0|x-ratelimit-reset: 99999999999999999999", null)]
    [TestCase(403, "x-ratelimit-remaining: 0|x-ratelimit-reset: 9223372036854775807", null)]
    [TestCase(403, "x-ratelimit-remaining: 0|x-ratelimit-reset: soon", null)]
    [TestCase(403, "x-ratelimit-remaining: 30|x-ratelimit-reset: +20", null)]
    [TestCase(429, "retry-after: 300|x-ratelimit-reset: +20", 5)]
    [TestCase(429, "retry-after: 1", 1)]
    [TestCase(403, "", null)]
    public async Task TooManyRequests(int code, string headers, int? minutes)
    {
        var clock = new UpdateClock();
        var answers = new Answers(_ =>
        {
            var answer = Answer("", code);
            answer.Headers.Date = Now.AddHours(1);
            foreach (var header in headers.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var (name, value) = (header.Split(": ")[0], header.Split(": ")[1]);
                if (value[0] is '+' or '-')
                    value = Now.AddHours(1).AddMinutes(int.Parse(value)).ToUnixTimeSeconds().ToString();
                answer.Headers.TryAddWithoutValidation(name, value);
            }

            return answer;
        });
        var source = new GitHubReleases(answers, clock);
        var error = await Fails(source.List(), ReleaseSourceError.RateLimited);
        Assert.That(error.RetryAt, Is.EqualTo(minutes is { } wait ? Now.AddMinutes(wait) : (DateTimeOffset?) null));

        // Before that time GitHub hears nothing more, whoever asks.
        var second = await Fails(source.List(), ReleaseSourceError.RateLimited);
        Assert.That(answers.Asked, Has.Count.EqualTo(minutes == null ? 2 : 1));
        Assert.That(second.RetryAt, Is.EqualTo(error.RetryAt));

        clock.Now = Now.AddMinutes(minutes ?? 0);
        await Fails(source.List(), ReleaseSourceError.RateLimited);
        Assert.That(answers.Asked, Has.Count.EqualTo(minutes == null ? 3 : 2));
    }

    [TestCase(404, ReleaseSourceError.Gone)]
    [TestCase(410, ReleaseSourceError.Gone)]
    [TestCase(500, ReleaseSourceError.Unreachable)]
    [TestCase(503, ReleaseSourceError.Unreachable)]
    [TestCase(301, ReleaseSourceError.Unreachable)]
    [TestCase(204, ReleaseSourceError.Unreachable)]
    [TestCase(403, ReleaseSourceError.RateLimited)]
    public async Task OtherCodes(int code, ReleaseSourceError expected)
    {
        var source = new GitHubReleases(new Answers(_ => Answer("[]", code)));
        await Fails(source.List(), expected);
        await Fails(source.Read(new UpdateVersion(42)), expected);
    }

    [Test]
    public async Task NoAnswer()
    {
        var broken = new Answers(_ => throw new HttpRequestException("no route"));
        await Fails(new GitHubReleases(broken).List(), ReleaseSourceError.Unreachable);
        Assert.That(await new DiscordUpdateWebhook(broken).Check(Webhook), Is.EqualTo(WebhookState.NoAnswer));

        var silent = new Answers(_ => Answer("")) { Wait = true };
        await Fails(new GitHubReleases(silent) { Limit = TimeSpan.FromMilliseconds(50) }.List(), ReleaseSourceError.Unreachable);
        Assert.That(await new DiscordUpdateWebhook(silent) { Limit = TimeSpan.FromMilliseconds(50) }.Check(Webhook), Is.EqualTo(WebhookState.NoAnswer));
    }

    // Also when the beginning of the answer has come already.
    [Test]
    public async Task StopsInTheMiddle()
    {
        var stuck = new Answers(_ => new HttpResponseMessage { Content = new StreamContent(new LongStream(true)) });
        await Fails(new GitHubReleases(stuck) { Limit = TimeSpan.FromMilliseconds(200) }.List(), ReleaseSourceError.Unreachable);
    }

    [Test]
    public void Cancelled()
    {
        var silent = new Answers(_ => Answer("")) { Wait = true };
        using var cancel = new CancellationTokenSource(50);
        Assert.CatchAsync<OperationCanceledException>(() => new GitHubReleases(silent).List(cancel.Token));
        Assert.CatchAsync<OperationCanceledException>(() => new GitHubReleases(silent).Read(new UpdateVersion(42), cancel.Token));
        Assert.CatchAsync<OperationCanceledException>(() => new DiscordUpdateWebhook(silent).Send(Webhook, "x", cancel.Token));
    }

    // An answer without an end must not fill the memory of the server.
    [Test]
    public async Task TooLong()
    {
        var endless = new GitHubReleases(new Answers(_ => new HttpResponseMessage { Content = new StreamContent(new LongStream(false)) }));
        await Fails(endless.List(), ReleaseSourceError.Unreadable);
        await Fails(endless.Read(new UpdateVersion(42)), ReleaseSourceError.Unreadable);

        // The signature has a limit of its own.
        var signature = new GitHubReleases(new Answers(request => Answer(new string('x', request.RequestUri!.AbsolutePath.EndsWith(".sig") ? 1025 : 5))));
        await Fails(signature.Read(new UpdateVersion(42)), ReleaseSourceError.Unreadable);

        const int limit = 1024 * 1024;
        Assert.That(await Read("[]" + new string(' ', limit - 2)), Is.Empty);
        await Fails(new GitHubReleases(new Answers(_ => Answer("[]" + new string(' ', limit - 1)))).List(), ReleaseSourceError.Unreadable);
    }

    #endregion

    // Bytes that are no text must come through as they are, or the signature would never fit.
    [Test]
    public async Task FilesByteByByte()
    {
        byte[] info = [0xEF, 0xBB, 0xBF, 0, 0xFF, 13, 10];
        byte[] signature = [0x30, 0x80, 0];
        var answers = new Answers(request => new HttpResponseMessage
        {
            Content = new ByteArrayContent(request.RequestUri!.AbsolutePath.EndsWith(".sig") ? signature : info),
        });
        var files = await new GitHubReleases(answers).Read(new UpdateVersion(42));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(files.Info, Is.EqualTo(info));
            Assert.That(files.Signature, Is.EqualTo(signature));
            Assert.That(answers.Asked, Is.EqualTo(new[] { $"GET {Info}", $"GET {Info}.sig" }));
            Assert.That(answers.Headers.Distinct(), Is.EqualTo(new[] { "User-Agent: game-server" }), "No key, and nothing about us.");
        }
    }

    #region Webhook

    [TestCase(200, WebhookState.Works)]
    [TestCase(204, WebhookState.Works)]
    [TestCase(401, WebhookState.Gone)]
    [TestCase(404, WebhookState.Gone)]
    [TestCase(400, WebhookState.NoAnswer)]
    [TestCase(403, WebhookState.NoAnswer)]
    [TestCase(429, WebhookState.NoAnswer)]
    [TestCase(500, WebhookState.NoAnswer)]
    [TestCase(302, WebhookState.NoAnswer)]
    public async Task WebhookAnswers(int code, WebhookState expected)
    {
        var answers = new Answers(_ => Answer("", code));
        var webhook = new DiscordUpdateWebhook(answers);
        Assert.That(await webhook.Check(Webhook), Is.EqualTo(expected));
        Assert.That(await webhook.Send(Webhook, "x"), Is.EqualTo(expected));
        Assert.That(answers.Asked, Is.EqualTo(new[] { $"GET {FakeUpdateWebhook.Address}", $"POST {FakeUpdateWebhook.Address}" }));
    }

    [Test]
    public async Task WebhookMessage()
    {
        var answers = new Answers(_ => Answer(""));
        var webhook = new DiscordUpdateWebhook(answers);
        const string text = "@everyone \"quotes\" \\ <@&123>\nä";
        await webhook.Send(Webhook, text);
        await webhook.Send(Webhook, new string('x', 1999) + "\U0001F600" + new string('x', 50));

        var first = JsonNode.Parse(answers.Bodies[0])!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?) first["content"], Is.EqualTo(text));
            Assert.That(first["allowed_mentions"]!.ToJsonString(), Is.EqualTo("""{"parse":[]}"""));
            Assert.That((string?) JsonNode.Parse(answers.Bodies[1])!["content"], Is.EqualTo(new string('x', 1999)), "No half sign is left.");
        }
    }

    #endregion

    #region With the real connection

    // GitHub hands out the files from another host.
    [Test]
    public async Task FollowsToAnotherHost()
    {
        using var server = new Server(head => head.Contains("Host: github.com")
            ? $"HTTP/1.1 302 Found\r\nLocation: https://release-assets.githubusercontent.com{head.Split(' ')[1]}?token=x\r\nContent-Length: 0\r\n\r\n"
            : "HTTP/1.1 200 OK\r\nContent-Length: 4\r\n\r\ngood");
        var files = await new GitHubReleases(server.Lead(GitHubReleases.MakeHandler())).Read(new UpdateVersion(42));
        Assert.That(files.Info, Is.EqualTo("good"u8.ToArray()));
        Assert.That(server.Hosts.Distinct(), Is.EqualTo(new[] { "github.com:443", "release-assets.githubusercontent.com:443" }));
    }

    [Test]
    public async Task NeverWithoutEncryption()
    {
        using var server = new Server(_ => "HTTP/1.1 302 Found\r\nLocation: http://github.com/x\r\nContent-Length: 0\r\n\r\n");
        await Fails(new GitHubReleases(server.Lead(GitHubReleases.MakeHandler())).Read(new UpdateVersion(42)), ReleaseSourceError.Unreachable);
        Assert.That(server.Hosts, Is.EqualTo(new[] { "github.com:443" }));
    }

    [Test]
    public async Task RoundInCircles()
    {
        using var server = new Server(_ => "HTTP/1.1 302 Found\r\nLocation: https://github.com/x\r\nContent-Length: 0\r\n\r\n");
        await Fails(new GitHubReleases(server.Lead(GitHubReleases.MakeHandler())).Read(new UpdateVersion(42)), ReleaseSourceError.Unreachable);
        Assert.That(server.Requests, Is.EqualTo(6));
    }

    [TestCase("HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\n[]")]
    [TestCase("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n2\r\n[]\r\n")]
    [TestCase("HTTP/1.1 200 OK\r\nContent-Le")]
    [TestCase("")]
    [TestCase("hello")]
    public async Task CutOff(string answer)
    {
        using var server = new Server(_ => answer);
        await Fails(new GitHubReleases(server.Lead(GitHubReleases.MakeHandler())).List(), ReleaseSourceError.Unreachable);
    }

    // Whoever is in between can't pretend to be GitHub or Discord.
    [Test]
    public async Task WrongCertificate()
    {
        using var server = new Server(_ => "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\n[]");
        await Fails(new GitHubReleases(server.Lead(GitHubReleases.MakeHandler(), false)).List(), ReleaseSourceError.Unreachable);
        Assert.That(await new DiscordUpdateWebhook(server.Lead(DiscordUpdateWebhook.MakeHandler(), false)).Check(Webhook), Is.EqualTo(WebhookState.NoAnswer));
        Assert.That(server.Requests, Is.Zero);
    }

    // The address is a secret, so no other host may see it.
    [Test]
    public async Task WebhookFollowsNobody()
    {
        using var server = new Server(_ => "HTTP/1.1 307 Temporary Redirect\r\nLocation: https://example.org/x\r\nContent-Length: 0\r\n\r\n");
        Assert.That(await new DiscordUpdateWebhook(server.Lead(DiscordUpdateWebhook.MakeHandler())).Send(Webhook, "x"), Is.EqualTo(WebhookState.NoAnswer));
        Assert.That(server.Hosts, Is.EqualTo(new[] { "discord.com:443" }));
    }

    #endregion

    #region Stand-ins

    private static HttpResponseMessage Answer(string text, int code = 200)
    {
        return new HttpResponseMessage((HttpStatusCode) code) { Content = new StringContent(text) };
    }

    private sealed class Answers(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        public List<string> Headers { get; } = [];
        public List<string> Bodies { get; } = [];
        public bool Wait { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked.Add($"{request.Method} {request.RequestUri}");
            Headers.AddRange(request.Headers.Select(header => $"{header.Key}: {string.Join(',', header.Value)}"));
            if (request.Content != null)
                Bodies.Add(await request.Content.ReadAsStringAsync(cancel));
            if (Wait)
                await Task.Delay(Timeout.Infinite, cancel);
            return answer(request);
        }
    }

    /// <summary>
    /// Has no end, or stands still after its first bytes.
    /// </summary>
    private sealed class LongStream(bool stuck) : Stream
    {
        private bool _begun;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default)
        {
            if (stuck && _begun)
                await Task.Delay(Timeout.Infinite, cancel);
            _begun = true;
            var length = stuck ? 1 : buffer.Length;
            buffer.Span[..length].Fill((byte) ' ');
            return length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// A server with encryption on this computer. Gives one answer for each connection and then hangs up.
    /// </summary>
    private sealed class Server : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly X509Certificate2 _certificate;
        private readonly Func<string, string> _answer;
        private int _requests;

        public int Requests => _requests;

        /// <summary>
        /// Where the game wanted to go.
        /// </summary>
        public ConcurrentQueue<string> Hosts { get; } = new();

        public Server(Func<string, string> answer)
        {
            _answer = answer;
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            _certificate = new CertificateRequest("CN=github.com", key, HashAlgorithmName.SHA256)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            _listener.Start();
            _ = Accept();
        }

        /// <summary>
        /// Every connection of this handler leads here.
        /// </summary>
        public SocketsHttpHandler Lead(SocketsHttpHandler handler, bool trust = true)
        {
            handler.UseProxy = false;
            if (trust)
                handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
            handler.ConnectCallback = async (context, cancel) =>
            {
                Hosts.Enqueue($"{context.DnsEndPoint.Host}:{context.DnsEndPoint.Port}");
                var client = new TcpClient();
                await client.ConnectAsync((IPEndPoint) _listener.LocalEndpoint, cancel);
                return client.GetStream();
            };
            return handler;
        }

        private async Task Accept()
        {
            try
            {
                while (true)
                {
                    _ = Serve(await _listener.AcceptTcpClientAsync());
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                // Closed at the end of the test.
            }
        }

        private async Task Serve(TcpClient client)
        {
            try
            {
                using var closed = client;
                await using var stream = new SslStream(client.GetStream());
                await stream.AuthenticateAsServerAsync(_certificate);
                var head = "";
                var buffer = new byte[4096];
                while (!head.Contains("\r\n\r\n"))
                {
                    var length = await stream.ReadAsync(buffer);
                    if (length == 0)
                        return;
                    head += Encoding.ASCII.GetString(buffer, 0, length);
                }

                Interlocked.Increment(ref _requests);
                await stream.WriteAsync(Encoding.ASCII.GetBytes(_answer(head)));
                await stream.ShutdownAsync();
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or System.Security.Authentication.AuthenticationException)
            {
                // The other side has hung up.
            }
        }

        public void Dispose()
        {
            _listener.Stop();
            _certificate.Dispose();
        }
    }

    #endregion
}
