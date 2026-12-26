// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.DocumentPrinter;

/// <summary>
/// A tabletop machine that prints ready-made forms onto blank paper.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedDocumentPrinterSystem))]
public sealed partial class DocumentPrinterComponent : Component
{
    /// <summary>
    /// Printable sheets in the tray.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int PaperCount;

    [DataField]
    public int PaperCapacity = 60;

    /// <summary>
    /// Stack type accepted as paper.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<StackPrototype> PaperStack;

    /// <summary>
    /// How many printable sheets one unit of <see cref="PaperStack"/> is worth.
    /// </summary>
    [DataField]
    public int SheetsPerStackUnit = 4;

    /// <summary>
    /// Loose sheet handed back for the remainder when the machine is taken apart.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId BlankPaper;

    /// <summary>
    /// Categories this printer offers; null means all of them.
    /// </summary>
    [DataField]
    public List<ProtoId<PrintedFormCategoryPrototype>>? Categories;

    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(2.3);

    /// <summary>
    /// Shared top of every form.
    /// </summary>
    [DataField(required: true)]
    public LocId Letterhead;

    /// <summary>
    /// Shared bottom of every form.
    /// </summary>
    [DataField(required: true)]
    public LocId Footer;

    /// <summary>
    /// Years added to the real date printed on forms.
    /// </summary>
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
