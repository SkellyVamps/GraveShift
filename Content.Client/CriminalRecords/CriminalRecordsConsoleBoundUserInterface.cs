// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.CriminalRecords.Systems; // GraveShift
using Content.Shared.Access.Systems;
using Content.Shared.CriminalRecords;
using Content.Shared.CriminalRecords.Components;
using Content.Shared.Station.Systems; // GraveShift
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components; // GraveShift
using Content.Shared.StationRecords.Systems; // GraveShift
using Robust.Client.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Client.CriminalRecords;

public sealed partial class CriminalRecordsConsoleBoundUserInterface : BoundUserInterface
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    // <GraveShift>
    [Dependency] private CriminalRecordsConsoleSystem _console = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private StationSystem _station = default!;
    // </GraveShift>
    private readonly AccessReaderSystem _accessReader;

    private CriminalRecordsConsoleWindow? _window;
    private CrimeHistoryWindow? _historyWindow;

    public CriminalRecordsConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _accessReader = EntMan.System<AccessReaderSystem>();
    }

    protected override void Open()
    {
        base.Open();

        var comp = EntMan.GetComponent<CriminalRecordsConsoleComponent>(Owner);

        _window = new(Owner, comp.MaxStringLength, _playerManager, _proto, _random, _accessReader);
        _window.OnKeySelected += key =>
            SendPredictedMessage(new CriminalRecordSelect(key)); // GraveShift - predicted
        _window.OnFiltersChanged += (type, filterValue) =>
            SendMessage(new SetStationRecordFilter(type, filterValue));
        _window.OnStatusSelected += status =>
            SendMessage(new CriminalRecordChangeStatus(status, null));
        _window.OnDialogConfirmed += (status, reason) =>
            SendMessage(new CriminalRecordChangeStatus(status, reason));
        _window.OnStatusFilterPressed += (statusFilter) =>
            SendMessage(new CriminalRecordSetStatusFilter(statusFilter));
        _window.OnHistoryUpdated += UpdateHistory;
        _window.OnHistoryClosed += () => _historyWindow?.Close();
        _window.OnClose += Close;

        _historyWindow = new(comp.MaxStringLength);
        _historyWindow.OnAddHistory += line => SendMessage(new CriminalRecordAddHistory(line));
        _historyWindow.OnDeleteHistory += index => SendMessage(new CriminalRecordDeleteHistory(index));

        _historyWindow.Close(); // leave closed until user opens it
    }

    /// <summary>
    /// Updates or opens a new history window.
    /// </summary>
    private void UpdateHistory(CriminalRecord record, bool access, bool open)
    {
        _historyWindow!.UpdateHistory(record, access);

        if (open)
            _historyWindow.OpenCentered();
    }

    // <GraveShift> - the selection is predicted, so what is shown is not always what the server sent last
    private CriminalRecordsConsoleState? _shownState;
    private uint? _shownKey;

    /// <summary>
    /// Called after every new state.
    /// </summary>
    public override void Update()
    {
        base.Update();
        _console.QueueRefresh(Owner);
    }

    /// <summary>
    /// Shows what the server sent last, with the person who is selected now.
    /// </summary>
    public void Refresh()
    {
        if (State is not CriminalRecordsConsoleState state
            || !EntMan.TryGetComponent(Owner, out CriminalRecordsConsoleComponent? comp))
            return;

        if (state == _shownState && comp.ActiveKey == _shownKey)
            return;

        _shownState = state;
        _shownKey = comp.ActiveKey;
        _window?.UpdateState(WithSelection(state, comp.ActiveKey));
    }

    /// <summary>
    /// Until the server has answered, the records of a newly selected person come from what the client knows itself.
    /// </summary>
    private CriminalRecordsConsoleState WithSelection(CriminalRecordsConsoleState state, uint? selected)
    {
        // Without a listing the console has no station with records.
        if (state.SelectedKey == selected || state.RecordListing == null)
            return state;

        var shown = new CriminalRecordsConsoleState(state.RecordListing, state.Filter)
        {
            FilterStatus = state.FilterStatus,
            SelectedKey = selected,
        };

        if (selected is not { } id)
            return shown;

        if (_station.GetOwningStation(Owner) is not { } station
            || !EntMan.TryGetComponent(station, out StationRecordsComponent? records))
            return state;

        var key = new StationRecordKey(id, station);
        if (!_records.TryGetRecord(key, out shown.StationRecord, records)
            || !_records.TryGetRecord(key, out shown.CriminalRecord, records))
            return state;

        return shown;
    }
    // </GraveShift>

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        _window?.Close();
        _historyWindow?.Close();
    }
}
