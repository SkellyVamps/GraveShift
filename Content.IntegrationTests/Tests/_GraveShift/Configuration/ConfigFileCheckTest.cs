// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.IO;
using Content.IntegrationTests.Fixtures;
using Content.Server._GraveShift.Configuration;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._GraveShift.Configuration;

[TestOf(typeof(ConfigFileCheck))]
public sealed class ConfigFileCheckTest : GameTest
{
    private static readonly TestCaseData[] Mistakes =
    [
        new TestCaseData("[discord]\nguild_id = \"1\"\nround_end_role = \"\"\n\nround_end_role = \"2\"\n",
            new[] { "The setting round_end_role is there 2 times under [discord], in the lines 3 and 5." }).SetName("Setting twice"),
        new TestCaseData("[discord]\r\ntoken = \"hidden\"\r\ntoken = \"hidden\"\r\nguild_id = \"1\"\r\nguild_id = \"1\"\r\n",
            new[] { "The setting token is there 2 times", "The setting guild_id is there 2 times under [discord], in the lines 4 and 5." }).SetName("Two settings twice"),
        new TestCaseData("[discord]\nguild_id = \"1\"\n[game]\nhostname = \"a\"\n[discord] # again\ntoken = \"hidden\"\n",
            new[] { "The section [discord] is there 2 times, in the lines 1 and 5." }).SetName("Section twice"),
        new TestCaseData("[game]\nhostname = \"hidden\nmaxplayers = 5\n", new[] { "can't be read" }).SetName("Quote missing"),
        new TestCaseData("[game]\nhostname \"hidden\"\n", new[] { "can't be read" }).SetName("Equals sign missing"),
        new TestCaseData("[database]\npg_port = \"hidden\"\n", new[] { "The setting database.pg_port needs a whole number" }).SetName("Text for a number"),
        new TestCaseData("[game]\nlobbyenabled = \"hidden\"\n", new[] { "The setting game.lobbyenabled needs true or false" }).SetName("Text for a switch"),
        new TestCaseData("[game]\nhostname = [\"hidden\"]\n", new[] { "The setting game.hostname has a value of a kind" }).SetName("List"),
    ];

    [TestCaseSource(nameof(Mistakes))]
    public void NamesTheMistake(string text, string[] expected)
    {
        var found = ConfigFileCheck.Find(text, Server.ResolveDependency<IConfigurationManager>());

        Assert.That(found, Has.Count.EqualTo(expected.Length), string.Join('\n', found));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.That(found[i], Does.Contain(expected[i]));
        }

        Assert.That(string.Join('\n', found), Does.Not.Contain("hidden"), "A value could be a password.");
    }

    // The same name in two sections, numbers and switches in quotes, and settings that nobody knows any more worked before too.
    [TestCase("")]
    [TestCase("# round_end_role = 1\n[discord]\nround_end_role = \"\"\n[game]\nround_end_role = \"\"\n")]
    [TestCase("[game]\nlobbyenabled = \"true\"\nmaxplayers = \"5\"\nremoved_long_ago = 3\n")]
    [TestCase("[game]\ndesc = \"\"\"\nhostname = a\nhostname = b\n\"\"\"\nhostname = \"c\"\n")]
    public void AcceptsWhatTheEngineReads(string text)
    {
        Assert.That(ConfigFileCheck.Find(text, Server.ResolveDependency<IConfigurationManager>()), Is.Empty);
    }

    // The file that each release brings along must pass.
    [Test]
    public void AcceptsOurOwnFile()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Resources", "ConfigPresets")))
        {
            folder = folder.Parent;
        }

        Assert.That(folder, Is.Not.Null);
        var path = Path.Combine(folder!.FullName, "Resources", "ConfigPresets", "server_config.toml");
        Assert.That(ConfigFileCheck.Find(File.ReadAllText(path), Server.ResolveDependency<IConfigurationManager>()), Is.Empty);
    }

    [Test]
    public void FindsTheSameFileAsTheEngine()
    {
        Assert.That(ConfigFileCheck.FilePath(["game"]), Is.EqualTo(Path.Combine(AppContext.BaseDirectory, "server_config.toml")));
        Assert.That(ConfigFileCheck.FilePath(["game", "--config-file", "other.toml"]), Is.EqualTo("other.toml"));
    }
}
