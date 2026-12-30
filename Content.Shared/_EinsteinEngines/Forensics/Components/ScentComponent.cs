// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared._EinsteinEngines.Forensics.Components;

/// <summary>
/// This component is for mobs that have a Scent.
/// </summary>
/// <remarks>
/// Moved to Shared (and networked) so that the predicted shared ForensicsSystem can handle scents.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ScentComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Scent = string.Empty;
}
