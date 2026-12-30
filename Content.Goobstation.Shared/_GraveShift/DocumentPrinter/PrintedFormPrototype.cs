// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.DocumentPrinter;

/// <summary>
/// One ready-made form offered by the document printer.
/// </summary>
[Prototype]
public sealed partial class PrintedFormPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<PrintedFormCategoryPrototype> Category;

    /// <summary>
    /// Number within the category; printed as two digits, "SEC-02".
    /// </summary>
    [DataField(required: true)]
    public int Number;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// One-line purpose shown in the window.
    /// </summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>
    /// Body of the form.
    /// </summary>
    [DataField(required: true)]
    public LocId Content;
}
