# Document printer with ready-made forms: final design

- **Feature folder:** `DocumentPrinter`
- **Target:** GraveShift, branch `claude/practical-ritchie-wt9twk`, RobustToolbox v299.2.1, code as it stands at HEAD (`ca0403038cd`).
- **Status:** design only. Nothing under `/home/user/GraveShift` was changed and nothing was built or run (a test run was in progress in that tree). C# shapes are copied from current systems but are uncompiled.
- **Provenance (clean room):** written from the short behaviour description in the task and from GraveShift's own code only. The other server's project was not opened, listed, searched or looked up, and `Docs/imperial-feature-inventory.md` was not read. Every structure, name, number, sentence of form text and piece of art is our own.
- **This is the second pass.** A first draft was checked line by line against the repository. What was wrong, and what was cut, is listed in "Changes from the draft" at the end. Everything cited below was opened and read at HEAD.

Sections: 0 summary, 1 behaviour, 2 architecture, 3 interactions, 4 tests, 5 plan, 6 risks, 7 owner decisions, 8 form catalogue, 9 house style and sample forms, 10 token reference, 11 optional sprite, 12 guidebook page, 13 changes from the draft.

---

## 0. The design on one page

- **A small tabletop machine of its own, not a lathe.** Its window has a department list, a search box, a form list, a paper gauge, an "ID" tick box and a Print button.
- **One prototype per form** (new prototype kind `printedForm`) and one per department tab (`printedFormCategory`). Form text lives in Fluent files. 48 forms in the first release.
- **Paper goes in as a number, not as stored items.** Clicking the machine with a stack of paper sheets or with a loose blank sheet fills an internal tray (60 sheets). One form costs one sheet.
- **Printing takes 2.3 seconds** (the fax machine's own print time) and drops a real paper item next to the machine. The item is an ordinary `Paper` descendant, so pens, stamps, signatures, folders, clipboards, the fax machine and the shredder work on it with no extra code.
- **Auto-fill:** station name, shift number, date, station clock time and alert level are always available to a form. Name and job from the printing person's ID card are filled only when the tick box is on. Everything else is a clickable blank, using the fill-in, signature and tick-box tags the paper window already supports.
- **Obtained without map edits:** machine board printable from round start at the circuit imprinter and the service techfab, a cargo crate, and (recommended) a flat-pack in the Head of Personnel's locker. Mappers get a pre-stocked variant.
- **No new art or sound** for the default option: tinted official fax sprite, official paper sprites, three existing mono sounds.
- **Existing files touched:** three one-line data edits, and a one-line bug fix in each of the three paperwork tag handlers (two forms open at once currently fill the wrong blank).
- **Deliberately not in the first release:** a live preview pane, an Eject button, emag handling, per-form overrides. See section 13.

---

## 1. Player-facing behaviour

### 1.1 The machine

The **document printer** is a small powered machine that sits on a table, the size of the fax machine. Examining it shows how much paper is in its tray. It needs power to be used. It can be unanchored with a wrench, and taken apart like other small machines, which returns its board, parts and the paper left inside.

Clicking it with an empty hand opens its window. Clicking it with paper loads the tray.

### 1.2 Loading paper

- Click the printer with a **stack of paper sheets** (the material stack sold in the paper crate): it takes as many sheets from the stack as fit. Each material sheet counts as **four** printable sheets (a material sheet holds 100 units of paper, a sheet of writing paper 25, so nothing is created or lost).
- Click the printer with a **single blank sheet of paper** (paper bin, locker, biogenerator): it takes that one sheet.
- Paper with writing or a stamp on it is refused ("The printer only takes blank paper."). Crumpled scrap, books, folders and envelopes are ignored.
- The tray holds **60 sheets**. When it is full, more is refused ("The paper tray is full.").
- Loading works without power.
- Paper comes back out only when the printer is taken apart (whole material sheets where possible, loose blank sheets for the remainder).

### 1.3 Choosing and printing a form

The window shows:

1. **Departments** on the left: All forms, General, Command, Personnel, Legal, Security, Medical, Science, Engineering, Supply, Service.
2. **Forms** of the chosen department on the right, each with its number and name ("SEC-02 Arrest and sentencing record"). A **search box** above the list filters by name, number or purpose across every department.
3. Under the list: the selected form's one-line purpose, the tick box **"Fill in my name and job from my ID"**, a line saying which ID the printer can see ("ID: Mara Voss, Security Officer" or "No ID found"), and the **Print** button.

A gauge at the top shows "Paper: 37 / 60".

Pressing **Print** takes one sheet from the tray and plays the printer sound and a short animation. 2.3 seconds later the form drops out next to the machine. One form prints at a time; the button reads "Printing..." until it is done. The button is disabled, with the reason written on it, when nothing is selected, when the tray is empty, or (only if the owner locks some departments, decision D2) when the person's ID does not allow that department.

### 1.4 What comes out

A printed form is a sheet of paper, slightly off-white, with a small mark at the top in its department's colour so it can be told apart from blank or hand-written paper on a desk. Its name is the form's name and number: "Arrest and sentencing record (SEC-02)".

Opened, it shows a **letterhead** (station name, form title, one reference line with form number, shift number, date and time), the **body** in short numbered sections, and a **footer** line.

### 1.5 What is filled in automatically

| Always filled | Source |
|---|---|
| Station name | the station the printer stands on |
| Shift number | the round number |
| Date | today's real date, one thousand years ahead (the convention Goob's own generated paperwork uses; see decision D5) |
| Time | the station clock, the same time the wall clocks show |
| Alert level | the station's current alert level (only on forms that ask for it) |
| Form number and title | the form itself |

| Filled only when the tick box is on | Source |
|---|---|
| Name | the full name on the ID card of the person pressing Print |
| Job | the job title on that ID card |

The printer finds the ID the way doors do: the card or PDA in the active hand first, then the ID slot. If the box is ticked but no ID is found, name and job are left as blanks and the person is told so.

Everything not filled automatically is a **blank**. Blanks are not rows of underscores: they are the "Fill" buttons the paper window already has. The reader clicks one, types the answer in a small box, and the text replaces the button. Signature lines have a "Sign" button that writes the signer's name and role. Check lists are tick boxes: clicking one offers Blank, Check or Cross, and the chosen mark is then fixed on the sheet.

### 1.6 Using a printed form afterwards (all existing behaviour)

- **Fill and sign:** in the normal paper window. No pen is needed for blanks, Sign buttons or tick boxes.
- **Pen:** the printed wording cannot be rewritten with a pen ("This page was written using tamper-proof ink."), the rule cargo's acquisition slips already follow. (Recommended setting; decision D3.)
- **Stamp:** any rubber stamp works. As the paper system works today, stamping a sheet **finalises** it: blanks and signature lines still empty disappear and tick boxes become plain boxes. Signing with the pen's "Sign" verb counts as a stamp and does the same. So the habit to teach is "fill, sign on the lines, then stamp". The guidebook page says so.
- **Copy and send:** the fax machine copies and sends printed forms like any paper; the copy keeps the form's look, name and tamper-proof ink.
- **File:** printed forms fit in folders, clipboards and paper bins.
- **Destroy:** shredder, fire, recycler, as for any paper.

### 1.7 Edge cases

| Situation | What happens |
|---|---|
| Tray empty | Print is disabled and reads "Out of paper". If two people race for the last sheet, the second gets "The paper tray is empty." |
| Printer already printing | Print is disabled; a second request is refused with "The printer is still printing." |
| Power lost while printing | The sheet already taken is still printed. The window closes and cannot be reopened until power returns. |
| Printer not on a station (shuttle, Central Command, wilderness) | Station name and alert level are left as blanks to fill in by hand. |
| ID box ticked, no ID found | Name and job stay blank; popup "No ID found. Name and job were left blank." |
| ID has a name but no job (or the reverse) | The missing one stays blank. |
| An ID name or station name containing square brackets or a backslash | Brackets are printed as round brackets and backslashes are dropped, so the text cannot inject formatting or fake blanks. |
| A cyborg prints | Works; there is no ID, so name and job stay blank. |
| The station AI | Cannot operate the printer remotely. |
| Stack does not fit completely | Only the sheets that fit are taken; the rest stays in the hand. |
| Fewer than four free slots and a material stack is used | Refused ("The paper tray is full."); loose blank sheets can still top it up. |
| Printer taken apart | Paper in the tray drops out, including the sheet of a form that was mid-print. |
| Printer smashed | Paper in the tray is lost (traced: destruction does not raise the deconstruction event). |
| Paper stamped before the blanks were filled | The blanks vanish (existing paper rule); print another copy. |
| Two people fill the same sheet at the same moment | The later click wins and the earlier answer is lost (existing paper behaviour: the client sends the whole text back). |
| Someone prints dozens of forms to litter the station | Limited by the print time and the 60-sheet tray; every print is in the admin log with the player's name. |

### 1.8 Where it comes from, and where a mapper would put it

- **Circuit imprinter (Science) and service techfab**, from round start: "document printer machine board", built in a machine frame like any small machine.
- **Cargo:** "document printer crate" (a flat-packed printer and a full stack of paper), 1500.
- **Head of Personnel's locker:** one flat-pack (unpacked with a multitool, like every flat-pack). Recommended; decision D1.
- **Mapping:** `GraveShiftDocumentPrinterFilled` starts with a full tray. Good spots: HoP's front desk, bridge, security front desk or warden's office, lawyer's office, library, cargo front desk, medbay reception, RD's and CE's offices. It needs a powered room and belongs on a table tile.

---

## 2. Architecture

### 2.1 Its own machine, not a lathe

| Question | As a lathe | As its own machine (chosen) |
|---|---|---|
| Prototypes for 48 forms | 48 pre-written paper entities + 48 lathe recipes + categories + packs: about 110 | 48 `printedForm` + 10 `printedFormCategory` + 10 small paper entities: 68; a new form is one YAML entry plus its text |
| Auto-fill | Not possible without new hooks: `PaperSystem.OnMapInit` (`Content.Shared/Paper/PaperSystem.cs`) resolves a prototype's `content` locale id with no arguments, and a lathe job does not know who queued it | The print request carries the user; the server composes the text before calling `PaperSystem.SetContent` |
| ID tick box, search | The lathe window has no place for the tick box; it would have to be forked | A small window written for the job |
| Paper as input | `SheetPaper` is a material, but loose `Paper` sheets have `PhysicalComposition` and no `Material` component, so they could not be loaded | A counter with a simple "is this blank paper" test |
| Test coupling | Every recipe enters `LatheTest.AllLatheRecipesValidTest` and `MaterialArbitrageTest` | Only the machine board recipe enters those sweeps |

### 2.2 New files

C# (each starts with `// SPDX-License-Identifier: AGPL-3.0-or-later`):

| File | Contents |
|---|---|
| `Content.Goobstation.Shared/_GraveShift/DocumentPrinter/PrintedFormCategoryPrototype.cs` | prototype kind `printedFormCategory` |
| `Content.Goobstation.Shared/_GraveShift/DocumentPrinter/PrintedFormPrototype.cs` | prototype kind `printedForm` |
| `Content.Goobstation.Shared/_GraveShift/DocumentPrinter/DocumentPrinterComponent.cs` | the machine's component |
| `Content.Goobstation.Shared/_GraveShift/DocumentPrinter/ActiveDocumentPrinterComponent.cs` | present only while a form is printing |
| `Content.Goobstation.Shared/_GraveShift/DocumentPrinter/DocumentPrinterUi.cs` | `DocumentPrinterUiKey`, `DocumentPrinterVisuals`, `DocumentPrinterVisualState`, `DocumentPrinterPrintMessage` |
| `Content.Goobstation.Shared/_GraveShift/DocumentPrinter/SharedDocumentPrinterSystem.cs` | subscriptions, paper loading, print request, access, appearance, catalogue helpers |
| `Content.Goobstation.Server/_GraveShift/DocumentPrinter/DocumentPrinterSystem.cs` | job completion, text composition, spawning, deconstruction |
| `Content.Goobstation.Client/_GraveShift/DocumentPrinter/DocumentPrinterSystem.cs` | refreshes the open window |
| `Content.Goobstation.Client/_GraveShift/DocumentPrinter/DocumentPrinterBoundUserInterface.cs` | BUI |
| `Content.Goobstation.Client/_GraveShift/DocumentPrinter/DocumentPrinterWindow.xaml` and `.xaml.cs` | the window (XAML starts with `<!-- SPDX-License-Identifier: AGPL-3.0-or-later -->`) |

Namespaces follow the folders: `Content.Goobstation.Shared._GraveShift.DocumentPrinter` and so on. Nothing is needed in `Content.Goobstation.Common`: no core code raises or calls anything of ours.

Data (YAML and FTL start with `# SPDX-License-Identifier: AGPL-3.0-or-later`; the guidebook XML with the comment form the SOP pages use):

| File | Contents |
|---|---|
| `Resources/Prototypes/_GraveShift/Entities/Structures/Machines/document_printer.yml` | `GraveShiftDocumentPrinter`, `GraveShiftDocumentPrinterFilled` |
| `Resources/Prototypes/_GraveShift/Entities/Objects/Misc/printed_forms.yml` | `GraveShiftPrintedForm` and nine department children |
| `Resources/Prototypes/_GraveShift/Entities/Objects/Devices/document_printer.yml` | machine board and flat-pack |
| `Resources/Prototypes/_GraveShift/Recipes/Lathes/document_printer.yml` | board recipe |
| `Resources/Prototypes/_GraveShift/Catalog/document_printer.yml` | cargo crate and cargo product |
| `Resources/Prototypes/_GraveShift/Guidebook/document_printer.yml` | guide entry |
| `Resources/Prototypes/_GraveShift/DocumentPrinter/categories.yml` | the ten `printedFormCategory` prototypes |
| `Resources/Prototypes/_GraveShift/DocumentPrinter/Forms/{general,command,personnel,legal,security,medical,science,engineering,supply,service}.yml` | the `printedForm` prototypes |
| `Resources/Locale/en-US/_GraveShift/document-printer/document-printer.ftl` | window, popups, examine, printout name, guide entry name |
| `Resources/Locale/en-US/_GraveShift/document-printer/form-common.ftl` | category names and codes, letterhead, footer |
| `Resources/Locale/en-US/_GraveShift/document-printer/forms-{general,...,service}.ftl` | name, purpose and body of each form |
| `Resources/ServerInfo/_GraveShift/Guidebook/Service/DocumentPrinter.xml` | guidebook page |
| `Content.IntegrationTests/Tests/_GraveShift/DocumentPrinter/DocumentPrinterInteractionTest.cs` | behaviour tests |
| `Content.IntegrationTests/Tests/_GraveShift/DocumentPrinter/PrintedFormCatalogueTest.cs` | sweep over every form |

