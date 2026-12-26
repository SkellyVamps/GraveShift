// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Power.Components;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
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
    [SidedDependency(Side.Client)] private readonly ClientLogSystem _clientLog = null!;

    [Test]
    public async Task TheAiReadsTheLogOfADoorThatAnswers()
    {
        var map = await Pair.CreateTestMap();
        EntityUid brain = default, human = default, locked = default, open = default;
        await Server.WaitAssertion(() =>
        {
            var core = SSpawnAtPosition("PlayerStationAiEmpty", map.GridCoords);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(core).NeedsPower = false;
            brain = SSpawnAtPosition("StationAiBrain", map.GridCoords);
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            locked = SSpawnAtPosition(LockedDoor, map.GridCoords);
            open = SSpawnAtPosition(PublicDoor, map.GridCoords);
            foreach (var door in new[] { locked, open })
            {
                SEntMan.GetComponent<ApcPowerReceiverComponent>(door).NeedsPower = false;
                var reader = (door, SEntMan.GetComponent<AccessReaderComponent>(door));
                _access.LogAccess(reader, "First Person", TimeSpan.FromSeconds(60));
                _access.LogAccess(reader, "Second Person", TimeSpan.FromSeconds(3661));
            }

            Assert.That(_containers.Insert(brain, _containers.GetContainer(core, StationAiCoreComponent.Container)), Is.True);
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, brain);
        });
        await Pair.RunTicksSync(15);

        await Server.WaitAssertion(() =>
        {
            Assert.That(FindVerb(locked, human), Is.Null, "Only the AI has it.");
            Assert.That(FindVerb(open, brain), Is.Null, "A door for everyone stays anonymous.");
            Read(locked, brain);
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
            var verb = FindVerb(locked, brain);
            Assert.That(verb, Is.Not.Null);
            SetPowered(locked, false);
            verb!.Act!.Invoke();
        });
        await AssertNoWindow("without power");

        await Server.WaitAssertion(() =>
        {
            SetPowered(locked, true);
            var verb = FindVerb(locked, brain);
            Assert.That(verb, Is.Not.Null);
            var whitelist = SEntMan.GetComponent<StationAiWhitelistComponent>(locked);
            _stationAi.SetWhitelistEnabled((locked, whitelist), false);
            verb!.Act!.Invoke();
        });
        await AssertNoWindow("with the AI wire cut");
        await Server.WaitAssertion(() => Assert.That(FindVerb(locked, brain), Is.Null));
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
