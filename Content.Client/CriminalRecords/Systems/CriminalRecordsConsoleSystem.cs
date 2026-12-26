// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.CriminalRecords;
using Content.Shared.CriminalRecords.Components;
using Content.Shared.CriminalRecords.Systems;

namespace Content.Client.CriminalRecords.Systems;

public sealed partial class CriminalRecordsConsoleSystem : SharedCriminalRecordsConsoleSystem
{
    // <GraveShift>
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private readonly HashSet<EntityUid> _refresh = new();

    /// <summary>
    /// Shows the console anew in the next frame. Not at once, because clicking another person deselects the first one
    /// before it selects the new one, and because the selection and the rest of the console arrive one after the other.
    /// </summary>
    public void QueueRefresh(EntityUid console)
    {
        _refresh.Add(console);
    }

    protected override void UpdateUserInterface(Entity<CriminalRecordsConsoleComponent> ent)
    {
        QueueRefresh(ent);
    }

    [SubscribeLocalEvent]
    private void OnAfterHandleState(Entity<CriminalRecordsConsoleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        QueueRefresh(ent);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_refresh.Count == 0)
            return;

        // The window can ask for another refresh while it updates.
        var consoles = new List<EntityUid>(_refresh);
        _refresh.Clear();

        foreach (var uid in consoles)
        {
            if (_ui.TryGetOpenUi<CriminalRecordsConsoleBoundUserInterface>(uid, CriminalRecordsConsoleKey.Key, out var bui))
                bui.Refresh();
        }
    }
    // </GraveShift>
}
