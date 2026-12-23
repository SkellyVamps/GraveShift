// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The service record as a window of its own, for players without a PDA (the lobby, ghosts, the station AI).
/// A rank that is not bound to a PDA (the station AI) has the crew ledger on a second tab. The right-click
/// option on a person opens the same window small, with the crew ledger on that person's profile alone.
/// </summary>
public sealed class MeritRecordWindow : DefaultWindow
{
    private readonly IEntitySystemManager _systems;
    private MeritClientSystem? _merits;

    /// <summary>
    /// The player's own record. Null in the small window of the right-click option.
    /// </summary>
    public readonly StandingRecordControl? Record;

    public readonly StandingLedgerControl Ledger;

    /// <summary>
    /// The two tabs. Null in the small window of the right-click option.
    /// </summary>
    public readonly TabContainer? Tabs;

    /// <summary>
    /// The roster token the small window is about, null for the service record window.
    /// </summary>
    public readonly int? Field;

    public MeritRecordWindow() : this(null)
    {
    }

    /// <param name="field">The roster token of the person the right-click option was used on.</param>
    public MeritRecordWindow(int? field)
    {
        _systems = IoCManager.Resolve<IEntitySystemManager>();
        Field = field;
        Resizable = true;

        if (field != null)
        {
            Title = Loc.GetString("merits-ledger-program-name");
            MinSize = new Vector2(380, 320);
            SetSize = new Vector2(440, 460);

            Ledger = new StandingLedgerControl(null, field);
            Contents.AddChild(Ledger);
            return;
        }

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
        if (Tabs == null || Record == null)
            return;

        _systems.TryGetEntitySystem(out MeritClientSystem? merits);
        var ledger = merits?.State?.Authority is { NeedsPda: false };

        TabContainer.SetTabVisible(Ledger, ledger);
        Tabs.TabsVisible = ledger;

        // Only leave the tab that is being hidden.
        if (!ledger && Tabs.CurrentTab == Ledger.GetPositionInParent())
            Tabs.CurrentTab = Record.GetPositionInParent();
    }
}
