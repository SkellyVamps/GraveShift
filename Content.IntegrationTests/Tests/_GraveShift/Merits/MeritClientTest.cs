// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.PDA;
using Content.Client.Players.PlayTimeTracking;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CartridgeLoader;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Verbs;
using Robust.Client;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Player;
using Content.Shared.Players;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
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
    [SidedDependency(Side.Client)] private IPlayerManager _cPlayer = default!;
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
    /// Puts the control an officer reads the crew records in on the client's screen: the crew ledger of the
    /// PDA that was issued to them, or, for a rank without a PDA, a ledger that is bound to none.
    /// </summary>
    private async Task<StandingLedgerControl> AddLedger()
    {
        StandingLedgerControl control = null;
        await Client.WaitPost(() =>
        {
            control = new StandingLedgerControl(_clientMerits.Ledger);
            _ui.WindowRoot.AddChild(control);
        });
        await RunTicksSync(2);

        return control;
    }

    /// <summary>
    /// Turns the test client into an officer with this job who has the PDA that was issued to them open, so
    /// that the server answers the requests of their crew ledger.
    /// </summary>
    private async Task<EntityUid> OfficerAs(string job)
    {
        var mind = await PlayerAs(job);
        await OpenPda(ServerSession!, await IssuedPda(mind));
        return mind;
    }

    private async Task RemoveControl(Control control)
    {
        await Client.WaitPost(() =>
        {
            if (control?.Parent != null)
                _ui.WindowRoot.RemoveChild(control);
        });
    }

    /// <summary>
    /// Presses a button the way a click does.
    /// </summary>
    private async Task Press(Control control)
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
    /// What the entries of an option button of the job form stand for, in its order: department or job ids,
    /// and <see cref="StandingLedgerControl.MoveBack"/> for the way back.
    /// </summary>
    private static List<string> Options(OptionButton options)
    {
        return Enumerable.Range(0, options.ItemCount).Select(index => (string) options.GetItemMetadata(index)).ToList();
    }

    /// <summary>
    /// The row of a crew member on the list, under a department or wherever it comes first. Must run on the
    /// client thread.
    /// </summary>
    private static StandingLedgerRow Row(StandingLedgerControl control, int token, string department = null)
    {
        var row = control.Rows.FirstOrDefault(row => row.Token == token && (department == null || row.Department == department));
        Assert.That(row, Is.Not.Null, "The crew member is not on the list.");
        return row!;
    }

    /// <summary>
    /// Gives a character's body the name of the character, so that it looks like who it is. The test crew
    /// are given a name on the mind only.
    /// </summary>
    private async Task NameBody(EntityUid mind)
    {
        await Server.WaitPost(() =>
        {
            var name = SEntMan.GetComponent<MindComponent>(mind).CharacterName;
            SEntMan.System<MetaDataSystem>().SetEntityName(Body(mind), name!);
        });
        await RunTicksSync(5);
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
            Assert.That(state.History[0].Applied, Is.EqualTo(2));
            Assert.That(state.History[0].Kind, Is.EqualTo(StandingChangeKind.Admin));
            Assert.That(state.History[0].Status, Is.EqualTo(StandingChangeStatus.Applied));
            Assert.That(state.RoundNet.GetValueOrDefault(Engineering), Is.EqualTo(2));
            Assert.That(state.Max, Is.EqualTo(230));
            Assert.That(state.History[0].Department, Is.EqualTo(Engineering));
            Assert.That(state.Authority, Is.Null, "A passenger is not an authority.");
        }
    }

    [Test]
    [Description("The lobby's job list names the points a job that is on points this round needs; a job nobody ready qualified for is open to everyone.")]
    public async Task LobbyLockReason()
    {
        // Points alone decide here; the exam's line of the reason is tested in MeritExamTest.
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);

        // Another player has the points and wants these jobs, so they are on points this round.
        var holder = await MakeCrew(Passenger);
        // In this order: the counters are set, and the Captain needs fewer Engineering points than the Chief Engineer.
        await GivePointsFor(holder.User, Captain);
        await GivePointsFor(holder.User, ChiefEngineer);
        await Decide((holder.User, new[] { ChiefEngineer, Captain }), (PlayerUser, new[] { ChiefEngineer }));
        await Refresh();

        var department = string.Empty;
        await Client.WaitPost(() =>
            department = _cLoc.GetString(CProtoMan.Index<DepartmentPrototype>(Engineering).Name));

        Assert.That(_clientMerits.State!.RoundDecided, Is.True);

        var (allowed, reason) = await ClientAllowed(ChiefEngineer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(allowed, Is.False);
            Assert.That(reason, Does.Contain("0 / 200"));
            Assert.That(reason, Does.Contain(department));
            Assert.That(reason, Does.Not.Contain("{"));
            Assert.That((await ClientAllowed(StationEngineer)).Allowed, Is.True);

            // One line for each counter that is short.
            var captain = await ClientAllowed(Captain);
            Assert.That(captain.Allowed, Is.False);
            Assert.That(captain.Reason, Does.Contain("0 / 200").And.Contain("0 / 100").And.Contain("0 / 30"));
            Assert.That(captain.Reason.Split('\n'), Has.Length.EqualTo(6));
        }

        await SetPoints(PlayerUser, Engineering, 199);
        await RunTicksSync(5);
        (allowed, reason) = await ClientAllowed(ChiefEngineer);
        Assert.That(allowed, Is.False);
        Assert.That(reason, Does.Contain("199 / 200"));

        await SetPoints(PlayerUser, Engineering, 200);
        await RunTicksSync(5);
        Assert.That((await ClientAllowed(ChiefEngineer)).Allowed, Is.True);

        // Engineering is one of the six counters the Captain needs: five lines are left.
        var still = await ClientAllowed(Captain);
        Assert.That(still.Allowed, Is.False);
        Assert.That(still.Reason.Split('\n'), Has.Length.EqualTo(5));

        // A round in which no ready player qualifies for Captain: the job is open to everyone.
        await Decide((PlayerUser, new[] { ChiefEngineer, Captain }));
        await Refresh();
        Assert.That(_clientMerits.State!.OpenJobs, Does.Contain(Captain));
        Assert.That(_clientMerits.State.OpenJobs, Does.Not.Contain(ChiefEngineer));
        Assert.That((await ClientAllowed(Captain)).Allowed, Is.True);

        await Decide((holder.User, new[] { Captain }), (PlayerUser, new[] { ChiefEngineer }));
        await Refresh();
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
    [Description("A rank holder's state carries the crew whose points they may change, the limits of the seat and what is left for each person.")]
    public async Task AuthorityShowsRoster()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await MakeCrew(MedicalDoctor);

        await Refresh();

        var authority = _clientMerits.State?.Authority;
        Assert.That(authority, Is.Not.Null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(authority!.Roster, Has.Count.EqualTo(1));
            Assert.That(authority.Roster[0].JobId, Is.EqualTo(StationEngineer));
            Assert.That(authority.Roster[0].Departments, Is.EqualTo(new[] { Engineering }));
            Assert.That(authority.Roster[0].Name, Does.StartWith("Crew Member"));
            Assert.That(authority.Roster[0].Points.GetValueOrDefault(Engineering), Is.Zero);
            Assert.That(authority.Roster[0].MovedFrom, Is.Null);

            // A department head, in a round whose X is 1: +7 and -2 in all, +10 and -8 per person.
            Assert.That(authority.Rank, Is.EqualTo(MeritRankKind.Head));
            Assert.That(authority.Department, Is.EqualTo(Engineering));
            Assert.That(authority.X, Is.EqualTo(1));
            Assert.That((authority.EmployeePlus, authority.EmployeeMinus), Is.EqualTo((10, 8)));
            Assert.That((authority.PoolPlusLeft, authority.PoolMinusLeft), Is.EqualTo((7, 2)));
            Assert.That(authority.Roster[0].PlusLeft, Is.EqualTo(7), "The round's pool is the smallest of the limits.");
            Assert.That(authority.OverturnsLeft, Is.Zero);
            Assert.That(authority.MovesLeft, Is.EqualTo(10));
            Assert.That(authority.NeedsPda, Is.True);
            Assert.That(authority.Pda, Is.Not.Null);
            Assert.That(authority.Roster[0].Movable, Is.True, "A department head moves their own members inside the department.");
            Assert.That(authority.Roster[0].MoveCostsOverturn, Is.False);
            Assert.That(_clientMerits.State!.Department, Is.EqualTo(Engineering));
            Assert.That(_clientMerits.State.Job, Is.EqualTo(ChiefEngineer));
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
            _clientMerits.ChangeResult += OnResult;
            _clientMerits.Change(authority.Roster[0].Token, Engineering, 2, Reason);
        });
        await RunTicksSync(10);
        await Client.WaitPost(() => _clientMerits.ChangeResult -= OnResult);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answered, Is.True);
            Assert.That(success, Is.True);
            Assert.That((await Rows(engineer.User)).Single().Amount, Is.EqualTo(2), "One entry worth two.");

            // The state that follows the change carries the new points and what is left.
            var after = _clientMerits.State!.Authority!;
            Assert.That(after.PoolPlusLeft, Is.EqualTo(5));
            Assert.That(after.Roster[0].Points.GetValueOrDefault(Engineering), Is.EqualTo(2));
            Assert.That(after.Roster[0].PlusLeft, Is.EqualTo(5));
        }
    }

    [Test]
    [Description("When the round ends an authority's client loses the issue form, also when nothing was recorded.")]
    public async Task RoundEndTakesAuthorityAway()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
        await Refresh();
        Assert.That(_clientMerits.State?.Authority, Is.Not.Null);

        await Server.WaitPost(() => Ticker.EndRound());
        await RunTicksSync(10);

        Assert.That(_clientMerits.State?.Authority, Is.Null);
    }

    [Test]
    [Description("Crew who join late reach the roster of a rank holder without the window being reopened. A Passenger earns nothing and is not listed.")]
    public async Task LateJoinerReachesRoster()
    {
        await OpenIssuing();
        await OfficerAs(Captain);
        await Refresh();

        var before = _clientMerits.State?.Authority?.Roster.Count;
        Assert.That(before, Is.Not.Null);

        // A real late join: the game picks the job.
        var session = await Server.AddDummySession();
        await RunTicksSync(10);

        var expected = false;
        var job = string.Empty;
        await Server.WaitPost(() =>
        {
            var mind = session.GetMind()!.Value;
            expected = Merits.TryGetReceiver(mind, out _, out _);
            job = Merits.CrewJob(mind)?.Id ?? string.Empty;
        });

        Assert.That(job, Is.Not.Empty, "The game gave the late joiner no job.");
        Assert.That(expected, Is.EqualTo(job != Passenger), "Every crew job but Passenger belongs to a department that has points.");
        Assert.That(_clientMerits.State!.Authority!.Roster, Has.Count.EqualTo(before!.Value + (expected ? 1 : 0)));

        // And one who joined a job of a department late, whatever the game picked above. The job is set by
        // the test after the spawn, so the state is asked for here.
        var engineer = await MakeCrew(StationEngineer, lateJoin: true);
        await Refresh();

        var token = await Token(engineer.Mind);
        Assert.That(_clientMerits.RosterEntry(token), Is.Not.Null, "The late joiner did not reach the roster.");
        Assert.That(_clientMerits.RosterEntry(token)!.Departments, Is.EqualTo(new[] { Engineering }));
    }

    [Test]
    [Description("The change form of a profile: minus one, the amount, plus one and a reason. Apply is greyed out until there is an amount and a reason; Cancel changes nothing; a change closes the form, is said on the profile and leaves the profile open.")]
    public async Task IssueFormAsksForACrewMember()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);
        await Refresh();

        var control = await AddLedger();
        try
        {
            Button profile = null;
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Body.Visible, Is.True);
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.List));
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.Overlay.Visible, Is.False);
                Assert.That(control.ApplyButton.Disabled, Is.True);
                Assert.That(control.PlusButton.Disabled, Is.True);
                Assert.That(control.MinusButton.Disabled, Is.True);

                // Nobody is picked: there is no form to open.
                control.OpenChange(Engineering);
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));

                profile = Row(control, token).ProfileButton;
                Assert.That(profile.Text, Is.EqualTo(_cLoc.GetString("merits-ledger-row-link")));
            });

            // The "profile" link of the row.
            await Press(profile);
            await WaitForClient(() => _clientMerits.Viewed != null, "The record of the crew member never arrived.");

            Button change = null;
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.Profile));
                Assert.That(_clientMerits.ViewToken, Is.EqualTo(token));

                // The one counter this head may change, with its "change" link.
                Assert.That(control.Header.Rows, Has.Count.EqualTo(1));
                Assert.That(control.Header.Rows[0].Department, Is.EqualTo(Engineering));
                change = control.Header.Rows[0].Change;
                Assert.That(change, Is.Not.Null);
                Assert.That(change!.Text, Is.EqualTo(_cLoc.GetString("merits-header-change")));
            });

            await Press(change);
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.Change));
                Assert.That(control.ChangeDepartment, Is.EqualTo(Engineering));
                Assert.That(control.Overlay.Visible, Is.True);
                Assert.That(control.ChangeBox.Visible, Is.True);
                Assert.That(control.OverturnBox.Visible, Is.False);
                Assert.That(control.MoveBox.Visible, Is.False);
                Assert.That(control.ChangeNameLabel.Text, Is.EqualTo(_clientMerits.RosterEntry(token)!.Name));
                Assert.That(control.ChangeCurrentLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-header-points",
                        ("department", _clientMerits.DepartmentName(Engineering)),
                        ("points", 0))));
                Assert.That(control.AmountLabel.Text, Is.EqualTo("0"));
                Assert.That(control.PlusButton.Disabled, Is.False);
                Assert.That(control.ApplyButton.Disabled, Is.True, "No amount and no reason yet.");
            });

            await Press(control.PlusButton);
            await Press(control.PlusButton);
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Amount, Is.EqualTo(2));
                Assert.That(control.AmountLabel.Text, Is.EqualTo("+2"));
                Assert.That(control.ApplyButton.Disabled, Is.True, "A change needs a reason.");

                control.ReasonEdit.SetText(Reason, true);
                Assert.That(control.ApplyButton.Disabled, Is.False);
            });

            await Press(control.MinusButton);
            await Client.WaitAssertion(() => Assert.That(control.AmountLabel.Text, Is.EqualTo("+1")));

            // Cancel closes the form and changes nothing; opened again it starts from nothing.
            await Press(control.ChangeCancelButton);
            await RunTicksSync(5);
            Assert.That(await Rows(engineer.User), Is.Empty);

            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.Overlay.Visible, Is.False);

                control.OpenChange(Engineering);
                Assert.That(control.Amount, Is.Zero);
                Assert.That(control.ReasonEdit.Text, Is.Empty);

                control.Step(1);
                control.Step(1);
                control.ReasonEdit.SetText(Reason, true);
            });

            await Press(control.ApplyButton);
            await RunTicksSync(10);
            Assert.That((await Rows(engineer.User)).Single().Amount, Is.EqualTo(2));

            await Client.WaitAssertion(() =>
            {
                // The form is gone, the profile stays open, and it says what was done.
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.Profile));
                Assert.That(_clientMerits.ViewToken, Is.EqualTo(token), "The profile must stay open after a change.");
                Assert.That(control.ResultLabel.Visible, Is.True);
                Assert.That(control.ResultLabel.Text, Is.Not.Empty);
                Assert.That(control.DialogErrorLabel.Visible, Is.False);

                // The flow is "this one two, then one more": the form opens again with what is left.
                control.OpenChange(Engineering);
                Assert.That(control.PlusButton.Disabled, Is.False, "Five of the round's seven are still left.");
                Assert.That(control.LeftLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-issue-left",
                        ("plus", 5), ("minus", _clientMerits.RosterEntry(token)!.MinusLeft))));
            });

            // The rest of the round's pool, after which nothing more can be given.
            await Client.WaitPost(() => _clientMerits.Change(token, Engineering, 5, Reason));
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.RosterEntry(token)!.PlusLeft, Is.Zero);

                control.OpenChange(Engineering);
                control.Step(1);
                Assert.That(control.Amount, Is.Zero, "The round's pool is used up.");
                Assert.That(control.PlusButton.Disabled, Is.True);
                Assert.That(control.ApplyButton.Disabled, Is.True);
            });
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The record window builds, shows the record, and closes again. An officer who is bound to a PDA has no crew ledger in it.")]
    public async Task WindowOpensAndCloses()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
        await MakeCrew(StationEngineer);
        Assert.That(await Grant(PlayerUser, Engineering, 2), Is.True);
        await Refresh();

        await Client.WaitPost(() => _clientMerits.ToggleWindow());
        await RunTicksSync(5);

        // A new state while the window is open rebuilds it.
        Assert.That(await Grant(PlayerUser, Medical, 1), Is.True);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientMerits.WindowOpen, Is.True);
            var window = _ui.WindowRoot.Children.OfType<MeritRecordWindow>().Single();

            Assert.That(window.Field, Is.Null);
            Assert.That(window.Record, Is.Not.Null);
            Assert.That(window.Record!.HistoryContainer.ChildCount, Is.EqualTo(2));
            Assert.That(window.Record.LedgerHintLabel.Visible, Is.True);

            // The crew records of this officer are on their PDA and not here.
            Assert.That(TabContainer.GetTabVisible(window.Ledger), Is.False);
            Assert.That(window.Tabs!.TabsVisible, Is.False);
            Assert.That(window.Tabs.CurrentTab, Is.EqualTo(window.Record.GetPositionInParent()));
            Assert.That(window.Ledger.Body.Visible, Is.False);
            Assert.That(window.Ledger.Rows, Is.Empty);

            // The PDA program uses the same control.
            var fragment = new MeritRecordUi();
            fragment.Setup(null!, null);
            Assert.That(fragment.GetUIFragmentRoot(), Is.TypeOf<StandingRecordControl>());
        });

        await Client.WaitPost(() => _clientMerits.ToggleWindow());
        await RunTicksSync(2);
        await Client.WaitAssertion(() => Assert.That(_clientMerits.WindowOpen, Is.False));
    }

    [Test]
    [Description("The service record page: the header block with the portrait, the name, the department's points and this round's net change, the job with the rounds worked in it and the next job the points unlock; eight department tiles four to a row, a counter at the maximum in green; the history newest first, a job change among it, and an entry that no longer counts dimmed and labelled.")]
    public async Task RecordPage()
    {
        await OpenIssuing();
        var mind = await PlayerAs(StationEngineer);
        var chief = await MakeCrew(ChiefEngineer);
        var token = await Token(mind);

        // Oldest first: an entry of an earlier round that an administrator voided since, a counter at the
        // maximum, two points from the head this round, and a move to another job.
        var old = await Seed(PlayerUser, null, 3, Engineering, ageHours: 72, roundId: 7);
        Assert.That(await RunOnServer(() => Merits.AdminToggleVoided(old.Id)), Is.True);
        await SetPoints(PlayerUser, Medical, 230);
        var (changed, answer, _) = await Change(chief.Mind, mind, Engineering, 2);
        Assert.That(changed, Is.True, answer);
        var (moved, why) = await Move(chief.Session, token, AtmosphericTechnician);
        Assert.That(moved, Is.True, why);
        await Refresh();

        var chiefName = string.Empty;
        await Server.WaitPost(() => chiefName = SEntMan.GetComponent<MindComponent>(chief.Mind).CharacterName);

        StandingRecordControl control = null;
        try
        {
            await Client.WaitPost(() =>
            {
                control = new StandingRecordControl();
                _ui.WindowRoot.AddChild(control);
            });
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                var state = _clientMerits.State!;
                var body = _cPlayer.LocalEntity!.Value;
                var engineering = _clientMerits.DepartmentName(Engineering);

                using (Assert.EnterMultipleScope())
                {
                    // The header block.
                    var header = control.Header;
                    Assert.That(header.NameLabel.Text, Is.EqualTo(CEntMan.GetComponent<MetaDataComponent>(body).EntityName));
                    Assert.That(header.NameLabel.Text, Is.Not.Empty);
                    Assert.That(header.Portrait.Visible, Is.True, "Someone with a body is shown as they are.");
                    Assert.That(header.Portrait.Entity?.Owner, Is.EqualTo(body));
                    Assert.That(header.Placeholder.Visible, Is.False);
                    Assert.That(header.NoteLabel.Visible, Is.False);

                    Assert.That(header.Rows, Has.Count.EqualTo(1));
                    Assert.That(header.Rows[0].Department, Is.EqualTo(Engineering));
                    Assert.That(header.Rows[0].Points.Text,
                        Is.EqualTo(_cLoc.GetString("merits-header-points", ("department", engineering), ("points", 2))));
                    Assert.That(header.Rows[0].Net!.Text, Is.EqualTo("+2"), "This round's net change.");
                    Assert.That(header.Rows[0].Net!.FontColorOverride, Is.EqualTo(StandingUi.Good));
                    Assert.That(header.Rows[0].Change, Is.Null, "Nobody changes their own points.");

                    Assert.That(header.JobLabel.Text,
                        Is.EqualTo(_cLoc.GetString("merits-header-job-moved",
                            ("job", _clientMerits.JobName(AtmosphericTechnician)),
                            ("home", _clientMerits.JobName(StationEngineer)))));
                    Assert.That(header.RoundsLabel.Text,
                        Is.EqualTo(_cLoc.GetString("merits-header-rounds", ("rounds", state.RoundsWorked))));

                    // The next job the department's points unlock, and how far along they are.
                    var hint = StandingMath.NextUnlock(MeritMath.GateList(CProtoMan.Index(MeritMath.Rules)), Engineering, 2, state.Max);
                    Assert.That(hint.Kind, Is.EqualTo(StandingHintKind.NextJob));
                    Assert.That(header.HintLabel.Text,
                        Is.EqualTo(_cLoc.GetString("merits-header-hint-next", ("job", _clientMerits.JobName(hint.Job!)))));
                    Assert.That(header.HintValueLabel.Text,
                        Is.EqualTo(_cLoc.GetString("merits-header-hint-progress", ("have", 2), ("need", hint.Needed))));
                    Assert.That(header.HintValueLabel.Text, Is.EqualTo($"2 / {hint.Needed}"));

                    // The tiles: every department, four to a row, each with its badge.
                    Assert.That(control.TileGrid.Columns, Is.EqualTo(4));
                    Assert.That(control.TileGrid.ChildCount, Is.EqualTo(8));
                    Assert.That(control.Tiles.Select(tile => tile.Department), Is.EqualTo(_clientMerits.DepartmentOrder()));
                    Assert.That(control.Tiles.Select(tile => tile.Department),
                        Is.EquivalentTo(new[] { Command, Security, Engineering, Medical, Science, Silicon, Cargo, Service }));
                    Assert.That(control.Tiles.Select(tile => tile.Badge.Texture), Has.None.Null);
                    Assert.That(control.Tiles.Select(tile => tile.NameLabel.Text), Has.None.Empty);

                    var medical = control.Tiles.Single(tile => tile.Department == Medical);
                    Assert.That(medical.PointsLabel.Text, Is.EqualTo("230"));
                    Assert.That(medical.AtMax, Is.True);
                    Assert.That(medical.PointsLabel.FontColorOverride, Is.EqualTo(StandingUi.Good), "A counter at the maximum is green.");

                    var own = control.Tiles.Single(tile => tile.Department == Engineering);
                    Assert.That(own.PointsLabel.Text, Is.EqualTo("2"));
                    Assert.That(own.AtMax, Is.False);
                    Assert.That(own.PointsLabel.FontColorOverride, Is.Null);
                    Assert.That(control.Tiles.Single(tile => tile.Department == Cargo).PointsLabel.Text, Is.EqualTo("0"));

                    // A counter at the maximum is enough for a head's job: the exam is on offer, and the page
                    // has its entry point. No crew records line for someone without a rank.
                    Assert.That(state.Exam.Offered, Is.True);
                    Assert.That(control.ExamBox.Visible, Is.True);
                    Assert.That(control.ExamStartButton.Visible, Is.True);
                    Assert.That(control.ExamScreen.Visible, Is.False);
                    Assert.That(control.LedgerHintLabel.Visible, Is.False);
                    Assert.That(control.PageScroll.Visible, Is.True);
                }

                // The history, newest first.
                var entries = control.HistoryContainer.Children.OfType<StandingHistoryEntry>().ToList();
                Assert.That(entries, Has.Count.EqualTo(4));
                Assert.That(control.HistoryEmptyLabel.Visible, Is.False);
                Assert.That(entries.Select(entry => entry.Entry.Kind),
                    Is.EqualTo(new[]
                    {
                        StandingChangeKind.JobChange, StandingChangeKind.Award, StandingChangeKind.Admin, StandingChangeKind.Award,
                    }));

                using (Assert.EnterMultipleScope())
                {
                    // A job change: no amount, "old job to new job" and who did it.
                    var move = entries[0];
                    Assert.That(move.AmountLabel.Visible, Is.False);
                    Assert.That(move.AuthorLabel.Text,
                        Is.EqualTo(_cLoc.GetString("merits-history-jobchange",
                            ("from", _clientMerits.JobName(StationEngineer)),
                            ("to", _clientMerits.JobName(AtmosphericTechnician)),
                            ("name", chiefName),
                            ("job", _clientMerits.JobName(ChiefEngineer)))));
                    Assert.That(move.RoundLabel.Text, Is.EqualTo(_cLoc.GetString("merits-history-round-now")));
                    Assert.That(move.Dimmed, Is.False);

                    // A change by an officer: signed amount in green, department tag, the author with the
                    // icon of their job, "this round", and the reason in italics.
                    var award = entries[1];
                    Assert.That(award.AmountLabel.Visible, Is.True);
                    Assert.That(award.AmountLabel.Text, Is.EqualTo("+2"));
                    Assert.That(award.AmountLabel.FontColorOverride, Is.EqualTo(StandingUi.Good));
                    Assert.That(award.TagLabel.Text, Is.EqualTo(_cLoc.GetString("merits-tag-Engineering")));
                    Assert.That(award.TagLabel.Text, Is.EqualTo("ENG"));
                    Assert.That(award.AuthorLabel.Text, Is.EqualTo(chiefName));
                    Assert.That(award.AuthorLabel.ToolTip, Is.EqualTo(_clientMerits.JobName(ChiefEngineer)));
                    Assert.That(award.AuthorIcon.Texture, Is.EqualTo(_clientMerits.JobIconTexture(ChiefEngineer)));
                    Assert.That(award.AuthorIcon.Texture, Is.Not.EqualTo(_clientMerits.IconTexture(MeritClientSystem.UnknownIcon)));
                    Assert.That(award.RoundLabel.Text, Is.EqualTo(_cLoc.GetString("merits-history-round-now")));
                    Assert.That(award.ReasonLabel.Visible, Is.True);
                    Assert.That(award.ReasonLabel.Text, Is.EqualTo($"[italic]{Reason}[/italic]"));
                    Assert.That(award.Dimmed, Is.False);
                    Assert.That(award.StateLabel.Visible, Is.False);
                    Assert.That(award.Modulate, Is.EqualTo(Color.White));
                    Assert.That(award.OverturnButton, Is.Null, "Nobody overturns in their own record.");

                    // An administrator's correction is Central Command's.
                    var admin = entries[2];
                    Assert.That(admin.TagLabel.Text, Is.EqualTo("MED"));
                    Assert.That(admin.AuthorLabel.Text, Is.EqualTo(_cLoc.GetString("merits-history-giver-admin")));
                    Assert.That(admin.AuthorIcon.Texture, Is.EqualTo(_clientMerits.IconTexture(MeritClientSystem.AdminIcon)));

                    // An entry that no longer counts: dimmed, and it says why. An earlier round by its number.
                    var voided = entries[3];
                    Assert.That(voided.Dimmed, Is.True);
                    Assert.That(voided.Modulate, Is.EqualTo(StandingUi.Dim));
                    Assert.That(voided.StateLabel.Visible, Is.True);
                    Assert.That(voided.StateLabel.Text, Is.EqualTo(_cLoc.GetString("merits-state-voided")));
                    Assert.That(voided.RoundLabel.Text, Is.EqualTo(_cLoc.GetString("merits-history-round", ("round", 7))));
                }
            });
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The crew ledger's list is grouped by department and marks the viewer's own row; the 'profile' link of a row opens that person's record; after a change the new points and the new entry are there without a click; Back returns to the list.")]
    public async Task PickingANameShowsTheirRecord()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering, ageHours: 72);
        await Seed(engineer.User, null, 1, Medical, ageHours: 48);
        var token = await Token(engineer.Mind);
        await Refresh();

        var control = await AddLedger();
        try
        {
            await Client.WaitAssertion(() =>
            {
                var ownName = CEntMan.GetComponent<MetaDataComponent>(_cPlayer.LocalEntity!.Value).EntityName;

                // The list: one heading for a department head, their own row first and marked, then the crew.
                Assert.That(control.ListScreen.Visible, Is.True);
                Assert.That(control.ProfileScreen.Visible, Is.False);
                Assert.That(control.Headings, Is.EqualTo(new[] { Engineering }));
                Assert.That(control.Rows, Has.Count.EqualTo(2));
                Assert.That(control.RosterEmptyLabel.Visible, Is.False);

                var own = control.Rows[0];
                Assert.That(own.Own, Is.True);
                Assert.That(own.Token, Is.Null);
                Assert.That(own.NameLabel.Text, Is.EqualTo(_cLoc.GetString("merits-ledger-row-own", ("name", ownName))));
                Assert.That(own.NameLabel.FontColorOverride, Is.EqualTo(StandingUi.Ledger));
                Assert.That(own.JobLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-ledger-row-job", ("job", _clientMerits.JobName(ChiefEngineer)))));
                Assert.That(own.ProfileButton.Text, Is.EqualTo(_cLoc.GetString("merits-ledger-row-own-link")));

                // Points, the job in brackets, the name.
                var row = Row(control, token);
                Assert.That(row.Own, Is.False);
                Assert.That(row.Department, Is.EqualTo(Engineering));
                Assert.That(row.PointsLabel.Text, Is.EqualTo("2"));
                Assert.That(row.JobLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-ledger-row-job", ("job", _clientMerits.JobName(StationEngineer)))));
                Assert.That(row.JobLabel.Text, Does.StartWith("(").And.EndWith(")"));
                Assert.That(row.JobLabel.ToolTip, Is.Null);
                Assert.That(row.NameLabel.Text, Does.StartWith("Crew Member"));
                Assert.That(row.NameLabel.FontColorOverride, Is.Null);

                // The limits of the seat.
                Assert.That(control.OverturnsLabel.Visible, Is.False, "A department head overturns nothing.");
                Assert.That(control.LimitLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-issue-limit",
                        ("plus", 7), ("minus", 2), ("x", 1), ("employeePlus", 10), ("employeeMinus", 8))));
                Assert.That(control.MovesLabel.Text, Is.EqualTo(_cLoc.GetString("merits-move-left", ("left", 10))));

                control.OpenProfile(token);

                // Asked for, not there yet.
                Assert.That(_clientMerits.ViewToken, Is.EqualTo(token));
                Assert.That(control.ListScreen.Visible, Is.False);
                Assert.That(control.ProfileScreen.Visible, Is.True);
                Assert.That(control.ViewStatusLabel.Visible, Is.True);
                Assert.That(control.ViewStatusLabel.Text, Is.EqualTo(_cLoc.GetString("merits-view-loading")));
                Assert.That(control.ViewContent.Visible, Is.False);
                Assert.That(control.BackButton.Visible, Is.True);
            });

            await WaitForClient(() => _clientMerits.Viewed != null, "The picked crew member's record never arrived.");

            var department = string.Empty;
            await Client.WaitAssertion(() =>
            {
                department = _cLoc.GetString(CProtoMan.Index<DepartmentPrototype>(Engineering).Name);
                var viewed = _clientMerits.Viewed!;

                Assert.That(control.ViewStatusLabel.Visible, Is.False);
                Assert.That(control.ViewContent.Visible, Is.True);

                // The header block of the profile.
                Assert.That(viewed.Name, Does.StartWith("Crew Member"));
                Assert.That(control.Header.NameLabel.Text, Is.EqualTo(viewed.Name));
                Assert.That(control.Header.JobLabel.Text, Is.EqualTo(_clientMerits.JobName(StationEngineer)));
                Assert.That(control.Header.RoundsLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-header-rounds", ("rounds", viewed.RoundsWorked))));
                Assert.That(control.Header.Rows, Has.Count.EqualTo(1));
                Assert.That(control.Header.Rows[0].Points.Text,
                    Is.EqualTo(_cLoc.GetString("merits-header-points", ("department", department), ("points", 2))));
                Assert.That(control.Header.Rows[0].Change, Is.Not.Null);
                Assert.That(control.Header.Rows[0].Net, Is.Null, "The line ends in the change link.");
                Assert.That(control.Header.HintLabel.Text, Is.Not.Empty);
                Assert.That(control.Header.Portrait.Visible, Is.Not.EqualTo(control.Header.Placeholder.Visible));

                // A department head: their own department's part only, said so.
                Assert.That(viewed.Full, Is.False);
                Assert.That(viewed.Standing, Is.EquivalentTo(new Dictionary<string, int> { [Engineering] = 2 }));
                Assert.That(control.ViewTiles.Visible, Is.False);
                Assert.That(control.ViewTiles.ChildCount, Is.Zero);
                Assert.That(control.ViewPartialLabel.Visible, Is.True);
                Assert.That(control.ViewPartialLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-view-partial", ("departments", department))));
                Assert.That(control.ViewExamLabel.Visible, Is.False);

                var history = control.ViewHistoryContainer.Children.OfType<StandingHistoryEntry>().ToList();
                Assert.That(history, Has.Count.EqualTo(1));
                Assert.That(history[0].AmountLabel.Text, Is.EqualTo("+2"));
                Assert.That(history[0].RoundLabel.Text, Is.EqualTo(_cLoc.GetString("merits-history-round", ("round", 0))));
                Assert.That(history[0].OverturnButton, Is.Null, "A department head has nothing to overturn.");
                Assert.That(viewed.History.Select(entry => entry.Handle), Is.All.Zero);

                // What is left for this person, and the one counter this head may change.
                var entry = _clientMerits.RosterEntry(token)!;
                Assert.That(entry.PlusLeft, Is.EqualTo(7));
                Assert.That(viewed.Changeable, Is.EqualTo(new[] { Engineering }));

                // A department head moves their own member inside the department.
                Assert.That(control.JobButton.Visible, Is.True);

                _clientMerits.Change(token, Engineering, 1, Reason);
            });

            // No click: the state that follows the change makes the client ask for the record again.
            await WaitForClient(() => _clientMerits.Viewed is { PlusLeft: 6 }, "The record was not fetched again after the change.");

            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.Profile));
                Assert.That(_clientMerits.ViewToken, Is.EqualTo(token));
                Assert.That(control.ResultLabel.Visible, Is.True);

                Assert.That(_clientMerits.Viewed!.Standing.GetValueOrDefault(Engineering), Is.EqualTo(3));
                Assert.That(control.Header.Rows[0].Points.Text,
                    Is.EqualTo(_cLoc.GetString("merits-header-points", ("department", department), ("points", 3))));

                // Newest first.
                var history = control.ViewHistoryContainer.Children.OfType<StandingHistoryEntry>().ToList();
                Assert.That(history, Has.Count.EqualTo(2));
                Assert.That(history[0].Entry.Status, Is.EqualTo(StandingChangeStatus.Applied));
                Assert.That(history[0].Entry.Kind, Is.EqualTo(StandingChangeKind.Award));
                Assert.That(history[0].Entry.Reason, Is.EqualTo(Reason));
                Assert.That(history[0].AmountLabel.Text, Is.EqualTo("+1"));
                Assert.That(history[0].RoundLabel.Text, Is.EqualTo(_cLoc.GetString("merits-history-round-now")));
                Assert.That(history[1].AmountLabel.Text, Is.EqualTo("+2"));

                control.OpenChange(Engineering);
                Assert.That(control.PlusButton.Disabled, Is.False);
                Assert.That(control.LeftLabel.Text,
                    Does.StartWith(_cLoc.GetString("merits-issue-left", ("plus", 6), ("minus", 0)).Split('6')[0] + "6"));
                control.CloseDialog();
            });

            // Back to the list: the record is let go of, and the row carries the new points.
            await Press(control.BackButton);
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.List));
                Assert.That(control.ListScreen.Visible, Is.True);
                Assert.That(control.ProfileScreen.Visible, Is.False);
                Assert.That(_clientMerits.ViewToken, Is.Null);
                Assert.That(_clientMerits.Viewed, Is.Null);
                Assert.That(control.ViewHistoryContainer.ChildCount, Is.Zero);
                Assert.That(Row(control, token).PointsLabel.Text, Is.EqualTo("3"));

                control.OpenProfile(token);
            });
            await WaitForClient(() => _clientMerits.Viewed != null, "The record did not open a second time.");

            // The rest of the round's pool in one change.
            await Client.WaitPost(() => _clientMerits.Change(token, Engineering, 6, Reason));
            await WaitForClient(() => _clientMerits.Viewed is { PlusLeft: 0 }, "The record was not fetched again after the second change.");

            await Client.WaitAssertion(() =>
            {
                control.OpenChange(Engineering);
                Assert.That(control.PlusButton.Disabled, Is.True);
                Assert.That(control.ApplyButton.Disabled, Is.True);
                Assert.That(_clientMerits.State!.Authority!.PoolPlusLeft, Is.Zero);
            });

            // The round ends: the ledger answers nobody, and the record that was open goes with it.
            await Server.WaitPost(() => Ticker.EndRound());
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.ViewToken, Is.Null);
                Assert.That(_clientMerits.Viewed, Is.Null);
                Assert.That(control.Body.Visible, Is.False);
                Assert.That(control.LockedLabel.Visible, Is.True);
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.List));
                Assert.That(control.ViewHistoryContainer.ChildCount, Is.Zero);
                Assert.That(control.Header.NameLabel.Text, Is.Empty);
                Assert.That(control.Rows, Is.Empty);
            });
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("Two profiles opened in quick succession: the first answer is dropped, the busy answer is asked again, and the ledger never stays on 'Fetching the record...'.")]
    public async Task TwoQuickSelectionsShowTheSecond()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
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

        var control = await AddLedger();
        try
        {
            await Client.WaitAssertion(() =>
            {
                _clientMerits.ViewAnswered += OnAnswer;

                control.OpenProfile(firstToken);
                control.OpenProfile(secondToken);

                Assert.That(_clientMerits.ViewToken, Is.EqualTo(secondToken));
                Assert.That(control.ViewStatusLabel.Text, Is.EqualTo(_cLoc.GetString("merits-view-loading")));
            });

            await WaitForClient(() => _clientMerits.Viewed != null, "The ledger stayed on 'Fetching the record...'.");

            await Client.WaitAssertion(() =>
            {
                // The second request came inside the server's interval and was answered "busy"; the first
                // answer was for a profile that was no longer the open one.
                Assert.That(answers, Does.Contain((firstToken, MeritViewStatus.Ok)));
                Assert.That(answers, Does.Contain((secondToken, MeritViewStatus.Busy)));
                Assert.That(answers[^1], Is.EqualTo((secondToken, MeritViewStatus.Ok)));

                Assert.That(_clientMerits.ViewToken, Is.EqualTo(secondToken));
                Assert.That(_clientMerits.ViewStatus, Is.EqualTo(MeritViewStatus.Ok));
                Assert.That(_clientMerits.Viewed!.Standing.GetValueOrDefault(Engineering), Is.EqualTo(2),
                    "The record on screen is not the second crew member's.");
                Assert.That(control.ViewStatusLabel.Visible, Is.False);
                Assert.That(control.ViewContent.Visible, Is.True);
                Assert.That(control.Header.NameLabel.Text, Is.EqualTo(_clientMerits.Viewed.Name));
                Assert.That(control.Header.NameLabel.Text, Is.EqualTo(_clientMerits.RosterEntry(secondToken)!.Name));

                // Going back to the list closes the record.
                control.Back();
                Assert.That(_clientMerits.ViewToken, Is.Null);
                Assert.That(_clientMerits.Viewed, Is.Null);
                Assert.That(control.ProfileScreen.Visible, Is.False);
            });
        }
        finally
        {
            await Client.WaitPost(() => _clientMerits.ViewAnswered -= OnAnswer);
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The job form: a department head picks a job of their own department for their own member; the Head of Personnel picks a department and then a job, is told what moving a head costs, and using the form moves the crew member and says so.")]
    public async Task JobChangeForm()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var token = await Token(engineer.Mind);
        var headToken = await Token(cmo.Mind);
        await Refresh();

        var control = await AddLedger();
        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority!.MovesLeft, Is.EqualTo(10));

                // Nobody picked: nobody to move.
                control.OpenJob();
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.MoveBox.Visible, Is.False);

                // A department head: their own department and nothing else, so no department to pick.
                control.OpenProfile(token);
                Assert.That(control.JobButton.Visible, Is.True);
                Assert.That(control.JobButton.Text, Is.EqualTo(_cLoc.GetString("merits-move-heading")));

                control.OpenJob();
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.Job));
                Assert.That(control.Overlay.Visible, Is.True);
                Assert.That(control.MoveBox.Visible, Is.True);
                Assert.That(control.ChangeBox.Visible, Is.False);
                Assert.That(Options(control.MoveDepartmentButton), Is.EqualTo(new[] { Engineering }));
                Assert.That(control.MoveDepartmentRow.Visible, Is.False);

                var jobs = Options(control.MoveJobButton);
                Assert.That(jobs, Does.Contain(AtmosphericTechnician));
                Assert.That(jobs, Does.Not.Contain(StationEngineer), "The job they hold is not offered.");
                Assert.That(jobs, Does.Not.Contain(ChiefEngineer), "A command job is never offered.");
                Assert.That(control.MoveCostLabel.Visible, Is.False);
                Assert.That(control.MoveConfirm.Disabled, Is.True, "A job change needs a reason.");

                control.MoveReasonEdit.SetText(Reason, true);
                Assert.That(control.MoveConfirm.Disabled, Is.False);

                control.CloseDialog();
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.Overlay.Visible, Is.False);
                control.Back();
            });

            // The same player as Head of Personnel.
            await OfficerAs(HeadOfPersonnel);
            await Refresh();

            await Client.WaitAssertion(() =>
            {
                // Their own row opens their own record inside the ledger, under the job they hold.
                Assert.That(control.Rows.Count(row => row.Own), Is.GreaterThanOrEqualTo(1));
                control.OpenOwn();
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.Own));
                Assert.That(control.OwnScreen.Visible, Is.True);
                Assert.That(control.ListScreen.Visible, Is.False);
                Assert.That(control.OwnRecord, Is.Not.Null);
                Assert.That(control.OwnRecord!.Header.JobLabel.Text, Is.EqualTo(_clientMerits.JobName(HeadOfPersonnel)));
                Assert.That(control.OwnRecord.Header.Rows.Single().Department, Is.EqualTo(_clientMerits.State!.Department));
                Assert.That(control.OwnRecord.Header.RoundsLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-header-rounds", ("rounds", _clientMerits.State.RoundsWorked))));

                control.Back();
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.List));
                Assert.That(control.OwnRecord, Is.Null);

                // A head can be moved, and the form says what that costs.
                control.OpenProfile(headToken);
                control.OpenJob();
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.Job));
                Assert.That(control.MoveCostLabel.Visible, Is.True);

                control.OpenProfile(token);
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None), "Another profile starts without a form.");
                control.OpenJob();
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.Job));
                Assert.That(control.MoveCostLabel.Visible, Is.False);
                Assert.That(control.MoveLeftLabel.Text, Is.EqualTo(_cLoc.GetString("merits-move-left", ("left", 10))));
                Assert.That(control.MoveNameLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-move-who",
                        ("name", _clientMerits.RosterEntry(token)!.Name),
                        ("job", _clientMerits.JobName(StationEngineer)))));

                // Every department someone can be moved to; no way back, because they are in their own job.
                Assert.That(control.MoveDepartmentRow.Visible, Is.True);
                Assert.That(Options(control.MoveDepartmentButton),
                    Is.EquivalentTo(new[] { Cargo, Engineering, Medical, Science, Security, Service }));

                // Jobs of the picked department, without command jobs; the senior jobs are marked for
                // someone without the points.
                Assert.That(Options(control.MoveJobButton), Is.Not.Empty);
                Assert.That(Options(control.MoveJobButton), Does.Not.Contain(Quartermaster).And.Not.Contain(HeadOfSecurity).And.Not.Contain(Captain));
                Assert.That(_clientMerits.MoveJobs(_clientMerits.RosterEntry(token)!, Engineering), Does.Contain(AtmosphericTechnician));
                Assert.That(_clientMerits.RosterEntry(token)!.JobsShort, Does.Contain(AtmosphericTechnician).And.Contain(Warden));

                // What the Change job button sends for the Medical Doctor entry.
                _clientMerits.ChangeJob(token, MedicalDoctor, Reason);
            });

            await WaitForClient(() => _clientMerits.RosterEntry(token) is { JobId: MedicalDoctor, MovedFrom: StationEngineer }, "The move did not reach the mover's roster.");
            await WaitForClient(() => _clientMerits.Viewed is { MovedFrom: StationEngineer, JobId: MedicalDoctor } viewed && viewed.Departments.Contains(Medical), "The open record was not fetched again after the move.");

            var name = string.Empty;
            await Server.WaitPost(() => name = SEntMan.GetComponent<MindComponent>(engineer.Mind).CharacterName);
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(MedicalDoctor));

            await Client.WaitAssertion(() =>
            {
                var home = _clientMerits.JobName(StationEngineer);

                // The form closed and the profile says what was done.
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.Profile));
                Assert.That(control.ResultLabel.Visible, Is.True);
                Assert.That(control.ResultLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-move-ok",
                        ("name", name),
                        ("job", _clientMerits.JobName(MedicalDoctor)),
                        ("left", 9),
                        ("overturns", 1))));

                // Still picked, now listed under the new department and job, with the one they joined as.
                var row = Row(control, token);
                Assert.That(row.Department, Is.EqualTo(Medical));
                Assert.That(row.JobLabel.Text, Does.Contain(_clientMerits.JobName(MedicalDoctor)));
                Assert.That(row.JobLabel.ToolTip, Is.EqualTo(_cLoc.GetString("merits-issue-roster-moved", ("home", home))));
                Assert.That(control.Header.JobLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-header-job-moved",
                        ("job", _clientMerits.JobName(MedicalDoctor)),
                        ("home", home))));
                Assert.That(control.MovesLabel.Text, Is.EqualTo(_cLoc.GetString("merits-move-left", ("left", 9))));

                // The move is in their history.
                var move = control.ViewHistoryContainer.Children.OfType<StandingHistoryEntry>().First();
                Assert.That(move.Entry.Kind, Is.EqualTo(StandingChangeKind.JobChange));
                Assert.That(move.AmountLabel.Visible, Is.False);

                // The way back comes first, and is the entry that is picked to begin with.
                control.OpenJob();
                Assert.That(control.MoveLeftLabel.Text, Is.EqualTo(_cLoc.GetString("merits-move-left", ("left", 9))));
                var offered = Options(control.MoveDepartmentButton);
                Assert.That(offered[0], Is.EqualTo(StandingLedgerControl.MoveBack));
                Assert.That(control.MoveDepartmentButton.SelectedId, Is.Zero);
                Assert.That(offered.Skip(1), Is.EquivalentTo(new[] { Cargo, Engineering, Medical, Science, Security, Service }));
                Assert.That(Options(control.MoveJobButton), Is.EqualTo(new[] { StationEngineer }));

                control.MoveReasonEdit.SetText(Reason, true);
                Assert.That(control.MoveConfirm.Disabled, Is.False);
            });

            // Back again, with the button of the form. The server allows one move every two seconds.
            await Task.Delay(MeritSystem.AssignInterval + TimeSpan.FromMilliseconds(150));
            await Press(control.MoveConfirm);
            await WaitForClient(() => _clientMerits.RosterEntry(token) is { MovedFrom: null, JobId: StationEngineer }, "The crew member was not moved back.");
            Assert.That(await JobOf(engineer.Mind), Is.EqualTo(StationEngineer));

            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.MoveReasonEdit.Text, Is.Empty);
                Assert.That(Row(control, token).Department, Is.EqualTo(Engineering));
                Assert.That(Row(control, token).JobLabel.ToolTip, Is.Null);

                control.OpenJob();
                Assert.That(Options(control.MoveDepartmentButton),
                    Is.EquivalentTo(new[] { Cargo, Engineering, Medical, Science, Security, Service }));
            });
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The Captain overturns a department head's decision from the history of the profile: the link, the form with the decision and a reason, and the entry dimmed and labelled afterwards.")]
    public async Task OverturnForm()
    {
        await OpenIssuing();
        await OfficerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var (changed, answer, _) = await Change(chief.Mind, engineer.Mind, Engineering, 2);
        Assert.That(changed, Is.True, answer);
        var token = await Token(engineer.Mind);
        await Refresh();

        var chiefName = string.Empty;
        await Server.WaitPost(() => chiefName = SEntMan.GetComponent<MindComponent>(chief.Mind).CharacterName);

        var control = await AddLedger();
        try
        {
            var before = 0;
            await Client.WaitAssertion(() =>
            {
                before = _clientMerits.State!.Authority!.OverturnsLeft;
                Assert.That(before, Is.GreaterThan(0));

                // The Captain's list has every department, and says how many decisions may be overturned.
                Assert.That(control.Headings, Is.EqualTo(_clientMerits.DepartmentOrder()));
                Assert.That(control.Headings, Has.Count.EqualTo(8));
                Assert.That(control.OverturnsLabel.Visible, Is.True);
                Assert.That(control.OverturnsLabel.Text, Is.EqualTo(_cLoc.GetString("merits-issue-overturns", ("left", before))));

                // A head is listed under Command and under their own department.
                var chiefToken = _clientMerits.State.Authority.Roster.Single(row => row.JobId == ChiefEngineer).Token;
                Assert.That(control.Rows.Where(row => row.Token == chiefToken).Select(row => row.Department),
                    Is.EquivalentTo(new[] { Command, Engineering }));

                control.OpenProfile(token);
            });
            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");

            Button link = null;
            await Client.WaitAssertion(() =>
            {
                // The whole record for the Captain: the tiles too.
                Assert.That(_clientMerits.Viewed!.Full, Is.True);
                Assert.That(control.ViewTiles.Visible, Is.True);
                Assert.That(control.ViewTiles.ChildCount, Is.EqualTo(_clientMerits.Viewed.Standing.Count));
                Assert.That(control.ViewPartialLabel.Visible, Is.False);

                var entry = control.ViewHistoryContainer.Children.OfType<StandingHistoryEntry>().Single();
                Assert.That(entry.Entry.Handle, Is.Not.Zero);
                link = entry.OverturnButton;
                Assert.That(link, Is.Not.Null);
                Assert.That(link!.Text, Is.EqualTo(_cLoc.GetString("merits-overturn-link", ("left", before))));
            });

            await Press(link);
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.Overturn));
                Assert.That(control.OverturnBox.Visible, Is.True);
                Assert.That(control.ChangeBox.Visible, Is.False);
                Assert.That(control.OverturnDecisionLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-overturn-decision",
                        ("amount", "+2"),
                        ("department", _clientMerits.DepartmentName(Engineering)),
                        ("name", chiefName),
                        ("job", _clientMerits.JobName(ChiefEngineer)))));
                Assert.That(control.OverturnInvestigatedBox.Visible, Is.False, "Only a decision of the Captain or the station AI needs an investigation.");
                Assert.That(control.OverturnConfirmButton.Disabled, Is.True, "Overturning needs a reason.");

                control.OverturnReasonEdit.SetText(Reason, true);
                Assert.That(control.OverturnConfirmButton.Disabled, Is.False);
            });

            await Press(control.OverturnConfirmButton);
            await WaitForClient(() => _clientMerits.State!.Authority!.OverturnsLeft == before - 1, "The decision was not overturned.");
            await WaitForClient(() => _clientMerits.Viewed is { } viewed && viewed.History.Any(row => row.Status == StandingChangeStatus.Overturned),
                "The record was not fetched again after the overturn.");

            Assert.That((await Rows(engineer.User)).Select(row => (StandingChangeStatus) row.Status), Does.Contain(StandingChangeStatus.Overturned));
            Assert.That(await Standing(engineer.User, Engineering), Is.Zero);

            await Client.WaitAssertion(() =>
            {
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.ResultLabel.Visible, Is.True);
                Assert.That(control.OverturnsLabel.Text, Is.EqualTo(_cLoc.GetString("merits-issue-overturns", ("left", before - 1))));

                // The decision stays in the history, dimmed and labelled, and cannot be overturned twice.
                var overturned = control.ViewHistoryContainer.Children.OfType<StandingHistoryEntry>()
                    .Single(entry => entry.Entry.Kind == StandingChangeKind.Award);
                Assert.That(overturned.Dimmed, Is.True);
                Assert.That(overturned.Modulate, Is.EqualTo(StandingUi.Dim));
                Assert.That(overturned.StateLabel.Visible, Is.True);
                Assert.That(overturned.StateLabel.Text, Is.EqualTo(_cLoc.GetString("merits-state-overturned")));
                Assert.That(overturned.OverturnButton, Is.Null);
            });
        }
        finally
        {
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The crew records of an officer are in the crew ledger of the PDA that was issued to them and nowhere else: not in the service record, not in a ledger on another PDA. On the PDA the ledger gives the frame its own colour. The server answers a request only while that PDA is open.")]
    public async Task LedgerOnlyOnTheIssuedPda()
    {
        await OpenIssuing();
        var chief = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var token = await Token(engineer.Mind);
        var pda = await IssuedPda(chief);
        var otherPda = await IssuedPda(engineer.Mind);
        await Refresh();

        var results = new List<(bool Success, string Message)>();
        void OnResult(bool success, string message) => results.Add((success, message));

        StandingRecordControl record = null;
        StandingLedgerControl ledger = null;
        StandingLedgerControl stranger = null;
        StandingLedgerControl loose = null;
        PdaWindow frame = null;

        try
        {
            await Client.WaitAssertion(() =>
            {
                var authority = _clientMerits.State!.Authority;
                Assert.That(authority, Is.Not.Null);
                Assert.That(authority!.NeedsPda, Is.True);
                Assert.That(authority.Pda, Is.EqualTo(SEntMan.GetNetEntity(pda)));
                Assert.That(_clientMerits.Ledger, Is.EqualTo(authority.Pda));

                record = new StandingRecordControl();
                ledger = new StandingLedgerControl(authority.Pda);
                stranger = new StandingLedgerControl(SEntMan.GetNetEntity(otherPda));
                loose = new StandingLedgerControl();
                _ui.WindowRoot.AddChild(record);
                _ui.WindowRoot.AddChild(ledger);
                _ui.WindowRoot.AddChild(stranger);
                _ui.WindowRoot.AddChild(loose);

                // The service record: the officer's own record, and a line that says where the crew records are.
                Assert.That(record.LedgerHintLabel.Visible, Is.True);
                Assert.That(record.LedgerHintLabel.Text, Is.EqualTo(_cLoc.GetString("merits-ledger-hint")));
                Assert.That(record.Header.Rows.Single().Change, Is.Null);

                // The crew ledger on the issued PDA: the crew records.
                Assert.That(ledger.Body.Visible, Is.True);
                Assert.That(ledger.LockedLabel.Visible, Is.False);
                Assert.That(ledger.Rows.Count(row => !row.Own), Is.EqualTo(1));
                Assert.That(ledger.Shows(authority), Is.True);

                // A crew ledger on someone else's PDA: one line.
                Assert.That(stranger.LockedLabel.Visible, Is.True);
                Assert.That(stranger.LockedLabel.Text, Is.EqualTo(_cLoc.GetString("merits-ledger-not-yours")));
                Assert.That(stranger.Body.Visible, Is.False);
                Assert.That(stranger.Rows, Is.Empty);

                // A ledger that is on no PDA shows an officer who is bound to one nothing at all.
                Assert.That(loose.Body.Visible, Is.False);
                Assert.That(loose.LockedLabel.Visible, Is.False);
                Assert.That(loose.Rows, Is.Empty);

                // On a PDA the ledger gives the frame its own colour, and gives the old one back when it leaves.
                frame = new PdaWindow();
                _ui.WindowRoot.AddChild(frame);
                frame.BorderColor = "#3f3f3f";
                var before = Color.FromHex(frame.BorderColor);

                var framed = new StandingLedgerControl(authority.Pda);
                frame.AddChild(framed);
                Assert.That(Color.FromHex(frame.BorderColor), Is.EqualTo(Color.FromHex(StandingUi.LedgerFrame)));
                Assert.That(Color.FromHex(frame.BorderColor), Is.Not.EqualTo(before));

                frame.RemoveChild(framed);
                Assert.That(Color.FromHex(frame.BorderColor), Is.EqualTo(before));

                // The service record program leaves the frame alone.
                var plain = new StandingRecordControl();
                frame.AddChild(plain);
                Assert.That(Color.FromHex(frame.BorderColor), Is.EqualTo(before));
                frame.RemoveChild(plain);

                _clientMerits.ChangeResult += OnResult;

                // The PDA is not open: the server refuses, whatever the client sends.
                _clientMerits.Change(token, Engineering, 1, Reason);
            });

            await WaitForClient(() => results.Count == 1, "The request was never answered.");
            Assert.That(results[0], Is.EqualTo((false, _cLoc.GetString("merits-ledger-fail-pda"))));
            Assert.That(await Rows(engineer.User), Is.Empty);

            await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));
            await Client.WaitPost(() => _clientMerits.ViewRecord(token));
            await WaitForClient(() => _clientMerits.ViewStatus != null, "The request for the record was never answered.");
            Assert.That(_clientMerits.ViewStatus, Is.EqualTo(MeritViewStatus.Refused));
            await Client.WaitPost(() => _clientMerits.ClearView());

            // Open: the same requests are answered.
            await OpenPda(ServerSession!, pda);

            await Client.WaitPost(() => _clientMerits.Change(token, Engineering, 1, Reason));
            await WaitForClient(() => results.Count == 2, "The request was never answered.");
            Assert.That(results[1].Success, Is.True, results[1].Message);
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1));

            await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));
            await Client.WaitPost(() => _clientMerits.ViewRecord(token));
            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");
            await Client.WaitPost(() => _clientMerits.ClearView());

            // Closed again: refused again.
            await ClosePda(ServerSession!, pda);
            await Client.WaitPost(() => _clientMerits.Change(token, Engineering, 1, Reason));
            await WaitForClient(() => results.Count == 3, "The request was never answered.");
            Assert.That(results[2], Is.EqualTo((false, _cLoc.GetString("merits-ledger-fail-pda"))));
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1));
        }
        finally
        {
            await Client.WaitPost(() => _clientMerits.ChangeResult -= OnResult);
            await RemoveControl(record);
            await RemoveControl(ledger);
            await RemoveControl(stranger);
            await RemoveControl(loose);
            await RemoveControl(frame);
        }
    }

    [Test]
    [Description("The right-click option on a person: offered to a rank holder who carries their issued PDA, on everyone alike; it opens a small crew ledger window on that person's profile with the change form open, and the server answers for that one person while the PDA is carried but closed. Someone who does not look like anyone on record opens nothing, and without the PDA there is no option.")]
    public async Task RightClickOpensTheProfile()
    {
        await OpenIssuing();

        // The PDA stays in the ID slot, closed, for the whole test.
        await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var other = await MakeCrew(StationEngineer);
        var masked = await MakeCrew(StationEngineer);
        await NameBody(engineer.Mind);
        await NameBody(other.Mind);
        var token = await Token(engineer.Mind);
        var otherToken = await Token(other.Mind);
        await Refresh();

        var results = new List<(bool Success, string Message)>();
        void OnResult(bool success, string message) => results.Add((success, message));

        var user = EntityUid.Invalid;
        var target = EntityUid.Invalid;
        var text = string.Empty;

        try
        {
            await Server.WaitAssertion(() =>
            {
                var verbs = SEntMan.System<SharedVerbSystem>();
                user = ServerSession!.AttachedEntity!.Value;
                target = Body(engineer.Mind);
                var stranger = Body(masked.Mind);
                text = SLoc.GetString("merits-verb-change");

                int Offered(EntityUid on, EntityUid by) => verbs.GetLocalVerbs(on, by, typeof(Verb)).Count(verb => verb.Text == text);

                Assert.That(text, Is.Not.Empty.And.Not.StartWith("merits-"));
                Assert.That(Merits.MayUseVerb(ServerSession, user), Is.True);
                Assert.That(Merits.CarriesIssuedPda(PlayerMind(), user), Is.True);
                Assert.That(Offered(target, user), Is.EqualTo(1));

                // Offered on everyone alike: the menu does not tell who is on record.
                Assert.That(Offered(stranger, user), Is.EqualTo(1));

                // Not on oneself, and not to someone without a rank.
                Assert.That(Offered(user, user), Is.Zero);
                Assert.That(Offered(user, target), Is.Zero);
                Assert.That(Merits.MayUseVerb(engineer.Session, target), Is.False);

                // Someone who does not look like the person the ledger lists opens nothing.
                Assert.That(Identity.Name(stranger, SEntMan, user),
                    Is.Not.EqualTo(SEntMan.GetComponent<MindComponent>(masked.Mind).CharacterName));
                Assert.That(Merits.OpenField(ServerSession, user, stranger), Is.False);
            });
            await RunTicksSync(5);
            await Client.WaitAssertion(() => Assert.That(_clientMerits.FieldWindowOpen, Is.False));

            // Choosing the option on someone who looks like who they are.
            await Server.WaitAssertion(() =>
            {
                Assert.That(Identity.Name(target, SEntMan, user),
                    Is.EqualTo(SEntMan.GetComponent<MindComponent>(engineer.Mind).CharacterName));

                var verb = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(Verb)).Single(verb => verb.Text == text);
                Assert.That(verb.Message, Is.EqualTo(SLoc.GetString("merits-verb-change-tooltip")));
                verb.Act!.Invoke();
            });
            await RunTicksSync(5);

            StandingLedgerControl ledger = null;
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.FieldWindowOpen, Is.True, "The option did not open the window.");
                Assert.That(_clientMerits.WindowOpen, Is.False);

                // The small window: the crew ledger on this one profile, and no service record.
                var window = _clientMerits.FieldWindow!;
                Assert.That(window.Field, Is.EqualTo(token));
                Assert.That(window.Record, Is.Null);
                Assert.That(window.Tabs, Is.Null);
                Assert.That(window.Title, Is.EqualTo(_cLoc.GetString("merits-ledger-program-name")));

                ledger = window.Ledger;
                Assert.That(ledger.Body.Visible, Is.True);
                Assert.That(ledger.Current, Is.EqualTo(StandingLedgerControl.Screen.Profile));
                Assert.That(ledger.BackButton.Visible, Is.False, "The small window has no list to go back to.");
                Assert.That(_clientMerits.ViewToken, Is.EqualTo(token));

                _clientMerits.ChangeResult += OnResult;
            });

            // The PDA is closed: the record is answered because it is this person's and the PDA is carried.
            await WaitForClient(() => _clientMerits.Viewed != null, "The record of the chosen person never arrived.");

            await Client.WaitAssertion(() =>
            {
                Assert.That(ledger.Header.NameLabel.Text, Is.EqualTo(_clientMerits.RosterEntry(token)!.Name));

                // The change form is open by itself.
                Assert.That(ledger.Open, Is.EqualTo(StandingLedgerControl.Dialog.Change));
                Assert.That(ledger.ChangeDepartment, Is.EqualTo(Engineering));
                Assert.That(ledger.ChangeNameLabel.Text, Is.EqualTo(_clientMerits.RosterEntry(token)!.Name));

                ledger.Back();
                Assert.That(ledger.Current, Is.EqualTo(StandingLedgerControl.Screen.Profile));

                ledger.Step(1);
                ledger.ReasonEdit.SetText(Reason, true);
                Assert.That(ledger.ApplyButton.Disabled, Is.False);
            });

            await Press(ledger.ApplyButton);
            await WaitForClient(() => results.Count == 1, "The change was never answered.");
            Assert.That(results[0].Success, Is.True, results[0].Message);
            Assert.That((await Rows(engineer.User)).Single().Amount, Is.EqualTo(1));

            await Client.WaitAssertion(() =>
            {
                // Closed after the change, and not opened by itself a second time.
                Assert.That(ledger.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(ledger.ResultLabel.Visible, Is.True);

                // Anyone else still needs the PDA open.
                _clientMerits.Change(otherToken, Engineering, 1, Reason);
            });
            await WaitForClient(() => results.Count == 2, "The request about someone else was never answered.");
            Assert.That(results[1], Is.EqualTo((false, _cLoc.GetString("merits-ledger-fail-pda"))));
            Assert.That(await Rows(other.User), Is.Empty);

            // The option on someone else moves the window, and the permission, to them.
            await Server.WaitAssertion(() => Assert.That(Merits.OpenField(ServerSession!, user, Body(other.Mind)), Is.True));
            await RunTicksSync(5);
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.FieldWindow!.Field, Is.EqualTo(otherToken));
                Assert.That(_ui.WindowRoot.Children.OfType<MeritRecordWindow>().Count(), Is.EqualTo(1));
                _clientMerits.Change(token, Engineering, 1, Reason);
            });
            await WaitForClient(() => results.Count == 3, "The request about the first person was never answered.");
            Assert.That(results[2], Is.EqualTo((false, _cLoc.GetString("merits-ledger-fail-pda"))));

            await Client.WaitPost(() => _clientMerits.Change(otherToken, Engineering, 1, Reason));
            await WaitForClient(() => results.Count == 4, "The request about the second person was never answered.");
            Assert.That(results[3].Success, Is.True, results[3].Message);

            // The PDA leaves the officer: no option, and nothing is answered any more.
            await Server.WaitAssertion(() =>
            {
                Assert.That(_inventory.TryUnequip(user, "id", force: true), Is.True);
                Assert.That(Merits.CarriesIssuedPda(PlayerMind(), user), Is.False);
                Assert.That(Merits.MayUseVerb(ServerSession!, user), Is.False);
                Assert.That(SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(Verb)).Any(verb => verb.Text == text), Is.False);
                Assert.That(Merits.OpenField(ServerSession, user, target), Is.False);
            });
            await RunTicksSync(5);

            await Client.WaitPost(() => _clientMerits.Change(otherToken, Engineering, 1, Reason));
            await WaitForClient(() => results.Count == 5, "The request without the PDA was never answered.");
            Assert.That(results[4], Is.EqualTo((false, _cLoc.GetString("merits-ledger-fail-pda"))));
            Assert.That(await Rows(other.User), Has.Count.EqualTo(1));

            // Closing the window lets go of the record.
            await Client.WaitPost(() => _clientMerits.FieldWindow?.Close());
            await RunTicksSync(2);
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.FieldWindowOpen, Is.False);
                Assert.That(_clientMerits.ViewToken, Is.Null);
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                _clientMerits.ChangeResult -= OnResult;
                _clientMerits.FieldWindow?.Close();
            });
        }
    }

    [Test]
    [Description("A head has a crew member's profile open and the crew member is moved to another department: the profile leaves the head's ledger at once.")]
    public async Task MovedCrewLeavesThePanel()
    {
        await OpenIssuing();
        await OfficerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);
        var token = await Token(engineer.Mind);
        var card = await Card(engineer.Mind);
        await Refresh();

        var control = await AddLedger();
        try
        {
            await Client.WaitPost(() =>
            {
                control.OpenProfile(token);
                control.OpenChange(Engineering);
            });
            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.ViewHistoryContainer.ChildCount, Is.EqualTo(1));
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.Change));
            });

            await WriteJob(card, StationEngineer, MedicalDoctor);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority!.Roster.Select(row => row.Token), Does.Not.Contain(token));
                Assert.That(_clientMerits.ViewToken, Is.Null, "The old head's client still holds the record.");
                Assert.That(_clientMerits.Viewed, Is.Null);

                // Back on the list, which no longer has them; the form went with the profile.
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.List));
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
                Assert.That(control.Overlay.Visible, Is.False);
                Assert.That(control.Rows.Where(row => !row.Own), Is.Empty);
                Assert.That(control.RosterEmptyLabel.Visible, Is.True);
                Assert.That(control.ProfileScreen.Visible, Is.False);
                Assert.That(control.Header.NameLabel.Text, Is.Empty);
                Assert.That(control.Header.Rows, Is.Empty);
                Assert.That(control.ViewHistoryContainer.ChildCount, Is.Zero);
                Assert.That(control.ApplyButton.Disabled, Is.True);

                // Their profile cannot be opened from here any more.
                control.OpenChange(Engineering);
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.None));
            });

            // Asking for it anyway is refused by the server.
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
    [Description("As shipped: a head with a crew member's profile open is demoted at the ID card console. The crew records leave the ledger at once, the server refuses what the client still asks for, and writing the card back brings them back.")]
    public async Task DemotedHeadLosesCrewRecords()
    {
        await OpenIssuing();
        var chief = await OfficerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        await Seed(engineer.User, null, 2, Engineering);
        var token = await Token(engineer.Mind);
        var card = await Card(chief);
        await Refresh();

        var results = new List<(bool Success, string Message)>();
        void OnResult(bool success, string message) => results.Add((success, message));

        var control = await AddLedger();
        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority, Is.Not.Null);
                Assert.That(control.Body.Visible, Is.True);

                _clientMerits.ChangeResult += OnResult;
                control.OpenProfile(token);
            });
            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");

            // Nobody asks for anything: the server tells the client by itself.
            await WriteJob(card, ChiefEngineer, MedicalDoctor);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority, Is.Null, "The demoted head's client still holds the crew records state.");
                Assert.That(_clientMerits.ViewToken, Is.Null, "The demoted head's client still holds the record.");
                Assert.That(_clientMerits.Viewed, Is.Null);
                Assert.That(_clientMerits.RosterEntry(token), Is.Null);

                // The ledger answers nobody now: one line, no list and no profile.
                Assert.That(control.Body.Visible, Is.False, "The crew records are still offered.");
                Assert.That(control.LockedLabel.Visible, Is.True);
                Assert.That(control.Current, Is.EqualTo(StandingLedgerControl.Screen.List));
                Assert.That(control.Rows, Is.Empty);
                Assert.That(control.Headings, Is.Empty);
                Assert.That(control.ViewHistoryContainer.ChildCount, Is.Zero);
                Assert.That(control.Header.NameLabel.Text, Is.Empty);

                // Their own record is still theirs to read, under the job they were moved to.
                Assert.That(_clientMerits.State.Department, Is.EqualTo(Medical));
                Assert.That(_clientMerits.State.Job, Is.EqualTo(MedicalDoctor));
                Assert.That(_clientMerits.State.MovedFrom, Is.EqualTo(ChiefEngineer));
            });

            // A client that asks anyway is refused by the server: opening a record, changing points.
            await Task.Delay(MeritSystem.ViewInterval + TimeSpan.FromMilliseconds(150));
            await Client.WaitPost(() => _clientMerits.ViewRecord(token));
            await WaitForClient(() => _clientMerits.ViewStatus != null, "The request for the record was never answered.");
            Assert.That(_clientMerits.ViewStatus, Is.EqualTo(MeritViewStatus.Refused));
            Assert.That(_clientMerits.Viewed, Is.Null);
            await Client.WaitPost(() => _clientMerits.ClearView());

            await Client.WaitPost(() => _clientMerits.Change(token, Engineering, 1, Reason));
            await WaitForClient(() => results.Count == 1, "The request to change points was never answered.");
            Assert.That(results[0], Is.EqualTo((false, _cLoc.GetString("merits-issue-fail-authority"))));
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1), "A demoted head changed someone's points.");

            // Written back to the job they joined as.
            await WriteJob(card, MedicalDoctor, ChiefEngineer);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Authority, Is.Not.Null, "The crew records state did not come back.");
                Assert.That(_clientMerits.State.Authority!.Department, Is.EqualTo(Engineering));
                Assert.That(_clientMerits.RosterEntry(token), Is.Not.Null);
                Assert.That(control.Body.Visible, Is.True);
                Assert.That(control.LockedLabel.Visible, Is.False);
                Assert.That(Row(control, token).PointsLabel.Text, Is.EqualTo("2"));

                control.OpenProfile(token);
            });
            await WaitForClient(() => _clientMerits.Viewed != null, "The record did not open after the card was written back.");

            await Client.WaitPost(() => _clientMerits.Change(token, Engineering, 1, Reason));
            await WaitForClient(() => results.Count == 2, "The request to change points was never answered.");
            Assert.That(results[1].Success, Is.True, results[1].Message);
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(2));
        }
        finally
        {
            await Client.WaitPost(() => _clientMerits.ChangeResult -= OnResult);
            await RemoveControl(control);
        }
    }

    [Test]
    [Description("The station AI has no PDA: its action button opens the service record window, which has the crew ledger on a second tab, with the profile of a crew member and the job form.")]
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
            StandingLedgerControl control = null;
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.WindowOpen, Is.True, "The action did not open the service record.");
                Assert.That(_clientMerits.FieldWindowOpen, Is.False);

                var window = _ui.WindowRoot.Children.OfType<MeritRecordWindow>().Single();
                control = window.Ledger;

                Assert.That(_clientMerits.State!.Authority, Is.Not.Null);
                Assert.That(_clientMerits.State.Authority!.Rank, Is.EqualTo(MeritRankKind.Top));
                Assert.That(_clientMerits.State.Authority.OverturnsLeft, Is.EqualTo(3));
                Assert.That(_clientMerits.State.Authority.NeedsPda, Is.False, "The station AI is not bound to a PDA.");
                Assert.That(_clientMerits.Ledger, Is.Null);

                // The second tab, and no line about a PDA.
                Assert.That(window.Record, Is.Not.Null);
                Assert.That(TabContainer.GetTabVisible(control), Is.True);
                Assert.That(window.Tabs!.TabsVisible, Is.True);
                Assert.That(window.Record!.LedgerHintLabel.Visible, Is.False);
                Assert.That(control.Body.Visible, Is.True);
                Assert.That(control.LockedLabel.Visible, Is.False);
                Assert.That(control.Headings, Has.Count.EqualTo(8));
                Assert.That(control.OverturnsLabel.Visible, Is.True);

                window.Tabs.CurrentTab = control.GetPositionInParent();
                Assert.That(Row(control, token, Engineering).PointsLabel.Text, Is.EqualTo("2"));

                control.OpenProfile(token);
                Assert.That(control.JobButton.Visible, Is.True);
                control.OpenJob();
                Assert.That(control.Open, Is.EqualTo(StandingLedgerControl.Dialog.Job));
                Assert.That(control.MoveBox.Visible, Is.True);
                control.CloseDialog();
            });

            await WaitForClient(() => _clientMerits.Viewed != null, "The record never arrived.");

            await Client.WaitAssertion(() =>
            {
                // The whole record: every department, both rows, and no "showing only" line.
                Assert.That(_clientMerits.Viewed!.Full, Is.True);
                Assert.That(_clientMerits.Viewed.Standing.GetValueOrDefault(Engineering), Is.EqualTo(2));
                Assert.That(_clientMerits.Viewed.Standing.GetValueOrDefault(Medical), Is.EqualTo(1));
                Assert.That(control!.ViewTiles.Visible, Is.True);
                Assert.That(control.ViewTiles.ChildCount, Is.EqualTo(_clientMerits.Viewed.Standing.Count));
                Assert.That(control.ViewTiles.Children.OfType<StandingTile>().Single(tile => tile.Department == Medical).PointsLabel.Text,
                    Is.EqualTo("1"));
                Assert.That(control.ViewHistoryContainer.ChildCount, Is.EqualTo(2));
                Assert.That(control.ViewPartialLabel.Visible, Is.False);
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
