// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Humanoid.Markings;

public sealed partial record MarkingLayerData
{
    /// <summary>
    /// The layer of the body this picture is drawn in. Without it, the body part of the marking decides.
    /// A tail, for example, has one picture behind the body and one in front of it.
    /// </summary>
    [DataField]
    public HumanoidVisualLayers? Layer;

    /// <summary>
    /// The state of another picture of the same marking. This picture always has its colour, and players can't choose one for it.
    /// </summary>
    [DataField]
    public string? ColorLink;
}
