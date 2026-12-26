// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Access.Components;

namespace Content.Goobstation.Server._GraveShift.AccessLogs;

/// <summary>
/// The access log a station AI read last, as it was then. This is what it can fax.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(AiAccessLogSystem))]
public sealed partial class AiReadAccessLogComponent : Component
{
    [ViewVariables]
    public string Device = string.Empty;

    /// <summary>
    /// The newest comes first.
    /// </summary>
    [ViewVariables]
    public List<AccessRecord> Records = new();

    [ViewVariables]
    public TimeSpan NextFax;
}