`Resources/Prototypes/_GraveShift/`, `Resources/ServerInfo/_GraveShift/`, the three `_GraveShift` code folders and `Content.IntegrationTests/Tests/_GraveShift/` do not exist yet at HEAD; `Resources/Locale/en-US/_GraveShift/` does (it holds `labels.ftl` and `warp-points.ftl`).

Optional, only under decision D7 option B: `Resources/Textures/_GraveShift/Structures/Machines/document_printer.rsi/` (section 11).

### 2.3 Existing files touched

| File | Change | Why |
|---|---|---|
| `Resources/Prototypes/_Goobstation/Recipes/Lathes/Packs/circuits.yml` | In `latheRecipePack` `ServiceBoardsStaticGoob`, add `- GraveShiftDocumentPrinterMachineCircuitboard # GraveShift - document printer` | That pack is listed under `staticPacks` of both `CircuitImprinter` (`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`) and `ServiceTechFab` (`Resources/Prototypes/_Goobstation/Entities/Structures/Machines/lathe.yml`) and already carries `PhotocopierMachineCircuitboard` |
| `Resources/Prototypes/Guidebook/service.yml` | In `guideEntry` `Service`, add `- GraveShiftDocumentPrinter # GraveShift` to `children` | Same way Goob's `Painting` entry is attached |
| `Resources/Prototypes/Catalog/Fills/Lockers/heads.yml` | In `entityTable` `LockerFillHeadOfPersonnel`, add `- id: GraveShiftDocumentPrinterFlatpack # GraveShift - document printer` | One guaranteed printer on every map with no map edit; the table already holds `ShredderFlatpack # Goob`. Only under decision D1 option A |
| `Content.Client/_Starlight/UserInterface/RichText/FormTagHandler.cs`, `SignatureTagHandler.cs`, `CheckTagHandler.cs` | In `CountFormButtonsBefore` / `CountSignatureButtonsBefore` / `CountCheckButtonsBefore`, change `while (root.Parent != null)` to `while (root.Parent != null && root is not PaperWindow) // GraveShift - count only inside this paper window` | Bug at HEAD, found by reading: each handler climbs to the root of the whole UI and counts every "Fill" / "Sign" / tick-box button on screen before the clicked one. With two sheets open, a click in the second window is given an index shifted by the first window's buttons, so the wrong blank is filled or nothing happens. Nothing in the repository used these tags until now (no `[form]`, `[signature]` or `[check]` in any locale or prototype file), so nobody met it; a forms feature will. Confirm in game first (open two printed forms, click Fill in each), then apply |

### 2.4 Prototype kinds

Plain data prototypes in `Content.Goobstation.Shared`. Bare `[Prototype]` derives the kind name from the class name, as `Content.Goobstation.Shared/Xenobiology/BreedPrototype.cs` does. Goob's `documentType` kind (`Content.Goobstation.Shared/NTR/Documents/DocumentTypePrototype.cs`) belongs to the Nanotrasen Representative's task documents; our names do not collide with it.

```csharp
// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Goobstation.Shared._GraveShift.DocumentPrinter;

/// <summary>One department tab of the document printer.</summary>
[Prototype]
public sealed partial class PrintedFormCategoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Tab name, for example "Security".</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>Short prefix of form numbers, for example "SEC".</summary>
    [DataField(required: true)]
    public LocId Code;

    /// <summary>Sort position of the tab.</summary>
    [DataField]
    public int Order;

    /// <summary>Dark accent used on the paper; passed to form text as $accent.</summary>
    [DataField(required: true)]
    public Color Ink;

    /// <summary>Paper entity spawned for this department's forms.</summary>
    [DataField(required: true)]
    public EntProtoId Paper;

    /// <summary>Access levels allowed to print; any one is enough. Empty means everyone.</summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> Access = new();
}

/// <summary>One ready-made form.</summary>
[Prototype]
public sealed partial class PrintedFormPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<PrintedFormCategoryPrototype> Category;

    /// <summary>Number within the category; printed as two digits, "SEC-02".</summary>
    [DataField(required: true)]
    public int Number;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>One-line purpose shown in the window.</summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>Body of the form.</summary>
    [DataField(required: true)]
    public LocId Content;
}
```

Every id and locale key is a required YAML field, so the YAML linter checks all of them (`LocIdSerializer.Validate` in RobustToolbox rejects a `LocId` with no message). Nothing is defaulted in C# where the linter cannot see it.

```yaml
- type: printedFormCategory
  id: Security
  name: graveshift-form-category-security
  code: graveshift-form-category-security-code
  order: 40
  ink: "#6E1A1A"
  paper: GraveShiftPrintedFormSecurity

- type: printedForm
  id: SecArrestRecord
  category: Security
  number: 2
  name: graveshift-form-sec-arrest-record-name
  description: graveshift-form-sec-arrest-record-desc
  content: graveshift-form-sec-arrest-record-content
```

Identifier convention: prototypes of kinds upstream also uses (entities, lathe recipes, cargo products, guide entries) are prefixed `GraveShift`; prototypes of our own two kinds are not.

| id | code | order | `ink` (paper) | paper entity |
|---|---|---|---|---|
| General | GEN | 0 | `#8C3B1F` rust | `GraveShiftPrintedForm` |
| Command | CMD | 10 | `#1F3A5F` | `GraveShiftPrintedFormCommand` |
| Personnel | PER | 20 | `#2F5D62` | `GraveShiftPrintedFormPersonnel` |
| Legal | LAW | 30 | `#3A3A3F` | `GraveShiftPrintedFormLegal` |
| Security | SEC | 40 | `#6E1A1A` dried-blood red | `GraveShiftPrintedFormSecurity` |
| Medical | MED | 50 | `#1F6F8B` | `GraveShiftPrintedFormMedical` |
| Science | SCI | 60 | `#6B2F7A` | `GraveShiftPrintedFormScience` |
| Engineering | ENG | 70 | `#A65A00` | `GraveShiftPrintedFormEngineering` |
| Supply | SUP | 80 | `#5E4A2E` | `GraveShiftPrintedFormSupply` |
| Service | SRV | 90 | `#4F6B4A` oxidised green | `GraveShiftPrintedFormService` |

### 2.5 Components

```csharp
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedDocumentPrinterSystem))]
public sealed partial class DocumentPrinterComponent : Component
{
    /// <summary>Printable sheets in the tray.</summary>
    [DataField, AutoNetworkedField]
    public int PaperCount;

    [DataField]
    public int PaperCapacity = 60;

    /// <summary>Stack type accepted as paper, and what one unit of it is worth.</summary>
    [DataField(required: true)]
    public ProtoId<StackPrototype> PaperStack;

    [DataField]
    public int SheetsPerStackUnit = 4;

    /// <summary>Loose sheet handed back for the remainder when the machine is taken apart.</summary>
    [DataField(required: true)]
    public EntProtoId BlankPaper;

    /// <summary>Categories this printer offers; null means all of them.</summary>
    [DataField]
    public List<ProtoId<PrintedFormCategoryPrototype>>? Categories;

    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(2.3);

    /// <summary>Shared top and bottom of every form.</summary>
    [DataField(required: true)]
    public LocId Letterhead;

    [DataField(required: true)]
    public LocId Footer;

    [DataField]
    public int YearOffset = 1000;

    [DataField]
    public string DateFormat = "dd.MM.yyyy";

    [DataField]
    public SoundSpecifier? PrintSound = new SoundPathSpecifier("/Audio/Machines/printer.ogg");

    [DataField]
    public SoundSpecifier? InsertSound = new SoundPathSpecifier("/Audio/_Goobstation/Items/handling/paper_drop.ogg");

    [DataField]
    public SoundSpecifier? DenySound = new SoundPathSpecifier("/Audio/Machines/buzz-sigh.ogg");
}

/// <summary>Exists only while a form is printing.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(SharedDocumentPrinterSystem))]
public sealed partial class ActiveDocumentPrinterComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    [DataField, AutoNetworkedField]
    public ProtoId<PrintedFormPrototype> Form;

    /// <summary>ID data captured when Print was pressed. Not networked; only the server reads it.</summary>
    [DataField]
    public string? HolderName;

    [DataField]
    public string? HolderJob;
}
```

The active component has the shape of `ActiveMicrowaveComponent` (`Content.Shared/Kitchen/Components/ActiveMicrowaveComponent.cs`). Neither component is added or changed at spawn, so a spawned printer serialises exactly like its prototype (`PrototypeSaveTest`).

### 2.6 UI key, visuals, message (`DocumentPrinterUi.cs`)

```csharp
[Serializable, NetSerializable]
public enum DocumentPrinterUiKey : byte { Key }

[Serializable, NetSerializable]
public enum DocumentPrinterVisuals : byte { State }

[Serializable, NetSerializable]
public enum DocumentPrinterVisualState : byte { Idle, Printing, Empty }

[Serializable, NetSerializable]
public sealed class DocumentPrinterPrintMessage(ProtoId<PrintedFormPrototype> form, bool fillFromId) : BoundUserInterfaceMessage
{
    public readonly ProtoId<PrintedFormPrototype> Form = form;
    public readonly bool FillFromId = fillFromId;
}
```

No BUI state class: the window reads the networked component, as the smart fridge does.

### 2.7 `SharedDocumentPrinterSystem` (abstract, partial)

Shape copied from `SharedSmartFridgeSystem` (`Content.Shared/SmartFridge/SharedSmartFridgeSystem.cs`): `[Dependency] private X _x = default!;` fields, `SubscribeLocalEvent` in `Initialize`, `Subs.BuiEvents` for the message, predicted sounds and popups.

Dependencies: `IGameTiming`, `ISharedAdminLogManager`, `SharedAudioSystem`, `SharedPopupSystem`, `SharedAppearanceSystem`, `SharedPowerReceiverSystem`, `SharedStackSystem`, `SharedIdCardSystem`, `AccessReaderSystem`, `TagSystem`. One static field: `private static readonly ProtoId<TagPrototype> PaperTag = "Paper";` (checked by `StaticFieldValidationTest`).

Subscriptions:

| Event | Handler |
|---|---|
| `DocumentPrinterComponent`, `MapInitEvent` | `UpdateAppearance` (Empty or Idle) |
| `DocumentPrinterComponent`, `ExaminedEvent` | in details range: "The tray holds N of M sheets." |
| `DocumentPrinterComponent`, `InteractUsingEvent` | `OnInteractUsing` (paper loading) |
| `Subs.BuiEvents<DocumentPrinterComponent>(DocumentPrinterUiKey.Key, ...)` | `DocumentPrinterPrintMessage` to `OnPrintMessage` |

**Paper loading.**

```csharp
/// <summary>How many printable sheets one unit of this item is worth; 0 if the printer does not take it.
/// notBlank is true when it is writing paper that has text or stamps on it.</summary>
public int GetSheetsPerUnit(Entity<DocumentPrinterComponent> ent, EntityUid item, out bool notBlank)
{
    notBlank = false;

    if (TryComp<StackComponent>(item, out var stack))
        return stack.StackTypeId == ent.Comp.PaperStack ? ent.Comp.SheetsPerStackUnit : 0;

    if (!TryComp<PaperComponent>(item, out var paper) || !_tag.HasTag(item, PaperTag))
        return 0;

    notBlank = !string.IsNullOrWhiteSpace(paper.Content) || paper.StampedBy.Count > 0;
    return notBlank ? 0 : 1;
}
```

The material stack is recognised by its **stack type** (`SheetPaper` has `stackType: Paper` and carries the tags `Sheet`, `ConstructionMaterial`, `DroneUsable`, not `Paper`). Loose sheets are recognised by `PaperComponent` plus the `Paper` tag: `PaperScrap` has the tag but no `PaperComponent`; folders, envelopes and books fail one test or the other.

`OnInteractUsing(ent, ref args)`:

1. Return if `args.Handled`.
2. `perUnit = GetSheetsPerUnit(ent, args.Used, out var notBlank)`. If 0 and not `notBlank`: return without handling, so tools and everything else still reach their own systems. If `notBlank`: popup `popup-not-blank`, `args.Handled = true`, return.
3. `free = PaperCapacity - PaperCount`.
4. Stack: `units = Math.Min(stack.Count, free / perUnit)`. If 0: popup `popup-full`, handled, return. Else `_stack.TryUse((args.Used, stack), units)` and add `units * perUnit`.
5. Loose sheet: if `free < 1`: popup `popup-full`, handled, return. Else `PredictedQueueDel(args.Used)` and add 1.
6. `Dirty(ent)`, `_audio.PlayPredicted(ent.Comp.InsertSound, ent, args.User)`, `_popup.PopupClient(popup-inserted with count, ent, args.User)`, `UpdateAppearance(ent)`, `UpdateUI(ent)`, `args.Handled = true`.

**Print request.**

```csharp
private void OnPrintMessage(Entity<DocumentPrinterComponent> ent, ref DocumentPrinterPrintMessage args)
{
    TryPrint(ent, args.Form, args.FillFromId, args.Actor);
}

public bool TryPrint(Entity<DocumentPrinterComponent> ent, ProtoId<PrintedFormPrototype> formId, bool fillFromId, EntityUid user)
{
    // The id comes from a client: it must exist and be offered by this printer.
    if (!ProtoMan.TryIndex(formId, out var form) || !IsFormOffered(ent, form))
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

    var usedId = false;
    if (fillFromId)
    {
        if (_idCard.TryFindIdCard(user, out var id))
        {
            active.HolderName = id.Value.Comp.FullName;
            active.HolderJob = id.Value.Comp.LocalizedJobTitle;
            usedId = true;
        }
        else
        {
            _popup.PopupClient(Loc.GetString("graveshift-document-printer-popup-no-id"), ent, user);
        }
    }

    Dirty(ent.Owner, active);
    _audio.PlayPredicted(ent.Comp.PrintSound, ent, user);
    UpdateAppearance(ent);
    UpdateUI(ent);
    _adminLog.Add(LogType.Action, LogImpact.Low,
        $"{ToPrettyString(user):player} printed form {formId} on {ToPrettyString(ent):entity}{(usedId ? $" with ID data '{active.HolderName}', '{active.HolderJob}'" : "")}");
    return true;
}
```

