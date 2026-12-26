// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.DocumentPrinter;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Access.Systems;
using Content.Shared.Construction;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.DocumentPrinter;

/// <summary>
/// Loading paper into the document printer, printing through its window, and taking it apart.
/// </summary>
public sealed class DocumentPrinterInteractionTest : InteractionTest
{
    private const string FilledPrinter = "DocumentPrinterTestFilled";
    private const string EmptyPrinter = "DocumentPrinterTestEmpty";
    private const string NinePrinter = "DocumentPrinterTestNine";
    private const string LockedPrinter = "DocumentPrinterTestLockedPrinter";
    private const string LockedForm = "DocumentPrinterTestLockedForm";
    private const string RealPrinter = "GraveShiftDocumentPrinter";

    private const string Blank = "[form]";
    private const string SecurityPaper = "GraveShiftPrintedFormSecurity";
    private const string PersonnelPaper = "GraveShiftPrintedFormPersonnel";
    private const string GeneralPaper = "GraveShiftPrintedForm";
    private const string LoosePaper = "Paper";
    private const string PaperStack = "Paper";

    private static readonly ProtoId<PrintedFormPrototype> ArrestRecord = "SecArrestRecord";

    [TestPrototypes]
    private const string TestPrototypes = $@"
- type: entity
  parent: GraveShiftDocumentPrinterFilled
  id: {FilledPrinter}
  components:
  - type: ApcPowerReceiver
    needsPower: false

- type: entity
  parent: GraveShiftDocumentPrinter
  id: {EmptyPrinter}
  components:
  - type: ApcPowerReceiver
    needsPower: false

- type: entity
  parent: {EmptyPrinter}
  id: {NinePrinter}
  components:
  - type: DocumentPrinter
    paperCount: 9

- type: printedFormCategory
  id: DocumentPrinterTestLocked
  name: graveshift-form-category-command
  code: graveshift-form-category-command-code
  ink: ""#000000""
  paper: GraveShiftPrintedForm
  access: [ Command ]

- type: printedForm
  id: {LockedForm}
  category: DocumentPrinterTestLocked
  number: 1
  name: graveshift-form-gen-memorandum-name
  description: graveshift-form-gen-memorandum-desc
  content: graveshift-form-gen-memorandum-content

- type: entity
  parent: {FilledPrinter}
  id: {LockedPrinter}
  components:
  - type: DocumentPrinter
    categories: [ DocumentPrinterTestLocked ]
";

    [SidedDependency(Side.Server)] private SharedIdCardSystem _sIdCard = null!;
    [SidedDependency(Side.Server)] private PaperSystem _sPaper = null!;
    [SidedDependency(Side.Server)] private ILocalizationManager _sLoc = null!;

