// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Diagnostics;
using System.IO;
using Content.Server._GraveShift.Database;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// The game and start.sh must mean the same by their common files. So this runs the script's own functions on them.
/// </summary>
[TestOf(typeof(UpdateMarks))]
[Platform(Include = "Linux", Reason = "The start script only runs on Linux.")]
[Parallelizable(ParallelScope.All)]
public sealed class UpdateMarksScriptTest
{
    private const string LastLine = "main \"$@\"; exit $?";

    // What the script has at hand when it installs version 41 over version 40.
    private const string Install =
        """
        for v in 40 41; do mkdir -p versions/graveshift-$v; echo x >versions/graveshift-$v/.verified; echo x >versions/graveshift-$v/Robust.Server; done
        mkdir -p data/database-copies
        printf 'VERSION=graveshift-41\nDATABASE=%s\n' "$SUM" >update/ready
        echo graveshift-40 >versions/current.txt
        CUR=graveshift-40 NEW=graveshift-41 COPY=
        """;

    internal static string ScriptPath()
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "Tools", "_GraveShift", "pelican", "start.sh");
            if (File.Exists(file))
                return file;
        }

        throw new FileNotFoundException("The source tree is not above the test's folder.");
    }

    /// <summary>
    /// Runs commands with all functions of start.sh, but without its main part, in the folder of the server.
    /// </summary>
    internal static async Task<string> Run(UpdateFolder folder, string commands)
    {
        var script = await File.ReadAllTextAsync(ScriptPath());
        Assert.That(script.TrimEnd(), Does.EndWith($"\n{LastLine}"), "The script starts in another way now, change this test.");
        var functions = script.TrimEnd()[..^LastLine.Length];

        var start = new ProcessStartInfo("bash")
        {
            WorkingDirectory = folder.Home,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "-s" },
            Environment = { ["SUM"] = UpdateFolder.Sum },
        };
        using var bash = Process.Start(start)!;
        var output = bash.StandardOutput.ReadToEndAsync();
        var errors = bash.StandardError.ReadToEndAsync();
        await bash.StandardInput.WriteAsync($"{functions}\nROOT=$PWD\n{{\n{commands}\n}} </dev/null\n");
        bash.StandardInput.Close();
        await bash.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Assert.That(await errors, Is.Empty);
        return await output;
    }

    [Test]
    public async Task GameReadsWhatTheScriptWrites([Values] bool copy)
    {
        using var folder = new UpdateFolder();
        var output = await Run(folder,
            $"""
            {Install}
            {(copy ? $"COPY={UpdateFolder.Copy}; echo x >$COPY; echo x >update/db" : "")}
            prepare_trial && switch_and_finish && echo installed
            on_trial && echo trial
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(output, Is.EqualTo("installed\ntrial\n"));
            Assert.That(folder.Marks.OnTrial, Is.True);
            Assert.That(folder.Marks.HasCopy, Is.EqualTo(copy));
            Assert.That(folder.Marks.Database, Is.EqualTo(UpdateFolder.Sum));
        }
    }

    // Each line changes a normal trial. Whether the version still is on trial must be the same on both sides.
    [TestCase("", true)]
    [TestCase("rm update/trial/not-proven", false)]
    [TestCase("rm update/trial/info", false)]
    [TestCase("echo graveshift-40 >versions/current.txt", false)]
    [TestCase(@"printf '\357\273\277graveshift-41 \r\n' >versions/current.txt", true)]
    [TestCase("sed -i 's/$/\\r/' update/trial/info", true)]
    [TestCase("sed -i 's/^VERSION=.*/VERSION=graveshift-41x/' update/trial/info", false)]
    [TestCase("echo VERSION=graveshift-39 >>update/trial/info", false)]
    [TestCase("echo ' VERSION=graveshift-39' >>update/trial/info", true)]
    public async Task BothAgreeOnTheTrial(string change, bool expected)
    {
        using var folder = new UpdateFolder();
        var output = await Run(folder,
            $"""
            {Install}
            prepare_trial && switch_and_finish
            {change}
            read_current; on_trial && echo True || echo False
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(output, Is.EqualTo($"{expected}\n"));
            Assert.That(folder.Marks.OnTrial, Is.EqualTo(expected));
        }
    }

    [Test]
    public async Task ScriptUnderstandsTheReason(
        [Values(DatabaseGate.Unreachable, DatabaseGate.NewerDatabase, DatabaseGate.OtherDatabase, DatabaseGate.NoCopy,
            DatabaseGate.WrongLogin, DatabaseGate.NoDatabase, DatabaseGate.NoRights, DatabaseGate.CannotChange)] string reason,
        [Values] bool trial)
    {
        using var folder = new UpdateFolder();
        if (trial)
            folder.Trial();
        folder.Marks.WriteRefusal(reason);

        // The same question as after the game has ended, then what the script says.
        var output = await Run(folder,
            """
            sleep() { :; }
            tell_once() { :; }
            stay_off() { echo off; }
            CUR=graveshift-41
            [[ -e $T/refused || -e $U/refused ]] && echo found
            refused && echo again
            """);

        var (text, end) = reason switch
        {
            DatabaseGate.Unreachable => ("The database cannot be reached", "again\n"),
            DatabaseGate.NewerDatabase => ("already changed by a newer version", "off\n"),
            DatabaseGate.OtherDatabase => ("not the database from before the update", "off\n"),
            DatabaseGate.NoCopy => ("no copy was made", "off\n"),
            DatabaseGate.WrongLogin => ("does not accept the user or the password", "off\n"),
            DatabaseGate.NoDatabase => ("no database with the name", "off\n"),
            DatabaseGate.NoRights => ("no right to use the database", "off\n"),
            _ => ("no right to change the tables", "off\n"),
        };
        Assert.That(output, Does.StartWith("found\n").And.Contain(text).And.EndWith(end));
    }

    [Test]
    public async Task ScriptSeesThatTheDatabaseIsBeingChanged()
    {
        using var folder = new UpdateFolder().Trial();
        const string look = "[[ -e $T/migrating ]] && echo yes || echo no";
        folder.Marks.SetMigrating(true);
        Assert.That(await Run(folder, look), Is.EqualTo("yes\n"));
        folder.Marks.SetMigrating(false);
        Assert.That(await Run(folder, look), Is.EqualTo("no\n"));
    }

    // The names that the script gives to the game.
    [Test]
    public async Task ScriptSetsTheVariables()
    {
        Assert.That(await File.ReadAllTextAsync(ScriptPath()),
            Does.Contain($"export {UpdateMarks.HomeVariable}=$ROOT {UpdateMarks.ScriptVariable}=$SCRIPT_VERSION"));
    }
}
