// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid;

namespace Content.Client._GraveShift.Body;

/// <summary>
/// What the client drew on a body or on a loose limb and has to take away again before it draws something else.
/// </summary>
[RegisterComponent]
public sealed partial class DrawnLooksComponent : Component
{
    /// <summary>
    /// Layers of a body with a picture that isn't the one of the limb itself.
    /// </summary>
    [ViewVariables]
    public HashSet<HumanoidVisualLayers> ExtraLayers = new();

    /// <summary>
    /// The pictures over that of a loose limb: its markings and their displacement maps.
    /// </summary>
    [ViewVariables]
    public List<string> Pictures = new();
}
