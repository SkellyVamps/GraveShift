// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Mindshield;
using Content.Shared.Mindshield.Components; // Goobstation
using Content.Shared.Overlays;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.Overlays;

public sealed partial class ShowMindShieldIconsSystem : EquipmentHudSystem<ShowMindShieldIconsComponent>
{
    [Dependency] private MindShieldSystem _mindShield = default!;

    private static readonly ProtoId<SecurityIconPrototype> BrokenStatusIcon = "MindShieldBrokenIcon"; // Goobstation

    [SubscribeLocalEvent]
    private void OnGetStatusIconsEvent(Entity<StatusIconComponent> ent, ref GetStatusIconsEvent args)
    {
        // Is active checks for our ability to display status icons
        if (!IsActive)
            return;

        _mindShield.GetMindshieldStatus(ent.Owner, out _, out var isVisible);
        if (!isVisible)
            return;

        var statusIcon = MindShieldSystem.StatusIcon;
        // Goobstation - check if mindshield is broken (the mindshield now lives on the implant, the status on the mob)
        if (TryComp<MindShieldStatusComponent>(ent.Owner, out var status) && status.IsBroken)
            statusIcon = BrokenStatusIcon;

        if (ProtoMan.Resolve(statusIcon, out var statusIconPrototype))
            args.StatusIcons.Add(statusIconPrototype);
    }
}
