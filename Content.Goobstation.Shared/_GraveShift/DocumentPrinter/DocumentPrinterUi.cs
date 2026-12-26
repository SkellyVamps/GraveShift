// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.DocumentPrinter;

[Serializable, NetSerializable]
public enum DocumentPrinterUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DocumentPrinterVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum DocumentPrinterVisualState : byte
{
    Idle,
    Printing,
    Empty,
}

/// <summary>
/// Sent by the window when Print is pressed.
/// </summary>
[Serializable, NetSerializable]
public sealed class DocumentPrinterPrintMessage(ProtoId<PrintedFormPrototype> form, bool fillFromId) : BoundUserInterfaceMessage
{
    public readonly ProtoId<PrintedFormPrototype> Form = form;
    public readonly bool FillFromId = fillFromId;
}
