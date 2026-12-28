// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid;

namespace Content.Server.Humanoid;

// GraveShift - the window for admins is official's, in SharedVisualBodySystem.Modifiers.cs. Nobody used the functions that changed one marking any more.
public sealed partial class HumanoidAppearanceSystem : SharedHumanoidAppearanceSystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HumanoidAppearanceComponent, HumanoidMarkingModifierBaseLayersSetMessage>(OnBaseLayersSet);
    }
}
