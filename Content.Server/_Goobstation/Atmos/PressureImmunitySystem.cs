// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;

namespace Content.Server._Goobstation.Atmos;

/// <summary>
/// Goobstation - makes <see cref="PressureImmunityComponent"/> work with official's cached
/// <see cref="BarotraumaComponent.HasImmunity"/> / <see cref="RefreshPressureImmunityEvent"/>.
/// </summary>
public sealed partial class PressureImmunitySystem : EntitySystem
{
    [Dependency] private BarotraumaSystem _barotrauma = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<PressureImmunityComponent> ent, ref ComponentStartup args)
    {
        _barotrauma.RefreshPressureImmunity(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<PressureImmunityComponent> ent, ref ComponentShutdown args)
    {
        _barotrauma.RefreshPressureImmunity(ent);
    }

    [SubscribeLocalEvent]
    private void OnRefresh(Entity<PressureImmunityComponent> ent, ref RefreshPressureImmunityEvent args)
    {
        // Still raised on the component while it is shutting down.
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.IsImmune = true;
    }
}
