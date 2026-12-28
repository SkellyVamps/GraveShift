// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared._GraveShift.Body;

/// <summary>
/// A limb that keeps its own colour and doesn't take the colour of the skin, such as a prosthetic.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class OwnColorComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;
}
