// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
    [Description("merits_grant adds to a counter and merits_set sets it, both as administrative entries; merits_void takes an entry away and gives it back.")]
    public async Task GrantSetVoidAndRestore()
    {
        var name = ServerSession!.Name;

        var shell = await Run("merits_grant", name, Engineering, "4", "rebuilt", "the", "engine");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[]
        {
            SLoc.GetString("cmd-merits-changed", ("department", Engineering), ("applied", "+4"), ("points", 4)),
        }));

        var row = (await Rows(PlayerUser)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.Kind, Is.EqualTo((int) StandingChangeKind.Admin));
            Assert.That(row.Status, Is.EqualTo((int) StandingChangeStatus.Applied));
            Assert.That((row.Amount, row.Applied), Is.EqualTo((4, 4)));
            Assert.That(row.Department, Is.EqualTo(Engineering));
            Assert.That(row.AuthorUserId, Is.Null);
            Assert.That(row.Reason, Is.EqualTo("rebuilt the engine"));
            Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(4));
        }

        shell = await Run("merits_void", row.Id.ToString());
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { SLoc.GetString("cmd-merits-voided", ("id", row.Id)) }));
        Assert.That((await Rows(PlayerUser)).Single().Status, Is.EqualTo((int) StandingChangeStatus.Voided));
        Assert.That(await Standing(PlayerUser, Engineering), Is.Zero);

        shell = await Run("merits_void", row.Id.ToString());
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { SLoc.GetString("cmd-merits-restored", ("id", row.Id)) }));
        Assert.That((await Rows(PlayerUser)).Single().Status, Is.EqualTo((int) StandingChangeStatus.Applied));
        Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(4));

        shell = await Run("merits_grant", name, Engineering, "-1", "left", "the", "airlock", "open");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(3));

        // A correction stops at the limits of the counter like any change.
        shell = await Run("merits_grant", name, Engineering, "-10", "too", "much");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(await Standing(PlayerUser, Engineering), Is.Zero);

        shell = await Run("merits_set", name, Security, "150", "moved", "from", "another", "server");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[]
        {
            SLoc.GetString("cmd-merits-changed", ("department", Security), ("applied", "+150"), ("points", 150)),
        }));
        Assert.That(await Standing(PlayerUser, Security), Is.EqualTo(150));
        Assert.That(await StoredStanding(PlayerUser, Security), Is.EqualTo(150));

        var set = (await Rows(PlayerUser)).First();
        Assert.That((set.Kind, set.SetValue, set.Applied), Is.EqualTo(((int) StandingChangeKind.Admin, (int?) 150, 150)));

        // The history replays to what the counters read.
        shell = await Run("merits_recount", name);
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { Text("cmd-merits-recount-same") }));
    }

    private string ExamName(string exam) => SProtoMan.Index<MeritExamPrototype>(exam).DisplayName;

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
            Assert.That(shell.Lines, Does.Contain("Medical: 2"));
            Assert.That(shell.Lines, Does.Contain("Engineering: 0"));
            Assert.That(shell.Lines, Does.Contain("Silicon: 0"));
            foreach (var exam in new[] { MeritMath.ExamId, "Security", "Medical", "Science", "Engineering", "Cargo" })
            {
                Assert.That(shell.Lines, Does.Contain($"{ExamName(exam)}: not passed, 0 attempts"));
            }
            Assert.That(text, Does.Contain("note [bold]with markup[/bold]"));
            Assert.That(text, Does.Contain("Admin [Applied]"));
        }

        shell = await Run("merits_stats");
        text = string.Join('\n', shell.Lines);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);

            // Twenty-four gates, six exams, then the running round and the record views.
            Assert.That(shell.Lines, Has.Count.EqualTo(32));
            Assert.That(shell.Lines, Does.Contain($"{ExamName(MeritMath.ExamId)}: passed by 0 accounts"));
            Assert.That(shell.Lines, Does.Contain($"{ExamName("Security")}: passed by 0 accounts"));
            Assert.That(text, Does.Contain("ChiefEngineer: 0 accounts qualify, needs Engineering 200 and the " + ExamName("Engineering") + " - " + Text("cmd-merits-stats-open")));
            Assert.That(text, Does.Contain("Warden: 0 accounts qualify, needs Security 150 - " + Text("cmd-merits-stats-open")));
            Assert.That(shell.Lines[30], Is.EqualTo("This round: 0 entries, +0 / -0 points, 0 authors, 0 overturns, 0 moves"));
            Assert.That(shell.Lines[31], Is.EqualTo("Record views this round: 0 by 0 rank holders"));
        }

        // An account with the points is counted; for a command job only with the exam.
        await SetPoints(PlayerUser, Security, 200);
        shell = await Run("merits_stats");
        text = string.Join('\n', shell.Lines);
        Assert.That(text, Does.Contain("Warden: 1 accounts qualify"));
        Assert.That(text, Does.Contain("HeadOfSecurity: 0 accounts qualify"));

        // The command exam does not count for a department head.
        await Run("merits_exam", name, "pass");
        shell = await Run("merits_stats");
        Assert.That(string.Join('\n', shell.Lines), Does.Contain("HeadOfSecurity: 0 accounts qualify"));
        Assert.That(shell.Lines, Does.Contain($"{ExamName(MeritMath.ExamId)}: passed by 1 accounts"));

        await Run("merits_exam", name, "pass", "Security");
        shell = await Run("merits_stats");
        Assert.That(string.Join('\n', shell.Lines), Does.Contain("HeadOfSecurity: 1 accounts qualify"));
        Assert.That(shell.Lines, Does.Contain($"{ExamName("Security")}: passed by 1 accounts"));

        // The running round: what was changed, by whom, the moves and the record views.
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var doctor = await MakeCrew(MedicalDoctor);
        await SetPoints(doctor.User, Medical, 5);

        Assert.That((await Change(captain, engineer.Mind, Engineering, 3)).Success, Is.True);
        Assert.That((await Change(captain, doctor.Mind, Medical, -1)).Success, Is.True);
        Assert.That((await View(ServerSession!, await Token(engineer.Mind))).Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That((await View(ServerSession!, await Token(doctor.Mind))).Status, Is.EqualTo(MeritViewStatus.Ok));
        Assert.That((await Move(ServerSession!, await Token(doctor.Mind), StationEngineer, wait: false)).Success, Is.True);

        shell = await Run("merits_stats");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Has.Count.EqualTo(33));
            Assert.That(shell.Lines[30], Is.EqualTo("This round: 2 entries, +3 / -1 points, 1 authors, 0 overturns, 1 moves"));
            Assert.That(shell.Lines[31], Is.EqualTo("Record views this round: 2 by 1 rank holders"));
            Assert.That(shell.Lines[32], Does.StartWith($"{name} ("));
            Assert.That(shell.Lines[32], Does.EndWith("): +3 / -1 to 2 people"));
        }

        // What the Captain's seat has left.
        shell = await Run("merits_limits", name);
        text = string.Join('\n', shell.Lines);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(text, Does.Contain("seat Captain"));
            Assert.That(text, Does.Contain("Pool: +3 of 4 given, -1 of 1 taken"));
            Assert.That(text, Does.Contain("Overturns left: 3 of 3"));
            Assert.That(text, Does.Contain("Job changes left: 9 of 10"));
        }

        // A lost PDA: the one the player carries becomes the one issued to them.
        var carried = await IssuedPda(captain);
        shell = await Run("merits_rebind", name);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Has.Count.EqualTo(1));
            Assert.That(shell.Lines[0], Does.Contain(name).And.Contain("is now the PDA issued to"));
            Assert.That(await IssuedPda(captain), Is.EqualTo(carried));
        }

        shell = await Run("merits_rebind", "nobody-by-this-name");
        Assert.That(shell.Errors, Is.EqualTo(new[] { Text("cmd-merits-no-player") }));

        // Everything that author did in the round, taken back in one go.
        shell = await Run("merits_void_given", name, Ticker.RoundId.ToString());
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { SLoc.GetString("cmd-merits-void-given-done", ("count", 2), ("round", Ticker.RoundId)) }));
        Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
        Assert.That(await Standing(doctor.User, Medical), Is.EqualTo(5));
    }

    [Test]
    [Description("Voided and undone entries count against the limit on a pair, but are still no part of what merits_pairs and the merits_given totals show.")]
    public async Task PairsAndTotalsLeaveOutVoidedAndUndone()
    {
        var name = ServerSession!.Name;
        var other = await MakeCrew(StationEngineer);

        await Seed(other.User, PlayerUser, 1, ageHours: 24);
        var voided = await Seed(other.User, PlayerUser, 8, ageHours: 23);
        var undone = await Seed(other.User, PlayerUser, 4, ageHours: 22);
        Assert.That((await Run("merits_void", voided.Id.ToString())).Errors, Is.Empty);
        var result = await RunOnServer(() => Manager.SetStatus(other.User, new[] { undone.Id }, StandingChangeStatus.Undone, StandingChangeStatus.Applied));
        Assert.That(result?.Changed, Has.Count.EqualTo(1));

        await Server.WaitAssertion(() =>
            Assert.That(Merits.PairUsed(PlayerUser, other.User), Is.EqualTo(new StandingAllowance(13, 0))));

        var shell = await Run("merits_pairs", "30", "1");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { $"{name} -> {other.Session.Name}: 1 points" }));

        shell = await Run("merits_given", name);
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Has.Count.EqualTo(4));
        Assert.That(shell.Lines[3], Does.Contain($"({other.User.UserId}): +1 / -0"));
    }

    [Test]
    [Description("merits_given lists what an account gave and took; merits_pairs lists the pairs with the most points given.")]
    public async Task GivenAndPairs()
    {
        var name = ServerSession!.Name;
        var two = await MakeCrew(StationEngineer);
        var one = await MakeCrew(StationEngineer);
        var none = await MakeCrew(StationEngineer);

        // The test player gave one account sixteen points in two entries, another one, and a third only a
        // deduction and an award that was voided.
        await Seed(two.User, PlayerUser, 8, ageHours: 48);
        await Seed(two.User, PlayerUser, 8, ageHours: 24);
        await Seed(one.User, PlayerUser, 1, ageHours: 72);
        await Seed(none.User, null, 5, ageHours: 30);
        await Seed(none.User, PlayerUser, -3, ageHours: 24);
        var voided = await Seed(none.User, PlayerUser, 3, ageHours: 23);
        Assert.That((await Run("merits_void", voided.Id.ToString())).Errors, Is.Empty);

        // Outside the default 30 days.
        await Seed(one.User, PlayerUser, 3, ageHours: 40 * 24);

        var shell = await Run("merits_given", name);
        var text = string.Join('\n', shell.Lines);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);

            // Five entries of the period, then one total per receiver.
            Assert.That(shell.Lines, Has.Count.EqualTo(8));
            Assert.That(shell.Lines.Take(5), Is.All.StartWith("#"));
            Assert.That(shell.Lines.Skip(5), Is.All.StartWith("Total for "));
            Assert.That(text, Does.Contain($"({two.User.UserId}): +16 / -0"));
            Assert.That(text, Does.Contain($"({one.User.UserId}): +1 / -0"));
            Assert.That(text, Does.Contain($"({none.User.UserId}): +0 / -3"), "A voided entry is no part of a total.");
        }

        // A longer period reaches the old entry.
        shell = await Run("merits_given", name, "60");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(string.Join('\n', shell.Lines), Does.Contain($"({one.User.UserId}): +4 / -0"));

        // Someone who gave nothing. Looked up after they left: the player lookup of a connected player
        // reads connection data that a test session does not have.
        var twoName = two.Session.Name;
        var oneName = one.Session.Name;
        await Server.RemoveDummySession(two.Session);
        await RunTicksSync(5);

        shell = await Run("merits_given", twoName);
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { Text("cmd-merits-show-none") }));

        // The default minimum of fifteen finds the one pair that has reached the limit on a pair.
        shell = await Run("merits_pairs");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Is.EqualTo(new[] { $"{name} -> {twoName}: 16 points" }));
        }

        shell = await Run("merits_pairs", "30", "17");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[] { Text("cmd-merits-pairs-none") }));

        // With the old entry in the period the second pair has four.
        shell = await Run("merits_pairs", "60", "1");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Is.EqualTo(new[]
        {
            $"{name} -> {twoName}: 16 points",
            $"{name} -> {oneName}: 4 points",
        }));

        // Bad arguments print the help.
        foreach (var args in new[]
                 {
                     new[] { "merits_pairs", "many" }, new[] { "merits_pairs", "30", "0" },
                     new[] { "merits_pairs", "0" }, new[] { "merits_pairs", "30", "2", "x" },
                     new[] { "merits_given" }, new[] { "merits_given", name, "soon" },
                     new[] { "merits_given", name, "0" }, new[] { "merits_given", name, "30", "x" },
                     new[] { "merits_void_given", name }, new[] { "merits_void_given", name, "x" },
                     new[] { "merits_recount" }, new[] { "merits_limits" }, new[] { "merits_stats", "x" },
                     new[] { "merits_rebind" }, new[] { "merits_rebind", name, "x" },
                 })
        {
            shell = await Run(args[0], args.Skip(1).ToArray());
            Assert.That(shell.Errors, Has.Count.EqualTo(1), string.Join(' ', args));
            Assert.That(shell.Lines, Is.EqualTo(new[] { Text($"cmd-{args[0]}-help") }), string.Join(' ', args));
        }
    }

    [Test]
    public async Task BadArguments()
    {
        var name = ServerSession!.Name;

        var shell = await Run("merits_grant", name, "Civilian", "1", "x");
        Assert.That(shell.Errors, Is.EqualTo(new[] { Text("cmd-merits-bad-department") }));

        var badAmount = SLoc.GetString("cmd-merits-bad-amount", ("max", 230));
        foreach (var amount in new[] { "0", "231", "-231", "many" })
        {
            shell = await Run("merits_grant", name, Engineering, amount, "x");
            Assert.That(shell.Errors, Is.EqualTo(new[] { badAmount }), amount);
        }

        var badValue = SLoc.GetString("cmd-merits-bad-value", ("max", 230));
        foreach (var value in new[] { "-1", "231", "many" })
        {
            shell = await Run("merits_set", name, Engineering, value, "x");
            Assert.That(shell.Errors, Is.EqualTo(new[] { badValue }), value);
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
