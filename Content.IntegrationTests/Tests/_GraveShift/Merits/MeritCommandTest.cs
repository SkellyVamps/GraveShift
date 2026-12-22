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

            // Eleven gates, then the running round and the record views.
            Assert.That(shell.Lines, Has.Count.EqualTo(13));
            Assert.That(text, Does.Contain("ChiefEngineer: 0 qualify, needs 5 Engineering"));
            Assert.That(text, Does.Contain("Captain: 0 qualify, needs 12 in total"));
            Assert.That(text, Does.Contain(Text("cmd-merits-stats-waived")));
            Assert.That(shell.Lines[11], Is.EqualTo("This round: 0 entries, +0 / -0 points, 0 givers, 0 moves"));
            Assert.That(shell.Lines[12], Is.EqualTo("Record views this round: 0 by 0 authorities"));
        }

        // With the valve off the jobs read as locked, and a qualifying account is counted.
        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 0);
        await Run("merits_grant", name, Medical, "1", "more");
        shell = await Run("merits_stats");
        text = string.Join('\n', shell.Lines);
        Assert.That(text, Does.Contain("Chemist: 1 qualify, needs 3 Medical - " + Text("cmd-merits-stats-locked")));

        // The running round: what was recorded, by whom, the moves and the record views.
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var doctor = await MakeCrew(MedicalDoctor);

        Assert.That((await Issue(captain, engineer.Mind, count: 3)).Success, Is.True);
        Assert.That((await Issue(captain, doctor.Mind, demerit: true, count: 2)).Success, Is.True);
        Assert.That((await View(ServerSession!, await Token(engineer.Mind))).Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That((await View(ServerSession!, await Token(doctor.Mind))).Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That((await Assign(ServerSession!, await Token(doctor.Mind), Engineering)).Success, Is.True);

        shell = await Run("merits_stats");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Has.Count.EqualTo(14));
            Assert.That(shell.Lines[11], Is.EqualTo("This round: 2 entries, +3 / -2 points, 1 givers, 1 moves"));
            Assert.That(shell.Lines[12], Is.EqualTo("Record views this round: 2 by 1 authorities"));
            Assert.That(shell.Lines[13], Does.StartWith($"Giver {name} ("));
            Assert.That(shell.Lines[13], Does.EndWith("): +3 / -2 to 2 people"));
        }
    }

    [Test]
    [Description("merits_show prints the true sum when it is below what the standing reads.")]
    public async Task ShowPrintsTheTrueSum()
    {
        var name = ServerSession!.Name;
        await Run("merits_grant", name, Engineering, "-9", "buried");
        await Run("merits_grant", name, Medical, "-2", "above the floor");

        var shell = await Run("merits_show", name);
        var text = string.Join('\n', shell.Lines);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Does.Contain("Engineering: -3 (sum -9)"));
            Assert.That(shell.Lines, Does.Contain("Medical: -2"));
            Assert.That(shell.Lines, Does.Contain("Security: 0"));
            Assert.That(text, Does.Contain("Total: -5"));
            Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(-3));
        }
    }

    [Test]
    [Description("merits_given lists what an account recorded for others; merits_pairs lists the pairs with the most merit points.")]
    public async Task GivenAndPairs()
    {
        var name = ServerSession!.Name;
        var two = await MakeCrew(StationEngineer);
        var one = await MakeCrew(StationEngineer);
        var none = await MakeCrew(StationEngineer);

        // The test player gave one account two merit points in two entries, another one, and a third only a
        // demerit and a merit that was voided.
        await Seed(two.User, PlayerUser, 1, ageDays: 2);
        await Seed(two.User, PlayerUser, 1, ageDays: 1);
        await Seed(one.User, PlayerUser, 1, ageDays: 3);
        await Seed(none.User, PlayerUser, -3, ageDays: 1);
        await Seed(none.User, PlayerUser, 3, status: MeritEntryStatus.Voided, ageDays: 1);

        // Outside the default 30 days.
        await Seed(one.User, PlayerUser, 3, ageDays: 40);

        var shell = await Run("merits_given", name);
        var text = string.Join('\n', shell.Lines);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);

            // Five entries of the period, then one total per receiver.
            Assert.That(shell.Lines, Has.Count.EqualTo(8));
            Assert.That(shell.Lines.Take(5), Is.All.StartWith("#"));
            Assert.That(shell.Lines.Skip(5), Is.All.StartWith("Total for "));
            Assert.That(text, Does.Contain(two.User.UserId.ToString()));
            Assert.That(text, Does.Contain($"({two.User.UserId}): +2 / -0"));
            Assert.That(text, Does.Contain($"({one.User.UserId}): +1 / -0"));
            Assert.That(text, Does.Contain($"({none.User.UserId}): +0 / -3"), "A voided entry is no part of a total.");
        }

        // A longer period reaches the old entry.
        shell = await Run("merits_given", name, "60");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(string.Join('\n', shell.Lines), Does.Contain($"({one.User.UserId}): +4 / -0"));

        // Someone who recorded nothing. Looked up after they left: the player lookup of a connected player
        // reads connection data that a test session does not have.
        var twoName = two.Session.Name;
        var oneName = one.Session.Name;
        await Server.RemoveDummySession(two.Session);
        await RunTicksSync(5);

        shell = await Run("merits_given", twoName);
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { Text("cmd-merits-show-none") }));

        // Pairs with at least two merit points: one pair, and not the pair with one point.
        shell = await Run("merits_pairs", "30", "2");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Has.Count.EqualTo(1));
            Assert.That(shell.Lines[0], Is.EqualTo($"{name} -> {twoName}: 2 merit points"));
        }

        // The default minimum of six finds nobody.
        shell = await Run("merits_pairs");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { Text("cmd-merits-pairs-none") }));

        // With the old entry in the period the second pair has four.
        shell = await Run("merits_pairs", "60", "1");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[]
        {
            $"{name} -> {oneName}: 4 merit points",
            $"{name} -> {twoName}: 2 merit points",
        }));

        // Bad arguments print the help.
        foreach (var args in new[]
                 {
                     new[] { "merits_pairs", "many" }, new[] { "merits_pairs", "30", "0" },
                     new[] { "merits_pairs", "0" }, new[] { "merits_pairs", "30", "2", "x" },
                     new[] { "merits_given" }, new[] { "merits_given", name, "soon" },
                     new[] { "merits_given", name, "0" }, new[] { "merits_given", name, "30", "x" },
                 })
        {
            shell = await Run(args[0], args.Skip(1).ToArray());
            Assert.That(shell.Errors, Has.Count.EqualTo(1), string.Join(' ', args));
            Assert.That(shell.Lines, Is.EqualTo(new[] { Text($"cmd-{args[0]}-help") }), string.Join(' ', args));
        }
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
