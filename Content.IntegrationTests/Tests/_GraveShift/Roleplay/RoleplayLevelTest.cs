// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client.Info;
using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.Info;
using Content.Client._GraveShift.Roleplay;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Goobstation.Server._GraveShift.Roleplay;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration;
using Content.Server.GameTicking;
using Content.Shared._GraveShift.Roleplay;
using Content.Shared.Administration;
using Content.Shared.GameTicking;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Console;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Roleplay;

/// <summary>
/// The roleplay level in a running game: when it changes, and what players see of it.
/// </summary>
[TestOf(typeof(RoleplayLevelSystem))]
public sealed class RoleplayLevelTest : GameTest
{
    private static readonly DateTimeOffset LightTime = new(2026, 7, 10, 17, 59, 0, TimeSpan.FromHours(-4));
    private static readonly DateTimeOffset MediumTime = new(2026, 7, 10, 18, 0, 0, TimeSpan.FromHours(-4));

    private static readonly RoleplayPeriod Weekend = new(
        new RoleplayWeekTime(DayOfWeek.Friday, 18, 0),
        new RoleplayWeekTime(DayOfWeek.Monday, 0, 0),
        "America/New_York");

    private static readonly RoleplayLevelInfo OnScheduleLight = new(RoleplayLevel.Light, Weekend);
    private static readonly RoleplayLevelInfo OnScheduleMedium = new(RoleplayLevel.Medium, Weekend);

    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly RoleplayLevelSystem _roleplay = default!;
    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private readonly IStateManager _state = default!;

