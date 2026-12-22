// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Players.PlayTimeTracking;
using Content.Goobstation.Client._GraveShift.Merits;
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
    [Description("An authority's state carries the crew they may record entries for, and their budget.")]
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
            Assert.That(authority.MeritsLeft, Is.EqualTo(3));
            Assert.That(authority.DemeritsLeft, Is.EqualTo(2));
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
            _clientMerits.Issue(authority.Roster[0].Token, false, Teamwork, "kept the lights on");
        });
        await RunTicksSync(10);
        await Client.WaitPost(() => _clientMerits.IssueResult -= OnResult);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(answered, Is.True);
            Assert.That(success, Is.True);
            Assert.That(await Rows(engineer.User), Has.Count.EqualTo(1));
            Assert.That(_clientMerits.State!.Authority!.MeritsLeft, Is.EqualTo(2));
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
    [Description("The issue form says why its button is greyed out until a crew member is picked.")]
    public async Task IssueFormAsksForACrewMember()
    {
        await OpenIssuing();
        await PlayerAs(ChiefEngineer);
        await MakeCrew(StationEngineer);
        await Refresh();

        await Client.WaitAssertion(() =>
        {
            var hint = _cLoc.GetString("merits-issue-pick");
            var control = new MeritRecordControl();
            _ui.WindowRoot.AddChild(control);

            try
            {
                var result = control.FindControl<Label>("ResultLabel");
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
            }
            finally
            {
                _ui.WindowRoot.RemoveChild(control);
            }
        });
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
}