`Deny` plays `DenySound` with `PlayPredicted`, shows the popup with `PopupClient`, returns false. The BUI system has already checked that the sender has the window open and is in range before the handler runs.

**Completion is not in the shared system.** The server system owns the `Update` loop (2.8). The client only predicts the *start* of a job; it learns of the end from the server's state. This keeps the client from adding and removing a networked component over and over while states are re-applied.

**Access.**

```csharp
public bool CanUserPrint(PrintedFormPrototype form, EntityUid user)
{
    var needed = ProtoMan.Index(form.Category).Access;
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
```

A per-category list is used instead of an `AccessReader` component because the rule differs per tab, not per machine. With the recommended default (decision D2 option A) every list is empty and this returns true at once.

**Other helpers** (public, used by the window and the tests): `IsFormOffered(ent, form)` (`Categories` is null or contains the form's category), `GetOfferedForms(ent)` (sorted by category `Order`, then `Number`), `GetFormCode(form)` (`Loc.GetString(category.Code)` + "-" + `Number.ToString("00")`).

**Appearance.** `UpdateAppearance(ent)` sets `DocumentPrinterVisuals.State` to `Printing` when the active component is present, else `Empty` when `PaperCount` is 0, else `Idle`. It is called explicitly from the four places that change either fact (map init, loading, print start, print end). It is **not** hooked to component start-up or shutdown, so nothing touches the appearance of an entity that is being deleted. The powered light needs no code: `SharedPowerNetSystem` already sets `PowerDeviceVisuals.Powered`.

`protected virtual void UpdateUI(Entity<DocumentPrinterComponent> ent) { }` is overridden on the client.

### 2.8 Server system

`Content.Goobstation.Server/_GraveShift/DocumentPrinter/DocumentPrinterSystem.cs`: `public sealed partial class DocumentPrinterSystem : SharedDocumentPrinterSystem`. Extra dependencies: `PaperSystem` (`Content.Shared.Paper`), `MetaDataSystem`, `StackSystem` (`Content.Server.Stack`), `StationSystem` (`Content.Shared.Station.Systems`), `GameTicker` (`Content.Shared.GameTicking`), `AlertLevelSystem` (`Content.Shared.AlertLevel`).

**Update.**

```csharp
public override void Update(float frameTime)
{
    base.Update(frameTime);

    var query = EntityQueryEnumerator<ActiveDocumentPrinterComponent, DocumentPrinterComponent>();
    while (query.MoveNext(out var uid, out var active, out var printer))
    {
        if (_timing.CurTime < active.EndTime)
            continue;

        SpawnPrintout((uid, printer), active);
        RemComp<ActiveDocumentPrinterComponent>(uid);
        UpdateAppearance((uid, printer));
    }
}
```

A job finishes whether or not the printer still has power: the sheet has been taken already.

**`SpawnPrintout`.** Index the form and its category. `var paper = Spawn(category.Paper, Transform(ent).Coordinates);` then `_paper.SetContent(paper, BuildFormText(ent, form, GetFormContext(ent, active.HolderName, active.HolderJob)));` then `_meta.SetEntityName(paper, Loc.GetString("graveshift-document-printer-printout-name", ("title", Loc.GetString(form.Name)), ("code", GetFormCode(form))))`. The fax machine prints the same way (`Spawn`, `SetContent`, `SetEntityName` in `FaxSystem.SpawnPaperFromQueue`, `Content.Server/Fax/FaxSystem.cs`).

**Text composition.**

```csharp
public const string BlankField = "[form]";

/// <summary>Final values of the automatic fields, already safe to place in paper markup.</summary>
public readonly record struct PrintedFormContext(
    string Station, string Date, string Time, string Shift, string Alert, string Name, string Job);

public PrintedFormContext GetFormContext(Entity<DocumentPrinterComponent> ent, string? holderName, string? holderJob)
public string BuildFormText(Entity<DocumentPrinterComponent> ent, PrintedFormPrototype form, PrintedFormContext context)

/// <summary>Makes outside text safe for paper markup: no tags, no fake blanks.</summary>
public static string Sanitize(string? value)
{
    if (string.IsNullOrWhiteSpace(value))
        return BlankField;

    return value.Replace('[', '(').Replace(']', ')').Replace("\\", string.Empty).Trim();
}
```

`GetFormContext`:

- `Station`: `_station.GetOwningStation(ent)`; if found, `Sanitize(Name(station.Value))`, else `BlankField`.
- `Date`: `DateTime.UtcNow.AddYears(ent.Comp.YearOffset).ToString(ent.Comp.DateFormat, CultureInfo.InvariantCulture)`. Goob's own generated paperwork does `DateTime.Now.AddYears(1000)` with the same format (`Content.Goobstation.Server/NTR/Documents/RandomDocumentSystem.cs`). Nothing else in the code base has a calendar.
- `Time`: the station clock. `SharedClockSystem.GetGlobalTime()` is private, so the same sum is made here: the `TimeOffset` of the first `GlobalTimeManagerComponent` found with an `EntityQueryEnumerator` (zero if there is none), plus `_ticker.RoundDuration()`, formatted `hh\:mm`. The component's `[Access]` attribute restricts writes, not reads.
- `Shift`: `_ticker.RoundId.ToString(CultureInfo.InvariantCulture)`.
- `Alert`: with a station and `_alertLevel.TryGetLevel(station.Value, out var level)`: `Sanitize(ProtoMan.Index(level.Value).LocalizedName)`; else `BlankField`.
- `Name`, `Job`: `Sanitize(holderName)`, `Sanitize(holderJob)`.

Brackets are replaced, not escaped. The paper window finds the blank a button stands for by searching the raw text for the literal `[form]`, and the stamp clean-up deletes every literal `[form]`; an escaped `\[form]` in a name would still match both and corrupt the sheet. With no square brackets at all in outside text, neither can happen.

`BuildFormText` calls `Loc.GetString` for `ent.Comp.Letterhead`, `form.Content` and `ent.Comp.Footer` with the same full argument set and joins the three with newlines. Arguments: `station`, `date`, `time`, `shift`, `alert`, `name`, `job`, `code` (`GetFormCode`), `title` (`Loc.GetString(form.Name)`), `accent` (`category.Ink.ToHexNoAlpha()`). All are passed as **strings** (Fluent would add thousands separators to numbers) and **all are always passed** (the localization manager logs an error for a variable a message uses but did not receive, and integration tests fail on error logs).

**Deconstruction.** Subscribe `DocumentPrinterComponent`, `MachineDeconstructedEvent` with the handler signature `MaterialStorageSystem.OnDeconstructed` uses. Sheets to return = `PaperCount`, plus 1 if `ActiveDocumentPrinterComponent` is present. Spawn `sheets / SheetsPerStackUnit` units with `_stack.SpawnMultipleAtPosition(ent.Comp.PaperStack, units, coords)` (the `ProtoId<StackPrototype>` overload) and `sheets % SheetsPerStackUnit` entities of `BlankPaper`. The event is raised by the `machine` to `machineFrame` edge of the `Machine` construction graph (`Resources/Prototypes/Recipes/Construction/Graphs/machines/machine.yml`); destruction goes through `ChangeConstructionNodeBehavior`, which runs the target node's actions and not that edge's, so a smashed printer drops no paper.

### 2.9 Client

`DocumentPrinterSystem : SharedDocumentPrinterSystem`, shape of `Content.Client/SmartFridge/SmartFridgeSystem.cs`:

- overrides `UpdateUI` to call `Refresh()` on the open `DocumentPrinterBoundUserInterface` found with `SharedUserInterfaceSystem.TryGetOpenUi`;
- subscribes `DocumentPrinterComponent`, `AfterAutoHandleStateEvent` to `UpdateUI`;
- subscribes `ActiveDocumentPrinterComponent`, `ComponentStartup` and `ComponentRemove` to `UpdateUI` (guarded by `TryComp<DocumentPrinterComponent>`), so the Print button follows the server's start and end of a job.

`DocumentPrinterBoundUserInterface`, shape of `Content.Client/SmartFridge/SmartFridgeBoundUserInterface.cs`: `Open()` creates the window with `this.CreateWindow<DocumentPrinterWindow>()`, wires `OnPrintPressed` to `SendPredictedMessage(new DocumentPrinterPrintMessage(form, fill))`, then `Refresh()`. `Refresh()` reads `DocumentPrinterComponent` through `EntMan` and pushes paper count, capacity, busy state and the offered forms into the window.

`DocumentPrinterWindow.xaml`: a `FancyWindow` (`xmlns:controls="using:Content.Client.UserInterface.Controls"`, as `Content.Goobstation.Client/Supermatter/Consoles/SupermatterConsoleWindow.xaml`), default size about 620 by 480, resizable.

```
+--------------------------------------------------------------+
| Document printer                              Paper: 37 / 60 |
+--------------+-----------------------------------------------+
| All forms    | [ Search forms.............................. ]|
| GEN General  | SEC-01 Incident report                        |
| CMD Command  | SEC-02 Arrest and sentencing record           |
| PER Personnel| SEC-03 Search warrant                         |
| LAW Legal    | SEC-04 Arrest warrant                         |
| SEC Security | ...                                           |
| ...          +-----------------------------------------------+
|              | Records who was detained, on what charges,    |
|              | the sentence given and who signed for it.     |
|              | [x] Fill in my name and job from my ID        |
|              | ID: Mara Voss, Security Officer               |
|              |                                     [ Print ] |
+--------------+-----------------------------------------------+
```

- Left: one toggle button per offered category in a `ButtonGroup`, plus "All forms".
- Right, top: `LineEdit` and an `ItemList` (`SelectMode="Single"`, the control `Content.Goobstation.Client/Factory/UI/Plumbing/PlumbingFilterWindow.xaml` uses). One item per form, text from `list-entry` (code and name), metadata the form id. The filter matches name, code and description without regard to case, and ignores the category selection while the search box is not empty.
- Right, bottom: description `RichTextLabel`, `CheckBox`, ID `Label`, Print `Button`.
- The tick box state belongs to the window, starts unticked and is sent with each print request.
- The ID line calls `SharedIdCardSystem.TryFindIdCard` on the local player when the window opens, when the tick box changes and on every `Refresh()`.
- Print is disabled with the reason as its text when nothing is selected, a job is running, the tray is empty, or `CanUserPrint` is false for the local player.
- **No button in this window may have the exact text "Fill", "Sign", "☐", "✔" or "✖".** The paperwork tag handlers identify their buttons by that text (see 2.3).

### 2.10 Entity prototypes

Machine. Parents are the ones `KitchenMicrowave` uses (`Resources/Prototypes/Entities/Structures/Machines/microwave.yml`) without Goob's `BaseAutomatedMachine`; fixture, draw depth and layer set are the fax machine's (`fax_machine.yml`), tinted the way `FaxMachineCentcom` tints its `icon` layer.

```yaml
- type: entity
  id: GraveShiftDocumentPrinter
  parent: [ BaseMachinePowered, SmallConstructibleMachine, BaseSmallConstructibleMachineDestructible ]
  name: document printer
  description: A tabletop printer loaded with every form the station has ever needed, and a few it hoped it never would. Feed it blank paper.
  components:
  - type: DocumentPrinter
    paperStack: Paper
    blankPaper: Paper
    letterhead: graveshift-form-letterhead
    footer: graveshift-form-footer
  - type: Sprite
    sprite: Structures/Machines/fax_machine.rsi
    drawdepth: SmallObjects
    layers:
    - state: icon
      color: "#E0B36A"
    - state: idle
      map: [ "light" ]
    - state: printing
      map: [ "printing" ]
      visible: false
  - type: Appearance
  - type: GenericVisualizer
    visuals:
      enum.PowerDeviceVisuals.Powered:
        light:
          True: { visible: true }
          False: { visible: false }
      enum.DocumentPrinterVisuals.State:
        printing:
          Printing: { visible: true }
          Idle: { visible: false }
          Empty: { visible: false }
        light:
          Printing: { color: "#FFFFFF" }
          Idle: { color: "#FFFFFF" }
          Empty: { color: "#FF5A5A" }
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: "-0.25,-0.25,0.25,0.25"
        density: 25
        mask:
        - TabletopMachineMask
        layer:
        - TabletopMachineLayer
  - type: ESForcedFacingUi
  - type: ActivatableUI
    key: enum.DocumentPrinterUiKey.Key
  - type: ActivatableUIRequiresPower
  - type: UserInterface
    interfaces:
      enum.DocumentPrinterUiKey.Key:
        type: DocumentPrinterBoundUserInterface
  - type: ApcPowerReceiver
    powerLoad: 100
  - type: Machine
    board: GraveShiftDocumentPrinterMachineCircuitboard
  - type: GuideHelp
    guides:
    - GraveShiftDocumentPrinter

- type: entity
  id: GraveShiftDocumentPrinterFilled
  parent: GraveShiftDocumentPrinter
  suffix: Filled
  components:
  - type: DocumentPrinter
    paperCount: 60
```

Notes: `paperStack: Paper` is the stack prototype in `Resources/Prototypes/Stacks/Sheets/organic.yml`; `blankPaper: Paper` is the entity in `Resources/Prototypes/Entities/Objects/Misc/paper.yml`. The printer adds no container, so the `machine_board` and `machine_parts` containers inherited from `ConstructibleMachine` are enough. It has no `StationAiWhitelist` and no automation slots. The fax sprite's `printing` state is a small overlay (the sheet sliding out), so it does not need the tint.

Printed form paper. Parent `Paper`; layer set as the acquisition slips (`Resources/Prototypes/Entities/Objects/Misc/acquisition_slips.yml`), which put the colourable `acquisition_form_header` mark over the sheet. All states are in `Resources/Textures/Objects/Misc/bureaucracy.rsi`.

```yaml
- type: entity
  parent: Paper
  id: GraveShiftPrintedForm
  name: printed form
  description: A form from a document printer. It means nothing until somebody signs it.
  components:
  - type: Paper
    editingDisabled: true   # decision D3: printed text cannot be rewritten with a pen; blanks, tick boxes, signatures and stamps still work
  - type: Sprite
    layers:
    - state: paper
      color: "#E8E0CC"
    - state: paper_words
      color: "#E8E0CC"
      map: ["enum.PaperVisualLayers.Writing"]
      visible: false
    - state: acquisition_form_header
      color: "#8C3B1F"
    - state: paper_stamp-generic
      map: ["enum.PaperVisualLayers.Stamp"]
      visible: false
  - type: PaperVisuals
    backgroundImagePath: "/Textures/Interface/Paper/paper_background_default.svg.96dpi.png"
    backgroundModulate: "#E8E0CC"
    backgroundPatchMargin: 16.0, 16.0, 16.0, 16.0
    contentMargin: 16.0, 16.0, 16.0, 16.0

- type: entity
  parent: GraveShiftPrintedForm
  id: GraveShiftPrintedFormSecurity
  suffix: Security
  components:
  - type: Sprite
    layers:
    - state: paper
      color: "#E8E0CC"
    - state: paper_words
      color: "#E8E0CC"
      map: ["enum.PaperVisualLayers.Writing"]
      visible: false
    - state: acquisition_form_header
      color: "#6E1A1A"
    - state: paper_stamp-generic
      map: ["enum.PaperVisualLayers.Stamp"]
      visible: false
# ...and the same for Command, Personnel, Legal, Medical, Science, Engineering, Supply, Service, each with its ink colour from 2.4.
```

Everything else comes from `Paper` and `BasePaper`: `PaperComponent`, the paper window, `FaxableObject`, the `Document` and `Paper` tags, `Shreddable`, flammability, 25 units of paper in `PhysicalComposition`. The prototypes have no `content`, so a spawned copy saves identically to its prototype. One entity per department exists because the fax machine re-spawns a copied sheet from its prototype id, so the copy keeps its department mark.

Board, flat-pack, recipe, crate, cargo product, guide entry. Formats copied from `PhotocopierMachineCircuitboard` (`Resources/Prototypes/_Goobstation/Entities/Objects/Devices/Circuitboards/paint.yml`) and its recipe (`_Goobstation/Recipes/Lathes/electronics.yml`), `ShredderFlatpack` (`_Goobstation/Entities/Objects/Devices/flatpack.yml`), `CrateServiceFaxMachine` (`Catalog/Fills/Crates/service.yml`) and `ServiceFaxMachine` (`Catalog/Cargo/cargo_service.yml`).

```yaml
- type: entity
  parent: BaseMachineCircuitboard
  id: GraveShiftDocumentPrinterMachineCircuitboard
  name: document printer machine board
  description: A machine printed circuit board for a document printer.
  components:
  - type: Sprite
    state: service
  - type: MachineBoard
    prototype: GraveShiftDocumentPrinter
    stackRequirements:
      Manipulator: 1
      Glass: 1
      Cable: 2

- type: entity
  parent: BaseFlatpack
  id: GraveShiftDocumentPrinterFlatpack
  name: document printer flatpack
  description: A flatpack used for constructing a document printer.
  components:
  - type: Flatpack
    entity: GraveShiftDocumentPrinter

- type: latheRecipe
  parent: [ BaseCircuitboardRecipe, BaseServiceMachineRecipeCategory ]
  id: GraveShiftDocumentPrinterMachineCircuitboard
  result: GraveShiftDocumentPrinterMachineCircuitboard

- type: entity
  parent: CrateGenericSteel
  id: GraveShiftCrateServiceDocumentPrinter
  name: document printer crate
  description: A flat-packed document printer and a stack of paper to feed it. Signatures not included.
  components:
  - type: EntityTableContainerFill
    containers:
      entity_storage: !type:AllSelector
        children:
        - id: GraveShiftDocumentPrinterFlatpack
        - id: SheetPaper

- type: cargoProduct
  id: GraveShiftServiceDocumentPrinter
  icon:
    sprite: Objects/Misc/bureaucracy.rsi
    state: acquisition_form
  product: GraveShiftCrateServiceDocumentPrinter
  cost: 1500
  category: cargoproduct-category-name-service
  group: market

- type: guideEntry
  id: GraveShiftDocumentPrinter
  name: guide-entry-graveshift-document-printer
  text: "/ServerInfo/_GraveShift/Guidebook/Service/DocumentPrinter.xml"
```

Price scale (`cargo_service.yml`, `cargo_materials.yml`): fax machine crate 2000, bureaucracy crate 1000, paper crate (90 sheets) 185. 1500 sits between the first two. A flat-pack has a static price of 250 (`BaseFlatpack`) and paper is priced at 0.01 per unit, so the crate's contents are worth far less than its cost and `CargoTest.NoCargoOrderArbitrage` holds. `BaseCircuitboardRecipe` costs 100 steel and 500 glass and takes 4 seconds.

Entity names and descriptions stay in the YAML `name:` and `description:` fields, as everywhere in this repository (`EntityPrototypeLocalizationTest.TestNoManualEntityLocStrings` fails if a locale key is written there). Every other player-facing string is a Fluent key.

### 2.11 Locale keys

`document-printer.ftl`, all prefixed `graveshift-document-printer-` (24 keys):

- window: `window-title`, `search-placeholder`, `all-categories`, `category-entry` (`{ $code }`, `{ $name }`), `list-entry` (`{ $code }`, `{ $name }`), `paper-count` (`{ $count }`, `{ $capacity }`), `print-button`, `print-button-busy`, `print-button-no-paper`, `print-button-locked`, `print-button-no-selection`, `fill-from-id`, `id-found` (`{ $name }`, `{ $job }`), `id-missing`;
- popups: `popup-inserted` (`{ $count }`), `popup-full`, `popup-not-blank`, `popup-no-paper`, `popup-busy`, `popup-denied`, `popup-no-id`;
- other: `examine` (`{ $count }`, `{ $capacity }`), `printout-name` (`{ $title }`, `{ $code }`);
- and `guide-entry-graveshift-document-printer`.

`form-common.ftl` (22 keys): `graveshift-form-category-<id>` and `graveshift-form-category-<id>-code` for the ten categories, `graveshift-form-letterhead`, `graveshift-form-footer`.

`forms-<category>.ftl`: three keys per form, `graveshift-form-<cat>-<slug>-name`, `-desc`, `-content` (144 keys).

Total: 190 keys.

### 2.12 Art and sound

Nothing new is drawn or recorded for the default option. All assets are referenced in place, so their licence lines stay untouched.

| Asset | Used for | Source and licence |
|---|---|---|
| `Resources/Textures/Structures/Machines/fax_machine.rsi`, states `icon`, `idle` (4 frames), `printing` (14 frames), 32x32 | the machine: body tinted `#E0B36A`, blinking lights (red when the tray is empty), paper-feed overlay while printing | official, CC-BY-SA-3.0, from TauCetiClassic per its `meta.json` |
| `Resources/Textures/Objects/Misc/bureaucracy.rsi`, states `paper`, `paper_words`, `acquisition_form_header`, `paper_stamp-generic`, `acquisition_form` | the printed form item; cargo product icon | official, CC-BY-SA-3.0 |
| `Resources/Textures/Interface/Paper/paper_background_default.svg.96dpi.png` | paper window background, tinted off-white | official |
| circuit board sprite, state `service` | machine board | from `BaseMachineCircuitboard` |
| flat-pack sprite | flat-pack | default layers of `BaseFlatpack`, coloured from the board's `service` state |
| `/Audio/Machines/printer.ogg` (mono, 4.7 s) | printing; the fax machine uses the same file for its 2.3 s print | official, CC-BY-SA-3.0, /tg/station |
| `/Audio/_Goobstation/Items/handling/paper_drop.ogg` (mono) | loading paper | Goob, already used by `BasePaper` |
| `/Audio/Machines/buzz-sigh.ogg` (mono) | refusal | official, CC-BY-SA-3.0 |

Channel counts were read from the Ogg headers; positional sounds must be mono (`Content.IntegrationTests/Tests/Audio/StereoTest.cs`). `custom_deny.ogg` is avoided because its attribution is CC-BY-NC.

---

## 3. How it meets the existing systems, and what it must not break

### 3.1 Paper (official, with the Starlight paperwork tags and the Delta-V signing)

- The only paper code changed is the one-line index fix in the three tag handlers (2.3). The printer itself only calls `PaperSystem.SetContent` on a freshly spawned sheet.
- Blanks, signature lines and tick boxes are the three tags already allowed in paper text by `Content.Client/RichText/UserFormattableTags.cs` (`FormTagHandler`, `SignatureTagHandler`, `CheckTagHandler` in `Content.Client/_Starlight/UserInterface/RichText/`). Forms use them and `head`, `bold`, `italic`, `bolditalic`, `color`, `mono`, `bullet`, nothing else. **These forms are the first content in the repository to use the three paperwork tags**, so they will be the first real exercise of that code.
- Today's behaviour that shapes the forms and the guidebook page (read in `Content.Shared/Paper/PaperSystem.cs` and `Content.Client/Paper/UI/PaperWindow.xaml.cs`), none of it changed here:
  - Filling a blank needs no pen. The client replaces the n-th `[form]` in the text and sends the whole text back (`PaperWindow.OpenFormDialog`, then `PaperInputTextMessage`, handled by `PaperSystem.OnInputTextMessage`). That handler also clears the entity's description, so a printed form loses its one-line description after the first blank is filled; the name is kept.
  - The "Sign" button writes the identity name and the first mind role (`PaperSystem.GetPlayerSignature`).
  - A tick box is answered once: Blank, Check or Cross (`PaperWindow.OpenCheckDialog`); the tag is replaced by the chosen character.
  - Rubber stamps, and the pen's "Sign" verb (`Content.Server/_DV/Paper/SignatureSystem.cs`, which signs through `PaperSystem.TryStamp`), **finalise** the sheet: `TryStamp` calls `CleanUnfilledTags`, which removes unfilled `[form]` and `[signature]` tags and turns `[check]` into a plain box.
  - `editingDisabled: true` blocks only the pen editor (`PaperSystem.OnInteractUsing`), with "This page was written using tamper-proof ink."; blanks, signatures, tick boxes and stamps are unaffected.
- `PaperComponent.ContentSize` is 10000 characters. The longest form in the first release is under 2500; the sweep test caps forms at 6000.

### 3.2 Fax, folders, clipboards, bins, shredder

- The fax machine copies and sends by spawning the sheet's own prototype and setting content, name, stamps and the `EditingDisabled` flag (`FaxSystem.SpawnPaperFromQueue`). A printed form arrives as the same department-marked, tamper-proof form. Nothing to do.
- Folders, clipboards and paper bins accept the `Document` tag, which every `BasePaper` descendant has.
- The tray refuses anything with writing or stamps, so a filled form cannot be turned back into blank paper. The shredder (`Shreddable` on `BasePaper`) destroys forms.
- Goob's `Photocopier` copies paintings, not paper (`Content.Goobstation.Server/Paint/PhotocopierSystem.cs`); untouched.

### 3.3 Goob's Nanotrasen Representative paperwork

Goob has its own document system for the NTR's tasks (`DocumentTypePrototype`, `RandomDocumentSystem`, the "station report" paper). The printer does not touch it or reuse its prototype kind, and the catalogue has no "station report" form. "Situation report to Central Command" (CMD-04) is an ordinary fax-ready form.

### 3.4 Lathes, research, cargo

- One recipe is added to an existing static pack. No technology is added, so Goob's research tree (unique `position` per technology, `TechnologyPrototypePositionTests`) is not involved.
- Under D1 option B (research first) no new technology is needed either: the recipe line goes into the dynamic pack `ServiceBoards` (listed under `dynamicPacks` of `ServiceTechFab`; check it is also on `CircuitImprinter` before relying on it) and one line is added to `recipeUnlocks` of an existing first-tier service technology in `Resources/Prototypes/Research/civilianservices.yml`. `ResearchTest.AllTechPrintableTest` checks that pairing. This variant was not read in detail; read both files before implementing it.
- One cargo product is added under the existing service category.
- Blank paper still comes from the paper crate (`CrateMaterialPaper`), paper bins and the biogenerator.

### 3.5 Access and ID cards

- Read-only use of `SharedIdCardSystem.TryFindIdCard` (active hand, the entity itself, then the ID slot) and `AccessReaderSystem.FindAccessTags`. No access prototypes are added.
- The ID tick box reads the **card**, not the person. Printing with a stolen or forged ID puts that card's name and job on the form, and the admin log records which name and job were used. Same trust model as doors.
- No emag behaviour in the first release: with every department open there is nothing to unlock. If the owner locks departments (D2 option B or C), add a `GotEmaggedEvent` handler for `EmagType.Access` in the same step, shaped like `Content.Goobstation.Shared/Silicon/Bots/PlantbotSystem.cs`.

### 3.6 Station, clock, alert level

Read-only use of `StationSystem.GetOwningStation`, `GameTicker.RoundId` and `RoundDuration()`, `GlobalTimeManagerComponent.TimeOffset` and `AlertLevelSystem.TryGetLevel`, all in `Content.Shared` at HEAD. The time on a form matches a 24-hour wall clock because it is the same sum `SharedClockSystem.GetClockTime` makes.

### 3.7 Power, construction

Standard `ApcPowerReceiver`, `ActivatableUIRequiresPower`, `Machine` and the `Machine` construction graph. `MachineBoardTest.TestMachineBoardHasValidMachine` requires board and machine to point at each other; they do.

### 3.8 Things that must stay true

1. A spawned `GraveShiftDocumentPrinter`, `GraveShiftDocumentPrinterFilled` and every `GraveShiftPrintedForm*` serialises exactly like its prototype.
2. No `Loc.GetString` call for a form omits a token.
3. No Fluent syntax error enters the form files: a parse error is logged as an error at start-up and fails every integration test, not only ours.
4. Outside text (ID name, ID job, station name, alert level name) always goes through `Sanitize` before it enters paper markup.
5. No button text in the printer window equals "Fill", "Sign" or a tick-box glyph.

---

## 4. Tests

### 4.1 New: `DocumentPrinterInteractionTest : InteractionTest`

`Content.IntegrationTests/Tests/_GraveShift/DocumentPrinter/DocumentPrinterInteractionTest.cs`. Helpers used all exist in `Content.IntegrationTests/Tests/Interaction/InteractionTest.Helpers.cs` (`SpawnTarget`, `Activate`, `SendBui`, `InteractUsing`, `PlaceInHands`, `Interact`, `RunTicks`, `IsUiOpen`, `Comp<T>`) or on `GameTest` (`RunSeconds`). Test prototypes, declared with `[TestPrototypes]`:

```yaml
- type: entity
  parent: GraveShiftDocumentPrinterFilled
  id: DocumentPrinterTestFilled
  components:
  - type: ApcPowerReceiver
    needsPower: false

- type: entity
  parent: GraveShiftDocumentPrinter
  id: DocumentPrinterTestEmpty
  components:
  - type: ApcPowerReceiver
    needsPower: false

- type: entity
  parent: DocumentPrinterTestEmpty
  id: DocumentPrinterTestNine
  components:
  - type: DocumentPrinter
    paperCount: 9

- type: printedFormCategory
  id: DocumentPrinterTestLocked
  name: graveshift-form-category-command        # real keys, so nothing unknown is logged
  code: graveshift-form-category-command-code
  ink: "#000000"
  paper: GraveShiftPrintedForm
  access: [ Command ]

- type: printedForm
  id: DocumentPrinterTestLockedForm
  category: DocumentPrinterTestLocked
  number: 1
  name: graveshift-form-gen-memorandum-name
  description: graveshift-form-gen-memorandum-desc
  content: graveshift-form-gen-memorandum-content

- type: entity
  parent: DocumentPrinterTestFilled
  id: DocumentPrinterTestLockedPrinter
  components:
  - type: DocumentPrinter
    categories: [ DocumentPrinterTestLocked ]
```

| Test | Steps | Assertions |
|---|---|---|
| `PrintConsumesPaperAndSpawnsForm` | `SpawnTarget("DocumentPrinterTestFilled")`; `Activate()`; `SendBui(DocumentPrinterUiKey.Key, new DocumentPrinterPrintMessage("SecArrestRecord", false))`; then `RunSeconds(4)` | UI open after `Activate`; after the message `PaperCount == 59` and `ActiveDocumentPrinterComponent` present on the server; after the wait it is gone and exactly one `GraveShiftPrintedFormSecurity` exists; its `PaperComponent.Content` is not empty, contains `SEC-02`, contains `[form]`, contains neither `{` nor `$`; `FormattedMessage.ValidMarkup(content)` is true; its entity name contains the localized form name |
| `IdToggleFillsNameAndJob` | `PlaceInHands("CaptainIDCard")`; server-side `SharedIdCardSystem.TryChangeFullName(card, "Mara [form] Voss")` and `TryChangeJobTitle(card, "Night Clerk")`; print `PerHiring` with `FillFromId: true` | content contains `Mara (form) Voss` and `Night Clerk`; it does not contain `Mara [form]`; the number of `[form]` occurrences equals that of a copy printed without the ID minus two |
| `IdToggleWithoutIdLeavesBlanks` | print `GenHandover` with `FillFromId: true` and empty hands | printed; the "Handed over by" line contains `[form]` |
| `EmptyTrayDoesNotPrint` | `SpawnTarget("DocumentPrinterTestEmpty")`; `Activate()`; send the print message | no active component, `PaperCount == 0`, no printed form after `RunSeconds(4)` |
| `SecondRequestWhileBusyIsIgnored` | send two print messages back to back | `PaperCount == 59`, and exactly one form exists after the wait |
| `LoadsStackPartially` | `SpawnTarget("DocumentPrinterTestEmpty")`; `InteractUsing("Paper", 30)` | `PaperCount == 60`; the held stack still has 15. (In `InteractionTest` the specifier `"Paper"` resolves to the paper **stack**, because a `StackPrototype` with that id exists) |
| `LoadsLooseSheet` | `InteractUsing("PaperOffice")` on the empty printer | `PaperCount == 1`; the sheet is deleted |
| `RefusesWrittenPaper` | `PlaceInHands("PaperOffice")`, `PaperSystem.SetContent(sheet, "x")` server-side, `Interact()` | `PaperCount == 0`; the sheet still exists and is still held |
| `IgnoresOtherItems` | `InteractUsing("PaperScrap")`, then `InteractUsing("BoxFolderBlue")` | `PaperCount == 0`; both items still exist |
| `DeconstructionReturnsPaper` | `SpawnTarget("DocumentPrinterTestNine")`; server-side raise `MachineDeconstructedEvent` on it | near the printer: paper stack units totalling 2 and exactly 1 loose `Paper` |
| `LockedCategoryNeedsAccess` | `SpawnTarget("DocumentPrinterTestLockedPrinter")`; `Activate()`; print `DocumentPrinterTestLockedForm` with empty hands; then `PlaceInHands("CaptainIDCard")` and print again | first: no active component, `PaperCount == 60`; second: prints, `PaperCount == 59` |
| `UnpoweredPrinterDoesNotOpen` | `SpawnTarget("GraveShiftDocumentPrinter")` (real prototype, no power); `Activate()` | `IsUiOpen(DocumentPrinterUiKey.Key)` is false |

`BoxFolderBlue` is an example id; use any folder prototype present in `folders.yml`.

### 4.2 New: `PrintedFormCatalogueTest : GameTest`

`Content.IntegrationTests/Tests/_GraveShift/DocumentPrinter/PrintedFormCatalogueTest.cs`, server side (shape of `Content.IntegrationTests/Tests/Localization/LocalizedDatasetPrototypeTest.cs`), over every `PrintedFormPrototype` and `PrintedFormCategoryPrototype`, using a spawned `GraveShiftDocumentPrinter` for the letterhead and footer:

- `AllFormsCompose`: for each form, `BuildFormText(printer, form, sampleContext)` with a fixed context (station `Test Station`, date `01.01.3000`, time `12:00`, shift `1`, alert `Green`, name and job set to the blank). Assert: not empty; at most 6000 characters; no `{`, `}` or `$` left; `FormattedMessage.ValidMarkup` is true; every tag name found by walking `FormattedMessage.FromMarkupOrThrow(text).Nodes` is one of `head`, `bold`, `italic`, `bolditalic`, `color`, `mono`, `bullet`, `form`, `signature`, `check`; the text contains at least one `[form]` or `[signature]`. The framework's "no errors logged" check also catches a missing Fluent variable.
- `FormNumbersAreUnique`: no two forms share (category, number); numbers are 1 to 99.
- `EveryCategoryIsUsable`: each category has at least one form, and its `Paper` entity prototype has `PaperComponent`.
- `ContextWithoutStationIsBlank`: `GetFormContext` for a printer on a test map with no station gives `Station == "[form]"` and `Alert == "[form]"`.
- `SanitizeRemovesMarkup`: `Sanitize("a[form]b\\")` is `a(form)b`; `Sanitize(null)` and `Sanitize("  ")` are `[form]`.

### 4.3 Existing tests that will exercise the feature

| Test | What it checks for us |
|---|---|
| YAML linter (`Content.YAMLLinter`) | every `LocId`, `ProtoId`, `EntProtoId` and colour in the new YAML, including all 144 form keys and the machine's `letterhead`, `footer`, `paperStack`, `blankPaper` |
| `PrototypeSaveTest` | the printer, its filled variant, board, flat-pack, crate and the ten form papers save identically to their prototypes |
| `EntityTest` (spawn and delete every entity) | start-up and deletion of the printer and form papers |
| `MachineBoardTest.TestMachineBoardHasValidMachine` | board and machine point at each other |
| `LatheTest.AllLatheRecipesValidTest`, `TestLatheRecipeIngredientsFitLathe` | the board recipe |
| `MaterialArbitrageTest` | board recipe and machine construction cost |
| `CargoTest.NoCargoOrderArbitrage` | crate contents are worth less than 1500 |
| `GuideEntryPrototypeTests`, `DocumentParsingTest` | the guidebook page parses |
| `EntityPrototypeLocalizationTest.TestNoManualEntityLocStrings` | entity names and descriptions |
| `StaticFieldValidationTest` | the static `PaperTag` id |
| `StereoTest` | positional sounds are mono |
| `StartupErrorsTest` and every other integration test | no Fluent parse error in the new FTL files |

---

## 5. Implementation plan

Each step compiles on its own and leaves the linter and the tests green.

1. **Prototype kinds, categories, form paper.** Add the two prototype classes. Add `printed_forms.yml` (base form and nine children), `categories.yml` (all ten) and `form-common.ftl` (category names and codes, letterhead, footer). Build; run the YAML linter, `PrototypeSaveTest`, `EntityTest`.
2. **Components, enums, message.** Add the two components and `DocumentPrinterUi.cs`. Add `SharedDocumentPrinterSystem` with `Initialize`, examine, paper loading and appearance, plus empty server and client subclasses. Build.
3. **Machine entity.** Add `document_printer.yml` (machine and filled variant) without the `UserInterface`, `ActivatableUI`, `ActivatableUIRequiresPower`, `Machine` and `GuideHelp` components yet, and the examine and loading strings in `document-printer.ftl`. In game: spawn it, load paper both ways, examine it. Run `PrototypeSaveTest` and `EntityTest`.
4. **Printing.** Add `TryPrint` and the helpers to the shared system; add `Update`, text composition, `SpawnPrintout` and the deconstruction handler to the server system. Add the three sample forms (SEC-02, PER-01, GEN-04) and GEN-01 Memorandum (the tests use it) with their prototypes and FTL. Add `PrintedFormCatalogueTest`.
5. **Window.** Add the BUI, the window and the client system, then the `ActivatableUI`, `ActivatableUIRequiresPower`, `UserInterface` and `ESForcedFacingUi` components on the machine, and the window strings. Add `DocumentPrinterInteractionTest`.
6. **Paper window fix.** In game, print two forms, open both, click Fill in each. If the second window fills the wrong blank (expected), apply the one-line change to the three tag handlers (2.3) and repeat.
7. **Obtaining it.** Board (and the `Machine` component on the printer), flat-pack, recipe, the one-line pack edit, crate, cargo product, the one-line locker edit. Run `MachineBoardTest`, `LatheTest`, `MaterialArbitrageTest`, `CargoTest`.
8. **Guidebook.** `DocumentPrinter.xml`, the guide entry, the one-line `service.yml` edit, `GuideHelp` on the machine.
9. **Catalogue.** Write the remaining 44 forms one department per commit (prototype file and FTL file together). Before each commit run a check that no line in the form files matches `^\s+\[` (a line that starts with a tag must be written `{"["}tag]`). The catalogue test and the linter check each batch; the owner reads each FTL file as plain text.
10. **Only if chosen by the owner.** Department locks (YAML `access:` lines plus the emag handler), original sprite (section 11), research gating (3.4).

---

## 6. Risks and open technical questions

1. **Fluent line starts.** In a multi-line Fluent message a line may not begin with `[`, `*` or `.`. Almost every form line begins with a tag, so each is written `{"["}bold]...`, the idiom Goob uses in `Resources/Locale/en-US/_Goobstation/paper/station-report.ftl` (no locale file at HEAD has a continuation line starting with a tag). One forgotten line is a parse error that fails every integration test. Mitigation: step 9's grep check and one department per commit.
2. **The paperwork tags have never carried real content.** `[form]`, `[signature]` and `[check]` are a Starlight port with no user in this repository until now. One bug was found by reading (2.3); more may appear in play (layout of many inline buttons on a long sheet, two people filling at once). If they prove unreliable, the fallback is to replace `BlankField` and the three tags with underscore lines in the FTL files; the machine and catalogue are unaffected.
3. **Inherited weaknesses, not introduced here.** `PaperSystem.OnInputTextMessage` accepts whatever text a client sends when "filling a blank": it checks neither `EditingDisabled`, nor that only a tag changed, nor stamps. Tamper-proof forms (D3 option A) are tamper-proof against honest clients only. The Sign button writes the first mind role, which for a non-crew antagonist is the antagonist role name. Hardening `OnInputTextMessage` would be a separate change.
4. **Upstream merges.** If a future merge drops or renames the Starlight tags, forms would show raw tags. The blank is one constant and the catalogue test lists the allowed tags in one place.
5. **Prediction.** Only the start of a job and paper loading are predicted, with the same calls the smart fridge uses. If loading mispredicts for stacks (for example the held stack flickering), make step 4 of `OnInteractUsing` server-only behind `_net.IsServer`; the tray count still arrives by component state.
6. **`[Access]` on the components.** Server and client subclasses write fields of components marked `[Access(typeof(SharedDocumentPrinterSystem))]`. This is the usual pattern (smart fridge, microwave). If the analyzer objects to a specific write, move it into a protected method of the shared class.
7. **Real clock in the date.** The date comes from `DateTime.UtcNow`. Tests never assert its value. A round crossing midnight UTC shows two dates.
8. **Tinted fax sprite may be mistaken for a fax machine** by new players (D7 option B removes the doubt at the cost of plainer art).
9. **Two Space Law documents exist and disagree.** The registered guidebook page is `Resources/ServerInfo/Guidebook/ServerRules/SpaceLaw/SpaceLaw.xml` (entry in `Resources/Prototypes/Guidebook/rules.yml`). The first designer reported a second, unregistered file `Resources/ServerInfo/Guidebook/Security/SpaceLaw.xml` that differs on sentencing; that second file was not re-read in this pass. The forms follow the **registered** page, which was re-read: Warden, then Head of Security, then highest-ranking Command member; stackable charges; no brig time above ten minutes.
10. **Form text will age.** Forms quote rules. If the owner changes Space Law or the SOP pages, the matching form must be edited. Section 8 lists the rule each form leans on.
11. **Parallel features** also create `_GraveShift` folders and may append to the same data files; conflicts should be limited to those single lines.
12. **Language of printed text.** Text is composed on the server in the server's culture and baked into the sheet, like every pre-written paper. Fine while only `en-US` exists.
13. **Glyphs.** The letterhead rule uses `─` (the box-drawing character Goob's station report already prints on paper) and the reference line uses `/` as separator, to stay inside what the paper fonts are known to render. Check the monospace line in game once.
14. **Round number on paper.** The shift number is the server's round id, which players already see in the lobby and at round end.

---

## 7. Owner decisions

Seven choices only the owner can make. Each is a data or text change of a few lines; none blocks the start of implementation.

### D1. How should a crew get a document printer?

- **A. Everywhere from the start (recommended).** The machine board is printable from round start at the circuit imprinter and the service techfab, Cargo sells a crate for 1500, and the Head of Personnel's locker holds one flat-packed printer. *Consequence:* every round on every map has paperwork from the first minute, with no mapping work.
- **B. Research first.** The board needs a first-tier service research before it can be printed; Cargo still sells the crate; nothing in the HoP's locker. *Consequence:* early in a round there are no forms unless Cargo pays for a printer, and Science decides how fast they spread.
- **C. Cargo and mapping only.** No board; printers come from the crate or from being placed on the map. *Consequence:* a station whose map has no printer depends on Cargo's budget for every form.

*Why A:* forms are flavour and procedure, not power. Hiding them behind research or money only means most rounds never see them.

### D2. Who may print which forms?

- **A. Anyone may print any form (recommended).** *Consequence:* a warrant is worth exactly as much as the signature and stamp on it; fake and prank paperwork are part of the game; nobody meets "access denied" at the printer.
- **B. Command and Security forms need a Command or Security ID; the rest is open.** *Consequence:* warrants and orders are harder to fake (an antagonist needs a stolen ID or an emag), but an ordinary crew member cannot print a blank incident report to hand in.
- **C. Every department's forms need that department's ID (General and Legal stay open).** *Consequence:* the most controlled; in practice each department needs its own printer and the HoP's desk cannot serve everyone.

*Why A:* authority in this game sits in stamps, signatures and IDs, not in who owns the stationery. The lock is one line of YAML per department, so B or C can be switched on later.

### D3. Can the printed wording of a form be rewritten with a pen?

- **A. No: tamper-proof ink (recommended).** Only blanks, tick boxes, signature lines and stamps can change. *Consequence:* what the printer printed (station, time, title, fixed wording) can be trusted; a forger has to print and fill a new sheet; free-hand notes go on a separate memo.
- **B. Yes: a pen opens the whole text, as on plain paper.** *Consequence:* complete freedom, including changing a warrant after it was signed, and anyone editing sees the raw formatting tags.

*Why A:* the blanks already take any text, so nothing is lost, and a form that can be silently rewritten is not worth stamping. Cargo's acquisition slips already follow this rule.

### D4. Should the first release include joke forms?

- **A. Yes, both (recommended):** "Haunting report" (GEN-98) and "Request for relief crew" (GEN-99), at the end of the General list. *Consequence:* two forms carry the server's premise in a dry way; every other form stays serious.
- **B. No joke forms.** *Consequence:* the printer is strictly a work tool and the catalogue has 46 forms.
- **C. Only "Request for relief crew".** *Consequence:* keeps the one that states the premise ("relief is not scheduled") and drops the sillier one.

*Why A:* the branding document asks for humour that comes from tired people making do. The relief form's full text is in section 9.6 to judge.

### D5. What date should forms show?

- **A. Shift number, station clock, and the real date one thousand years ahead (recommended).** Example: "Shift 4127 / 22.12.3026 / 02:41". *Consequence:* matches the paperwork Goob already generates; the setting's year becomes "today plus 1000".
- **B. Shift number and station clock only.** Example: "Shift 4127 / 02:41". *Consequence:* the lore never commits to a calendar year; forms from different rounds are told apart by shift number alone.
- **C. A fixed lore year chosen by the owner, with the real day and month.** *Consequence:* the setting gets an official year, which then has to be kept consistent everywhere else.

*Why A:* an in-game date was asked for, and this is the only date convention the code base has. Year offset and date format are two fields on the machine.

### D6. Which house style should the letterhead and footer carry?

- **A. "Last Light" with roster touches (recommended).** Station name as letterhead, footer "A form is only paper until somebody signs it. Keep the lights on.", and "roster" and "clock out" wording in the personnel forms. *Consequence:* warm, dry and tired, as the branding document recommends.
- **B. "Dead Man's Roster".** Footer "Sign the roster.", darker gallows wording in more forms. *Consequence:* stronger identity, grimmer paperwork.
- **C. Neutral.** No motto; the footer only repeats the form number. *Consequence:* nothing to redo if the brand changes, but the forms have no voice.

*Why A:* the samples in section 9 are written this way. Letterhead and footer are two locale strings shared by every form.

### D7. What should the machine look like?

- **A. A recoloured fax machine (recommended).** The official fax machine sprite with a warm amber tint. *Consequence:* ready today and as good-looking as the machines around it, but at a glance it resembles a fax machine.
- **B. An original simple sprite drawn by a script.** Specified pixel by pixel in section 11. *Consequence:* unmistakably its own machine in the brand colours, but plainer than hand-drawn sprites.

*Why A:* nobody on the project draws sprites, and a tint is what the game does for the Central Command fax.

### Defaults settled without asking (all easy to change)

| Default | Value | Where it lives |
|---|---|---|
| Tray capacity | 60 sheets | `paperCapacity` |
| Cost of a form | 1 sheet | code |
| Worth of a material sheet | 4 printable sheets | `sheetsPerStackUnit` |
| Print time | 2.3 seconds, one job at a time | `printDelay` |
| New, built or flat-packed printers | start empty | prototype |
| Mapper variant | starts with 60 sheets | `GraveShiftDocumentPrinterFilled` |
| Cargo crate | 1500; flat-pack and one full paper stack (30 sheets, 120 forms) | cargo product |
| Machine board parts | 1 manipulator, 1 glass, 2 cable | board |
| Board recipe cost | the standard circuit board recipe | `BaseCircuitboardRecipe` |
| Power draw | 100 W | `ApcPowerReceiver` |
| ID tick box | off each time the window opens | window |
| Station AI | cannot use it remotely; cyborgs can use it by hand | no `StationAiWhitelist` |
| Paper on deconstruction | returned; lost if the machine is smashed | server system |
| Getting paper back out | only by taking the machine apart | no Eject button |
| Printed sheet look | off-white `#E8E0CC`, header mark in the department ink | `printed_forms.yml` |
| Name of a printed sheet | "Form name (CODE)" | locale |
| Form numbers | two digits per department; joke forms are 98 and 99 | form prototypes |
| Department inks | table in 2.4 | `categories.yml` |
| Guidebook page | under Service | `service.yml` |
| Form length | under 2500 characters | house style |

### Estimated size

- C#: 10 files and one XAML file, about 700 lines (prototype kinds 70, components and UI types 110, shared system 220, server 150, client 150 including XAML).
- Prototypes: 2 new kinds; 10 categories and 48 forms; 15 entity prototypes (2 machines, 10 form papers, board, flat-pack, crate), 1 lathe recipe, 1 cargo product, 1 guide entry.
- Locale: 190 keys in 12 files; the form bodies are about 1300 lines of text.
- Guidebook: 1 page. Art and audio: none (5 small PNG files only under D7 option B).
- Tests: 2 files, 17 test methods, about 400 lines.
- Edits to existing files: 3 single data lines and 3 single code lines.

---

## 8. Form catalogue for the first release (48)

"Leans on" names the rule a form must agree with (the clauses were re-read in this pass except where section 13 says otherwise). Unless a path is given, file names are under `Resources/ServerInfo/_Goobstation/Guidebook/SoP/`; "Space Law" is the registered page `Resources/ServerInfo/Guidebook/ServerRules/SpaceLaw/SpaceLaw.xml` and its crime list `SLCrimeList.xml`.

### General (GEN)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| GEN-01 | `GenMemorandum` | Memorandum | A short written message from one person or department to another. | sender | none |
| GEN-02 | `GenFaxCover` | Fax cover sheet | The first page of a fax: who sends it, who should read it, how many pages follow, how urgent it is. | sender | fax machines |
| GEN-03 | `GenConduct` | Complaint or commendation | Reports a crew member's conduct, bad or good, to their Head of Staff and records what was done about it. | reporter; Head of Staff | `StandardProcedures/FiringDemotion.xml`, causes |
| GEN-04 | `GenHandover` | Shift handover note | Tells whoever takes over a post what state it is in, what is dangerous and what was left unfinished. | both parties | none |
| GEN-05 | `GenRosterSheet` | Roster sign-in sheet | Ten numbered signature lines for a muster, a meeting or a show of hands. | everyone present | none |
| GEN-98 | `GenHaunting` | Haunting report | Joke form. Reports a suspected haunting to the Chaplain, after ruling out the ventilation. | witness; Chaplain | none |
| GEN-99 | `GenRelief` | Request for relief crew | Joke form. A formal request to be relieved; the reply is pre-printed. | applicant | none |

### Command (CMD)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| CMD-01 | `CmdActingHead` | Appointment of acting head of staff | Names an acting Head of Staff and records the "Acting" title for their ID. | Captain or Acting Captain | `StandardProcedures/HiringTransfers.xml` 2, 5 |
| CMD-02 | `CmdSuccession` | Command succession record | Records who became Acting Captain, their place in the succession list, and who was passed over and why. | new Acting Captain; one other Head | `StandardProcedures/CommandSuccession.xml` |
| CMD-03 | `CmdNoConfidence` | Vote of no confidence tally | The third party's count of a vote to remove a member of Command, with the reason and the result. | third party | `StandardProcedures/FiringDemotion.xml`, Vote of No Confidence |
| CMD-04 | `CmdSitrep` | Situation report to Central Command | A fax-ready summary of the station's state: alert level, losses, threats, what is being asked for. | Captain or senior officer | `Jobs/Command/NanotrasenRepSOP.xml`, Resources 1 (the fax line to Central Command) |
| CMD-05 | `CmdAiLawChange` | AI law change authorisation | Records the approval of the Captain and a second Head before the AI's laws are changed, with the exact new wording. | Captain; second Head; Research Director | `Jobs/Command/ResearchDirectorSOP.xml`, Green Alert 5 |

### Personnel (PER)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| PER-01 | `PerHiring` | Hiring and transfer request | Asks for a crew member to be hired into, or moved to, a job, with the approval of the Head of Staff who would receive them. | receiving Head; HoP | `StandardProcedures/HiringTransfers.xml` 1 to 5; `Jobs/Command/HeadOfPersonnelSOP.xml` 1 |
| PER-02 | `PerAccessChange` | Access change request | Asks for extra access on an ID, with the approval of the Head who owns that area. | owning Head; HoP | `Jobs/Command/HeadOfPersonnelSOP.xml` 2 |
| PER-03 | `PerDismissal` | Notice of dismissal or demotion | Tells a crew member they are dismissed or demoted, why, and what happens to their ID and access. | Head of Staff or Captain; HoP | `StandardProcedures/FiringDemotion.xml` 1 to 5; `Jobs/Command/HeadOfPersonnelSOP.xml` 4 |
| PER-04 | `PerReplacementId` | Replacement ID request | Asks for a new ID after loss or destruction, with someone vouching for the holder. | witness or Head; HoP | none |
| PER-05 | `PerClockOut` | Clock-out declaration | Records that someone is leaving their post before the shift ends, who covers it and what was handed back. | crew member; their Head | none |

### Legal (LAW)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| LAW-01 | `LawWitnessStatement` | Witness statement | One witness's account of what they saw, in their own words. | witness; person taking it | none |
| LAW-02 | `LawRepresentation` | Request for legal representation | A detained person's request for a lawyer, with the time it was made and who was told. | detained; officer | Space Law, Treatment of Prisoners |
| LAW-03 | `LawSentenceReview` | Sentence review request | Asks the Warden, Head of Security or Captain to look again at a sentence, with the grounds. | detained or lawyer; reviewer | Space Law, Sentencing |
| LAW-04 | `LawAgreement` | Crew agreement | A plain contract between two parties: what each promises, until when, and who witnessed it. | both parties; witness | none |

### Security (SEC)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| SEC-01 | `SecIncident` | Incident report | What happened, where, when, who was involved and what was done. | reporting officer | none |
| SEC-02 | `SecArrestRecord` | Arrest and sentencing record | Records who was detained, on what charges, the sentence given and who signed for it. | arresting officer; sentencing authority | Space Law, Sentencing; `Legal/PunishmentsSOP.xml` |
| SEC-03 | `SecSearchWarrant` | Search warrant | Authorises a search of a named person or place on Green alert, or a search for implants. | Captain or Head of Security | `Legal/SearchesSOP.xml` 1, 7; Space Law, Searches |
| SEC-04 | `SecArrestWarrant` | Arrest warrant | Orders the arrest of a named person on listed charges. | Warden, Head of Security or Captain | Space Law crime list |
| SEC-05 | `SecConfiscation` | Confiscated property receipt | Lists what was taken from someone, why, where it is kept and whether it will be returned. | officer; owner (optional) | `Legal/PunishmentsSOP.xml` 2, 8; Space Law, Searches |
| SEC-06 | `SecWeaponPermit` | Weapon permit | Allows a named person to carry a named weapon, for a stated reason and time. | Captain, Head of Security or Warden | none directly (the miner and salvager SOP pages only limit found weapons to self-defence) |
| SEC-07 | `SecPermaOrder` | Permanent confinement order | Orders permanent confinement, with the grounds and the checklist for carrying it out. | sentencing authority; Captain | `Legal/PermaBrigSOP.xml`; Space Law |
| SEC-08 | `SecExecutionOrder` | Execution order | The Captain's authorisation of an execution, with the charges, the method and the witnesses. | Captain, or the chain of command | `Legal/ExecutionSOP.xml` 8; Space Law, Execution |

### Medical (MED)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| MED-01 | `MedTreatment` | Patient treatment record | What a patient came in with, what was done and what they must do next. | treating doctor | none |
| MED-02 | `MedSurgeryConsent` | Surgery consent | The patient's agreement to a named operation after hearing its risks. | patient; surgeon | none |
| MED-03 | `MedPrescription` | Prescription | Orders a named medicine, dose and duration for a named patient. | doctor or chemist | none |
| MED-04 | `MedDeathCertificate` | Death certificate | Records who died, when, of what, whether revival was tried and where the body went. | doctor; Chief Medical Officer | none |
| MED-05 | `MedQuarantine` | Quarantine notice | A notice for a door: what is inside, who may enter, and when it will be reviewed. | Chief Medical Officer or senior doctor | none |

### Science (SCI)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| SCI-01 | `SciAnomalyReport` | Anomaly and artifact report | Records what was found, how it behaves, how it is contained and who is responsible for it. | scientist; Research Director | none |
| SCI-02 | `SciCyborgConsent` | Cyborgification consent | A person's consent to have their brain placed in a cyborg; Robotics keeps it safe. | donor; roboticist | `Jobs/Science/RoboticistSOP.xml`, Green Alert 4 |
| SCI-03 | `SciMechAuthorisation` | Combat mech authorisation | Permission to build a combat mech, with the promise to deliver it to the Armory. | Captain or Head of Security; Research Director | `Jobs/Science/RoboticistSOP.xml`, Green Alert 1, Blue Alert 2 |

### Engineering (ENG)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| ENG-01 | `EngWorkOrder` | Work order | Asks Engineering for a repair or a build, with place and urgency, and records its completion. | requester; engineer | none |
| ENG-02 | `EngBuildingPermit` | Building permit | The Chief Engineer's permission for a named person to build in, or alter, a named area. | Chief Engineer | `Jobs/Command/ChiefEngineerSOP.xml` 7 |
| ENG-03 | `EngCondemned` | Condemned area notice | A notice for a door: the area is condemned, why, and who may still enter. | Chief Engineer | `Jobs/Command/ChiefEngineerSOP.xml` 6 |
| ENG-04 | `EngEngineLog` | Engine inspection log | A list of engine checks, one line every thirty minutes: time, state, fuel, initials. | engineers on watch | `Jobs/Engineering/StationEngineerSOP.xml` 3 |

### Supply (SUP)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| SUP-01 | `SupRequisition` | Requisition slip | Asks Cargo to order something for a department, with the reason and the Head's approval. | requester; Head of Staff; Quartermaster | `Jobs/Command/QuartermasterSOP.xml` 5; `Jobs/Cargo/CargoTechSOP.xml` 6, 7, 8 |
| SUP-02 | `SupRestrictedOrder` | Restricted order authorisation | Approval for an order Cargo may not place on its own word, such as security gear or an engine crate. | Head of Security or Captain (security gear); Chief Engineer (engine crate); Quartermaster | `Jobs/Command/QuartermasterSOP.xml` 4, 6; `Jobs/Cargo/CargoTechSOP.xml` 2 |
| SUP-03 | `SupSalvageLog` | Salvage expedition log | Who went out, where to, when they are due back and what they brought home. | salvage lead; Quartermaster | none |

### Service (SRV)

| No. | id | Name | Purpose | Signed by | Leans on |
|---|---|---|---|---|---|
| SRV-01 | `SrvKitchenOrder` | Kitchen and bar order | A written order for food or drink for a department or an event, with numbers and a time. | requester; chef or bartender | none |
| SRV-02 | `SrvCropPermit` | Controlled crop permit | Permission to hand out experimental plants, or to grow poisons on request. | Head of Personnel (plants); Captain or Head of Security (poisons) | `Jobs/Service/BotanistSOP.xml` 1, 3, 5 |
| SRV-03 | `SrvFuneral` | Funeral and final wishes record | A person's wishes for their body and belongings, or the record of a funeral held. | the person or a witness; Chaplain | none |
| SRV-04 | `SrvPressAccess` | Press access authorisation | Lets a Reporter into a named secure area for a stated time and purpose. | Captain or the area's Head | `Jobs/Service/ReporterSOP.xml` 4 |

### Candidates for a second wave (not in the first release)

Lost and found record; alert level change record; custody transfer of command items; new hire screening record; complaint against Security; parole and release terms; armory issue log; detective's case file; psychological evaluation; restricted chemical authorisation (`Jobs/Command/ChiefMedicalOfficerSOP.xml` 3, `Jobs/Medical/ChemistSOP.xml` 1, 2); cloning and revival record; autopsy report; hazardous test notice; research project log; atmospherics change record; damage and breach report; export manifest; delivery receipt; standing order; public notice; janitorial request; venue booking; kitchen remains authorisation (`Jobs/Service/ChefSOP.xml` 1).

---

## 9. House style and three complete sample forms

### 9.1 Rules of the house style

1. **Letterhead (shared by every form).** The station's name in bold in the department's ink; the title as a second-level heading; one monospace reference line with form number, shift number, date and time; a rule in the department's ink.
2. **Body.** Short numbered sections with bold capital headings. One field per line, written "Label: " followed by a blank. Choices are tick boxes. Lists use the bullet tag.
3. **One reminder per section at most.** Where a rule must be remembered, one italic sentence under the heading says it in plain words, without legal language, and names the other form to use by its number.
4. **Sign-off is always the last numbered section**, one line per signer, naming the role.
5. **Filing line.** The last line of the body, in italics, says who keeps the original.
6. **Footer (shared).** A rule and one italic line.
7. **Voice.** Plain and short. Jobs are called what the ID cards call them. Dry understatement is allowed once per form, usually in the filing line. No jokes at the expense of the person the form is about. No corporate boilerplate.
8. **Length.** About thirty lines; under 2500 characters.
9. **Ink.** Dark colours only. The brand's amber and green are for lights, never for text on paper.
10. **Outside text is never trusted.** Station, alert level, name and job arrive already sanitised (no square brackets, no backslashes); form text itself must never build a tag out of a token other than `{ $accent }`.
11. **Whose ID.** The name and job tokens always stand for the person who prints the form for themselves: the arresting officer, the applicant, the person handing over. The purpose line of each form says who that is.

### 9.2 Shared letterhead and footer (`form-common.ftl`)

A line of a multi-line Fluent message cannot begin with `[`, so a line that starts with a tag is written `{"["}tag]`. This is the only unusual thing about the files. The rule line uses the box-drawing character Goob's station report already prints on paper.

```ftl
# SPDX-License-Identifier: AGPL-3.0-or-later

# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent

graveshift-form-letterhead =
    {"["}color={ $accent }][bold]{ $station }[/bold][/color]
    {"["}head=2]{ $title }[/head]
    {"["}mono]Form { $code }  /  Shift { $shift }  /  { $date }  /  { $time }[/mono]
    {"["}color={ $accent }]────────────────────────────[/color]

graveshift-form-footer =
    {"["}color={ $accent }]────────────────────────────[/color]
    {"["}italic]A form is only paper until somebody signs it. Keep the lights on.[/italic]

graveshift-form-category-security = Security
graveshift-form-category-security-code = SEC
```

### 9.3 Sample 1: SEC-02 Arrest and sentencing record (`forms-security.ftl`)

Agrees with the registered Space Law page (Sentencing: the Warden, then the Head of Security, then the highest-ranking member of Command; separate charges add up; no timed sentence above ten minutes. Treatment Of Prisoners: medical care, and legal counsel if requested and available) and with `Legal/PunishmentsSOP.xml` (2 and 9: the detained keeps uniform, headset, PDA and shoes and anything vital; 3: timer set and charges declared; 4: cuffs removed; 8: searched items returned unless contraband). Printed by the arresting officer.

```ftl
graveshift-form-sec-arrest-record-name = Arrest and sentencing record
graveshift-form-sec-arrest-record-desc = Records who was detained, on what charges, the sentence given and who signed for it. Printed by the arresting officer.
graveshift-form-sec-arrest-record-content =
    {"["}bold]1. THE DETAINED[/bold]
    Name: [form]
    Job on ID: [form]
    Detained at (place and time): [form]

    {"["}bold]2. ARRESTING OFFICER[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]3. CHARGES[/bold]
    {"["}italic]Write the Space Law code and name of each charge, for example "I-II Petty Theft" or "III-I Assault/Battery", and the time given for it.[/italic]
    Charge 1: [form]
    Charge 2: [form]
    Charge 3: [form]
    Evidence and witnesses: [form]

    {"["}bold]4. SENTENCE[/bold]
    {"["}italic]Times for separate charges add up, but no timed sentence may run longer than ten minutes. Past that point the answer is form SEC-07, not a longer timer.[/italic]
    Total time, in minutes: [form]
    {"["}check] Released with a warning
    {"["}check] Timed sentence in a cell
    {"["}check] Referred for permanent confinement (attach SEC-07)
    Sentenced by: [form]
    {"["}italic]Sentencing belongs to the Warden. With no Warden, the Head of Security. With neither, the highest-ranking member of Command.[/italic]

    {"["}bold]5. BEFORE THE CELL DOOR CLOSES[/bold]
    {"["}check] The charges were read out to the detained
    {"["}check] Searched, and anything taken is listed on a receipt (SEC-05)
    {"["}check] Kept their uniform, headset, PDA and shoes, and whatever they need to stay alive
    {"["}check] Injuries treated, or a medic called
    {"["}check] Told they may ask for a lawyer
    {"["}check] Cell timer set and cuffs removed

    {"["}bold]6. SIGNATURES[/bold]
    Arresting officer: [signature]
    Sentencing authority: [signature]
    Detained (optional): [signature]

    {"["}italic]The Warden keeps the original. The detained may ask for a copy.[/italic]
```

What the reader sees when a Security Officer prints it with the ID box ticked (Fill and Sign buttons shown in angle brackets, tick-box buttons as `[ ]`):

```
Waystation Ember                                    (bold, dark red)
Arrest and sentencing record                        (large heading)
Form SEC-02  /  Shift 4127  /  22.12.3026  /  02:41 (monospace)
────────────────────────────                        (dark red)

1. THE DETAINED
Name: <Fill>
Job on ID: <Fill>
Detained at (place and time): <Fill>

2. ARRESTING OFFICER
Name: Mara Voss
Job: Security Officer

3. CHARGES
Write the Space Law code and name of each charge, for example
"I-II Petty Theft" or "III-I Assault/Battery", and the time given for it.
Charge 1: <Fill>
Charge 2: <Fill>
Charge 3: <Fill>
Evidence and witnesses: <Fill>

4. SENTENCE
Times for separate charges add up, but no timed sentence may run longer
than ten minutes. Past that point the answer is form SEC-07, not a longer timer.
Total time, in minutes: <Fill>
[ ] Released with a warning
[ ] Timed sentence in a cell
[ ] Referred for permanent confinement (attach SEC-07)
Sentenced by: <Fill>
Sentencing belongs to the Warden. With no Warden, the Head of Security.
With neither, the highest-ranking member of Command.

5. BEFORE THE CELL DOOR CLOSES
[ ] The charges were read out to the detained
[ ] Searched, and anything taken is listed on a receipt (SEC-05)
[ ] Kept their uniform, headset, PDA and shoes, and whatever they need to stay alive
[ ] Injuries treated, or a medic called
[ ] Told they may ask for a lawyer
[ ] Cell timer set and cuffs removed

6. SIGNATURES
Arresting officer: <Sign>
Sentencing authority: <Sign>
Detained (optional): <Sign>

The Warden keeps the original. The detained may ask for a copy.
────────────────────────────
A form is only paper until somebody signs it. Keep the lights on.
```

### 9.4 Sample 2: PER-01 Hiring and transfer request (`forms-personnel.ftl`)

Agrees with `StandardProcedures/HiringTransfers.xml`: the receiving department's Head of Staff authorises (1, and `Jobs/Command/HeadOfPersonnelSOP.xml` 1); an acting Head of Staff is appointed with the approval of the Captain or Acting Captain (2), which is why a department with no Head is sent to form CMD-01 first; Nanotrasen Representative and Blueshield Officer only through Central Command (3); Security and Command hires are mindshielded and checked (4); new Command promotions carry "Acting" (5). Printed by the applicant.

```ftl
graveshift-form-per-hiring-name = Hiring and transfer request
graveshift-form-per-hiring-desc = Asks for a crew member to be hired into, or moved to, a job, with the approval of the Head of Staff who would receive them. Printed by the applicant.
graveshift-form-per-hiring-content =
    {"["}bold]1. WHO IS MOVING[/bold]
    Name: { $name }
    Job now: { $job }
    Job asked for: [form]
    Department: [form]
    {"["}check] New hire
    {"["}check] Transfer from another department
    {"["}check] Promotion inside the department
    {"["}check] Cover for this shift only

    {"["}bold]2. WHY[/bold]
    Reason, and any experience that counts: [form]

    {"["}bold]3. THE RECEIVING DEPARTMENT[/bold]
    {"["}italic]Nobody joins a department without the approval of its Head of Staff. A department with no Head needs one appointed by the Captain or Acting Captain first (form CMD-01).[/italic]
    {"["}check] Approved
    {"["}check] Refused
    Conditions, or the reason for refusing: [form]
    Head of Staff: [signature]

    {"["}bold]4. SECURITY AND COMMAND POSTS ONLY[/bold]
    {"["}check] Mindshield implanted
    {"["}check] Checked for implants, contraband and suspicious radios
    Checked by: [signature]
    {"["}italic]A newly promoted Head of Staff is "Acting" on their ID and needs the approval of the Captain or Acting Captain. Nanotrasen Representative and Blueshield Officer are appointed by Central Command alone; this form cannot do it.[/italic]

    {"["}bold]5. HEAD OF PERSONNEL[/bold]
    {"["}check] ID updated with the new job and access
    {"["}check] The old department has been told
    Processed by: [signature]

    {"["}italic]The Head of Personnel keeps the original. The new department gets a copy.[/italic]
```

### 9.5 Sample 3: GEN-04 Shift handover note (`forms-general.ftl`)

No rule behind this one; it is the house tone in its plainest form. Printed by the person going off. It uses the alert-level token.

```ftl
graveshift-form-gen-handover-name = Shift handover note
graveshift-form-gen-handover-desc = Tells whoever takes over a post what state it is in, what is dangerous and what was left unfinished. Printed by the person handing over.
graveshift-form-gen-handover-content =
    {"["}bold]1. THE POST[/bold]
    Post or department: [form]
    Handed over by: { $name }, { $job }
    Handed over to: [form]
    Alert level at handover: { $alert }

    {"["}bold]2. HOW THINGS STAND[/bold]
    {"["}check] Power is steady
    {"["}check] The air is breathable
    {"["}check] Doors and locks work
    {"["}check] Supplies will last the shift
    What is broken, missing or held together with tape: [form]

    {"["}bold]3. WHAT WILL HURT YOU[/bold]
    Hazards, sealed rooms, and anything that must not be switched off: [form]

    {"["}bold]4. WORK LEFT OPEN[/bold]
    {"["}bullet/]First: [form]
    {"["}bullet/]Then: [form]
    {"["}bullet/]If there is time: [form]

    {"["}bold]5. KEYS AND KIT[/bold]
    Handed over (IDs, remotes, tools): [form]
    Still missing: [form]

    {"["}bold]6. SIGNED[/bold]
    Going off: [signature]
    Coming on: [signature]

    {"["}italic]Leave this where the next person will find it. If there is no next person, leave it anyway.[/italic]
```

### 9.6 Bonus: GEN-99 Request for relief crew (joke form, for decision D4)

```ftl
graveshift-form-gen-relief-name = Request for relief crew
graveshift-form-gen-relief-desc = Joke form. A formal request to be relieved. The reply comes pre-printed to save everyone time.
graveshift-form-gen-relief-content =
    {"["}bold]1. REQUEST[/bold]
    Requested by: { $name }, { $job }
    Hours on shift (a number, or "all of them"): [form]
    {"["}check] Tired
    {"["}check] Outnumbered
    {"["}check] On fire
    {"["}check] Would simply like to go home
    Anything else the relief crew should know: [form]

    {"["}bold]2. SIGNED[/bold]
    Applicant: [signature]

    {"["}bold]3. REPLY (PRE-PRINTED)[/bold]
    {"["}mono]REQUEST RECEIVED. RELIEF IS NOT SCHEDULED.[/mono]
    {"["}mono]YOU ARE THE SHIFT. KEEP THE LIGHTS ON.[/mono]

    {"["}italic]This form may be burned for warmth.[/italic]
```

---

## 10. Token reference

Tokens are Fluent variables. Every one is supplied on every print, to the letterhead, the body and the footer alike, so any form may use any of them.

| Token | Printed value | When the value is missing |
|---|---|---|
| `{ $station }` | name of the station the printer stands on, sanitised | a blank to fill in |
| `{ $date }` | UTC date plus `yearOffset` years, format `dateFormat` (`22.12.3026`) | never missing |
| `{ $time }` | station clock, `hh:mm` | the clock offset alone before the round starts |
| `{ $shift }` | round number | `0` when the server has no round id |
| `{ $alert }` | localized name of the station's alert level, sanitised | a blank to fill in |
| `{ $name }` | full name on the printing person's ID, sanitised; only with the tick box on | a blank to fill in |
| `{ $job }` | job title on that ID, sanitised; only with the tick box on | a blank to fill in |
| `{ $code }` | form number, such as `SEC-02` | never missing |
| `{ $title }` | the form's name | never missing |
| `{ $accent }` | the department's ink as `#RRGGBB`, for use inside `[color=...]` | never missing |

"Sanitised" means square brackets become round brackets and backslashes are removed (2.8).

Tags a form may use: `[head=1..3]`, `[bold]`, `[italic]`, `[bolditalic]`, `[color=#RRGGBB]`, `[mono]`, `[bullet/]`, and the three paperwork tags `[form]` (a blank), `[signature]` (a signature line) and `[check]` (a tick box). House rule: keep blanks, signature lines and tick boxes in plain body text, outside `[head]`, `[mono]` and `[italic]` runs. The one exception is automatic: when the printer is not on a station, the station name in the letterhead becomes a blank inside bold coloured text, which the handlers accept (each creates its button wherever the tag stands).

---

## 11. Optional original sprite (decision D7 option B)

`Resources/Textures/_GraveShift/Structures/Machines/document_printer.rsi`, 32 by 32 pixels, one direction, origin at the top left, x to the right, y downwards. `meta.json`: `"version": 1`, `"license": "CC-BY-SA-3.0"`, `"copyright": "Original work for GraveShift, drawn by script"`, `"size": {"x": 32, "y": 32}`.

| State | Frames and delays | Shader | Contents |
|---|---|---|---|
| `icon` | 1 | normal | the machine, idle |
| `printing` | 6 frames, 0.15 s each except the last at 0.5 s | normal | the machine with a sheet sliding out |
| `light-ready` | 1 | unshaded | LED only, green |
| `light-busy` | 2 frames, 0.2 s | unshaded | LED only, amber then dim amber |
| `light-empty` | 2 frames, 0.5 s | unshaded | LED only, red then nothing |

Drawing instructions for `icon` (filled rectangles, inclusive coordinates, later items over earlier ones):

1. Paper tray outline `#2B2F36`: x 10 to 21, y 5 to 11. Paper fill `#E8E0CC`: x 11 to 20, y 6 to 10. Sheet edge line `#C9C0A8`: x 11 to 20, y 8.
2. Body outline `#2B2F36`: x 5 to 26, y 10 to 25. Body fill `#5E6670`: x 6 to 25, y 11 to 24. Top face `#7B848F`: x 6 to 25, y 11 to 13. Bottom shade `#49505A`: x 6 to 25, y 23 to 24.
3. Control strip `#0B1426`: x 7 to 24, y 14 to 16. Amber accent `#F2A33A`: x 8 to 17, y 15.
4. Output slot `#1B1E24`: x 9 to 22, y 18 to 19.
5. Feet `#2B2F36`: single pixels at (7,26), (8,26), (23,26), (24,26).

`printing`, frame k from 0 to 5: `icon`, plus a sheet `#E8E0CC` at x 10 to 21, y 20 to 20+k, with a mark `#8C3B1F` at x 12 to 15 on row 20, and in odd frames the tray paper drawn one row lower (y 7 to 10) to suggest feeding.

Light states are transparent except the LED at x 21 to 22, y 15: `#3FD17A` (ready), `#F2A33A` then `#8A5E22` (busy), `#DE3A3A` then transparent (empty).

Python with Pillow was available in the design environment, so a short script can draw the five PNG files and print them as character grids for a sanity check. With this option the machine prototype's sprite block becomes:

```yaml
  - type: Sprite
    sprite: _GraveShift/Structures/Machines/document_printer.rsi
    drawdepth: SmallObjects
    layers:
    - state: icon
      map: [ "base" ]
    - state: light-ready
      shader: unshaded
      map: [ "light" ]
  - type: GenericVisualizer
    visuals:
      enum.PowerDeviceVisuals.Powered:
        light:
          True: { visible: true }
          False: { visible: false }
      enum.DocumentPrinterVisuals.State:
        base:
          Idle: { state: icon }
          Empty: { state: icon }
          Printing: { state: printing }
        light:
          Idle: { state: light-ready }
          Empty: { state: light-empty }
          Printing: { state: light-busy }
```


---

## 12. Guidebook page (outline)

`Resources/ServerInfo/_GraveShift/Guidebook/Service/DocumentPrinter.xml`: the SPDX comment, then a `<Document>` with `<GuideEntityEmbed Entity="GraveShiftDocumentPrinter"/>` at the top (the embed form `Resources/ServerInfo/_Goobstation/Guidebook/Service/Painting.xml` uses) and five short sections. Do not write the literal paperwork tags in the page; call them "Fill button", "Sign button" and "tick box".

1. **What it is.** One paragraph, and where to get one (board, crate, the HoP's flat-pack; a flat-pack is unpacked with a multitool).
2. **Loading paper.** Paper stacks and loose blank sheets; what is refused; paper comes back only when the machine is taken apart.
3. **Printing.** Pick a department, pick a form, tick the ID box if the form is about you, press Print.
4. **Filling in.** Fill buttons, Sign buttons, tick boxes. "Fill first, sign on the lines, stamp last: a stamp, or signing with the pen's Sign verb, finalises the sheet and removes any blanks still empty."
5. **The departments.** One line per department with two or three of its forms.

---

## 13. Changes from the draft

### Corrected because the draft was wrong

1. **Paper stacks would have been refused.** The draft recognised paper by a whitelist on the `Paper` tag. `SheetPaper` carries `Sheet`, `ConstructionMaterial` and `DroneUsable`, not `Paper` (`Resources/Prototypes/Entities/Objects/Materials/Sheets/other.yml`), so the main way of loading the printer, and the draft's own `LoadsStackPartially` test, would have failed. Stacks are now recognised by stack type, loose sheets by `PaperComponent` plus the `Paper` tag. The whitelist, blacklist, `PaperMaterial` and `MaterialPerSheet` fields and the `PhysicalComposition` arithmetic are gone.
2. **Escaping outside text was not enough.** The draft escaped ID and station names with `FormattedMessage.EscapeText`. The paper window finds blanks by searching the raw text for the literal `[form]`, and stamping deletes every literal `[form]`; an ID named `[form]` would be escaped to `\[form]`, still match both, shift every Fill button to the wrong blank and leave a stray backslash after stamping. Outside text is now sanitised (brackets replaced, backslashes dropped), with a test.
3. **Two forms open at once fill the wrong blank.** Not noticed by the draft. The three Starlight tag handlers count buttons across the whole screen. A one-line fix per handler is added (2.3), with an in-game check first.
4. **Ids defaulted in C# were invisible to the YAML linter** (`Paper`, `PaperStack`, `BlankPaper`, `Header`, `Footer`), which the draft patched with a special test. They are now required YAML fields, checked by the linter; the test is dropped.
5. **Appearance was driven from component start-up and shutdown** of the active component, which also runs while an entity is being deleted. It is now set explicitly at the four places that change it.
6. **The client predicted the end of a job** in a shared `Update`, adding and removing a networked component as states are re-applied. Completion is now server-only; the client predicts the start and follows the server for the end.
7. **A form in mid-print was lost on deconstruction.** Its sheet is now returned with the rest.
8. **Open question closed:** smashing the machine does not raise `MachineDeconstructedEvent` (`ChangeConstructionNodeBehavior` runs the target node's actions; the event sits on the deconstruction edge), so paper is lost on destruction, as the draft guessed.
9. **Print time 2 s became 2.3 s**, the fax machine's `PrintingTime`, which the reused animation and sound were made for.
10. **Catalogue:** SEC-06's cited SOP clauses (`ShaftMinerSOP` 4, `SalvageSpecialistSOP` 4) say nothing about permits; the entry now says so. The letterhead's `·` and `—` were replaced by `/` and `─`.
11. **Smaller API points:** `EntityQuery<T>().FirstOrDefault()` replaced by an enumerator; the draft's un-networked `User` field on the active component was unused (the admin log is written at request time) and is removed; the admin log now records the ID name and job used.

### Cut as needless for a first release

- **Live preview pane.** The largest piece of UI work; it needed a second text pipeline on the client (placeholder context, substituted tags, nine extra locale keys) because the paperwork tags only work inside the paper window. The purpose line stays; a sheet costs almost nothing to print and look at. Text composition is now server-only.
- **Eject button** and its message, sound and test. Paper comes back on deconstruction.
- **Emag handling.** Dead code while every department is open; added with the locks if the owner wants them.
- **Per-form overrides** (`PaperCost`, `Paper`, `Access`, `Header`, `Footer`) and the per-category window colour. Letterhead and footer moved to the machine.
- Net effect: 10 C# files and about 700 lines instead of 12 and about 1000; one BUI message instead of two; 190 locale keys instead of about 200.

### Checked and found correct

Shared `StationSystem`, `GameTicker` (`RoundId`, `RoundDuration()`) and `AlertLevelSystem.TryGetLevel` exist in `Content.Shared` at HEAD; `SharedClockSystem.GetGlobalTime` is private and `GlobalTimeManagerComponent.TimeOffset` is readable; `RandomDocumentSystem` adds 1000 years; `PaperSystem` behaviour (`SetContent`, `OnInputTextMessage` clearing the description, `GetPlayerSignature`, `TryStamp` stripping tags, `EditingDisabled`, `ContentSize` 10000); the three tag handlers and `UserFormattableTags`; `FaxSystem` copying by prototype id with the lock flag; `SharedIdCardSystem.TryFindIdCard`, `FullName`, `LocalizedJobTitle`; `AccessReaderSystem.FindAccessTags`; the smart fridge and microwave shapes; machine parents, fixture masks, `ESForcedFacingUi`; fax sprite states and frame counts; `bureaucracy.rsi` states; acquisition slip layers; `ServiceBoardsStaticGoob` on both lathes; `PhotocopierMachineCircuitboard` and its recipe parents; `BaseFlatpack`, `ShredderFlatpack` in the HoP table; cargo prices (2000, 1000, 185); the `Service` guide entry and `Painting`; the `{"["}` Fluent idiom; all four draft sounds mono; every `InteractionTest` helper and existing test named in section 4; the registered Space Law page (sentencing chain, stackable charges, ten-minute cap), crime codes I-II and III-I, `PunishmentsSOP` 2, 3, 4, 8, 9, `PermaBrigSOP` 1 to 8, `FiringDemotion`, `HiringTransfers` 1 to 5, and the SOP clauses listed in section 8 for SEC-03, SEC-08, ENG-02, ENG-03, ENG-04, SUP-01, SUP-02, SRV-02, SRV-04, PER-01 to PER-03, SCI-02, SCI-03, CMD-03, CMD-04, CMD-05.

Not re-checked in this pass: the second, unregistered Space Law file the draft reported; `CommandSuccession` beyond its headings; the SOP clauses cited only for second-wave candidates; the research-gated variant of D1.
