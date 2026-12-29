// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.IO;
using System.Linq;
using Content.Goobstation.Server._GraveShift.Updates;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// Staff see which settings a new version brings, by name only.
/// </summary>
[TestOf(typeof(ConfigKeys))]
[Parallelizable(ParallelScope.All)]
public sealed class ConfigKeysTest
{
    private const string Example =
        """
        top = 1
        # A sentence with a = in it.
        # not_really = "a setting"
        [net] # a comment
        port = 1212
          tickrate=30

        [graveshift.update]
        watch = false
        webhook = "[database]"
        """;

    // Each own config, and what is new for it.
    [TestCase("", "top net.port net.tickrate graveshift.update.watch graveshift.update.webhook")]
    [TestCase(Example, "")]
    [TestCase("top = 5\n[net]\nport = 1\ntickrate = 2", "graveshift.update.watch graveshift.update.webhook")]
    [TestCase("top = 5\r\n[ net ]\r\n\"port\"=1\r\n\t'tickrate'\t= 2\r\n[graveshift . \"update\"]\r\nwatch = true\r\nwebhook = \"\"\r\n", "")]
    [TestCase("\uFEFF[net]\nport = 1\ntickrate = 2\n[graveshift]\nupdate.watch = 1\nupdate . webhook = 1\n", "top")]
    [TestCase("top = 1\nnet.port = 1\nnet.tickrate = 1\ngraveshift.update.watch = 1\ngraveshift.update.webhook = 1", "")]
    public void Missing(string own, string expected)
    {
        Assert.That(string.Join(' ', ConfigKeys.Missing(Example, own)), Is.EqualTo(expected));
    }

    // Somebody who has put a # in front knows the setting.
    [TestCase("[net]\nport = 1\n#tickrate = 30\n", true)]
    [TestCase("[net]\nport = 1\n##  tickrate = 30\n", true)]
    [TestCase("[database]\n# [net]\n# port = 1\n# tickrate = 30\n", true)]
    [TestCase("[net]\nport = 1\n# [other]\n# tickrate = 30\n", true)]
    [TestCase("[net]\nport = 1\n[database]\n# tickrate = 30\n", false)]
    [TestCase("[net]\nport = 1\n# the tickrate = 30\n", false)]
    [TestCase("[net]\nport = 1\ntickrate_two = 30\n", false)]
    [TestCase("[net]\nport = 1\nTickrate = 30\n", false)]
    public void Comments(string own, bool known)
    {
        Assert.That(ConfigKeys.Missing(Example, own).Contains("net.tickrate"), Is.EqualTo(!known));
    }

    // Lines of a longer text are no settings, whatever they look like.
    [Test]
    public void LongTexts()
    {
        const string own = "[a]\ndesc = \"\"\"\n[net]\nport = 1\n\"\"\"\nx = '''one line'''\ny = 1\nrules = '''\ntickrate = 1 '''\n";
        Assert.That(ConfigKeys.Missing(own, ""), Is.EqualTo(new[] { "a.desc", "a.x", "a.y", "a.rules" }));
        Assert.That(ConfigKeys.Missing(Example, own), Does.Contain("net.port").And.Contain("net.tickrate"));
    }

    [Test]
    public void ValuesAreNeverShown()
    {
        const string secret = "[database]\npg_password = \"hunter2 = x\"\nbroken hunter2 = 5\n= hunter2\n[hunter2\nhunter2]\n\"hun ter2\" = 1\n";
        Assert.That(string.Join(' ', ConfigKeys.Missing(secret, "")), Is.EqualTo("database.pg_password"));
        Assert.That(ConfigKeys.Missing("", secret), Is.Empty);
    }

    [Test]
    public void OurOwnExample()
    {
        var project = Path.GetDirectoryName(UpdateMarksScriptTest.ScriptPath())!;
        var text = File.ReadAllText(Path.Combine(project, "..", "..", "..", "Resources", "ConfigPresets", "server_config.toml"));
        var all = ConfigKeys.Missing(text, "");
        Assert.That(all, Does.Contain("graveshift.update.watch").And.Contain("database.pg_password").And.Contain("net.port").And.Contain("discord.update_channel_id"));
        Assert.That(all, Is.All.Match(@"\A[a-z0-9_]+(\.[a-zA-Z0-9_]+)+\z"));
        Assert.That(ConfigKeys.Missing(text, text), Is.Empty);
        Assert.That(ConfigKeys.Missing(text, text.Replace("\nwatch = false", "")), Is.EqualTo(new[] { "graveshift.update.watch" }));
    }
}
