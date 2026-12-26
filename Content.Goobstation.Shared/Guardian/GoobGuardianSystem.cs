// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Guardian;
using Content.Shared.Guardian.Components;

namespace Content.Goobstation.Shared.Guardian;

public sealed partial class GoobGuardianSystem : EntitySystem
{
    [Dependency] private GuardianSystem _guardian = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GuardianComponent, GuardianToggleSelfActionEvent>(OnPerformSelfAction); // Goobstation
    }

    private void OnPerformSelfAction(Entity<GuardianComponent> ent, ref GuardianToggleSelfActionEvent args)
    {
        if (ent.Comp.GuardianLoose && TryComp<GuardianHostComponent>(ent.Comp.Host, out var hostComp))
            _guardian.ToggleGuardian((ent.Comp.Host.Value, hostComp));

        args.Handled = true;
    }
}
