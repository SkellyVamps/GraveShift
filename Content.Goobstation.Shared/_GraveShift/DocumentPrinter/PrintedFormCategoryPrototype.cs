// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Access;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.DocumentPrinter;

/// <summary>
/// One department tab of the document printer.
/// </summary>
[Prototype]
public sealed partial class PrintedFormCategoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Tab name, for example "Security".
    /// </summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// Short prefix of form numbers, for example "SEC".
    /// </summary>
    [DataField(required: true)]
    public LocId Code;

    /// <summary>
    /// Sort position of the tab.
    /// </summary>
    [DataField]
    public int Order;

    /// <summary>
    /// Dark accent used on the paper; passed to form text as $accent.
    /// </summary>
    [DataField(required: true)]
    public Color Ink;

    /// <summary>
    /// Paper entity spawned for this department's forms.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Paper;

    /// <summary>
    /// Access levels allowed to print; any one is enough. Empty means everyone.
    /// </summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> Access = new();
}
