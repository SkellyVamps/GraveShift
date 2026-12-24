// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Client._GraveShift.Lobby;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.Client.Lobby.UI.Roles;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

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
    [SidedDependency(Side.Server)] private MeritGateSystem _gate = default!;
    [SidedDependency(Side.Server)] private MeritExamSystem _exam = default!;
    [SidedDependency(Side.Client)] private JobRequirementsManager _requirements = default!;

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

    [Test]
    [Description("While the exam of a job is still needed, the note of a command job says so; a job that needs no exam does not.")]
    public async Task GatedJobNoteNamesTheMissingExam()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, true);
        await SetPoints(Engineering, 12);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var setup = _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            var editor = Descendants(setup).OfType<HumanoidProfileEditor>().Single();
            editor.RefreshJobs();

            var exam = _loc.GetString("merits-lobby-note-exam", ("exam", CProtoMan.Index<MeritExamPrototype>("Engineering").DisplayName));
            var notes = Descendants(editor).OfType<JobPointNoteLabel>().ToList();
            var command = notes.Where(label => label.Job == "ChiefEngineer").Select(label => label.Note).ToList();
            var other = notes.Where(label => label.Job == "AtmosphericTechnician").Select(label => label.Note).ToList();

            Assert.That(command, Is.Not.Empty.And.All.EndsWith(exam));
            Assert.That(other, Is.Not.Empty.And.None.Contains(exam));
        });
    }

    [Test]
    [Description("A point-gated job in the character editor carries a note with the points it needs and the player's own, and stays selectable even in a round where the job is locked for them.")]
    public async Task GatedJobShowsANote()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await SetPoints(Engineering, 12);
        await RunTicksSync(5);

        const string job = "ChiefEngineer";
        HumanoidProfileEditor editor = null;
        await Client.WaitAssertion(() =>
        {
            var setup = _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            editor = Descendants(setup).OfType<HumanoidProfileEditor>().Single();
            editor.RefreshJobs();

            // A job of two departments is listed under both, with the same note.
            var notes = Descendants(editor).OfType<JobPointNoteLabel>().Where(label => label.Job == job).ToList();
            Assert.That(notes, Is.Not.Empty);
            var need = _loc.GetString("merits-lobby-note-need",
                ("department", _merits.DepartmentName(Engineering)),
                ("need", 200),
                ("have", 12));
            var text = _loc.GetString("merits-lobby-note", ("needs", need));
            Assert.That(notes.Select(note => note.Note), Is.All.EqualTo(text));
            Assert.That(Descendants(editor).OfType<JobPointNoteLabel>().Select(label => label.Job).Distinct().Count(),
                Is.EqualTo(12));
        });

        // A qualified player puts the job on points: joining it is locked, the editor's priority stays free.
        var holder = await Server.AddDummySession();
        await RunTicksSync(5);
        Task<StandingApplyResult?> grant = null!;
        await Server.WaitPost(() => grant = _serverMerits.AdminGrant(holder.UserId, Engineering, 0, "Test Admin", "test", 200));
        Assert.That(await grant, Is.Not.Null);
        await Server.WaitPost(() => _gate.Decide(new[] { holder.UserId },
            new Dictionary<NetUserId, HumanoidCharacterProfile>
            {
                [holder.UserId] = new HumanoidCharacterProfile().WithJobPriority(job, JobPriority.High),
            }));
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            editor.RefreshJobs();
            var chiefEngineer = CProtoMan.Index<JobPrototype>(job);

            Assert.That(_requirements.IsAllowed(chiefEngineer, null, out _), Is.False, "The job is not on points.");
            Assert.That(_requirements.IsAllowed(chiefEngineer, null, out _, meritGate: false), Is.True);

            var rows = Descendants(editor).OfType<JobPointNoteLabel>()
                .Where(label => label.Job == job)
                .Select(note => note.Parent!.GetChild(note.GetPositionInParent() - 1))
                .ToList();
            Assert.That(rows, Is.Not.Empty);
            Assert.That(rows.Select(row => Descendants(row).OfType<RequirementsSelector>().Single().Locked), Is.All.False);
        });
    }
}
