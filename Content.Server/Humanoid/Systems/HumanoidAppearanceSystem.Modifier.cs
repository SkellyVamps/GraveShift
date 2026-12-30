// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.Humanoid;

namespace Content.Server.Humanoid;

// GraveShift - only our addition to official's window: pictures and colours of single body layers
public sealed partial class HumanoidAppearanceSystem
{
    [Dependency] private readonly IAdminManager _adminManager = default!;

    private void OnBaseLayersSet(EntityUid uid, HumanoidAppearanceComponent component,
        HumanoidMarkingModifierBaseLayersSetMessage message)
    {
        if (!_adminManager.HasAdminFlag(message.Actor, AdminFlags.Fun))
        {
            return;
        }

        // GraveShift start
        // The window only sends pictures that exist, but a message can hold anything.
        if (message.Info?.Id is { } id && !ProtoMan.HasIndex(id))
            return;

        SetCustomBaseLayer(uid, message.Layer, message.Info, humanoid: component);
        // GraveShift end
    }
}
