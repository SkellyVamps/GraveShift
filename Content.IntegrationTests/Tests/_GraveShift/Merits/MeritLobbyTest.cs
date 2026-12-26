// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Lobby.UI;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Robust.Client.Console;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// The lobby's Service Record button: the way to the record and the command exam for a player who has not
/// joined the round.
/// </summary>
[TestOf(typeof(MeritsCommand))]
public sealed class MeritLobbyTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private MeritSystem _serverMerits = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private IClientConsoleHost _console = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private MeritClientSystem _merits = default!;

    private async Task Click(Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var screen = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            var args = new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick,
                state,
                screen,
                default,
                screen.Position / control.UIScale - control.GlobalPosition,
                screen.Position - control.GlobalPixelPosition);

            await Client.DoGuiEvent(control, args);
            await RunTicksSync(1);
        }
    }

    /// <summary>
    /// The page in the open Service Record window. Must run on the client thread.
    /// </summary>
    private StandingRecordControl Record()
    {
        return _ui.WindowRoot.Children.OfType<MeritRecordWindow>().Single().Record;
    }

    [Test]
    [Description("An exam can be taken in the lobby: with the points for a job that needs it the start button of that exam works there.")]
    public async Task ExamCanBeTakenInTheLobby()
    {
        await RunTicksSync(5);
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        Task<StandingApplyResult?> grant = null!;
        await Server.WaitPost(() => grant = _serverMerits.AdminGrant(ServerSession!.UserId, "Engineering", 0, "Test Admin", "test", 200));
        Assert.That(await grant, Is.Not.Null, "The counter could not be set.");

        await Client.WaitPost(() => _merits.ToggleWindow());
        await RunTicksSync(5);

        // The list of exams starts closed. A click on its heading opens it, another one closes it.
        CollapsibleHeading heading = null;
        await Client.WaitAssertion(() =>
        {
            heading = Record().ExamHeading;
            Assert.That(Record().ExamList.VisibleInTree, Is.False, "The list of exams is open.");
        });

        foreach (var open in new[] { true, false, true })
        {
            await Click(heading);
            await RunTicksSync(5);
            await Client.WaitAssertion(() => Assert.That(Record().ExamList.VisibleInTree, Is.EqualTo(open)));
        }

        Button start = null;
        await Client.WaitAssertion(() =>
        {
            var record = Record();
            var ready = record.ExamRows.Where(row => !row.StartButton.Disabled).ToList();
            Assert.That(ready.Select(row => row.Exam), Is.EqualTo(new[] { "Engineering" }));
            start = ready.Single().StartButton;
        });

        await Click(start);
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var record = Record();
            Assert.That(record.ExamRunning, Is.True, "The questions did not come.");
            Assert.That(record.ExamQuestionContainer.ChildCount, Is.GreaterThan(0));
        });

        await Client.WaitPost(() => _merits.ToggleWindow());
        await RunTicksSync(2);
        await Client.WaitAssertion(() => Assert.That(_merits.WindowOpen, Is.False));
    }

    [Test]
    [Description("The lobby screen has a labelled Service Record button; pressing it opens the record window through the merits command, and pressing it again closes it.")]
    public async Task LobbyButtonOpensRecord()
    {
        await RunTicksSync(5);
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        CommandButton button = null;
        await Client.WaitAssertion(() =>
        {
            var lobby = _ui.ActiveScreen as LobbyGui;
            Assert.That(lobby, Is.Not.Null, "The client is not on the lobby screen.");
            button = lobby!.ServiceRecordButton;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(button.Text, Is.EqualTo(_loc.GetString("merits-lobby-button")));
                Assert.That(button.Text, Is.Not.Empty);
                Assert.That(button.Text, Does.Not.StartWith("merits-"));
                Assert.That(button.ToolTip, Is.EqualTo(_loc.GetString("merits-lobby-button-tooltip")));
                Assert.That(button.ToolTip, Does.Not.StartWith("merits-"));

                // The button has no logic of its own: it runs the console command.
                Assert.That(button.Command, Is.EqualTo(MeritsCommand.Name));
                Assert.That(_console.AvailableCommands, Does.ContainKey(MeritsCommand.Name));

                // A command button hides itself from players who may not run its command.
                Assert.That(button.Visible, Is.True, "An ordinary player does not see the button.");
                Assert.That(button.VisibleInTree, Is.True);
                Assert.That(button.Disabled, Is.False);
                Assert.That(_merits.WindowOpen, Is.False);
            }
        });

        await Click(button);
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(_merits.WindowOpen, Is.True, "Pressing the button did not open the record."));

        // The player's record arrived in the lobby: every exam is listed, although none can be started yet.
        await Client.WaitAssertion(() =>
        {
            Assert.That(_merits.State, Is.Not.Null);

            var record = Record();
            Assert.That(record.ExamBox.VisibleInTree, Is.True, "The exams are not shown.");
            Assert.That(record.ExamRows.Select(row => row.Exam),
                Is.EqualTo(MeritMath.Exams(CProtoMan.Index(MeritMath.Rules)).Select(exam => exam.Id)));
            Assert.That(record.ExamRows.Select(row => row.StartButton.Visible), Is.All.True);
            Assert.That(record.ExamRows.Select(row => row.StartButton.Disabled), Is.All.True);
            Assert.That(record.ExamRows.Select(row => row.MissingLabel.Visible), Is.All.True);
        });

        await Click(button);
        await RunTicksSync(2);
        await Client.WaitAssertion(() => Assert.That(_merits.WindowOpen, Is.False, "Pressing the button again did not close the record."));
    }
}
