// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Paper;
using Robust.Server.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

// The audit terminal: who it answers to, what it shows and what it prints.
public sealed partial class MeritAuditRuleSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly EntProtoId Paper = "Paper";

    private readonly List<(TimeSpan At, EntityUid Terminal, string Name, string Text)> _printing = new();

    private void InitializeTerminal()
    {
        Subs.BuiEvents<MeritAuditTerminalComponent>(MeritAuditTerminalUiKey.Key,
            subs =>
            {
                subs.Event<MeritAuditRefreshMessage>(OnRefresh);
                subs.Event<MeritAuditStartMessage>(OnStart);
                subs.Event<MeritAuditReportMessage>(OnReport);
            });
    }

    /// <summary>
    /// Whether a body is that of an auditor who arrived in the role, played by the account that took it,
    /// while the rule runs.
    /// </summary>
    private bool IsAuditor(EntityUid user, out Entity<MeritAuditRuleComponent> rule, out NetUserId account)
    {
        rule = default;
        account = default;

        if (!TryComp<MeritInspectorComponent>(user, out var inspector)
            || !inspector.Arrived
            || !TryComp<MeritAuditRuleComponent>(inspector.Rule, out var comp)
            || !IsRunning(inspector.Rule)
            || !_player.TryGetSessionByEntity(user, out var session)
            || session.UserId != comp.InspectorAccount)
            return false;

        rule = (inspector.Rule, comp);
        account = session.UserId;
        return true;
    }

    private void OnRefresh(Entity<MeritAuditTerminalComponent> terminal, ref MeritAuditRefreshMessage args)
    {
        SendStatus(terminal, args.Actor, string.Empty);
    }

    private void OnStart(Entity<MeritAuditTerminalComponent> terminal, ref MeritAuditStartMessage args)
    {
        var answer = IsAuditor(args.Actor, out var rule, out var account)
            ? OrderAudit(rule, terminal, account)
            : string.Empty;

        SendStatus(terminal, args.Actor, answer);
    }

    private void OnReport(Entity<MeritAuditTerminalComponent> terminal, ref MeritAuditReportMessage args)
    {
        var answer = IsAuditor(args.Actor, out _, out var account)
            ? FileReport(terminal, account, args.Outcome, args.Text)
            : string.Empty;

        SendStatus(terminal, args.Actor, answer);
    }

    /// <summary>
    /// What one player looking at the terminal is told. Everyone but the auditor learns only that they are
    /// not authorised.
    /// </summary>
    public MeritAuditStatusMessage StatusFor(EntityUid user, string answer = "")
    {
        if (!IsAuditor(user, out _, out var account))
            return new MeritAuditStatusMessage(false);

        var open = OpenOrder(account);
        var pending = _orders
            .Where(order => order.Outcome != null && !order.Settled)
            .Select(order => new MeritAuditPending(order.Department.Id, order.VerdictAt))
            .ToList();

        return new MeritAuditStatusMessage(true,
            open?.Department.Id,
            open?.ReportFrom ?? default,
            AuditsLeft(),
            pending,
            answer);
    }

    /// <summary>
    /// The last answer any terminal was given, for tests.
    /// </summary>
    public MeritAuditStatusMessage? LastStatusForTest { get; private set; }

    private void SendStatus(EntityUid terminal, EntityUid actor, string answer)
    {
        var status = StatusFor(actor, answer);
        LastStatusForTest = status;
        _ui.ServerSendUiMessage(terminal, MeritAuditTerminalUiKey.Key, status, actor);
    }

    private void RefreshTerminals()
    {
        var query = EntityQueryEnumerator<MeritAuditTerminalComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            foreach (var actor in _ui.GetActors(uid, MeritAuditTerminalUiKey.Key).ToList())
            {
                SendStatus(uid, actor, string.Empty);
            }
        }
    }

    /// <summary>
    /// Prints a document after the terminal's delay. A terminal that is gone prints nothing.
    /// </summary>
    private void QueuePrint(EntityUid terminal, string name, string text)
    {
        if (TryComp<MeritAuditTerminalComponent>(terminal, out var comp))
            _printing.Add((Timing.CurTime + comp.PrintDelay, terminal, name, text));
    }

    private void PrintDue()
    {
        for (var i = _printing.Count - 1; i >= 0; i--)
        {
            var (at, terminal, name, text) = _printing[i];
            if (Timing.CurTime < at)
                continue;

            _printing.RemoveAt(i);
            if (!TerminatingOrDeleted(terminal))
                Print(terminal, name, text);
        }
    }

    private void Print(EntityUid terminal, string name, string text)
    {
        var paper = Spawn(Paper, _transform.GetMapCoordinates(terminal));
        _paper.SetContent(paper, text);
        _meta.SetEntityName(paper, name);

        // Into the holder's hand when someone holds the terminal.
        var holder = Transform(terminal).ParentUid;
        _hands.TryPickupAnyHand(holder, paper, checkActionBlocker: false);
    }
}
