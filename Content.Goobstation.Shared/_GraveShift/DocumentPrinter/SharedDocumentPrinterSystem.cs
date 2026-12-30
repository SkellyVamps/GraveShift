// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using Content.Shared.Access.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Shared._GraveShift.DocumentPrinter;

/// <summary>
/// Paper loading, print requests, access and appearance of the document printer.
/// Finishing a print job is done by the server system only.
/// </summary>
public abstract partial class SharedDocumentPrinterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> PaperTag = "Paper";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DocumentPrinterComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DocumentPrinterComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<DocumentPrinterComponent, InteractUsingEvent>(OnInteractUsing);

        Subs.BuiEvents<DocumentPrinterComponent>(DocumentPrinterUiKey.Key,
            sub =>
            {
                sub.Event<DocumentPrinterPrintMessage>(OnPrintMessage);
            });
    }

    private void OnMapInit(Entity<DocumentPrinterComponent> ent, ref MapInitEvent args)
    {
        UpdateAppearance(ent);
    }

    private void OnExamined(Entity<DocumentPrinterComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("graveshift-document-printer-examine",
            ("count", ent.Comp.PaperCount),
            ("capacity", ent.Comp.PaperCapacity)));
    }

    #region Paper loading

    /// <summary>
    /// How many printable sheets one unit of this item is worth; 0 if the printer does not take it.
    /// </summary>
    /// <param name="notBlank">True when the item is writing paper that has text or stamps on it.</param>
    public int GetSheetsPerUnit(Entity<DocumentPrinterComponent> ent, EntityUid item, out bool notBlank)
    {
        notBlank = false;

        if (TryComp<StackComponent>(item, out var stack))
            return stack.StackTypeId == ent.Comp.PaperStack ? Math.Max(ent.Comp.SheetsPerStackUnit, 0) : 0;

        if (!TryComp<PaperComponent>(item, out var paper) || !_tag.HasTag(item, PaperTag))
            return 0;

        notBlank = !string.IsNullOrWhiteSpace(paper.Content) || paper.StampedBy.Count > 0;
        return notBlank ? 0 : 1;
    }

    private void OnInteractUsing(Entity<DocumentPrinterComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var perUnit = GetSheetsPerUnit(ent, args.Used, out var notBlank);

        if (notBlank)
        {
            _popup.PopupEntity(Loc.GetString("graveshift-document-printer-popup-not-blank"), ent, args.User);
            args.Handled = true;
            return;
        }

        // Not paper: leave the interaction to tools and everything else.
        if (perUnit <= 0)
            return;

        var free = ent.Comp.PaperCapacity - ent.Comp.PaperCount;
        int added;

        if (TryComp<StackComponent>(args.Used, out var stack))
        {
            var units = Math.Min(stack.Count, free / perUnit);
            if (units <= 0)
            {
                _popup.PopupEntity(Loc.GetString("graveshift-document-printer-popup-full"), ent, args.User);
                args.Handled = true;
                return;
            }

            if (!_stack.TryUse((args.Used, stack), units))
                return;

            added = units * perUnit;
        }
        else
        {
            if (free < 1)
            {
                _popup.PopupEntity(Loc.GetString("graveshift-document-printer-popup-full"), ent, args.User);
                args.Handled = true;
                return;
            }

            QueueDel(args.Used);
            added = 1;
        }

        ent.Comp.PaperCount += added;
        Dirty(ent);

        _audio.PlayPredicted(ent.Comp.InsertSound, ent, args.User);
        _popup.PopupEntity(Loc.GetString("graveshift-document-printer-popup-inserted", ("count", added)), ent, args.User);
        UpdateAppearance(ent);
        UpdateUI(ent);
        args.Handled = true;
    }

    #endregion

    #region Printing

    private void OnPrintMessage(Entity<DocumentPrinterComponent> ent, ref DocumentPrinterPrintMessage args)
    {
        TryPrint(ent, args.Form, args.FillFromId, args.Actor);
    }

    /// <summary>
    /// Starts printing a form. Takes one sheet from the tray; the server drops the form when the job ends.
    /// </summary>
    public bool TryPrint(Entity<DocumentPrinterComponent> ent, ProtoId<PrintedFormPrototype> formId, bool fillFromId, EntityUid user)
    {
        // The id comes from a client: it must exist and be offered by this printer.
        if (string.IsNullOrEmpty(formId.Id)
            || !ProtoMan.TryIndex(formId, out var form)
            || !IsFormOffered(ent, form))
            return false;

        if (!_power.IsPowered(ent.Owner))
            return false;

        if (HasComp<ActiveDocumentPrinterComponent>(ent))
            return Deny(ent, user, "graveshift-document-printer-popup-busy");

        if (!CanUserPrint(form, user))
            return Deny(ent, user, "graveshift-document-printer-popup-denied");

        if (ent.Comp.PaperCount < 1)
            return Deny(ent, user, "graveshift-document-printer-popup-no-paper");

        ent.Comp.PaperCount--;
        Dirty(ent);

        var active = EnsureComp<ActiveDocumentPrinterComponent>(ent);
        active.EndTime = _timing.CurTime + ent.Comp.PrintDelay;
        active.Form = formId;
        active.HolderName = null;
        active.HolderJob = null;

        var idNote = string.Empty;
        if (fillFromId)
        {
            if (TryGetIdInfo(user, out var holderName, out var holderJob))
            {
                active.HolderName = holderName;
                active.HolderJob = holderJob;
                idNote = $" with ID data '{active.HolderName}', '{active.HolderJob}'";
            }
            else
            {
                _popup.PopupEntity(Loc.GetString("graveshift-document-printer-popup-no-id"), ent, user);
            }
        }

        Dirty(ent.Owner, active);
        _audio.PlayPredicted(ent.Comp.PrintSound, ent, user);
        UpdateAppearance(ent);
        UpdateUI(ent);
        _adminLog.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(user):player} printed form {formId.Id} on {ToPrettyString(ent.Owner):entity}{idNote}");
        return true;
    }

    private bool Deny(Entity<DocumentPrinterComponent> ent, EntityUid user, LocId message)
    {
        _audio.PlayPredicted(ent.Comp.DenySound, ent, user);
        _popup.PopupEntity(Loc.GetString(message), ent, user);
        return false;
    }

    /// <summary>
    /// The name and job the printer would read from this person's ID: the card or PDA in the active hand
    /// first, then the ID slot. Either value may be null or empty when the card does not carry it.
    /// </summary>
    public bool TryGetIdInfo(EntityUid user, out string? name, out string? job)
    {
        name = null;
        job = null;

        if (!_idCard.TryFindIdCard(user, out var id))
            return false;

        name = id.Value.Comp.FullName;
        job = id.Value.Comp.LocalizedJobTitle;
        return true;
    }

    /// <summary>
    /// Whether the user's access allows printing forms of this form's category.
    /// </summary>
    public bool CanUserPrint(PrintedFormPrototype form, EntityUid user)
    {
        if (!ProtoMan.TryIndex(form.Category, out var category))
            return false;

        var needed = category.Access;
        if (needed.Count == 0)
            return true;

        var held = _accessReader.FindAccessTags(user);
        foreach (var level in needed)
        {
            if (held.Contains(level))
                return true;
        }

        return false;
    }

    #endregion

    #region Catalogue helpers

    /// <summary>
    /// Whether this printer offers the form's category.
    /// </summary>
    public bool IsFormOffered(Entity<DocumentPrinterComponent> ent, PrintedFormPrototype form)
    {
        return ent.Comp.Categories == null || ent.Comp.Categories.Contains(form.Category);
    }

    /// <summary>
    /// Every form this printer offers, sorted by category order and then by number.
    /// </summary>
    public List<PrintedFormPrototype> GetOfferedForms(Entity<DocumentPrinterComponent> ent)
    {
        var forms = new List<(int Order, PrintedFormPrototype Form)>();
        foreach (var form in ProtoMan.EnumeratePrototypes<PrintedFormPrototype>())
        {
            if (!IsFormOffered(ent, form) || !ProtoMan.TryIndex(form.Category, out var category))
                continue;

            forms.Add((category.Order, form));
        }

        return forms
            .OrderBy(x => x.Order)
            .ThenBy(x => x.Form.Category.Id, StringComparer.Ordinal)
            .ThenBy(x => x.Form.Number)
            .ThenBy(x => x.Form.ID, StringComparer.Ordinal)
            .Select(x => x.Form)
            .ToList();
    }

    /// <summary>
    /// The form's number as printed, for example "SEC-02".
    /// </summary>
    public string GetFormCode(PrintedFormPrototype form)
    {
        var prefix = ProtoMan.TryIndex(form.Category, out var category)
            ? Loc.GetString(category.Code)
            : form.Category.Id;

        return $"{prefix}-{form.Number.ToString("00", CultureInfo.InvariantCulture)}";
    }

    #endregion

    /// <summary>
    /// Sets the visual state from the two facts that decide it: a running job and an empty tray.
    /// Called explicitly wherever either changes.
    /// </summary>
    protected void UpdateAppearance(Entity<DocumentPrinterComponent> ent)
    {
        DocumentPrinterVisualState state;
        if (HasComp<ActiveDocumentPrinterComponent>(ent))
            state = DocumentPrinterVisualState.Printing;
        else if (ent.Comp.PaperCount <= 0)
            state = DocumentPrinterVisualState.Empty;
        else
            state = DocumentPrinterVisualState.Idle;

        _appearance.SetData(ent.Owner, DocumentPrinterVisuals.State, state);
    }

    protected virtual void UpdateUI(Entity<DocumentPrinterComponent> ent)
    {
    }
}
