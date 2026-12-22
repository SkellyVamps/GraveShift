// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Shared.Console;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestOf(typeof(MeritsGrantCommand))]
public sealed class MeritCommandTest : MeritGameTest
{
    [SidedDependency(Side.Server)] private IConsoleHost _console = default!;
    [SidedDependency(Side.Client)] private MeritClientSystem _clientMerits = default!;

    /// <summary>
    /// A console that keeps what a command printed.
    /// </summary>
    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public readonly List<string> Errors = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }

    private async Task<RecordingShell> Run(string command, params string[] args)
    {
        var shell = new RecordingShell(_console);
        await Server.WaitPost(() =>
        {
            Assert.That(_console.AvailableCommands, Does.ContainKey(command));
            _console.AvailableCommands[command].Execute(shell, $"{command} {string.Join(' ', args)}", args);
        });
        await RunTicksSync(2);
        return shell;
    }

    [Test]
    [Description("merits_grant writes a filed administrative row; merits_void takes it away and gives it back.")]
    public async Task GrantVoidAndRestore()
    {
        var name = ServerSession!.Name;

        var shell = await Run("merits_grant", name, Engineering, "4", "rebuilt", "the", "engine");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-done")));

        var row = (await Rows(PlayerUser)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Kind, Is.EqualTo((int) MeritEntryKind.AdminGrant));
            Assert.That(row.Status, Is.EqualTo((int) MeritEntryStatus.Filed));
            Assert.That(row.Amount, Is.EqualTo(4));
            Assert.That(row.Department, Is.EqualTo(Engineering));
            Assert.That(row.GiverUserId, Is.Null);
            Assert.That(row.GiverName, Is.EqualTo("Server"));
            Assert.That(row.ReasonId, Is.EqualTo(MeritSystem.AdminGrantReason));
            Assert.That(row.Note, Is.EqualTo("rebuilt the engine"));
            Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(4));
        }

        shell = await Run("merits_void", row.Id.ToString());
        Assert.That(shell.Errors, Is.Empty);
        Assert.That((await Rows(PlayerUser)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Voided));
        Assert.That(await Standing(PlayerUser, Engineering), Is.Zero);

        shell = await Run("merits_void", row.Id.ToString());
        Assert.That(shell.Errors, Is.Empty);
        Assert.That((await Rows(PlayerUser)).Single().Status, Is.EqualTo((int) MeritEntryStatus.Filed));
        Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(4));

        // A negative grant is a demerit.
        shell = await Run("merits_grant", name, Engineering, "-1", "left", "the", "airlock", "open");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(3));
    }

    [Test]
    public async Task ShowAndStats()
    {
        var name = ServerSession!.Name;
        await Run("merits_grant", name, Medical, "2", "note [bold]with markup[/bold]");

        var shell = await Run("merits_show", name);
        var text = string.Join('\n', shell.Lines);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(text, Does.Contain("Medical: 2"));
            Assert.That(text, Does.Contain("Engineering: 0"));
            Assert.That(text, Does.Contain("Total: 2"));
            Assert.That(text, Does.Contain("note [bold]with markup[/bold]"));
            Assert.That(text, Does.Contain(MeritSystem.AdminGrantReason));
        }

        shell = await Run("merits_stats");
        text = string.Join('\n', shell.Lines);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Has.Count.EqualTo(11));
            Assert.That(text, Does.Contain("ChiefEngineer: 0 qualify, needs 5 Engineering"));
            Assert.That(text, Does.Contain("Captain: 0 qualify, needs 12 in total"));
            Assert.That(text, Does.Contain(Text("cmd-merits-stats-waived")));
        }

        // With the valve off the jobs read as locked, and a qualifying account is counted.
        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 0);
        await Run("merits_grant", name, Medical, "1", "more");
        shell = await Run("merits_stats");
        text = string.Join('\n', shell.Lines);
        Assert.That(text, Does.Contain("Chemist: 1 qualify, needs 3 Medical - " + Text("cmd-merits-stats-locked")));
    }

    [Test]
    [Description("merits_stats recounts, and clients are told when that opens or locks a job.")]
    public async Task StatsTellsClientsWhatChanged()
    {
        // Standing alone decides here; the exam's part in the count is tested in MeritExamTest.
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 1);
        await RunOnServer(() => Merits.RecountAndPush());
        await RunTicksSync(5);
        Assert.That(_clientMerits.State!.WaivedGates, Does.Contain(ChiefEngineer));

        // A filed row that nothing has counted yet.
        await Seed(PlayerUser, null, 5);
        await RunTicksSync(5);
        Assert.That(_clientMerits.State!.WaivedGates, Does.Contain(ChiefEngineer));

        var shell = await Run("merits_stats");
        await RunTicksSync(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(string.Join('\n', shell.Lines),
                Does.Contain("ChiefEngineer: 1 qualify, needs 5 Engineering - " + Text("cmd-merits-stats-locked")));
            Assert.That(_clientMerits.State!.WaivedGates, Does.Not.Contain(ChiefEngineer));
            Assert.That(_clientMerits.State.WaivedGates, Does.Contain(HeadOfSecurity));
        }
    }

    [Test]
    public async Task BadArguments()
    {
        var name = ServerSession!.Name;

        var shell = await Run("merits_grant", name, "Silicon", "1", "x");
        Assert.That(shell.Errors, Is.EqualTo(new[] { Text("cmd-merits-bad-department") }));

        foreach (var amount in new[] { "0", "51", "-51", "many" })
        {
            shell = await Run("merits_grant", name, Engineering, amount, "x");
            Assert.That(shell.Errors, Is.EqualTo(new[] { Text("cmd-merits-bad-amount") }), amount);
        }

        shell = await Run("merits_grant", name, Engineering, "1");
        Assert.That(shell.Errors, Has.Count.EqualTo(1));

        shell = await Run("merits_void", "999999");
        Assert.That(shell.Errors, Is.EqualTo(new[] { Text("cmd-merits-no-entry") }));

        shell = await Run("merits_void", "abc");
        Assert.That(shell.Errors, Is.EqualTo(new[] { Text("cmd-merits-no-entry") }));

        Assert.That(await Rows(PlayerUser), Is.Empty);
    }
}
