// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Robust.Shared.Analyzers;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The stop of all staff actions from Discord, which has to last over a restart of the server.
/// </summary>
[TestOf(typeof(ClerkSystem))]
public sealed class ClerkStopSwitchTest : ClerkTest
{
    private const string FileFault = "The file \"clerk-stopped\"";

    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;

    private IWritableDirProvider _folder = default!;

    private List<string> Log => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    private bool FileThere => _folder.Exists(ClerkSystem.StopFile);

    /// <summary>
    /// A data folder in which nothing works.
    /// </summary>
    [Virtual]
    public class BrokenFolder : DispatchProxy
    {
        protected override object Invoke(MethodInfo? method, object?[]? args) => throw new UnauthorizedAccessException("test: no access");
    }

    public override async Task DoSetup()
    {
        await base.DoSetup();
        _folder = Clerk.DataFolder;
        Assert.That(FileThere, Is.False, "Another test has left the file behind.");
        Assert.That(Clerk.StaffActionsAllowed);
    }

    public override async Task DoTeardown()
    {
        await Server.WaitPost(() => Clerk.DataFolder = _folder);
        await base.DoTeardown();
        Assert.That(FileThere, Is.False, "The file would stop the next test.");
    }

    private async Task<string> ReadCheck() => WholeText(await AsAdministrator("clerk check"));

