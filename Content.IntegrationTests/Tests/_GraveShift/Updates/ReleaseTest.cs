// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.Server.Database;
using Microsoft.EntityFrameworkCore;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// Only a release that we have signed is accepted, and only as what it was signed for.
/// </summary>
[TestOf(typeof(SignedRelease))]
[Parallelizable(ParallelScope.All)]
public sealed class ReleaseTest
{
    private static readonly UpdateVersion Version = new(42);

    private static ReleaseProblem Refused(ReleaseFiles files, ReleaseKeys keys, int version = 42)
    {
        return Assert.Throws<ReleaseRejectedException>(() => SignedRelease.Open(new UpdateVersion(version), files.Info, files.Signature, keys))!.Problem;
    }

    [Test]
    public void GoodRelease()
    {
        using var maker = new ReleaseMaker();
        var files = maker.Release(42);
        var release = SignedRelease.Open(Version, files.Info, files.Signature, maker.Keys);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(release.Version, Is.EqualTo(Version));
            Assert.That(release.Size, Is.EqualTo(300_000_000));
            Assert.That(release.UnpackedSize, Is.EqualTo(900_000_000));
            Assert.That(release.Sha256, Is.EqualTo(ReleaseMaker.Sum(42)));
            Assert.That(release.Address, Is.EqualTo("https://github.com/SkellyVamps/GraveShift/releases/download/graveshift-42/SS14.Server_linux-x64.zip"));
            Assert.That(release.Info.Commit, Is.EqualTo(42.ToString("x40")));
            Assert.That(release.Info.Branch, Is.EqualTo("test"));
            Assert.That(release.Info.Postgres, Is.EqualTo(new[] { 16, 17 }));
            Assert.That(release.Info.Migrations.Select(m => (m.Id, m.Checksum)), Is.EqualTo(ReleaseMaker.Steps.Take(2)));
            Assert.That(release.Info.Changelog.Select(e => e.Id), Is.EqualTo(new[] { 40, 41, 42 }));
            Assert.That(release.Info.Changelog[2].Changes, Is.EqualTo(new[] { new ReleaseChange("Add", "Change number 42.") }));
        }
    }

    // Signed by "openssl dgst -sha256 -sign", as the workflow does it. .NET normally reads another format.
    [Test]
    public void SignatureFromOpenssl()
    {
        const string key = """
            -----BEGIN PUBLIC KEY-----
            MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE4JSjRvWv+6hAZ+7j6fveYvEstPUr
            J6Io++zI8IJ12xbDkYS/R74oJjskT2pjxOMV5VkiG0tk7CQnNe9k9/q8yQ==
            -----END PUBLIC KEY-----

            """;
        var text = $$"""{"repository": "SkellyVamps/GraveShift", "size": 5, "sha256": "{{new string('c', 64)}}", "unpacked_size": 9, "format": 1, "version": "graveshift-42", "number": 42, "commit": "{{new string('d', 40)}}", "branch": "b", "dotnet": [], "start_script": 2, "start_script_sha256": "x", "postgres": [16], "migrations": [{"id": "20200929113117_Init", "checksum": "0123456789abcdef"}], "changelog": []}""" + "\n";
        var signature = Convert.FromBase64String("MEUCIQCuMiJWGggVPKIN2PTMSCothVGjqkbZTR+UchUVM9AZ2wIgMdrbjx24+3tFDR7WC/LxpQx+6Kz/9ENrxij5161sqfQ=");
        var keys = new ReleaseKeys(key);
        Assert.That(SignedRelease.Open(Version, Encoding.ASCII.GetBytes(text), signature, keys).Size, Is.EqualTo(5));

        // One more space changes nothing for a reader, but it is not what was signed.
        Assert.That(Refused(new ReleaseFiles(Encoding.ASCII.GetBytes(text + " "), signature), keys), Is.EqualTo(ReleaseProblem.WrongSignature));
    }

    [Test]
    public void WrongSignatures()
    {
        using var maker = new ReleaseMaker();
        using var stranger = new ReleaseMaker();
        var good = maker.Release(42);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refused(stranger.Release(42), maker.Keys), Is.EqualTo(ReleaseProblem.WrongSignature));
            Assert.That(Refused(good with { Signature = [] }, maker.Keys), Is.EqualTo(ReleaseProblem.WrongSignature));
            Assert.That(Refused(good with { Signature = new byte[72] }, maker.Keys), Is.EqualTo(ReleaseProblem.WrongSignature));
            Assert.That(Refused(good with { Signature = good.Signature[..^1] }, maker.Keys), Is.EqualTo(ReleaseProblem.WrongSignature));
            Assert.That(Refused(good with { Signature = maker.Release(43).Signature }, maker.Keys), Is.EqualTo(ReleaseProblem.WrongSignature));
            Assert.That(Refused(good with { Info = [] }, maker.Keys), Is.EqualTo(ReleaseProblem.WrongSignature));
            Assert.That(Refused(good, new ReleaseKeys("")), Is.EqualTo(ReleaseProblem.NoKey));
        }
    }

    [Test]
    public void BothKeysCount()
    {
        using var first = new ReleaseMaker();
        using var second = new ReleaseMaker();
        using var stranger = new ReleaseMaker();
        // As "set-key" writes the file, and as Windows would.
        var keys = new ReleaseKeys($"{first.PublicKey}\n{second.PublicKey}\n".Replace("\n", "\r\n"));
        foreach (var maker in new[] { first, second })
        {
            var files = maker.Release(42);
            Assert.That(SignedRelease.Open(Version, files.Info, files.Signature, keys).Version, Is.EqualTo(Version));
        }

        Assert.That(Refused(stranger.Release(42), keys), Is.EqualTo(ReleaseProblem.WrongSignature));
    }

    [Test]
    public void DamagedKeys()
    {
        using var maker = new ReleaseMaker();
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        const string bitcoin = "-----BEGIN PUBLIC KEY-----\nMFYwEAYHKoZIzj0CAQYFK4EEAAoDQgAEJK9wgiZhKp4xkECmOXipLYDyvE/CRBO1\nkWXH1N/rQEVB7B5u9few64Veph01iOVUgieYAM4cA1kVKyEOd4a4HQ==\n-----END PUBLIC KEY-----";
        string[] wrong =
        [
            "no key",
            maker.PublicKey[..^5],
            maker.PublicKey + "\nmore",
            maker.PublicKey.Replace("MFkw", "MFkx"),
            $"{maker.PublicKey}\n{maker.PublicKey}\n{maker.PublicKey}",
            other.ExportSubjectPublicKeyInfoPem(),
            bitcoin,
        ];
        foreach (var text in wrong)
        {
            Assert.Throws<FormatException>(() => _ = new ReleaseKeys(text), text);
        }

        Assert.That(new ReleaseKeys(" \r\n").IsEmpty);
    }

    // The key in the program is the one in the project.
    [Test]
    public void BuiltInKeys()
    {
        var file = File.ReadAllText(Path.Combine(Project(), "Tools", "_GraveShift", "pelican", "release-key.pub"));
        Assert.That(ReleaseKeys.BuiltIn().IsEmpty, Is.EqualTo(string.IsNullOrWhiteSpace(file)));
    }

    [Test]
    public void SignedForSomethingElse()
    {
        using var maker = new ReleaseMaker();
        Assert.That(Refused(maker.Release(41), maker.Keys), Is.EqualTo(ReleaseProblem.OtherVersion));

        foreach (var repository in new[] { "somebody/GraveShift", "skellyvamps/GraveShift", "" })
        {
            var json = ReleaseMaker.Make(42);
            json["repository"] = repository;
            Assert.That(Refused(maker.Sign(json), maker.Keys), Is.EqualTo(ReleaseProblem.OtherRepository), repository);
        }
    }

    private static IEnumerable<TestCaseData> BadFields()
    {
        JsonNode?[] texts = [null, "", 5, "x\ny"];
        (string Name, JsonNode?[] Values)[] fields =
        [
            ("format", [null, 0, 2, "1", 1.5]),
            ("version", ["graveshift-042", "graveshift-42\n", "graveshift-42/..", "42", 42, null]),
            ("number", [41, "42", null, -42]),
            ("commit", [.. texts, new string('D', 40), new string('d', 39), new string('d', 40) + "\n"]),
            ("branch", [null, 5]),
            ("sha256", [.. texts, new string('C', 64), new string('c', 63), new string('c', 64) + "\n", "; rm -rf /"]),
            ("size", [null, 0, -1, "5", 1.5, 1_000_000_000_000]),
            ("unpacked_size", [null, 0, -1, "5", 1_000_000_000_000]),
            ("postgres", [null, 16, new JsonArray("16"), new JsonArray(0), new JsonArray(1000)]),
            ("migrations", [null, new JsonArray(), "x", new JsonArray("x"), Steps("20200929113117_Init", "0123456789ABCDEF"), Steps("../../x", "0123456789abcdef"),
                Steps("20200929113117_a b", "0123456789abcdef"), Twice()]),
            ("changelog", [null, 5, new JsonArray(5)]),
        ];
        foreach (var (name, values) in fields)
        {
            yield return new TestCaseData(name, null, true).SetName($"BadField({name} is missing)");
            foreach (var value in values)
            {
                yield return new TestCaseData(name, value, false).SetName($"BadField({name} = {value?.ToJsonString() ?? "null"})");
            }
        }

        JsonNode Steps(string id, string sum) => new JsonArray(new JsonObject { ["id"] = id, ["checksum"] = sum });

        JsonNode Twice() => new JsonArray(
            new JsonObject { ["id"] = "20200929113117_Init", ["checksum"] = "0123456789abcdef" },
            new JsonObject { ["id"] = "20200929113117_init", ["checksum"] = "0123456789abcdef" });
    }

    [TestCaseSource(nameof(BadFields))]
    public void BadField(string name, JsonNode? value, bool missing)
    {
        using var maker = new ReleaseMaker();
        var json = ReleaseMaker.Make(42);
        if (missing)
            json.Remove(name);
        else
            json[name] = value?.DeepClone();
        Assert.That(Refused(maker.Sign(json), maker.Keys), Is.EqualTo(ReleaseProblem.Unreadable));
    }

    [TestCase("")]
    [TestCase("[]")]
    [TestCase("null")]
    [TestCase("{")]
    public void NotOurFormat(string text)
    {
        using var maker = new ReleaseMaker();
        Assert.That(Refused(maker.Sign(Encoding.UTF8.GetBytes(text)), maker.Keys), Is.EqualTo(ReleaseProblem.Unreadable));
        Assert.Throws<FormatException>(() => ReleaseInfo.Read(Encoding.UTF8.GetBytes(text)));
    }

    // The install script would take the first of two, the game the last.
    [Test]
    public void SameNameTwice()
    {
        using var maker = new ReleaseMaker();
        var text = ReleaseMaker.Make(42).ToJsonString();
        var twice = Encoding.ASCII.GetBytes($$"""{"sha256":"{{new string('e', 64)}}",{{text[1..]}}""");
        Assert.That(Refused(maker.Sign(twice), maker.Keys), Is.EqualTo(ReleaseProblem.Unreadable));
    }

    [Test]
    public void TextsAreCutAndNewNamesIgnored()
    {
        var json = ReleaseMaker.Make(42);
        json["something_new"] = new JsonObject { ["a"] = 1 };
        json["branch"] = new string('b', 500);
        json["changelog"] = new JsonArray(new JsonObject
        {
            ["id"] = 7,
            ["author"] = "a\nb",
            ["changes"] = new JsonArray(new JsonObject { ["type"] = "Fix", ["message"] = new string('x', 498) + "\U0001F600" + new string('x', 9) }),
        });
        var info = ReleaseInfo.Read(ReleaseMaker.Bytes(json));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(info.Branch, Has.Length.EqualTo(100).And.EndsWith("…"));
            Assert.That(info.Changelog[0].Author, Does.Not.Contain("\n"));
            Assert.That(info.Changelog[0].Changes[0].Message, Is.EqualTo(new string('x', 498) + "…"), "No half sign is left.");
        }
    }

    [TestCase("graveshift-1", 1)]
    [TestCase("graveshift-999999999", 999999999)]
    [TestCase("graveshift-0", null)]
    [TestCase("graveshift-01", null)]
    [TestCase("graveshift-1000000000", null)]
    [TestCase("graveshift-41 ", null)]
    [TestCase("graveshift-41\n", null)]
    [TestCase("Graveshift-41", null)]
    [TestCase("graveshift-٤١", null)]
    [TestCase("graveshift-41;ls", null)]
    [TestCase("../graveshift-41", null)]
    [TestCase("latest", null)]
    [TestCase("", null)]
    [TestCase(null, null)]
    public void Versions(string? text, int? number)
    {
        Assert.That(UpdateVersion.Read(text)?.Number, Is.EqualTo(number));
        if (number != null)
            Assert.That(UpdateVersion.Read(text).ToString(), Is.EqualTo(text));
    }

    [TestCase("https://discord.com/api/webhooks/123/abc_DEF-1", true)]
    [TestCase(" https://discordapp.com/api/webhooks/123/abc \n", true)]
    [TestCase("https://ptb.discord.com/api/v10/webhooks/123/abc", true)]
    [TestCase("https://canary.discord.com/api/webhooks/123/abc", true)]
    [TestCase("http://discord.com/api/webhooks/123/abc", false)]
    [TestCase("https://discord.com.example.org/api/webhooks/123/abc", false)]
    [TestCase("https://example.org/https://discord.com/api/webhooks/123/abc", false)]
    [TestCase("https://discord.com/api/v9/webhooks/123/abc", false)]
    [TestCase("https://discord.com/api/webhooks/123/abc?wait=true", false)]
    [TestCase("https://discord.com/api/webhooks/123/abc\"\nurl = \"x", false)]
    [TestCase("", false)]
    public void WebhookAddresses(string text, bool good)
    {
        var address = WebhookAddress.Read(text);
        Assert.That(address?.Secret, Is.EqualTo(good ? text.Trim() : null));
        Assert.That($"{address}", Does.Not.Contain("123"), "It must not get into a log by accident.");
    }

    private static string Project()
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Tools", "_GraveShift", "make_release_info.py")))
                return dir.FullName;
        }

        throw new DirectoryNotFoundException("The source tree is not above the test's folder.");
    }

    // The file as the workflow writes it, with everything that is in the project today, signed with the same command.
    [Test]
    [Platform(Include = "Linux", Reason = "Needs Python and openssl, as the release workflow does.")]
    public async Task MadeByTheWorkflow()
    {
        const string make = """
            import sys, types
            from pathlib import Path
            import make_release_info as make
            try:
                import yaml
            except ImportError:
                make.read_changelog = lambda: []
            args = types.SimpleNamespace(tag="graveshift-42", commit="d" * 40, branch="main", repository="SkellyVamps/GraveShift")
            zip = Path(sys.argv[1]) / "server.zip"
            zip.write_bytes(b"not really a zip")
            info = make.release_info(args, ["Microsoft.NETCore.App 10.0"])
            (Path(sys.argv[1]) / "update.json").write_text(make.update_json(args, zip, 12345, info), encoding="ascii")
            """;
        using var folder = new UpdateFolder();
        await Execute("python3", "-B", "-c", make, folder.Home);
        await Execute("openssl", "ecparam", "-name", "prime256v1", "-genkey", "-noout", "-out", folder.At("private"));
        await Execute("openssl", "ec", "-in", folder.At("private"), "-pubout", "-out", folder.At("public"));
        await Execute("openssl", "dgst", "-sha256", "-sign", folder.At("private"), "-out", folder.At("update.json.sig"), folder.At("update.json"));

        var info = await File.ReadAllBytesAsync(folder.At("update.json"));
        var signature = await File.ReadAllBytesAsync(folder.At("update.json.sig"));
        var release = SignedRelease.Open(Version, info, signature, new ReleaseKeys(await File.ReadAllTextAsync(folder.At("public"))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(release.Size, Is.EqualTo("not really a zip".Length));
            Assert.That(release.Sha256, Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData("not really a zip"u8))));
            Assert.That(release.UnpackedSize, Is.EqualTo(12345));
            Assert.That(release.Info.Commit, Is.EqualTo(new string('d', 40)));
            Assert.That(release.Info.Migrations, Has.Count.GreaterThan(50));
            Assert.That(release.Info.Postgres, Does.Contain(16));
        }

        async Task Execute(string program, params string[] arguments)
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                WorkingDirectory = Path.Combine(Project(), "Tools", "_GraveShift"),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.That(process.ExitCode, Is.Zero, $"{program}: {await output}{await errors}");
        }
    }

    [Test]
    [Platform(Include = "Linux", Reason = "Needs Python, as the release workflow does.")]
    [Description("The release names its database steps by a rule in Python. The game compares them with what its own database code says.")]
    public async Task StepsAreNamedAsTheGameNamesThem()
    {
        var start = new ProcessStartInfo("python3")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.Combine(Project(), "Tools", "_GraveShift"),
            ArgumentList = { "-B", "-c", "import json, make_release_info; print(json.dumps(make_release_info.read_migrations()))" },
        };
        using var python = Process.Start(start)!;
        var output = python.StandardOutput.ReadToEndAsync();
        var errors = python.StandardError.ReadToEndAsync();
        await python.WaitForExitAsync();
        Assert.That(python.ExitCode, Is.Zero, await errors);

        var json = ReleaseMaker.Make(42);
        json["migrations"] = JsonNode.Parse(await output);
        var steps = ReleaseInfo.Read(ReleaseMaker.Bytes(json)).Migrations.Select(m => m.Id);
        await using var db = new PostgresServerDbContext(new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql("Host=unused").Options);
        Assert.That(steps, Is.EqualTo(db.Database.GetMigrations()));
    }
}
