// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Goobstation.Shared._GraveShift.DocumentPrinter;

/// <summary>
/// Exists on a document printer only while a form is printing.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(SharedDocumentPrinterSystem))]
public sealed partial class ActiveDocumentPrinterComponent : Component
{
    /// <summary>
    /// When the form drops out.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// The form being printed.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<PrintedFormPrototype> Form;

    /// <summary>
    /// ID data captured when Print was pressed. Not networked; only the server reads it.
    /// </summary>
    [DataField]
    public string? HolderName;

    [DataField]
    public string? HolderJob;
}
