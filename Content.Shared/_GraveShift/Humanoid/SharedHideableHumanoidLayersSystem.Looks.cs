// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Humanoid;

public abstract partial class SharedHideableHumanoidLayersSystem
{
    /// <summary>
    /// Whether clothes hide this layer now. Only for drawing: the server always says no, because only the client works out what
    /// is really hidden.
    /// </summary>
    public bool IsHiddenByClothes(EntityUid uid, HumanoidVisualLayers layer)
    {
        return TryComp(uid, out HideableHumanoidLayersComponent? hideable) && hideable.LastHiddenLayers.Contains(layer);
    }
}