    /// <summary>
    /// Server entities of one prototype on the test map.
    /// </summary>
    private async Task<List<EntityUid>> FindOnMap(string prototype)
    {
        var found = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.MapID == MapId && meta.EntityPrototype?.ID == prototype && !SEntMan.Deleted(uid))
                    found.Add(uid);
            }
        });
        return found;
    }

    private async Task OpenPrinter(string prototype)
    {
        await SpawnTarget(prototype);
        await Activate();
        await RunTicks(5);
        Assert.That(IsUiOpen(DocumentPrinterUiKey.Key), "The printer window did not open.");
    }

    private async Task Print(string form, bool fillFromId)
    {
        await SendBui(DocumentPrinterUiKey.Key, new DocumentPrinterPrintMessage(form, fillFromId));
    }

    private string PaperText(EntityUid sheet)
    {
        return SEntMan.GetComponent<PaperComponent>(sheet).Content;
    }

    private static int CountBlanks(string text)
    {
        return text.Split(Blank).Length - 1;
    }

    [Test]
    public async Task PrintConsumesPaperAndSpawnsForm()
    {
        await OpenPrinter(FilledPrinter);

        await Print(ArrestRecord, false);
        Assert.Multiple(() =>
        {
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(59));
            Assert.That(HasComp<ActiveDocumentPrinterComponent>(), "No print job is running.");
        });

        await RunSeconds(4);
        Assert.That(HasComp<ActiveDocumentPrinterComponent>(), Is.False, "The print job never ended.");

        var forms = await FindOnMap(SecurityPaper);
        Assert.That(forms, Has.Count.EqualTo(1));

        var content = PaperText(forms[0]);
        var formName = _sLoc.GetString(SProtoMan.Index(ArrestRecord).Name);
        Assert.Multiple(() =>
        {
            Assert.That(content, Is.Not.Empty);
            Assert.That(content, Does.Contain("SEC-02"));
            Assert.That(content, Does.Contain(Blank));
            Assert.That(content, Does.Not.Contain("{"));
            Assert.That(content, Does.Not.Contain("$"));
            Assert.That(FormattedMessage.ValidMarkup(content), "The printed text is not valid markup.");
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(forms[0]).EntityName, Does.Contain(formName));
        });
    }

    [Test]
    public async Task IdToggleFillsNameAndJob()
    {
        await OpenPrinter(FilledPrinter);

        var card = ToServer(await PlaceInHands("CaptainIDCard"));
        await Server.WaitPost(() =>
        {
            _sIdCard.TryChangeFullName(card, "Mara [form] Voss");
            _sIdCard.TryChangeJobTitle(card, "Night Clerk");
        });
        await RunTicks(5);

        await Print("PerHiring", true);
        await RunSeconds(4);
        await Print("PerHiring", false);
        await RunSeconds(4);

        var forms = await FindOnMap(PersonnelPaper);
        Assert.That(forms, Has.Count.EqualTo(2));

        var texts = forms.Select(PaperText).ToList();
        var filled = texts.SingleOrDefault(text => text.Contains("Night Clerk"));
        var plain = texts.SingleOrDefault(text => !text.Contains("Night Clerk"));
        Assert.That(filled, Is.Not.Null, "No copy carries the job from the ID.");
        Assert.That(plain, Is.Not.Null, "No copy was printed without ID data.");

        Assert.Multiple(() =>
        {
            Assert.That(filled, Does.Contain("Mara (form) Voss"));
            Assert.That(filled, Does.Not.Contain("Mara [form]"));
            Assert.That(CountBlanks(filled!), Is.EqualTo(CountBlanks(plain!) - 2));
            Assert.That(FormattedMessage.ValidMarkup(filled!), "The printed text is not valid markup.");
        });
    }

    [Test]
    public async Task IdToggleWithoutIdLeavesBlanks()
    {
        await OpenPrinter(FilledPrinter);

        await Print("GenHandover", true);
        await RunSeconds(4);

        var forms = await FindOnMap(GeneralPaper);
        Assert.That(forms, Has.Count.EqualTo(1));

        var line = PaperText(forms[0]).Split('\n').FirstOrDefault(l => l.StartsWith("Handed over by"));
        Assert.That(line, Is.Not.Null, "The handover note has no \"Handed over by\" line.");
        Assert.That(line, Does.Contain(Blank));
    }

    [Test]
    public async Task EmptyTrayDoesNotPrint()
    {
        await OpenPrinter(EmptyPrinter);

        await Print(ArrestRecord, false);
        Assert.Multiple(() =>
        {
            Assert.That(HasComp<ActiveDocumentPrinterComponent>(), Is.False);
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(0));
        });

        await RunSeconds(4);
        Assert.That(await FindOnMap(SecurityPaper), Is.Empty);
    }

    [Test]
    public async Task SecondRequestWhileBusyIsIgnored()
    {
        await OpenPrinter(FilledPrinter);

        await Print(ArrestRecord, false);
        await Print(ArrestRecord, false);
        Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(59));

        await RunSeconds(4);
        Assert.Multiple(() =>
        {
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(59));
            Assert.That(HasComp<ActiveDocumentPrinterComponent>(), Is.False);
        });
        Assert.That(await FindOnMap(SecurityPaper), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task LoadsStackPartially()
    {
        await SpawnTarget(EmptyPrinter);

        // 30 units of four sheets each: only 15 fit into a tray of 60.
        var held = await PlaceInHands(PaperStack, 30);
        await Interact();

        Assert.Multiple(() =>
        {
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(60));
            Assert.That(SEntMan.Deleted(ToServer(held)), Is.False, "The whole stack was used up.");
            Assert.That(Comp<StackComponent>(held).Count, Is.EqualTo(15));
        });
    }

    [Test]
    public async Task LoadsLooseSheet()
    {
        await SpawnTarget(EmptyPrinter);

        var sheet = ToServer(await PlaceInHands("PaperOffice"));
        await Interact();
        await RunTicks(5);

        Assert.Multiple(() =>
        {
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(1));
            Assert.That(SEntMan.Deleted(sheet), "The loaded sheet still exists.");
        });
    }

    [Test]
    public async Task RefusesWrittenPaper()
    {
        await SpawnTarget(EmptyPrinter);

        var sheet = ToServer(await PlaceInHands("PaperOffice"));
        await Server.WaitPost(() => _sPaper.SetContent(sheet, "x"));
        await Interact();
        await RunTicks(5);

        Assert.Multiple(() =>
        {
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(0));
            Assert.That(SEntMan.Deleted(sheet), Is.False, "The written sheet was eaten.");
            Assert.That(HandSys.IsHolding(SPlayer, sheet), "The written sheet left the hand.");
        });
    }

    [Test]
    public async Task IgnoresOtherItems()
    {
        await SpawnTarget(EmptyPrinter);

        var scrap = ToServer(await PlaceInHands("PaperScrap"));
        await Interact();
        await RunTicks(5);
        Assert.Multiple(() =>
        {
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(0));
            Assert.That(SEntMan.Deleted(scrap), Is.False, "The paper scrap was eaten.");
        });

        // Putting the scrap down first: PlaceInHands deletes whatever is held.
        await Drop();
        var folder = ToServer(await PlaceInHands("BoxFolderRedEmpty"));
        await Interact();
        await RunTicks(5);
        Assert.Multiple(() =>
        {
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(0));
            Assert.That(SEntMan.Deleted(scrap), Is.False, "The paper scrap was eaten.");
            Assert.That(SEntMan.Deleted(folder), Is.False, "The folder was eaten.");
        });
    }

    [Test]
    public async Task DeconstructionReturnsPaper()
    {
        await SpawnTarget(NinePrinter);
        var printer = STarget!.Value;

        await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(printer, new MachineDeconstructedEvent()));
        await RunTicks(5);

        // Nine sheets: two stack units of four, and one loose sheet.
        var units = 0;
        await Server.WaitPost(() =>
        {
            var query = SEntMan.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var stack, out var xform))
            {
                if (xform.MapID == MapId && stack.StackTypeId.Id == PaperStack && !SEntMan.Deleted(uid))
                    units += stack.Count;
            }
        });

        Assert.That(units, Is.EqualTo(2));
        Assert.That(await FindOnMap(LoosePaper), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task LockedCategoryNeedsAccess()
    {
        await OpenPrinter(LockedPrinter);

        await Print(LockedForm, false);
        Assert.Multiple(() =>
        {
            Assert.That(HasComp<ActiveDocumentPrinterComponent>(), Is.False, "Printed without access.");
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(60));
        });

        await PlaceInHands("CaptainIDCard");
        await RunTicks(5);

        await Print(LockedForm, false);
        Assert.Multiple(() =>
        {
            Assert.That(HasComp<ActiveDocumentPrinterComponent>(), "Did not print with a Command ID in hand.");
            Assert.That(Comp<DocumentPrinterComponent>().PaperCount, Is.EqualTo(59));
        });

        await RunSeconds(4);
        Assert.That(await FindOnMap(GeneralPaper), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task UnpoweredPrinterDoesNotOpen()
    {
        await SpawnTarget(RealPrinter);
        await Activate();
        await RunTicks(5);

        Assert.That(IsUiOpen(DocumentPrinterUiKey.Key), Is.False);
    }
}
