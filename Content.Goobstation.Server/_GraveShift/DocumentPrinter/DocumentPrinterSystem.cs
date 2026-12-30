// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Goobstation.Shared._GraveShift.DocumentPrinter;
using Content.Server.Stack;
using Content.Shared.AlertLevel;
using Content.Shared.Clock;
using Content.Shared.Construction;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Content.Shared.Station.Systems;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.DocumentPrinter;

/// <summary>
/// Final values of the automatic fields of a printed form, already safe to place in paper markup.
/// </summary>
public readonly record struct PrintedFormContext(
    string Station,
    string Date,
    string Time,
    string Shift,
    string Alert,
    string Name,
    string Job);

/// <summary>
/// Finishes print jobs: composes the form text, spawns the sheet, and hands paper back on deconstruction.
/// </summary>
public sealed partial class DocumentPrinterSystem : SharedDocumentPrinterSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private AlertLevelSystem _alertLevel = default!;

    /// <summary>
    /// The paperwork tag of a blank the reader fills in. Stands in for every automatic value that is missing.
    /// </summary>
    public const string BlankField = "[form]";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DocumentPrinterComponent, MachineDeconstructedEvent>(OnDeconstructed);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ActiveDocumentPrinterComponent, DocumentPrinterComponent>();
        while (query.MoveNext(out var uid, out var active, out var printer))
        {
            if (_timing.CurTime < active.EndTime)
                continue;

            // The sheet was taken when the job started, so it finishes whether or not there is still power.
            SpawnPrintout((uid, printer), active);
            RemComp<ActiveDocumentPrinterComponent>(uid);
            UpdateAppearance((uid, printer));
        }
    }

    private void SpawnPrintout(Entity<DocumentPrinterComponent> ent, ActiveDocumentPrinterComponent active)
    {
        if (string.IsNullOrEmpty(active.Form.Id)
            || !ProtoMan.TryIndex(active.Form, out var form)
            || !ProtoMan.TryIndex(form.Category, out var category))
            return;

        var paper = SpawnAttachedTo(category.Paper, Transform(ent).Coordinates);
        var context = GetFormContext(ent, active.HolderName, active.HolderJob);

        _paper.SetContent(paper, BuildFormText(ent, form, context));
        _meta.SetEntityName(paper,
            Loc.GetString("graveshift-document-printer-printout-name",
                ("title", Loc.GetString(form.Name)),
                ("code", GetFormCode(form))));
    }

    #region Text composition

    /// <summary>
    /// Collects the automatic fields for a form printed on this printer right now.
    /// </summary>
    /// <param name="holderName">Full name from the printing person's ID, or null to leave a blank.</param>
    /// <param name="holderJob">Job title from that ID, or null to leave a blank.</param>
    public PrintedFormContext GetFormContext(Entity<DocumentPrinterComponent> ent, string? holderName, string? holderJob)
    {
        var station = _station.GetOwningStation(ent.Owner);

        var stationName = BlankField;
        var alert = BlankField;
        if (station != null)
        {
            stationName = Sanitize(Name(station.Value));

            if (_alertLevel.TryGetLevel(station.Value, out var level)
                && !string.IsNullOrEmpty(level.Value.Id)
                && ProtoMan.TryIndex(level.Value, out var levelProto))
            {
                alert = Sanitize(levelProto.LocalizedName);
            }
        }

        var date = DateTime.UtcNow
            .AddYears(ent.Comp.YearOffset)
            .ToString(ent.Comp.DateFormat, CultureInfo.InvariantCulture);

        // The station clock: the same sum SharedClockSystem makes for the wall clocks.
        var offset = TimeSpan.Zero;
        var clockQuery = EntityQueryEnumerator<GlobalTimeManagerComponent>();
        if (clockQuery.MoveNext(out _, out var clock))
            offset = clock.TimeOffset;

        var time = (offset + _ticker.RoundDuration()).ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        var shift = _ticker.RoundId.ToString(CultureInfo.InvariantCulture);

        return new PrintedFormContext(stationName, date, time, shift, alert, Sanitize(holderName), Sanitize(holderJob));
    }

    /// <summary>
    /// Letterhead, body and footer of a form with every token filled in.
    /// </summary>
    public string BuildFormText(Entity<DocumentPrinterComponent> ent, PrintedFormPrototype form, PrintedFormContext context)
    {
        var accent = ProtoMan.TryIndex(form.Category, out var category)
            ? category.Ink.ToHexNoAlpha()
            : Color.Black.ToHexNoAlpha();

        // Every token is always passed, and always as a string: a message that uses a variable it was not
        // given logs an error, and Fluent would add thousands separators to numbers.
        var args = new (string, object)[]
        {
            ("station", context.Station),
            ("date", context.Date),
            ("time", context.Time),
            ("shift", context.Shift),
            ("alert", context.Alert),
            ("name", context.Name),
            ("job", context.Job),
            ("code", GetFormCode(form)),
            ("title", Loc.GetString(form.Name)),
            ("accent", accent),
        };

        return string.Join('\n',
            Loc.GetString(ent.Comp.Letterhead, args),
            Loc.GetString(form.Content, args),
            Loc.GetString(ent.Comp.Footer, args));
    }

    /// <summary>
    /// Makes outside text safe for paper markup: no tags, no fake blanks.
    /// Square brackets become round ones and backslashes are dropped; nothing becomes a blank to fill in.
    /// </summary>
    public static string Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return BlankField;

        var cleaned = value
            .Replace('[', '(')
            .Replace(']', ')')
            .Replace("\\", string.Empty)
            .Replace("\r", string.Empty)
            .Replace('\n', ' ')
            .Trim();

        return cleaned.Length == 0 ? BlankField : cleaned;
    }

    #endregion

    private void OnDeconstructed(EntityUid uid, DocumentPrinterComponent component, MachineDeconstructedEvent args)
    {
        // The sheet of a form that was mid-print is handed back with the rest.
        var sheets = component.PaperCount;
        if (HasComp<ActiveDocumentPrinterComponent>(uid))
        {
            sheets++;

            // End the job here, so Update cannot also drop the form if the machine outlives this tick.
            RemComp<ActiveDocumentPrinterComponent>(uid);
        }

        if (sheets <= 0)
            return;

        var coords = Transform(uid).Coordinates;
        var perUnit = Math.Max(component.SheetsPerStackUnit, 1);
        var units = sheets / perUnit;
        var loose = sheets % perUnit;

        if (units > 0)
            _stack.SpawnMultipleAtPosition(component.PaperStack, units, coords);

        for (var i = 0; i < loose; i++)
        {
            SpawnAttachedTo(component.BlankPaper, coords);
        }
    }
}
