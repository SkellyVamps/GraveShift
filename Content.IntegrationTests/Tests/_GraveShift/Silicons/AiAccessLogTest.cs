// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Shared._GraveShift.AccessLogs;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Power.Components;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Fax.Components;
using Content.Shared.Remotes.Components;
using Content.Shared.Remotes.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using ClientLogSystem = Content.Goobstation.Client._GraveShift.AccessLogs.AiAccessLogSystem;
using ServerLogSystem = Content.Goobstation.Server._GraveShift.AccessLogs.AiAccessLogSystem;

namespace Content.IntegrationTests.Tests._GraveShift.Silicons;

/// <summary>
/// The station AI reads who used a door that checks IDs, and nobody else gets that option.
/// </summary>
[TestOf(typeof(ServerLogSystem))]
public sealed class AiAccessLogTest : GameTest
{
    private const string LockedDoor = "AirlockCommandLocked";
    private const string PublicDoor = "Airlock";

    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = true };

    [SidedDependency(Side.Server)] private readonly AccessReaderSystem _access = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly SharedStationAiSystem _stationAi = null!;
    [SidedDependency(Side.Server)] private readonly SharedVerbSystem _verbs = null!;
    [SidedDependency(Side.Server)] private readonly SharedDoorRemoteSystem _remote = null!;
    [SidedDependency(Side.Client)] private readonly ClientLogSystem _clientLog = null!;

    private EntityUid _brain;
    private EntityUid _human;
    private EntityUid _locked;
    private EntityUid _open;

    private async Task SetUpDoors()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var core = SSpawnAtPosition("PlayerStationAiEmpty", map.GridCoords);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(core).NeedsPower = false;
            _brain = SSpawnAtPosition("StationAiBrain", map.GridCoords);
            _human = SSpawnAtPosition("MobHuman", map.GridCoords);
            _locked = SSpawnAtPosition(LockedDoor, map.GridCoords);
            _open = SSpawnAtPosition(PublicDoor, map.GridCoords);
            foreach (var door in new[] { _locked, _open })
            {
                SEntMan.GetComponent<ApcPowerReceiverComponent>(door).NeedsPower = false;
                var reader = (door, SEntMan.GetComponent<AccessReaderComponent>(door));
                _access.LogAccess(reader, "First Person", TimeSpan.FromSeconds(60));
                _access.LogAccess(reader, "Second Person", TimeSpan.FromSeconds(3661));
            }

            Assert.That(_containers.Insert(_brain, _containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _brain);
        });
        await Pair.RunTicksSync(15);
    }

    [Test]
    public async Task TheAiReadsTheLogOfADoorThatAnswers()
    {
        await SetUpDoors();

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindVerb(_locked, _human), Is.Null, "Only the AI has it.");
            Assert.That(FindVerb(_open, _brain), Is.Null, "A door for everyone stays anonymous.");
            Read(_locked, _brain);
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientLog.Window, Is.Not.Null);
            var texts = _clientLog.Window!.Entries.Children
                .Select(entry => string.Join(" | ", entry.Children.First().Children.OfType<Label>().Select(label => label.Text)));
            Assert.That(texts, Is.EqualTo(new[] { "1 | 01:01:01 | Second Person", "2 | 00:01:00 | First Person" }));
            _clientLog.Window.Close();
        });

        // The verb was already in the menu when the power went.
        await Server.WaitAssertion(() =>
        {
            var verb = FindVerb(_locked, _brain);
            Assert.That(verb, Is.Not.Null);
            SetPowered(_locked, false);
            verb!.Act!.Invoke();
        });
        await AssertNoWindow("without power");

        await Server.WaitAssertion(() =>
        {
            SetPowered(_locked, true);
            var verb = FindVerb(_locked, _brain);
            Assert.That(verb, Is.Not.Null);
            var whitelist = SEntMan.GetComponent<StationAiWhitelistComponent>(_locked);
            _stationAi.SetWhitelistEnabled((_locked, whitelist), false);
            verb!.Act!.Invoke();
        });
        await AssertNoWindow("with the AI wire cut");
        await Server.WaitAssertion(() => Assert.That(FindVerb(_locked, _brain), Is.Null));
    }

    [Test]
    [Description("The door's own menu and the door control button lead to the same log.")]
    public async Task BothDoorMenusReadTheLog()
    {
        await SetUpDoors();
        await Client.WaitAssertion(() =>
        {
            Assert.That(MenuOffersLog(_locked), Is.True);
            Assert.That(MenuOffersLog(_open), Is.False);
        });

        await Server.WaitPost(() =>
            SEntMan.EventBus.RaiseLocalEvent(_locked, new StationAiReadAccessLogEvent { User = _brain }));
        await AssertWindowAndClose("from the door's menu");

        await Server.WaitAssertion(() =>
        {
            var remote = SEntMan.GetComponent<DoorRemoteComponent>(_brain);
            Assert.That(remote.Options.Select(option => option.Mode), Is.Unique.And.Contains(OperatingMode.ReadAccessLog)
                .And.Contains(OperatingMode.OpenClose).And.Contains(OperatingMode.ToggleOvercharge));
            remote.Mode = OperatingMode.ReadAccessLog;
            Assert.That(_remote.TryUseRemote((_brain, remote), _brain, _locked), Is.True);
            Assert.That(SEntMan.GetComponent<AccessReaderComponent>(_locked).AccessLog, Has.Count.EqualTo(2), "Reading must not leave an entry.");
            Assert.That(SEntMan.GetComponent<DoorComponent>(_locked).State, Is.EqualTo(DoorState.Closed));
        });
        await AssertWindowAndClose("with the door control");

        await Server.WaitAssertion(() =>
            Assert.That(_remote.TryUseRemote(_brain, _brain, _open), Is.True));
        await AssertNoWindow("a door for everyone");

        // A changed client can put any remote in any mode.
        await Server.WaitAssertion(() =>
        {
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, _human);
            Assert.That(_remote.TryUseRemote(_brain, _human, _locked), Is.True);
        });
        await AssertNoWindow("somebody who is not the AI");
    }

    [Test]
    [Description("The AI sends the log it read to a fax machine that works, and to no other.")]
    public async Task TheAiFaxesTheLog()
    {
        await SetUpDoors();
        EntityUid working = default, dead = default, hidden = default;
        await Server.WaitPost(() =>
        {
            working = AddFax("Security", true);
            dead = AddFax("Medical", false);
            hidden = AddFax("Hideout", true);
            SEntMan.GetComponent<FaxMachineComponent>(hidden).ResponsePings = false;
        });
        await Pair.RunTicksSync(5);

        await SendFax(working);
        await AssertPages(working, 0, "before reading a log");

        await Server.WaitAssertion(() =>
        {
            Read(_locked, _brain);
            _access.LogAccess((_locked, SEntMan.GetComponent<AccessReaderComponent>(_locked)), "Third Person");
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var button = _clientLog.Window!.FaxButton;
            Assert.That(button.ItemCount, Is.EqualTo(1), "Only the one that works and shows itself.");
            Assert.That(button.SelectedMetadata, Is.EqualTo(SEntMan.GetNetEntity(working)));
            Assert.That(_clientLog.Window.SendButton.Disabled, Is.False);
        });

        // Asked for directly, past the list.
        await SendFax(dead);
        await AssertPages(dead, 0, "without power");
        await SendFax(hidden);
        await AssertPages(hidden, 0, "one that does not show itself");

        await SendFax(working);
        await AssertPages(working, 1, "sent");
        await Server.WaitAssertion(() =>
        {
            var page = SEntMan.GetComponent<FaxMachineComponent>(working).PrintingQueue.Peek();
            Assert.That(page.Content, Does.Contain("00:01:00  First Person").And.Contain("01:01:01  Second Person"));
            Assert.That(page.Content, Does.Not.Contain("Third Person"), "The log as the AI read it.");
        });

        await SendFax(working);
        await AssertPages(working, 1, "twice at once");
    }

    private EntityUid AddFax(string name, bool powered)
    {
        var uid = SSpawnAtPosition("FaxMachineBase", new EntityCoordinates(SEntMan.GetComponent<TransformComponent>(_locked).GridUid!.Value, 0.5f, 0.5f));
        // Printing would empty the queue that the test looks at.
        var fax = SEntMan.GetComponent<FaxMachineComponent>(uid);
        fax.FaxName = name;
        fax.PrintingTime = 1000;
        SetPowered(uid, powered);
        return uid;
    }

    private async Task SendFax(EntityUid machine)
    {
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new AiFaxAccessLogEvent(SEntMan.GetNetEntity(machine))));
        await Pair.RunTicksSync(5);
    }

    private async Task AssertPages(EntityUid machine, int count, string when)
    {
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<FaxMachineComponent>(machine).PrintingQueue, Has.Count.EqualTo(count), when));
    }

    private bool MenuOffersLog(EntityUid door)
    {
        var ev = new GetStationAiRadialEvent();
        CEntMan.EventBus.RaiseLocalEvent(Pair.ToClientUid(door), ref ev);
        return ev.Actions.Any(action => action.Event is StationAiReadAccessLogEvent);
    }

    private async Task AssertWindowAndClose(string when)
    {
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientLog.Window, Is.Not.Null, when);
            Assert.That(_clientLog.Window!.Entries.ChildCount, Is.EqualTo(2), when);
            _clientLog.Window.Close();
        });
    }

    private void SetPowered(EntityUid device, bool powered)
    {
        var receiver = SEntMan.GetComponent<ApcPowerReceiverComponent>(device);
        receiver.NeedsPower = !powered;
        receiver.Powered = powered;
    }

    private async Task AssertNoWindow(string when)
    {
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(_clientLog.Window, Is.Null, when));
    }

    private void Read(EntityUid device, EntityUid user)
    {
        var verb = FindVerb(device, user);
        Assert.That(verb, Is.Not.Null);
        verb!.Act!.Invoke();
    }

    private Verb? FindVerb(EntityUid device, EntityUid user)
    {
        return _verbs.GetLocalVerbs(device, user, typeof(Verb))
            .FirstOrDefault(verb => verb.Text == "Read access log");
    }
}
