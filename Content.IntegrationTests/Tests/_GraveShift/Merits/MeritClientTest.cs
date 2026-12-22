// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Players.PlayTimeTracking;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CartridgeLoader;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Robust.Client;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Player;
using Content.Shared.Players;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestOf(typeof(MeritClientSystem))]
public sealed class MeritClientTest : MeritGameTest
{
    [SidedDependency(Side.Client)] private MeritClientSystem _clientMerits = default!;
    [SidedDependency(Side.Client)] private JobRequirementsManager _requirements = default!;
    [SidedDependency(Side.Client)] private IBaseClient _baseClient = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _cLoc = default!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;

    private async Task<(bool Allowed, string Reason)> ClientAllowed(string job)
    {
        var allowed = false;
        var text = string.Empty;
        await Client.WaitPost(() =>
        {
            allowed = _requirements.IsAllowed(CProtoMan.Index<JobPrototype>(job), null, out var reason);
            text = reason?.ToString() ?? string.Empty;
        });

        return (allowed, text);
    }

    private async Task Refresh()
    {
        await Client.WaitPost(() => _clientMerits.RequestState());
        await RunTicksSync(5);
    }

    /// <summary>
    /// Runs the game until something is true on the client. Real time passes as well: the server's limit on
    /// record requests and the client's wait after a busy answer are measured in it.
    /// </summary>
    private async Task WaitForClient(Func<bool> done, string what)
    {
        var reached = false;
        for (var i = 0; i < 150 && !reached; i++)
        {
            await RunTicksSync(3);
            await Client.WaitPost(() => reached = done());

            if (!reached)
                await Task.Delay(50);
        }

        Assert.That(reached, Is.True, what);
    }

    /// <summary>
    /// Puts a service record control on the client's screen.
    /// </summary>
    private async Task<MeritRecordControl> AddControl()
    {
        MeritRecordControl control = null;
        await Client.WaitPost(() =>
        {
            control = new MeritRecordControl();
            _ui.WindowRoot.AddChild(control);
        });

        return control;
    }

    private async Task RemoveControl(MeritRecordControl control)
    {
        await Client.WaitPost(() =>
        {
            if (control?.Parent != null)
                _ui.WindowRoot.RemoveChild(control);
        });
    }

    /// <summary>
    /// What the entries of the assign button stand for, in its order: department ids, and
    /// <see cref="MeritRecordControl.AssignBack"/> for the way back.
    /// </summary>
    private static List<string> AssignOptions(OptionButton options)
    {
        return Enumerable.Range(0, options.ItemCount).Select(index => (string) options.GetItemMetadata(index)).ToList();
    }

    /// <summary>
    /// The roster line of a token. Must run on the client thread.
    /// </summary>
    private static ItemList.Item RosterItem(MeritRecordControl control, int token)
    {
        var item = control.FindControl<ItemList>("RosterList").FirstOrDefault(row => Equals(row.Metadata, token));
        Assert.That(item, Is.Not.Null, "The crew member is not on the roster.");
        return item!;
    }

