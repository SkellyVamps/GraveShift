// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.DocumentPrinter;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Client._GraveShift.DocumentPrinter;

public sealed partial class DocumentPrinterBoundUserInterface : BoundUserInterface
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private DocumentPrinterSystem _printer = default!;

    private DocumentPrinterWindow? _window;

    public DocumentPrinterBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<DocumentPrinterWindow>();
        _window.OnPrintPressed += (form, fill) =>
            SendPredictedMessage(new DocumentPrinterPrintMessage(form, fill));
        _window.OnFillFromIdToggled += Refresh;
        Refresh();
    }

    /// <summary>
    /// Pushes the printer's current state into the window. No BUI state is used: the window reads the
    /// networked components.
    /// </summary>
    public void Refresh()
    {
        if (_window is not { } window || !EntMan.TryGetComponent(Owner, out DocumentPrinterComponent? printer))
            return;

        var ent = new Entity<DocumentPrinterComponent>(Owner, printer);
        var user = PlayerManager.LocalEntity;

        // A component that is being removed still answers HasComponent, so look at its life stage.
        var busy = EntMan.TryGetComponent(Owner, out ActiveDocumentPrinterComponent? active)
                   && active.LifeStage <= ComponentLifeStage.Running;

        var categories = new List<DocumentPrinterCategoryEntry>();
        var forms = new List<DocumentPrinterFormEntry>();

        // Offered forms come sorted by category, so each category's forms are contiguous.
        foreach (var form in _printer.GetOfferedForms(ent))
        {
            if (!_proto.TryIndex(form.Category, out var category))
                continue;

            if (categories.Count == 0 || categories[^1].Id != category.ID)
            {
                categories.Add(new DocumentPrinterCategoryEntry(
                    category.ID,
                    Loc.GetString(category.Code),
                    Loc.GetString(category.Name)));
            }

            var locked = user is not { } printingUser || !_printer.CanUserPrint(form, printingUser);

            forms.Add(new DocumentPrinterFormEntry(
                form.ID,
                category.ID,
                _printer.GetFormCode(form),
                Loc.GetString(form.Name),
                Loc.GetString(form.Description),
                locked));
        }

        string idLine;
        if (user is { } localUser && _printer.TryGetIdInfo(localUser, out var name, out var job))
        {
            idLine = Loc.GetString("graveshift-document-printer-id-found",
                ("name", string.IsNullOrWhiteSpace(name) ? "?" : name),
                ("job", string.IsNullOrWhiteSpace(job) ? "?" : job));
        }
        else
        {
            idLine = Loc.GetString("graveshift-document-printer-id-missing");
        }

        window.UpdateState(printer.PaperCount, printer.PaperCapacity, busy, categories, forms, idLine);
    }
}
