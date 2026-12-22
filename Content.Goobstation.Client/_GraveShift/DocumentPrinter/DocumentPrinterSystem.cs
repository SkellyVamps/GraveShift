// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.DocumentPrinter;

namespace Content.Goobstation.Client._GraveShift.DocumentPrinter;

/// <summary>
/// Keeps the open document printer window in step with the networked components.
/// </summary>
public sealed partial class DocumentPrinterSystem : SharedDocumentPrinterSystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DocumentPrinterComponent, AfterAutoHandleStateEvent>(OnPrinterState);

        // The Print button follows the start and end of a job, which the server decides.
        SubscribeLocalEvent<ActiveDocumentPrinterComponent, ComponentStartup>(OnActiveStartup);
        SubscribeLocalEvent<ActiveDocumentPrinterComponent, ComponentRemove>(OnActiveRemove);
    }

    private void OnPrinterState(Entity<DocumentPrinterComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateUI(ent);
    }

    private void OnActiveStartup(Entity<ActiveDocumentPrinterComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<DocumentPrinterComponent>(ent, out var printer))
            UpdateUI((ent.Owner, printer));
    }

    private void OnActiveRemove(Entity<ActiveDocumentPrinterComponent> ent, ref ComponentRemove args)
    {
        if (TryComp<DocumentPrinterComponent>(ent, out var printer))
            UpdateUI((ent.Owner, printer));
    }

    protected override void UpdateUI(Entity<DocumentPrinterComponent> ent)
    {
        base.UpdateUI(ent);

        if (!_ui.TryGetOpenUi<DocumentPrinterBoundUserInterface>(ent.Owner, DocumentPrinterUiKey.Key, out var bui))
            return;

        bui.Refresh();
    }
}