    [Test]
    public async Task StateReachesClient()
    {
        await RunTicksSync(5);
        Assert.That(_clientMerits.State, Is.Not.Null, "The client asks for its record when it joins.");
        Assert.That(_clientMerits.State!.History, Is.Empty);

        Assert.That(await Grant(PlayerUser, Engineering, 2), Is.True);
        await RunTicksSync(5);

        var state = _clientMerits.State;
        Assert.That(state, Is.Not.Null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state!.Standing.GetValueOrDefault(Engineering), Is.EqualTo(2));
            Assert.That(state.History, Has.Count.EqualTo(1));
            Assert.That(state.History[0].Amount, Is.EqualTo(2));
            Assert.That(state.History[0].Kind, Is.EqualTo(MeritEntryKind.AdminGrant));
            Assert.That(state.History[0].Status, Is.EqualTo(MeritEntryStatus.Filed));
            Assert.That(state.History[0].Department, Is.EqualTo(Engineering));
            Assert.That(state.Authority, Is.Null, "A passenger is not an authority.");
        }
    }

    [Test]
    [Description("The lobby's job list names the standing a locked job needs.")]
    public async Task LobbyLockReason()
    {
        // Standing alone decides here; the exam's line of the reason is tested in MeritExamTest.
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 0);
        await RunOnServer(() => Merits.RecountAndPush());
        await Refresh();

        var department = string.Empty;
        await Client.WaitPost(() =>
            department = _cLoc.GetString(CProtoMan.Index<DepartmentPrototype>(Engineering).Name));

        var (allowed, reason) = await ClientAllowed(ChiefEngineer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(allowed, Is.False);
            Assert.That(reason, Does.Contain("5"));
            Assert.That(reason, Does.Contain(department));
            Assert.That(reason, Does.Not.Contain("{"));
            Assert.That((await ClientAllowed(StationEngineer)).Allowed, Is.True);

            var captain = await ClientAllowed(Captain);
            Assert.That(captain.Allowed, Is.False);
            Assert.That(captain.Reason, Does.Contain("12"));
        }

        Assert.That(await Grant(PlayerUser, Engineering, 5), Is.True);
        await RunTicksSync(5);
        Assert.That((await ClientAllowed(ChiefEngineer)).Allowed, Is.True);
        Assert.That((await ClientAllowed(Captain)).Allowed, Is.False);

        // The safety valve: too few accounts qualify, so the job is open to everyone.
        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 2);
        await RunTicksSync(5);
        Assert.That(_clientMerits.State!.WaivedGates, Does.Contain(Captain));
        Assert.That((await ClientAllowed(Captain)).Allowed, Is.True);

        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 0);
        await RunTicksSync(5);
        Assert.That((await ClientAllowed(Captain)).Allowed, Is.False);

        // The lock switched off on the server.
        await OverrideCVar(Side.Server, MeritCVars.Gate, false);
        await RunTicksSync(5);
        Assert.That((await ClientAllowed(Captain)).Allowed, Is.True);
    }

    [Test]
    [Description("The record is loaded with the other player data without disturbing the connection.")]
    public async Task PlayerLoadedBeforeContentData()
    {
        await RunTicksSync(5);

        Assert.That(_baseClient.RunLevel, Is.EqualTo(ClientRunLevel.InGame));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Manager.IsLoaded(PlayerUser), Is.True);
            Assert.That(ServerSession!.AttachedEntity, Is.Not.Null);
        });
    }

    [Test]
    [Description("A crew member's PDA carries the service record program from the moment they spawn.")]
    public async Task CartridgeInstalledAtSpawn()
    {
        await Server.WaitAssertion(() =>
        {
            var mob = ServerSession!.AttachedEntity!.Value;
            Assert.That(_inventory.TryGetSlotEntity(mob, "id", out var pda), Is.True, "The test player has no PDA.");
            Assert.That(_containers.TryGetContainer(pda!.Value, CartridgeLoaderComponent.UnremovableContainerId, out var container),
                Is.True);

            var programs = container!.ContainedEntities
                .Select(program => SEntMan.GetComponent<MetaDataComponent>(program).EntityPrototype?.ID)
                .ToList();
            Assert.That(programs.Count(id => id == "MeritRecordCartridge"), Is.EqualTo(1));
        });
    }

    [Test]
    [Description("An authority's state carries the crew they may record entries for, the limits, and what they have given each.")]
    public async Task AuthorityShowsRoster()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await MakeCrew(MedicalDoctor);

        await Refresh();

        var authority = _clientMerits.State?.Authority;
        Assert.That(authority, Is.Not.Null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(authority!.Roster, Has.Count.EqualTo(1));
            Assert.That(authority.Roster[0].JobId, Is.EqualTo(StationEngineer));
            Assert.That(authority.Roster[0].Department, Is.EqualTo(Engineering));
            Assert.That(authority.Roster[0].Name, Does.StartWith("Crew Member"));
            Assert.That(authority.MeritLimit, Is.EqualTo(3));
            Assert.That(authority.DemeritLimit, Is.EqualTo(3));
            Assert.That(authority.Roster[0].MeritsGiven, Is.Zero);
            Assert.That(authority.Roster[0].DemeritsGiven, Is.Zero);
            Assert.That(authority.Roster[0].MovedFrom, Is.Null);
            Assert.That(authority.CanAssign, Is.False, "A department head never gets the Assign control.");
            Assert.That(_clientMerits.State!.Department, Is.EqualTo(Engineering));
            Assert.That(_clientMerits.State.MovedFrom, Is.Null);
        }

        // The request the window sends: the token stands for the mind.
        var answered = false;
        var success = false;
        void OnResult(bool ok, string message)
        {
            answered = true;
            success = ok;
        }

        await Client.WaitPost(() =>
        {
            _clientMerits.IssueResult += OnResult;
            _clientMerits.Issue(authority.Roster[0].Token, false, Teamwork, "kept the lights on", 2);
        });
        await RunTicksSync(10);
        await Client.WaitPost(() => _clientMerits.IssueResult -= OnResult);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answered, Is.True);
            Assert.That(success, Is.True);
            Assert.That((await Rows(engineer.User)).Single().Amount, Is.EqualTo(2), "One entry worth two.");

            // The state that follows the entry carries what this giver has given.
            var after = _clientMerits.State!.Authority!;
            Assert.That(after.MeritLimit, Is.EqualTo(3));
            Assert.That(after.Roster[0].MeritsGiven, Is.EqualTo(2));
            Assert.That(after.Roster[0].DemeritsGiven, Is.Zero);
        }
    }

    [Test]
    [Description("When the round ends an authority's client loses the issue form, also when nothing was recorded.")]
    public async Task RoundEndTakesAuthorityAway()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        await Refresh();
        Assert.That(_clientMerits.State?.Authority, Is.Not.Null);

        await Server.WaitPost(() => Ticker.EndRound());
        await RunTicksSync(10);

        Assert.That(_clientMerits.State?.Authority, Is.Null);
    }

    [Test]
    [Description("Crew who join late reach the roster of an authority without the window being reopened.")]
    public async Task LateJoinerReachesRoster()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        await Refresh();

        var before = _clientMerits.State?.Authority?.Roster.Count;
        Assert.That(before, Is.Not.Null);

        var session = await Server.AddDummySession();
        await RunTicksSync(10);

        var expected = false;
        await Server.WaitPost(() => expected = Merits.TryGetReceiver(session.GetMind()!.Value, out _, out _));
        Assert.That(expected, Is.True, "The game gave the late joiner no job with a tracked department.");
        Assert.That(_clientMerits.State!.Authority!.Roster, Has.Count.EqualTo(before!.Value + 1));
    }

    [Test]
    [Description("The issue form says why its button is greyed out until a crew member is picked, and the picked name stays picked after an entry.")]
    public async Task IssueFormAsksForACrewMember()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Refresh();

        MeritRecordControl control = null;
        var token = 0;

        try
        {
            await Client.WaitAssertion(() =>
            {
                var hint = _cLoc.GetString("merits-issue-pick");
                control = new MeritRecordControl();
                _ui.WindowRoot.AddChild(control);

                // The result line wraps (the answers are long and a PDA is narrow), so it is a rich text label.
                var result = control.FindControl<RichTextLabel>("ResultLabel");
                var roster = control.FindControl<ItemList>("RosterList");
                var confirm = control.FindControl<Button>("ConfirmButton");

                Assert.That(roster, Has.Count.EqualTo(1));
                Assert.That(result.Text, Is.EqualTo(hint));
                Assert.That(confirm.Disabled, Is.True);

                roster[0].Selected = true;
                Assert.That(result.Text, Is.Empty);
                Assert.That(confirm.Disabled, Is.False);

                roster[0].Selected = false;
                Assert.That(result.Text, Is.EqualTo(hint));

                // Picked again, and an entry is recorded for them.
                roster[0].Selected = true;
                token = (int) roster[0].Metadata!;
                _clientMerits.Issue(token, false, Teamwork, null, 2);
            });

            await RunTicksSync(10);
            Assert.That((await Rows(engineer.User)).Single().Amount, Is.EqualTo(2));

            await Client.WaitAssertion(() =>
            {
                var roster = control!.FindControl<ItemList>("RosterList");
                var result = control.FindControl<RichTextLabel>("ResultLabel");
                var confirm = control.FindControl<Button>("ConfirmButton");

                // The owner's flow is "this one three, the next one one": the name stays picked.
                Assert.That(roster, Has.Count.EqualTo(1));
                Assert.That(roster[0].Selected, Is.True, "The picked name must stay picked after an entry.");
                Assert.That(roster[0].Metadata, Is.EqualTo(token));
                Assert.That(result.Text, Is.Not.Empty.And.Not.EqualTo(_cLoc.GetString("merits-issue-pick")));
                Assert.That(confirm.Disabled, Is.False, "One of three merit points is still left for them.");
            });

            // The last point, after which nothing is left for this crew member.
            await Client.WaitPost(() => _clientMerits.Issue(token, false, Teamwork, null));
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                var roster = control!.FindControl<ItemList>("RosterList");
                var confirm = control.FindControl<Button>("ConfirmButton");

                Assert.That(roster[0].Selected, Is.True);
                Assert.That(confirm.Disabled, Is.True, "All three merit points are given.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (control?.Parent != null)
                    _ui.WindowRoot.RemoveChild(control);
            });
        }
    }

    [Test]
    [Description("The record window builds, shows the record and the issue form, and closes again.")]
    public async Task WindowOpensAndCloses()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        await MakeCrew(StationEngineer);
        Assert.That(await Grant(PlayerUser, Engineering, 2), Is.True);
        await Refresh();

        await Client.WaitPost(() => _clientMerits.ToggleWindow());
        await RunTicksSync(5);

        // A new state while the window is open rebuilds it.
        Assert.That(await Grant(PlayerUser, Medical, -1), Is.True);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            // The PDA program uses the same control.
            var fragment = new MeritRecordUi();
            fragment.Setup(null!, null);
            Assert.That(fragment.GetUIFragmentRoot(), Is.TypeOf<MeritRecordControl>());
        });

        await Client.WaitPost(() => _clientMerits.ToggleWindow());
        await RunTicksSync(2);
    }

    [Test]
    [Description("Picking a name on Crew records shows that person's record above the form; after an entry the given line and the pending row are there without a click.")]
    public async Task PickingANameShowsTheirRecord()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering, ageDays: 3);
        await Seed(engineer.User, null, 1, Medical, ageDays: 2);
        var token = await Token(engineer.Mind);
        await Refresh();

        var control = await AddControl();
        try
        {
            await Client.WaitAssertion(() =>
            {
                // Nobody picked: no record, no given line, three amounts with the lowest one picked.
                Assert.That(control.FindControl<Control>("ViewBox").Visible, Is.False);
                Assert.That(control.FindControl<Control>("GivenLabel").Visible, Is.False);
                Assert.That(control.FindControl<Control>("AssignBox").Visible, Is.False);
                Assert.That(control.FindControl<RichTextLabel>("LimitLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-issue-limit", ("merits", 3), ("demerits", 3))));

                var amounts = control.FindControl<BoxContainer>("AmountBox").Children.Cast<Button>().ToList();
                Assert.That(amounts.Select(button => button.Text), Is.EqualTo(new[] { "1", "2", "3" }));
                Assert.That(amounts.Select(button => button.Pressed), Is.EqualTo(new[] { true, false, false }));
                Assert.That(amounts.Select(button => button.Disabled), Is.All.False);

                RosterItem(control, token).Selected = true;

                // Asked for, not there yet.
                Assert.That(_clientMerits.ViewToken, Is.EqualTo(token));
                Assert.That(control.FindControl<Control>("ViewBox").Visible, Is.True);
                Assert.That(control.FindControl<Label>("ViewStatusLabel").Visible, Is.True);
                Assert.That(control.FindControl<Label>("ViewStatusLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-loading")));
                Assert.That(control.FindControl<Control>("ViewContent").Visible, Is.False);
            });

            await WaitForClient(() => _clientMerits.Viewed != null, "The picked crew member's record never arrived.");

            var department = string.Empty;
            await Client.WaitAssertion(() =>
            {
                department = _cLoc.GetString(CProtoMan.Index<DepartmentPrototype>(Engineering).Name);

                Assert.That(control.FindControl<Label>("ViewStatusLabel").Visible, Is.False);
                Assert.That(control.FindControl<Control>("ViewContent").Visible, Is.True);
                Assert.That(control.FindControl<Label>("ViewHeading").Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-heading", ("name", _clientMerits.Viewed!.Name))));
                Assert.That(_clientMerits.Viewed.Name, Does.StartWith("Crew Member"));
                Assert.That(control.FindControl<Label>("ViewDepartmentLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-department", ("department", department))));

                // A department head: their own department's part only, said so, and no total.
                Assert.That(control.FindControl<Control>("ViewStandingContainer").ChildCount, Is.EqualTo(1));
                Assert.That(control.FindControl<Control>("ViewHistoryContainer").ChildCount, Is.EqualTo(1));
                Assert.That(control.FindControl<Control>("ViewPartialLabel").Visible, Is.True);
                Assert.That(control.FindControl<RichTextLabel>("ViewPartialLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-partial", ("departments", department))));
                Assert.That(control.FindControl<Control>("ViewTotalLabel").Visible, Is.False);
                Assert.That(control.FindControl<Control>("ViewExamLabel").Visible, Is.False);

                // Only the gates the head has numbers for: those of Engineering, none that counts a total.
                var gates = control.FindControl<Control>("ViewGateContainer").Children.Cast<Label>().Select(row => row.Text).ToList();
                Assert.That(gates, Has.Count.EqualTo(2));
                Assert.That(gates, Has.None.Contains(CProtoMan.Index<JobPrototype>(Captain).LocalizedName));

                Assert.That(control.FindControl<Control>("GivenLabel").Visible, Is.True);
                Assert.That(control.FindControl<RichTextLabel>("GivenLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-issue-given",
                        ("merits", 0), ("meritLimit", 3), ("demerits", 0), ("demeritLimit", 3))));

                // A department head never gets the Assign control.
                Assert.That(control.FindControl<Control>("AssignBox").Visible, Is.False);

                _clientMerits.Issue(token, false, Teamwork, null);
            });

            // No click: the state that follows the entry makes the client ask for the record again.
            await WaitForClient(() => _clientMerits.Viewed is { MeritsGiven: 1 }, "The record was not fetched again after the entry.");

            await Client.WaitAssertion(() =>
            {
                Assert.That(RosterItem(control, token).Selected, Is.True);
                Assert.That(RosterItem(control, token).Text, Does.EndWith("+1 / -0"));
                Assert.That(control.FindControl<RichTextLabel>("GivenLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-issue-given",
                        ("merits", 1), ("meritLimit", 3), ("demerits", 0), ("demeritLimit", 3))));

                Assert.That(_clientMerits.Viewed!.History, Has.Count.EqualTo(2));
                Assert.That(_clientMerits.Viewed.History[0].Status, Is.EqualTo(MeritEntryStatus.Pending));
                Assert.That(_clientMerits.Viewed.History.Select(row => row.Id), Is.All.Zero);
                Assert.That(control.FindControl<Control>("ViewHistoryContainer").ChildCount, Is.EqualTo(2));

                // Two of three are left: the third amount is greyed out.
                var amounts = control.FindControl<BoxContainer>("AmountBox").Children.Cast<Button>().ToList();
                Assert.That(amounts.Select(button => button.Disabled), Is.EqualTo(new[] { false, false, true }));
                Assert.That(amounts[0].Pressed, Is.True);
                Assert.That(control.FindControl<Control>("FullLabel").Visible, Is.False);
            });

            // The rest of the allowance in one entry.
            await Client.WaitPost(() => _clientMerits.Issue(token, false, Teamwork, null, 2));
            await WaitForClient(() => _clientMerits.Viewed is { MeritsGiven: 3 }, "The record was not fetched again after the second entry.");

            await Client.WaitAssertion(() =>
            {
                var amounts = control.FindControl<BoxContainer>("AmountBox").Children.Cast<Button>().ToList();
                Assert.That(amounts.Select(button => button.Disabled), Is.All.True);
                Assert.That(control.FindControl<Button>("ConfirmButton").Disabled, Is.True);
                Assert.That(control.FindControl<Control>("FullLabel").Visible, Is.True);
                Assert.That(control.FindControl<RichTextLabel>("FullLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-issue-full",
                        ("limit", 3), ("kind", _cLoc.GetString("merits-word-merits")))));
            });

            // A kind that is switched off on the server (a limit of 0) says so and offers no amounts.
            await OverrideCVar(Side.Server, MeritCVars.PerReceiverMerits, 0);
            await WaitForClient(() => _clientMerits.State?.Authority?.MeritLimit == 0, "The new limit never arrived.");

            await Client.WaitAssertion(() =>
            {
                Assert.That(control.FindControl<Control>("AmountRow").Visible, Is.False);
                Assert.That(control.FindControl<BoxContainer>("AmountBox").ChildCount, Is.Zero);
                Assert.That(control.FindControl<Button>("ConfirmButton").Disabled, Is.True);
                Assert.That(control.FindControl<Control>("FullLabel").Visible, Is.True);
                Assert.That(control.FindControl<RichTextLabel>("FullLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-issue-off", ("kind", _cLoc.GetString("merits-word-merits")))));
            });

            // The round ends: the tab goes, and with it the record that was open.
            await Server.WaitPost(() => Ticker.EndRound());
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.ViewToken, Is.Null);
                Assert.That(_clientMerits.Viewed, Is.Null);
                Assert.That(control.FindControl<Control>("ViewBox").Visible, Is.False);
                Assert.That(control.FindControl<Control>("ViewHistoryContainer").ChildCount, Is.Zero);
                Assert.That(control.FindControl<ItemList>("RosterList"), Is.Empty);
            });
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("Two names picked in quick succession: the first answer is dropped, the busy answer is asked again, and the window never stays on 'Fetching the record...'.")]
    public async Task TwoQuickSelectionsShowTheSecond()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var first = await MakeCrew(StationEngineer);
        var second = await MakeCrew(StationEngineer);
        await Seed(first.User, null, 1, Engineering);
        await Seed(second.User, null, 2, Engineering);
        var firstToken = await Token(first.Mind);
        var secondToken = await Token(second.Mind);
        await Refresh();

        // What the server answers, in the order it reaches the client.
        var answers = new List<(int Token, MeritViewStatus Status)>();
        void OnAnswer(int token, MeritViewStatus status)
        {
            answers.Add((token, status));
        }

        var control = await AddControl();
        try
        {
            await Client.WaitAssertion(() =>
            {
                _clientMerits.ViewAnswered += OnAnswer;

                RosterItem(control, firstToken).Selected = true;
                RosterItem(control, secondToken).Selected = true;

                Assert.That(RosterItem(control, firstToken).Selected, Is.False, "Only one name is picked at a time.");
                Assert.That(_clientMerits.ViewToken, Is.EqualTo(secondToken));
                Assert.That(control.FindControl<Label>("ViewStatusLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-loading")));
            });

            await WaitForClient(() => _clientMerits.Viewed != null, "The window stayed on 'Fetching the record...'.");

            await Client.WaitAssertion(() =>
            {
                // The second request came inside the server's interval and was answered "busy"; the first
                // answer was for a name that was no longer the picked one.
                Assert.That(answers, Does.Contain((firstToken, MeritViewStatus.Ok)));
                Assert.That(answers, Does.Contain((secondToken, MeritViewStatus.Busy)));
                Assert.That(answers[^1], Is.EqualTo((secondToken, MeritViewStatus.Ok)));

                Assert.That(_clientMerits.ViewToken, Is.EqualTo(secondToken));
                Assert.That(_clientMerits.ViewStatus, Is.EqualTo(MeritViewStatus.Ok));
                Assert.That(_clientMerits.Viewed!.Standing.GetValueOrDefault(Engineering), Is.EqualTo(2),
                    "The record on screen is not the second crew member's.");
                Assert.That(control.FindControl<Label>("ViewStatusLabel").Visible, Is.False);
                Assert.That(control.FindControl<Control>("ViewContent").Visible, Is.True);
                Assert.That(control.FindControl<Label>("ViewHeading").Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-heading", ("name", _clientMerits.Viewed.Name))));

                // Letting go of the name closes the record.
                RosterItem(control, secondToken).Selected = false;
                Assert.That(_clientMerits.ViewToken, Is.Null);
                Assert.That(_clientMerits.Viewed, Is.Null);
                Assert.That(control.FindControl<Control>("ViewBox").Visible, Is.False);
            });
        }
        finally
        {
            await Client.WaitPost(() => _clientMerits.ViewAnswered -= OnAnswer);
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The Assign department control is there for the Head of Personnel, never for a department head and never for a picked head; using it moves the crew member and says so.")]
    public async Task AssignControlOnlyForAssigners()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var token = await Token(engineer.Mind);
        var headToken = await Token(cmo.Mind);
        await Refresh();

        var control = await AddControl();
        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority!.CanAssign, Is.False);
                RosterItem(control, token).Selected = true;
                Assert.That(control.FindControl<Control>("AssignBox").Visible, Is.False, "A department head got the Assign control.");
                RosterItem(control, token).Selected = false;
            });

            // The same player as Head of Personnel.
            await PlayerAs(HeadOfPersonnel);
            await Refresh();

            var engineering = string.Empty;
            var medical = string.Empty;
            await Client.WaitAssertion(() =>
            {
                engineering = _cLoc.GetString(CProtoMan.Index<DepartmentPrototype>(Engineering).Name);
                medical = _cLoc.GetString(CProtoMan.Index<DepartmentPrototype>(Medical).Name);

                Assert.That(_clientMerits.State!.Authority!.CanAssign, Is.True);

                // Their own record names the department their entries count toward.
                Assert.That(control.FindControl<Control>("RecordDepartmentLabel").Visible, Is.True);
                Assert.That(control.FindControl<RichTextLabel>("RecordDepartmentLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-record-department",
                        ("department", _cLoc.GetString(CProtoMan.Index<DepartmentPrototype>(Service).Name)))));

                // Nobody picked: nothing to assign.
                Assert.That(control.FindControl<Control>("AssignBox").Visible, Is.False);

                // A head is never moved, so the control is not offered for one.
                RosterItem(control, headToken).Selected = true;
                Assert.That(control.FindControl<Control>("AssignBox").Visible, Is.False, "The Assign control was offered for a head.");

                RosterItem(control, token).Selected = true;
                Assert.That(control.FindControl<Control>("AssignBox").Visible, Is.True);

                // Every tracked department but the one they are in; no way back, because they are at home.
                var options = control.FindControl<OptionButton>("AssignButton");
                Assert.That(AssignOptions(options),
                    Is.EquivalentTo(new[] { Cargo, Civilian, Medical, Science, Security, Service }));
                Assert.That(control.FindControl<Button>("AssignConfirm").Disabled, Is.False);

                // What the Assign button sends.
                _clientMerits.Assign(token, Medical);
            });

            await WaitForClient(() => _clientMerits.RosterEntry(token) is { Department: Medical }, "The move did not reach the assigner's roster.");
            await WaitForClient(() => _clientMerits.Viewed is { Department: Medical }, "The open record was not fetched again after the move.");

            var name = string.Empty;
            await Server.WaitPost(() => name = SEntMan.GetComponent<Content.Shared.Mind.MindComponent>(engineer.Mind).CharacterName);
            Assert.That(await DepartmentOf(engineer.Mind), Is.EqualTo(Medical));

            await Client.WaitAssertion(() =>
            {
                Assert.That(control.FindControl<RichTextLabel>("ResultLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-assign-ok", ("name", name), ("department", medical))));

                // Still picked, now listed under Medical with where they came from.
                var row = RosterItem(control, token);
                Assert.That(row.Selected, Is.True);
                Assert.That(row.Text, Does.Contain(_cLoc.GetString("merits-issue-roster-moved", ("home", engineering))));
                Assert.That(control.FindControl<Label>("ViewDepartmentLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-department-moved", ("department", medical), ("home", engineering))));

                // The way back comes first; their home is not offered a second time.
                var options = control.FindControl<OptionButton>("AssignButton");
                var offered = AssignOptions(options);
                Assert.That(offered[0], Is.EqualTo(MeritRecordControl.AssignBack));
                Assert.That(options.SelectedId, Is.Zero, "The way back is the entry that is picked to begin with.");
                Assert.That(offered.Skip(1), Is.EquivalentTo(new[] { Cargo, Civilian, Science, Security, Service }));
            });

            // Back again: null stands for their own department. The server allows one move every two seconds.
            await Task.Delay(MeritSystem.AssignInterval + TimeSpan.FromMilliseconds(150));
            await Client.WaitPost(() => _clientMerits.Assign(token, null));
            await WaitForClient(() => _clientMerits.RosterEntry(token) is { Department: Engineering, MovedFrom: null }, "The crew member was not sent back.");

            await Client.WaitAssertion(() =>
            {
                var options = control.FindControl<OptionButton>("AssignButton");
                Assert.That(AssignOptions(options),
                    Is.EquivalentTo(new[] { Cargo, Civilian, Medical, Science, Security, Service }));
                Assert.That(RosterItem(control, token).Text, Does.Not.Contain(_cLoc.GetString("merits-issue-roster-moved", ("home", engineering))));
            });
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("A head has a crew member's record open and the crew member is moved to another department: the record leaves the head's window at once.")]
    public async Task MovedCrewLeavesThePanel()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);
        var token = await Token(engineer.Mind);
        var card = await Card(engineer.Mind);
        await Refresh();

        var control = await AddControl();
        try
        {
            await Client.WaitPost(() => RosterItem(control, token).Selected = true);
            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");
            await Client.WaitAssertion(() =>
                Assert.That(control.FindControl<Control>("ViewHistoryContainer").ChildCount, Is.EqualTo(1)));

            await WriteJob(card, StationEngineer, MedicalDoctor);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority!.Roster.Select(row => row.Token), Does.Not.Contain(token));
                Assert.That(_clientMerits.ViewToken, Is.Null, "The old head's client still holds the record.");
                Assert.That(_clientMerits.Viewed, Is.Null);

                Assert.That(control.FindControl<ItemList>("RosterList"), Is.Empty);
                Assert.That(control.FindControl<Control>("ViewBox").Visible, Is.False);
                Assert.That(control.FindControl<Label>("ViewHeading").Text, Is.Empty);
                Assert.That(control.FindControl<Control>("ViewStandingContainer").ChildCount, Is.Zero);
                Assert.That(control.FindControl<Control>("ViewHistoryContainer").ChildCount, Is.Zero);
                Assert.That(control.FindControl<Control>("GivenLabel").Visible, Is.False);
                Assert.That(control.FindControl<Button>("ConfirmButton").Disabled, Is.True);
            });

            // Asking for it anyway is refused by the server, and the window says so without showing anything.
            await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));
            await Client.WaitPost(() => _clientMerits.ViewRecord(token));
            await WaitForClient(() => _clientMerits.ViewStatus != null, "The request for the record was never answered.");
            Assert.That(_clientMerits.ViewStatus, Is.EqualTo(MeritViewStatus.Refused));
            Assert.That(_clientMerits.Viewed, Is.Null);
            await Client.WaitPost(() => _clientMerits.ClearView());
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("As shipped: a head with a crew member's record open is demoted at the ID card console. The Crew records tab and the record leave the window at once, the server refuses what the client still asks for, and writing the card back brings the tab back.")]
    public async Task DemotedHeadLosesCrewRecords()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);
        var token = await Token(engineer.Mind);
        var card = await Card(chief);
        await Refresh();

        var results = new List<(bool Success, string Message)>();
        void OnResult(bool success, string message) => results.Add((success, message));

        var control = await AddControl();
        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority, Is.Not.Null);
                Assert.That(TabContainer.GetTabVisible(control.FindControl<Control>("IssueTab")), Is.True);

                _clientMerits.IssueResult += OnResult;
                control.FindControl<TabContainer>("Tabs").CurrentTab = control.FindControl<Control>("IssueTab").GetPositionInParent();
                RosterItem(control, token).Selected = true;
            });
            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");

            // Nobody asks for anything: the server tells the client by itself.
            await WriteJob(card, ChiefEngineer, MedicalDoctor);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority, Is.Null, "The demoted head's client still holds the Crew records state.");
                Assert.That(_clientMerits.ViewToken, Is.Null, "The demoted head's client still holds the record.");
                Assert.That(_clientMerits.Viewed, Is.Null);
                Assert.That(_clientMerits.RosterEntry(token), Is.Null);

                Assert.That(TabContainer.GetTabVisible(control.FindControl<Control>("IssueTab")), Is.False,
                    "The Crew records tab is still offered.");
                Assert.That(control.FindControl<TabContainer>("Tabs").CurrentTab, Is.Zero, "The window stayed on the hidden tab.");
                Assert.That(control.FindControl<ItemList>("RosterList"), Is.Empty);
                Assert.That(control.FindControl<Control>("ViewBox").Visible, Is.False);
                Assert.That(control.FindControl<Control>("ViewHistoryContainer").ChildCount, Is.Zero);

                // Their own record is still theirs to read.
                Assert.That(_clientMerits.State.Department, Is.EqualTo(Engineering));
            });

            // A client that asks anyway is refused by the server: opening a record, recording, assigning.
            await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));
            await Client.WaitPost(() => _clientMerits.ViewRecord(token));
            await WaitForClient(() => _clientMerits.ViewStatus != null, "The request for the record was never answered.");
            Assert.That(_clientMerits.ViewStatus, Is.EqualTo(MeritViewStatus.Refused));
            Assert.That(_clientMerits.Viewed, Is.Null);
            await Client.WaitPost(() => _clientMerits.ClearView());

            await Client.WaitPost(() => _clientMerits.Issue(token, false, Teamwork, null));
            await WaitForClient(() => results.Count == 1, "The request to record was never answered.");
            Assert.That(results[0], Is.EqualTo((false, _cLoc.GetString("merits-issue-fail-authority"))));
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1), "A demoted head recorded an entry.");

            // Written back to the job they joined as.
            await WriteJob(card, MedicalDoctor, ChiefEngineer);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority, Is.Not.Null, "The Crew records state did not come back.");
                Assert.That(_clientMerits.State.Authority!.Departments, Is.EqualTo(new[] { Engineering }));
                Assert.That(_clientMerits.RosterEntry(token), Is.Not.Null);
                Assert.That(TabContainer.GetTabVisible(control.FindControl<Control>("IssueTab")), Is.True);

                RosterItem(control, token).Selected = true;
            });
            await WaitForClient(() => _clientMerits.Viewed != null, "The record did not open after the card was written back.");

            await Client.WaitPost(() => _clientMerits.Issue(token, false, Teamwork, null));
            await WaitForClient(() => results.Count == 2, "The request to record was never answered.");
            Assert.That(results[1].Success, Is.True, results[1].Message);
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(2));
        }
        finally
        {
            await Client.WaitPost(() => _clientMerits.IssueResult -= OnResult);
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The station AI has no PDA: its action button opens the same window, with Crew records, the record of a picked crew member and the Assign control.")]
    public async Task AiActionOpensCrewRecords()
    {
        await OpenIssuing();
        await PlayerAs(StationAi);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);
        await Seed(engineer.User, null, 1, Medical);
        var token = await Token(engineer.Mind);
        await Refresh();

        await Client.WaitAssertion(() => Assert.That(_clientMerits.WindowOpen, Is.False));

        // What the action button raises on the server.
        await Server.WaitPost(() =>
        {
            var action = new MeritOpenRecordActionEvent { Performer = ServerSession!.AttachedEntity!.Value };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, action);
        });
        await RunTicksSync(5);

        try
        {
            MeritRecordControl control = null;
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.WindowOpen, Is.True, "The action did not open the service record.");

                var window = _ui.WindowRoot.Children.OfType<MeritRecordWindow>().Single();
                control = window.Contents.Children.OfType<MeritRecordControl>().Single();

                Assert.That(_clientMerits.State!.Authority, Is.Not.Null);
                Assert.That(_clientMerits.State.Authority!.StationWide, Is.True);
                Assert.That(_clientMerits.State.Authority.CanAssign, Is.True);

                RosterItem(control, token).Selected = true;
                Assert.That(control.FindControl<Control>("AssignBox").Visible, Is.True);
            });

            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");

            await Client.WaitAssertion(() =>
            {
                // The whole record: every department, the total, both rows, and no "showing only" line.
                Assert.That(_clientMerits.Viewed!.Full, Is.True);
                Assert.That(control!.FindControl<Control>("ViewStandingContainer").ChildCount, Is.EqualTo(7));
                Assert.That(control.FindControl<Control>("ViewHistoryContainer").ChildCount, Is.EqualTo(2));
                Assert.That(control.FindControl<Control>("ViewPartialLabel").Visible, Is.False);
                Assert.That(control.FindControl<Control>("ViewTotalLabel").Visible, Is.True);
                Assert.That(control.FindControl<Label>("ViewTotalLabel").Text,
                    Is.EqualTo(_cLoc.GetString("merits-standing-total", ("total", 3))));
            });

            // Closing the window lets go of the record.
            await Client.WaitPost(() => _clientMerits.ToggleWindow());
            await RunTicksSync(2);
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.WindowOpen, Is.False);
                Assert.That(_clientMerits.ViewToken, Is.Null);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (_clientMerits.WindowOpen)
                    _clientMerits.ToggleWindow();
            });
        }
    }
}