    private Task<FakeInteraction> AsAdministrator(string route)
    {
        Clock.Now += TimeSpan.FromSeconds(2);
        return Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = ClerkInteractionKind.Command,
            Route = route,
        });
    }

    /// <summary>
    /// What a restart does with the switch: the setting is as in the config file again, and the server looks for the file.
    /// </summary>
    private async Task Restart(bool setting = true)
    {
        await Set(ClerkCVars.StaffActions, setting);
        Discord = new FakeClerkDiscord();
        await Server.WaitPost(() =>
        {
            Clerk.ReadStopFile();
            Clerk.UseDiscord(Discord);
        });
        await Settle();
    }

    /// <returns>What the command answers. Faults come with "Error: ", since the usual shell of a test fails at them.</returns>
    private async Task<string> Type(string command)
    {
        var shell = new RecordingShell(_console);
        await Server.WaitPost(() => _console.AvailableCommands[command].Execute(shell, command, []));
        await Settle();
        return string.Join('\n', shell.Lines);
    }

    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession? Player => null;

        public void ExecuteCommand(string command) { }
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Lines.Add($"Error: {text}");
        public void Clear() { }
    }

    /// <summary>
    /// Runs something that has to write faults of the file into the log, and nothing else.
    /// </summary>
    private async Task<int> CountFaults(Func<Task> work)
    {
        var faults = 0;
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            if (!log.RenderMessage().StartsWith(FileFault))
                return false;

            Interlocked.Increment(ref faults);
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        try
        {
            await work();
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        return faults;
    }

    [Test]
    [Description("A stop from the game or from Discord lasts over any number of restarts, whatever the config says, until somebody types clerkstart.")]
    public async Task LastsOverARestart([Values] bool fromDiscord)
    {
        if (fromDiscord)
            Assert.That((await AsAdministrator("clerk stop")).Text, Does.StartWith("The desk is closed.").And.Not.Contain("restart"));
        else
            Assert.That(await Type("clerkstop"), Is.EqualTo("Staff actions from Discord are stopped."));

        Assert.That(FileThere);
        Assert.That(Log, Has.Count.EqualTo(fromDiscord ? 2 : 1).And.Some.Contains("has stopped all staff actions"));

        for (var i = 0; i < 2; i++)
        {
            await Restart();
            Assert.That(Clerk.StaffActionsAllowed, Is.False);
            Assert.That(Log.Single(), Does.StartWith("Staff actions from Discord are still stopped"));

            // Once for each start, not for each connection.
            await ChangeState(ClerkState.Connecting);
            await ChangeState(ClerkState.Ready);
            await Pass(TimeSpan.FromSeconds(5));
            Assert.That(Log, Has.Count.EqualTo(1));
        }

        Assert.That(await ReadCheck(), Does.Contain("Staff actions from Discord are switched off."));
        await Set(ClerkCVars.StaffActions, false);
        await Set(ClerkCVars.StaffActions, true);
        Assert.That(Clerk.StaffActionsAllowed, Is.False, "The setting is not enough.");

        await Type("clerkstart");
        Assert.That(FileThere, Is.False);
        Assert.That(Clerk.StaffActionsAllowed);
        await Restart();
        Assert.That(Clerk.StaffActionsAllowed);
        Assert.That(Log, Is.Empty);
    }

    [Test]
    [Description("The file alone refuses staff commands. That is how the start script stops them after it went back to an older version.")]
    public async Task TheFileAloneStops()
    {
        await SetRights(AdminFlags.Ban);
        await LinkPlayer();
        await Server.WaitPost(() => _folder.WriteAllText(ClerkSystem.StopFile, string.Empty));
        await Restart();
        Discord.Join(PlayerDiscord, "Player");

        Assert.That((await Command(PlayerDiscord, "links show", ("player", ServerSession!.Name))).Text, Does.StartWith("Staff actions from Discord are switched off."));
        await Type("clerkstart");
        Assert.That((await Command(PlayerDiscord, "links show", ("player", ServerSession!.Name))).Text, Does.Not.StartWith("Staff actions from Discord"));
    }

    [Test]
    [Description("With the setting off, staff can do nothing after any start, also without the file. A stop then still leaves its file.")]
    public async Task TheSettingAlone()
    {
        await Restart(false);
        Assert.That(Clerk.StaffActionsAllowed, Is.False);
        Assert.That(Log, Is.Empty, "The owner has set this and knows it.");

        await Type("clerkstop");
        Assert.That(FileThere);
        Assert.That(Log, Is.Empty, "It was like that already.");

        await Type("clerkstart");
        Assert.That(FileThere, Is.False);
        Assert.That(Clerk.StaffActionsAllowed);
        await Restart(false);
        Assert.That(Clerk.StaffActionsAllowed, Is.False);
    }

    [Test]
    [Description("If the file can't be written, the stop counts all the same, and everybody hears that a restart would end it.")]
    public async Task CannotWrite()
    {
        await Server.WaitPost(() => Clerk.DataFolder = DispatchProxy.Create<IWritableDirProvider, BrokenFolder>());
        var faults = await CountFaults(async () =>
        {
            var answer = (await AsAdministrator("clerk stop")).Text;
            Assert.That(answer, Does.StartWith("The desk is closed.").And.Contain("\"clerk-stopped\" can't be written"));
            Assert.That(Clerk.StaffActionsAllowed, Is.False);
            Assert.That(Log, Has.Some.Contains("can't be written"));

            Assert.That(await Type("clerkstop"), Does.Contain("stopped already").And.Contain("Error: The file"));
        });
        Assert.That(faults, Is.EqualTo(2), "Each stop tries again.");
        Assert.That(await ReadCheck(), Does.Contain("can't be written"));

        await Server.WaitPost(() => Clerk.DataFolder = _folder);
        await Type("clerkstop");
        Assert.That(FileThere, "The second try has worked.");
        Assert.That(await ReadCheck(), Does.Not.Contain("can't be written"));
    }

    [Test]
    [Description("If the file can't be read or deleted, everything stays stopped.")]
    public async Task CannotReadOrDelete()
    {
        await Server.WaitPost(() => Clerk.DataFolder = DispatchProxy.Create<IWritableDirProvider, BrokenFolder>());
        Assert.That(await CountFaults(() => Restart()), Is.EqualTo(1));
        Assert.That(Clerk.StaffActionsAllowed, Is.False);
        Assert.That(Log.Single(), Does.Contain("can't be read"));

        Assert.That(await CountFaults(async () => Assert.That(await Type("clerkstart"), Does.StartWith("Error: Staff actions from Discord stay stopped"))),
            Is.EqualTo(1));
        Assert.That(Clerk.StaffActionsAllowed, Is.False);
        Assert.That(Log, Has.Count.EqualTo(1), "Nobody is told that it is open.");

        await Server.WaitPost(() => Clerk.DataFolder = _folder);
        await Type("clerkstart");
        Assert.That(Clerk.StaffActionsAllowed);
        Assert.That(Log.Last(), Does.Contain("has allowed staff actions from Discord again"));
    }
}
