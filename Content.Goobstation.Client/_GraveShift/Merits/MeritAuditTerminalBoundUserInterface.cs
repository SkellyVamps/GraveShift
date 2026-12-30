// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Merits;
using Robust.Client.UserInterface;

namespace Content.Goobstation.Client._GraveShift.Merits;

public sealed class MeritAuditTerminalBoundUserInterface(EntityUid owner, Enum uiKey)
    : BoundUserInterface(owner, uiKey)
{
    private MeritAuditTerminalWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<MeritAuditTerminalWindow>();
        _window.StartPressed += () => SendMessage(new MeritAuditStartMessage());
        _window.ReportPressed += (outcome, text) => SendMessage(new MeritAuditReportMessage(outcome, text));
        SendMessage(new MeritAuditRefreshMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is MeritAuditStatusMessage status)
            _window?.Show(status);
    }
}