    private readonly TestClock _clock = new();

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession? Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Lines.Add(text);
        public void Clear() { }
    }

    public override async Task DoTeardown()
    {
        await Server.WaitPost(() => _roleplay.Clock = TimeProvider.System);
        await base.DoTeardown();
    }

    private async Task UseClock(DateTimeOffset now)
    {
        await Server.WaitPost(() =>
        {
            _clock.Now = now;
            _roleplay.Clock = _clock;
        });
    }

    private async Task NewLobby()
    {
        await Server.WaitPost(() => _ticker.RestartRound());
        await RunUntilSynced();
        await RunTicksSync(10);
    }

    private async Task AssertLevel(RoleplayLevelInfo expected, string because)
    {
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(_roleplay.Current, Is.EqualTo(expected), because));
        await Client.WaitAssertion(() =>
            Assert.That(_ui.GetUIController<InfoUIController>().RoleplayLevel, Is.EqualTo(expected), because));
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    private static string[] Notices(Control root)
    {
        return Descendants(root)
            .OfType<RoleplayLevelNotice>()
            .Select(notice => notice.Children.OfType<RichTextLabel>().Single().GetMessage() ?? string.Empty)
            .ToArray();
    }

    private static string Plain(string markup) => FormattedMessage.FromMarkupOrThrow(markup).ToMarkup();

    [Test]
    [Description("The level is set when a lobby opens, survives the switch time and a changed setting until the round is over, and reaches the client.")]
    public async Task StaysTheSameUntilTheRoundIsOver()
    {
        await UseClock(LightTime);
        await NewLobby();
        await AssertLevel(OnScheduleLight, "Friday afternoon is light.");

        await UseClock(MediumTime);
        await AssertLevel(OnScheduleLight, "The lobby was already open at 6 PM.");

        await Server.WaitPost(() => _ticker.StartRound());
        await RunTicksSync(10);
        await AssertLevel(OnScheduleLight, "The round started from that lobby.");

        await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "medium"));
        await AssertLevel(OnScheduleLight, "A changed setting counts from the next round.");

        await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "schedule"));
        await Server.WaitPost(() => _ticker.EndRound());
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        await AssertLevel(OnScheduleLight, "The round is only over with the next lobby.");

        await NewLobby();
        await AssertLevel(OnScheduleMedium, "The next lobby opened after 6 PM.");

        await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "light"));
        await AssertLevel(OnScheduleMedium, "A changed setting does not touch the open lobby either.");

        await NewLobby();
        await AssertLevel(new RoleplayLevelInfo(RoleplayLevel.Light, null), "Always light, also in medium time.");
    }

    [Test]
    [Description("The lobby and open rules name the level and follow it. Nobody is asked to accept the rules again.")]
    public async Task PlayersSeeTheLevel()
    {
        await UseClock(LightTime);
        await NewLobby();

        // The same control is in the pop-up when joining and in the rules window.
        RulesPopup popup = null!;
        await Client.WaitAssertion(() =>
        {
            popup = new RulesPopup();
            _ui.WindowRoot.AddChild(popup);
            Check(OnScheduleLight, "Light roleplay");
        });

        await UseClock(MediumTime);
        await NewLobby();

        await Client.WaitAssertion(() =>
        {
            Check(OnScheduleMedium, "Medium roleplay");
            Assert.That(_ui.WindowRoot.Children.OfType<RulesPopup>().Count(), Is.EqualTo(1), "The rules came up again.");
            popup.Orphan();
        });

        void Check(RoleplayLevelInfo level, string name)
        {
            var lobby = ((LobbyState) _state.CurrentState).Lobby!;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(lobby.RoleplayPanel.Visible, Is.True);
                Assert.That(lobby.RoleplayValue.Text, Is.EqualTo(name));
                Assert.That(lobby.RoleplayPanel.ToolTip, Does.EndWith("The server is medium from Friday 6:00 PM to Monday 12:00 AM (US Eastern time), and light the rest of the week."));
                Assert.That(Notices(popup), Is.EqualTo(new[]
                {
                    Plain(RoleplayLevelText.RulesNotice(level)),
                    Plain(RoleplayLevelText.MediumRuleNotice(level)),
                }));
            }
        }
    }

    [Test]
    [Description("The admin command shows this round's level, the level a new round would get, and the settings.")]
    public async Task CommandShowsTheLevel()
    {
        await UseClock(LightTime);
        await NewLobby();
        await UseClock(MediumTime);

        var console = Server.ResolveDependency<IConsoleHost>();
        var shell = new RecordingShell(console);
        await Server.WaitPost(() =>
            console.AvailableCommands["roleplaylevel"].Execute(shell, "roleplaylevel", Array.Empty<string>()));

        Assert.That(shell.Lines, Is.EqualTo(new[]
        {
            "This round: Light roleplay",
            "A new round opened now: Medium roleplay",
            "Setting: schedule. Medium from Friday 6:00 PM to Monday 12:00 AM. Time there: Friday 6:00 PM (America/New_York).",
        }));
    }

    [Test]
    [Description("The command changes the next rounds and not this one, and refuses what it does not know. It needs the right Server.")]
    public async Task CommandSetsTheLevel()
    {
        await UseClock(LightTime);
        await NewLobby();

        var console = Server.ResolveDependency<IConsoleHost>();
        var shell = new RecordingShell(console);
        Task Set(params string[] args)
        {
            shell.Lines.Clear();
            return Server.WaitPost(() => console.AvailableCommands["setroleplaylevel"].Execute(shell, "setroleplaylevel", args));
        }

        try
        {
            await Set("heavy");
            Assert.That(shell.Lines.Single(), Does.StartWith("\"heavy\" is none of"));
            await Set();
            Assert.That(Server.CfgMan.GetCVar(RoleplayLevelCVars.Mode), Is.EqualTo("schedule"));

            await Set("Medium");
            Assert.That(Server.CfgMan.GetCVar(RoleplayLevelCVars.Mode), Is.EqualTo("medium"));
            Assert.That(shell.Lines.Single(), Does.StartWith("The setting is now medium. A new round opened now: Medium roleplay. This round stays as it is: Light roleplay."));
            await AssertLevel(OnScheduleLight, "This round keeps its level.");
            await NewLobby();
            await AssertLevel(new RoleplayLevelInfo(RoleplayLevel.Medium, null), "The next one has the new level.");

            await Set("schedule");
            await NewLobby();
            await AssertLevel(OnScheduleLight, "The schedule counts again.");
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "schedule"));
        }

        var rights = typeof(SetRoleplayLevelCommand).GetCustomAttribute<AdminCommandAttribute>();
        Assert.That(rights?.Flags, Is.EqualTo(AdminFlags.Server));
    }

    [Test]
    [Description("The rules that an admin shows to a player name the level of this round.")]
    public async Task ShowRulesNamesTheLevel()
    {
        await UseClock(MediumTime);
        await NewLobby();
        await AssertLevel(OnScheduleMedium, "Friday evening is medium.");

        var name = ServerSession!.Name;
        await Server.WaitPost(() => Server.ResolveDependency<IConsoleHost>().ExecuteCommand($"showrules {name} 0"));
        await AssertLevel(OnScheduleMedium, "Showing the rules does not change the level.");

        await Client.WaitAssertion(() =>
        {
            var popup = _ui.WindowRoot.Children.OfType<RulesPopup>().Single();
            Assert.That(Notices(popup), Is.EqualTo(new[]
            {
                Plain(RoleplayLevelText.RulesNotice(OnScheduleMedium)),
                Plain(RoleplayLevelText.MediumRuleNotice(OnScheduleMedium)),
            }));

            // Takes it away again, as the accept button does.
            Client.ResolveDependency<IConsoleHost>().ExecuteCommand("fuckrules");
        });
    }

    private async Task Disconnect()
    {
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientDisconnect("For testing"));
        await RunTicksSync(10);
        Assert.That(Server.PlayerMan.PlayerCount, Is.Zero);
    }

    private async Task Connect(string name)
    {
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        await RunTicksSync(20);
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
    }

    private async Task NewLobbyOnEmptyServer()
    {
        await Disconnect();
        await UseClock(LightTime);
        await Server.WaitPost(() => _ticker.RestartRound());
        await RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(_roleplay.Current, Is.EqualTo(OnScheduleLight), "Friday afternoon is light."));
        await UseClock(MediumTime);
    }

    [Test]
    [Description("If a lobby opened on an empty server, the time counts from when the first player comes in.")]
    public async Task EmptyLobbyTakesTheTimeOfTheFirstPlayer()
    {
        var name = ServerSession!.Name;
        await NewLobbyOnEmptyServer();
        await Connect(name);
        await AssertLevel(OnScheduleMedium, "The first player came after 6 PM.");
    }

    [Test]
    [Description("The first player also counts when another one is connecting at the same time.")]
    public async Task EmptyLobbyWithAnotherPlayerConnecting()
    {
        var name = ServerSession!.Name;
        await NewLobbyOnEmptyServer();

        // Server.AddDummySession would also finish the connection, and this one has to be stuck halfway.
        var addSession = Server.PlayerMan.GetType().GetMethod("AddDummySession", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var other = new NetUserId(Guid.NewGuid());
        await Server.WaitAssertion(() =>
        {
            var session = (ICommonSession) addSession.Invoke(Server.PlayerMan, new object[] { other, "still-connecting" })!;
            Assert.That(session.Status, Is.EqualTo(SessionStatus.Connecting));
        });

        await Connect(name);
        await Server.WaitAssertion(() => Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(2)));
        await AssertLevel(OnScheduleMedium, "The first player came after 6 PM.");
        await Server.WaitPost(() => Server.PlayerMan.RemoveSession(other));
    }

    [Test]
    [Description("A lobby that already had a player keeps its level when that player leaves and comes back after the switch time.")]
    public async Task ReconnectingKeepsTheLevel()
    {
        await UseClock(LightTime);
        await NewLobby();
        await AssertLevel(OnScheduleLight, "Friday afternoon is light.");

        var name = ServerSession!.Name;
        await Disconnect();
        await UseClock(MediumTime);
        await Connect(name);
        await AssertLevel(OnScheduleLight, "It is still the same lobby.");
    }

    [Test]
    [Description("Settings that cannot be used are logged and replaced: UTC for the time zone, the schedule for the level.")]
    public async Task BadSettingsAreLoggedAndReplaced()
    {
        // Still light in New York, but already past 18:00 in UTC.
        var mediumInUtc = new RoleplayLevelInfo(RoleplayLevel.Medium, Weekend with { Zone = "UTC" });
        await UseClock(LightTime);
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(RoleplayLevelCVars.TimeZone, "America/Nowhere");
            Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "heavy");
            Server.CfgMan.SetCVar(RoleplayLevelCVars.MediumStart, "Caturday 18:00");
        });

        var errors = new List<string>();
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            var text = log.RenderMessage();
            if (!text.StartsWith("graveshift.roleplay."))
                return false;

            errors.Add(text);
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        try
        {
            await NewLobby();
            await AssertLevel(mediumInUtc, "It is Friday evening in UTC.");

            await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.TimeZone, ""));
            await NewLobby();
            await AssertLevel(mediumInUtc, "No name is UTC as well.");
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        Assert.That(errors, Has.Count.EqualTo(6));
        Assert.That(errors, Has.Some.Contains("America/Nowhere").And.Some.Contains("heavy").And.Some.Contains("Caturday"));
    }
}
