// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// The row of standing points above the job list of the character editor.
/// </summary>
[TestOf(typeof(StandingLobbyChip))]
public sealed class MeritLobbyRowTest : GameTest
{
    // Fresh and destructive: the test gives the player points, and a returned pair keeps its database.
    public override PoolSettings PoolSettings => new()
    {
        Fresh = true,
        Destructive = true,
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private MeritSystem _serverMerits = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private MeritClientSystem _merits = default!;

    private const string Medical = "Medical";
    private const string Engineering = "Engineering";

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;

            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }

    private async Task SetPoints(string department, int value)
    {
        Task<StandingApplyResult?> task = null!;
        await Server.WaitPost(() => task = _serverMerits.AdminGrant(ServerSession!.UserId, department, 0, "Test Admin", "test", value));
        Assert.That(await task, Is.Not.Null, "The counter could not be set.");
        await RunTicksSync(5);
    }

    [Test]
    [Description("The job tab of the character editor has a row above the job list with the player's standing points in every department; it follows the points without being reopened, and a counter at the maximum is green and marked.")]
    public async Task JobTabShowsTheCounters()
    {
        await RunTicksSync(5);
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        HumanoidProfileEditor editor = null;
        await Client.WaitAssertion(() =>
        {
            Assert.That(_merits.State, Is.Not.Null, "The player's record did not arrive in the lobby.");
            Assert.That(_merits.State!.Loaded, Is.True);

            var setup = _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            editor = Descendants(setup).OfType<HumanoidProfileEditor>().Single();

            // The row sits right above the job list.
            var row = editor.StandingRow;
            Assert.That(row.Visible, Is.True);
            Assert.That(row.Parent, Is.Not.Null);
            Assert.That(row.Parent!.GetChild(row.GetPositionInParent() + 1), Is.TypeOf<ScrollContainer>());

            var chips = row.Children.OfType<StandingLobbyChip>().ToList();
            Assert.That(chips, Has.Count.EqualTo(8));
            Assert.That(row.ChildCount, Is.EqualTo(8));
            Assert.That(chips.Select(chip => chip.Department), Is.EqualTo(_merits.DepartmentOrder()));
            Assert.That(chips.Select(chip => chip.PointsLabel.Text), Is.All.EqualTo("0"));
            Assert.That(chips.Select(chip => chip.MaxLabel.Visible), Is.All.False);
            Assert.That(chips.Select(chip => chip.TagLabel.Text), Is.Unique);
            Assert.That(chips.Select(chip => chip.TagLabel.Text), Has.None.Empty);
            Assert.That(chips.Single(chip => chip.Department == Medical).TagLabel.Text, Is.EqualTo(_loc.GetString("merits-tag-Medical")));
        });

        await SetPoints(Engineering, 12);
        await SetPoints(Medical, 230);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_merits.State!.Max, Is.EqualTo(230));

            // The same editor, not reopened.
            var chips = editor.StandingRow.Children.OfType<StandingLobbyChip>().ToList();
            Assert.That(chips, Has.Count.EqualTo(8));

            var engineering = chips.Single(chip => chip.Department == Engineering);
            Assert.That(engineering.PointsLabel.Text, Is.EqualTo("12"));
            Assert.That(engineering.AtMax, Is.False);
            Assert.That(engineering.MaxLabel.Visible, Is.False);
            Assert.That(engineering.PointsLabel.FontColorOverride, Is.Null);

            var medical = chips.Single(chip => chip.Department == Medical);
            Assert.That(medical.PointsLabel.Text, Is.EqualTo("230"));
            Assert.That(medical.AtMax, Is.True);
            Assert.That(medical.MaxLabel.Visible, Is.True);
            Assert.That(medical.MaxLabel.Text, Is.EqualTo(_loc.GetString("merits-lobby-chip-max")));
            Assert.That(medical.PointsLabel.FontColorOverride, Is.EqualTo(StandingUi.Good));
            Assert.That(medical.ToolTip,
                Is.EqualTo(_loc.GetString("merits-lobby-chip-tooltip",
                    ("department", _merits.DepartmentName(Medical)),
                    ("points", 230),
                    ("max", 230))));
        });

        // The system switched off: no row.
        await OverrideCVar(Side.Server, MeritCVars.Enabled, false);
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(editor.StandingRow.Visible, Is.False);
            Assert.That(editor.StandingRow.ChildCount, Is.Zero);
        });
    }
}
