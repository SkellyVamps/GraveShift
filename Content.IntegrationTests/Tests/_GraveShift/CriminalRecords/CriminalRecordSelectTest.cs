// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Client.CriminalRecords;
using Content.Client.CriminalRecords.Systems;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Shared.CriminalRecords;
using Content.Shared.CriminalRecords.Components;
using Content.Shared.Preferences;
using Content.Shared.Station.Components;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.CriminalRecords;

/// <summary>
/// Selecting a person at the criminal records console.
/// </summary>
[TestOf(typeof(CriminalRecordsConsoleComponent))]
public sealed class CriminalRecordSelectTest : InteractionTest
{
    private const string Console = "GraveShiftTestCriminalRecordsConsole";
    private const string FirstName = "Ada Firstrecord";
    private const string SecondName = "Bo Secondrecord";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Console}
  components:
  - type: CriminalRecordsConsole
  - type: UserInterface
    interfaces:
      enum.CriminalRecordsConsoleKey.Key:
        type: CriminalRecordsConsoleBoundUserInterface
";

    private EntityUid _station;
    private EntityUid _console;
    private uint _first;
    private uint _second;

    private CriminalRecordsConsoleComponent ServerConsole => SEntMan.GetComponent<CriminalRecordsConsoleComponent>(_console);
    private CriminalRecordsConsoleComponent ClientConsole => CEntMan.GetComponent<CriminalRecordsConsoleComponent>(ToClient(_console));

    public override async Task DoSetup()
    {
        await base.DoSetup();

        await Server.WaitAssertion(() =>
        {
            _station = SEntMan.Spawn(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<StationDataComponent>(_station);
            var records = SEntMan.AddComponent<StationRecordsComponent>(_station);
            SEntMan.System<ServerStationSystem>().AddGridToStation(_station, MapData.Grid.Owner);

            _first = AddPerson((_station, records), FirstName);
            _second = AddPerson((_station, records), SecondName);
        });

        await SpawnTarget(Console);
        _console = STarget!.Value;
        await Server.WaitPost(() => SUiSys.OpenUi(_console, CriminalRecordsConsoleKey.Key, SPlayer));
        await RunTicks(15);
    }

    protected override async Task TearDown()
    {
        await Server.WaitPost(() => SEntMan.DeleteEntity(_station));
        await base.TearDown();
    }

    private uint AddPerson(Entity<StationRecordsComponent> station, string name)
    {
        var records = SEntMan.System<StationRecordsSystem>();
        records.CreateGeneralRecord(station, null, name, 30, "Human", Gender.Epicene, "Passenger", null, null, new HumanoidCharacterProfile());
        var id = records.GetRecordByName(station.AsNullable(), name);
        Assert.That(id, Is.Not.Null);
        Assert.That(records.TryGetRecord<CriminalRecord>(new StationRecordKey(id!.Value, station), out _), Is.True);
        return id.Value;
    }

    /// <summary>
    /// Selects records one after the other, as clicks in the list do, and draws the next frame. Must run on the client.
    /// </summary>
    private void Select(params uint?[] keys)
    {
        var window = GetWindow<CriminalRecordsConsoleWindow>();
        foreach (var key in keys)
        {
            window.OnKeySelected!.Invoke(key);
        }

        Draw();
    }

    /// <summary>
    /// The window follows with the next frame. Must run on the client.
    /// </summary>
    private void Draw()
    {
        CEntMan.System<CriminalRecordsConsoleSystem>().FrameUpdate(0f);
    }

    /// <summary>
    /// The name in the open window, null when nobody is selected.
    /// </summary>
    private string? ShownName()
    {
        Draw();
        var window = GetWindow<CriminalRecordsConsoleWindow>();
        return GetControlFromField<BoxContainer>("PersonContainer", window).Visible
            ? GetControlFromField<Label>("PersonName", window).Text
            : null;
    }

    private CriminalRecordsConsoleState ServerState()
    {
        Assert.That(SUiSys.TryGetUiState<CriminalRecordsConsoleState>(_console, CriminalRecordsConsoleKey.Key, out var state), Is.True);
        return state!;
    }

    [Test]
    public async Task SelectionIsPredicted()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(ShownName(), Is.Null);

            Select(_first);
            Assert.That(ClientConsole.ActiveKey, Is.EqualTo(_first));
            Assert.That(ShownName(), Is.EqualTo(FirstName), "The record was not shown before the server answered.");
        });
        Assert.That(ServerConsole.ActiveKey, Is.Null);

        await RunTicks(15);

        Assert.That(ServerConsole.ActiveKey, Is.EqualTo(_first));
        Assert.That(ServerState().SelectedKey, Is.EqualTo(_first));
        Assert.That(ServerState().StationRecord?.Name, Is.EqualTo(FirstName));
        Assert.That(ServerState().CriminalRecord, Is.Not.Null);
        await Client.WaitAssertion(() =>
        {
            Assert.That(ClientConsole.ActiveKey, Is.EqualTo(_first));
            Assert.That(ShownName(), Is.EqualTo(FirstName));
            Select((uint?) null);
            Assert.That(ShownName(), Is.Null);
        });

        await RunTicks(15);

        Assert.That(ServerConsole.ActiveKey, Is.Null);
        Assert.That(ServerState().SelectedKey, Is.Null);
        await Client.WaitAssertion(() => Assert.That(ShownName(), Is.Null));
    }

    /// <summary>
    /// The list deselects the old person right before it selects the new one. That may not close the crime history.
    /// </summary>
    [Test]
    public async Task HistoryStaysOpenForTheNextPerson()
    {
        await Client.WaitPost(() => Select(_first));
        await RunTicks(15);

        CrimeHistoryWindow history = default!;
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<CriminalRecordsConsoleWindow>();
            window.OnHistoryUpdated!.Invoke(new CriminalRecord(), true, true);
            history = GetWindow<CrimeHistoryWindow>();
            Assert.That(history.IsOpen, Is.True);

            Select(null, _second);
            Assert.That(ShownName(), Is.EqualTo(SecondName));
            Assert.That(history.IsOpen, Is.True);
        });

        await RunTicks(15);

        Assert.That(ServerConsole.ActiveKey, Is.EqualTo(_second));
        await Client.WaitAssertion(() =>
        {
            Assert.That(ShownName(), Is.EqualTo(SecondName));
            Assert.That(history.IsOpen, Is.True);

            Select((uint?) null);
            Assert.That(history.IsOpen, Is.False);
        });
    }

    /// <summary>
    /// Everyone at a console looks at the same person.
    /// </summary>
    [Test]
    public async Task SelectionIsShared()
    {
        await Client.WaitPost(() => Select(_first));
        await RunTicks(15);

        await Server.WaitPost(() =>
        {
            var other = SEntMan.SpawnAtPosition(PlayerPrototype, SEntMan.GetCoordinates(PlayerCoords));
            SUiSys.OpenUi(_console, CriminalRecordsConsoleKey.Key, other);
            SUiSys.RaiseUiMessage(_console, CriminalRecordsConsoleKey.Key, new CriminalRecordSelect(_second) { Actor = other });
        });
        await RunTicks(15);

        await Client.WaitAssertion(() =>
        {
            Assert.That(ClientConsole.ActiveKey, Is.EqualTo(_second));
            Assert.That(ShownName(), Is.EqualTo(SecondName));
        });
    }

    [Test]
    public async Task UnknownRecordShowsNobody()
    {
        await Client.WaitPost(() => Select(uint.MaxValue));
        await RunTicks(15);

        Assert.That(ServerState().SelectedKey, Is.EqualTo(uint.MaxValue));
        Assert.That(ServerState().StationRecord, Is.Null);
        Assert.That(ServerState().CriminalRecord, Is.Null);
    }
}
