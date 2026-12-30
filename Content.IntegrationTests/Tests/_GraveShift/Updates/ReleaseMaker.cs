// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using Content.Goobstation.Server._GraveShift.Updates;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// Makes the two small files of a release as Tools/_GraveShift/make_release_info.py and the workflow do, signed with a key that only lives
/// in the test.
/// </summary>
public sealed class ReleaseMaker : IDisposable
{
    /// <summary>
    /// The first real step for PostgreSQL, and three made-up ones.
    /// </summary>
    public static readonly (string Id, string Checksum)[] Steps =
    [
        ("20200929113117_Init", "0000000000000001"),
        ("20270101000000_TestOne", "0000000000000002"),
        ("20270102000000_TestTwo", "0000000000000003"),
        ("20270103000000_TestThree", "0000000000000004"),
    ];

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public ReleaseKeys Keys => new(PublicKey);

    public string PublicKey => _key.ExportSubjectPublicKeyInfoPem();

    /// <summary>
    /// A made-up checksum of a server zip, another one for each version.
    /// </summary>
    public static string Sum(int number) => number.ToString("x64");

    /// <summary>
    /// The contents of graveshift-update.json. Change what the test is about, then hand it to <see cref="Sign(JsonObject)"/>.
    /// </summary>
    /// <param name="steps">How many of <see cref="Steps"/> the version knows.</param>
    public static JsonObject Make(int number, int steps = 2)
    {
        return new JsonObject
        {
            ["repository"] = SignedRelease.Repository,
            ["size"] = 300_000_000,
            ["sha256"] = Sum(number),
            ["unpacked_size"] = 900_000_000,
            ["format"] = 1,
            ["version"] = $"graveshift-{number}",
            ["number"] = number,
            ["commit"] = number.ToString("x40"),
            ["branch"] = "test",
            ["dotnet"] = new JsonArray("Microsoft.NETCore.App 10.0"),
            ["start_script"] = 2,
            ["start_script_sha256"] = new string('a', 64),
            ["postgres"] = new JsonArray(16, 17),
            ["migrations"] = new JsonArray(Steps.Take(steps)
                .Select(step => (JsonNode) new JsonObject { ["id"] = step.Id, ["checksum"] = step.Checksum })
                .ToArray()),
            // Each version has one more entry than the one before.
            ["changelog"] = new JsonArray(Enumerable.Range(Math.Max(1, number - 2), Math.Min(number, 3))
                .Select(id => (JsonNode) new JsonObject
                {
                    ["id"] = id,
                    ["time"] = "2027-01-01T00:00:00.0000000+00:00",
                    ["author"] = "somebody",
                    ["changes"] = new JsonArray(new JsonObject { ["type"] = "Add", ["message"] = $"Change number {id}." }),
                })
                .ToArray()),
        };
    }

    public static byte[] Bytes(JsonNode json) => Encoding.ASCII.GetBytes(json.ToJsonString() + "\n");

    /// <summary>
    /// What a version says about itself, as in release-info.json.
    /// </summary>
    public static ReleaseInfo Info(int number, int steps = 2) => ReleaseInfo.Read(Bytes(Make(number, steps)));

    public ReleaseFiles Sign(JsonObject json) => Sign(Bytes(json));

    public ReleaseFiles Sign(byte[] info)
    {
        return new ReleaseFiles(info, _key.SignData(info, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }

    public ReleaseFiles Release(int number, int steps = 2) => Sign(Make(number, steps));

    public void Dispose()
    {
        _key.Dispose();
    }
}

/// <summary>
/// A list of releases that only exists in memory.
/// </summary>
public sealed class FakeReleaseSource : IReleaseSource
{
    private readonly object _lock = new();

    /// <summary>
    /// The releases by their number. Changing or removing one is what somebody could do on GitHub.
    /// </summary>
    public SortedDictionary<int, ReleaseFiles> Releases { get; } = new();

    /// <summary>
    /// Numbers of releases that are not in the list although their files are there: prereleases.
    /// </summary>
    public HashSet<int> Unlisted { get; } = new();

    /// <summary>
    /// Thrown by the next calls until it is null again.
    /// </summary>
    public ReleaseSourceException? Fail { get; set; }

    /// <summary>
    /// Every answer waits for this.
    /// </summary>
    public Task Wait { get; set; } = Task.CompletedTask;

    /// <summary>
    /// "list" or the name of a version, in order.
    /// </summary>
    public List<string> Asked { get; } = new();

    public Task<IReadOnlyList<UpdateVersion>> List(CancellationToken cancel = default)
    {
        return Answer<IReadOnlyList<UpdateVersion>>("list",
            () => Releases.Keys.Where(number => !Unlisted.Contains(number)).Reverse().Select(number => new UpdateVersion(number)).ToList(),
            cancel);
    }

    public Task<ReleaseFiles> Read(UpdateVersion version, CancellationToken cancel = default)
    {
        return Answer(version.ToString(),
            () => Releases.TryGetValue(version.Number, out var files) ? files : throw new ReleaseSourceException(ReleaseSourceError.Gone),
            cancel);
    }

    private async Task<T> Answer<T>(string what, Func<T> answer, CancellationToken cancel)
    {
        lock (_lock)
        {
            Asked.Add(what);
        }

        // Real answers never come at once.
        await Task.Yield();
        await Wait.WaitAsync(cancel);
        lock (_lock)
        {
            return Fail is { } error ? throw error : answer();
        }
    }
}

/// <summary>
/// A webhook that only exists in memory.
/// </summary>
public sealed class FakeUpdateWebhook : IUpdateWebhook
{
    public const string Address = "https://discord.com/api/webhooks/1234567890/very-secret_Token";

    /// <summary>
    /// What Discord would say.
    /// </summary>
    public WebhookState State { get; set; } = WebhookState.Works;

    public int Checks { get; private set; }

    public List<string> Sent { get; } = new();

    public async Task<WebhookState> Check(WebhookAddress address, CancellationToken cancel = default)
    {
        Assert.That(address.Secret, Is.EqualTo(Address));
        Checks++;
        await Task.Yield();
        return State;
    }

    public async Task<WebhookState> Send(WebhookAddress address, string text, CancellationToken cancel = default)
    {
        Assert.That(address.Secret, Is.EqualTo(Address));
        if (State == WebhookState.Works)
            Sent.Add(text);
        await Task.Yield();
        return State;
    }
}
