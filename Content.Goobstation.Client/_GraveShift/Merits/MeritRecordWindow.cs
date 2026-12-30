// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The service record as a window of its own, for players without a PDA (the lobby, ghosts, the station AI).
/// A rank that is not bound to a PDA (the station AI) has the crew ledger on a second tab.
/// </summary>
public sealed class MeritRecordWindow : DefaultWindow
{
    private readonly IEntitySystemManager _systems;
    private MeritClientSystem? _merits;

    /// <summary>
    /// The player's own record.
    /// </summary>
    public readonly StandingRecordControl Record;

    public readonly StandingLedgerControl Ledger;

    public readonly TabContainer Tabs;

    public MeritRecordWindow()
    {
        _systems = IoCManager.Resolve<IEntitySystemManager>();
        Resizable = true;
        Title = Loc.GetString("merits-window-title");
        MinSize = new Vector2(440, 360);
        SetSize = new Vector2(540, 600);

        Tabs = new TabContainer { HorizontalExpand = true, VerticalExpand = true };
        Contents.AddChild(Tabs);

        Record = new StandingRecordControl();
        Tabs.AddChild(Record);
        TabContainer.SetTabTitle(Record, Loc.GetString("merits-tab-record"));

        Ledger = new StandingLedgerControl();
        Tabs.AddChild(Ledger);
        TabContainer.SetTabTitle(Ledger, Loc.GetString("merits-tab-issue"));

        UpdateTabs();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        if (!_systems.TryGetEntitySystem(out _merits))
            return;

        _merits.StateUpdated += UpdateTabs;
        UpdateTabs();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        if (_merits != null)
            _merits.StateUpdated -= UpdateTabs;

        _merits = null;
    }

    /// <summary>
    /// The crew ledger tab is there for a rank holder who has no PDA to keep it on, and for nobody else.
    /// </summary>
    private void UpdateTabs()
    {
        _systems.TryGetEntitySystem(out MeritClientSystem? merits);
        var ledger = merits?.State?.Authority is { NeedsPda: false };

        TabContainer.SetTabVisible(Ledger, ledger);
        Tabs.TabsVisible = ledger;

        // Only leave the tab that is being hidden.
        if (!ledger && Tabs.CurrentTab == Ledger.GetPositionInParent())
            Tabs.CurrentTab = Record.GetPositionInParent();
    }
}
