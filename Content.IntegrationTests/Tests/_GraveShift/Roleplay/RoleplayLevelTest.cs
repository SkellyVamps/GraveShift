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
using Content.Server.GameTicking;
using Content.Shared._GraveShift.Roleplay;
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
    private static readonly DateTimeOffset Friday = new(2026, 7, 10, 23, 59, 0, TimeSpan.FromHours(-4));
    private static readonly DateTimeOffset Saturday = new(2026, 7, 11, 0, 0, 0, TimeSpan.FromHours(-4));

    private static readonly RoleplayLevelInfo LightDay = new(RoleplayLevel.Light, RoleplayDays.Weekend);
    private static readonly RoleplayLevelInfo MediumDay = new(RoleplayLevel.Medium, RoleplayDays.Weekend);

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
    [Description("The level is set when a lobby opens, survives midnight and a changed setting until the round is over, and reaches the client.")]
    public async Task StaysTheSameUntilTheRoundIsOver()
    {
        await UseClock(Friday);
        await NewLobby();
        await AssertLevel(LightDay, "Friday evening is light.");

        await UseClock(Saturday);
        await AssertLevel(LightDay, "The lobby was already open at midnight.");

        await Server.WaitPost(() => _ticker.StartRound());
        await RunTicksSync(10);
        await AssertLevel(LightDay, "The round started from that lobby.");

        await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "medium"));
        await AssertLevel(LightDay, "A changed setting counts from the next round.");

        await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "schedule"));
        await Server.WaitPost(() => _ticker.EndRound());
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        await AssertLevel(LightDay, "The round is only over with the next lobby.");

        await NewLobby();
        await AssertLevel(MediumDay, "The next lobby opened on Saturday.");

        await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "light"));
        await AssertLevel(MediumDay, "A changed setting does not touch the open lobby either.");

        await NewLobby();
        await AssertLevel(new RoleplayLevelInfo(RoleplayLevel.Light, RoleplayDays.None), "Always light, also on a Saturday.");
    }

    [Test]
    [Description("The lobby and open rules name the level and follow it. Nobody is asked to accept the rules again.")]
    public async Task PlayersSeeTheLevel()
    {
        await UseClock(Friday);
        await NewLobby();

        // The same control is in the pop-up when joining and in the rules window.
        RulesPopup popup = null!;
        await Client.WaitAssertion(() =>
        {
            popup = new RulesPopup();
            _ui.WindowRoot.AddChild(popup);
            Check(LightDay, "Light roleplay");
        });

        await UseClock(Saturday);
        await NewLobby();

        await Client.WaitAssertion(() =>
        {
            Check(MediumDay, "Medium roleplay");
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
                Assert.That(lobby.RoleplayPanel.ToolTip, Does.EndWith("The server is light on weekdays and medium at weekends."));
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
        await UseClock(Friday);
        await NewLobby();
        await UseClock(Saturday);

        var console = Server.ResolveDependency<IConsoleHost>();
        var shell = new RecordingShell(console);
        await Server.WaitPost(() =>
            console.AvailableCommands["roleplaylevel"].Execute(shell, "roleplaylevel", Array.Empty<string>()));

        Assert.That(shell.Lines, Is.EqualTo(new[]
        {
            "This round: Light roleplay",
            "A new round opened now: Medium roleplay",
            "Setting: schedule. Medium days: Saturday and Sunday. Time there: Saturday, 00:00 (America/New_York).",
        }));
    }

    [Test]
    [Description("The rules that an admin shows to a player name the level of this round.")]
    public async Task ShowRulesNamesTheLevel()
    {
        await UseClock(Saturday);
        await NewLobby();
        await AssertLevel(MediumDay, "Saturday is medium.");

        var name = ServerSession!.Name;
        await Server.WaitPost(() => Server.ResolveDependency<IConsoleHost>().ExecuteCommand($"showrules {name} 0"));
        await AssertLevel(MediumDay, "Showing the rules does not change the level.");

        await Client.WaitAssertion(() =>
        {
            var popup = _ui.WindowRoot.Children.OfType<RulesPopup>().Single();
            Assert.That(Notices(popup), Is.EqualTo(new[]
            {
                Plain(RoleplayLevelText.RulesNotice(MediumDay)),
                Plain(RoleplayLevelText.MediumRuleNotice(MediumDay)),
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
        await UseClock(Friday);
        await Server.WaitPost(() => _ticker.RestartRound());
        await RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(_roleplay.Current, Is.EqualTo(LightDay), "Friday evening is light."));
        await UseClock(Saturday);
    }

    [Test]
    [Description("If a lobby opened on an empty server, the date counts from when the first player comes in.")]
    public async Task EmptyLobbyTakesTheDayOfTheFirstPlayer()
    {
        var name = ServerSession!.Name;
        await NewLobbyOnEmptyServer();
        await Connect(name);
        await AssertLevel(MediumDay, "The first player came on Saturday.");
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
        await AssertLevel(MediumDay, "The first player came on Saturday.");
        await Server.WaitPost(() => Server.PlayerMan.RemoveSession(other));
    }

    [Test]
    [Description("A lobby that already had a player keeps its level when that player leaves and comes back after midnight.")]
    public async Task ReconnectingKeepsTheLevel()
    {
        await UseClock(Friday);
        await NewLobby();
        await AssertLevel(LightDay, "Friday evening is light.");

        var name = ServerSession!.Name;
        await Disconnect();
        await UseClock(Saturday);
        await Connect(name);
        await AssertLevel(LightDay, "It is still the same lobby.");
    }

    [Test]
    [Description("Settings that cannot be used are logged and replaced: UTC for the time zone, the schedule for the level.")]
    public async Task BadSettingsAreLoggedAndReplaced()
    {
        // Friday evening in New York, but already Saturday in UTC.
        await UseClock(Friday);
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(RoleplayLevelCVars.TimeZone, "America/Nowhere");
            Server.CfgMan.SetCVar(RoleplayLevelCVars.Mode, "heavy");
            Server.CfgMan.SetCVar(RoleplayLevelCVars.MediumDays, "Saturday,Sunday,Caturday");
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
            await AssertLevel(MediumDay, "It is Saturday in UTC.");

            await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.TimeZone, ""));
            await NewLobby();
            await AssertLevel(MediumDay, "No name is UTC as well.");
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        Assert.That(errors, Has.Count.EqualTo(6));
        Assert.That(errors, Has.Some.Contains("America/Nowhere").And.Some.Contains("heavy").And.Some.Contains("Caturday"));
    }
}
