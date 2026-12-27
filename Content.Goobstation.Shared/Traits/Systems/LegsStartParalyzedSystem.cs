// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Body.Components; // GraveShift
using Content.Goobstation.Common.Traits;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared.Body.Part;

namespace Content.Goobstation.Shared.Traits.Assorted;

public sealed partial class LegsStartParalyzedSystem : EntitySystem
{
    [Dependency] private EntityManager _entMan = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<LegsStartParalyzedComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<LegsStartParalyzedComponent, ComponentRemove>(OnRemoved);
    }

    private void OnMapInit(EntityUid uid, LegsStartParalyzedComponent component, MapInitEvent args)
    {
        if (!_entMan.TryGetComponent<SurgicalBodyComponent>(uid, out var body)) // GraveShift
            return;

        foreach (var legEntity in body.LegEntities)
            EnsureComp<LimbParalyzedComponent>(legEntity);
    }

    private void OnRemoved(EntityUid uid, LegsStartParalyzedComponent component, ComponentRemove args)
    {
        if (!TryComp<SurgicalBodyComponent>(uid, out var body)) // GraveShift
            return;

        foreach (var legEntity in body.LegEntities)
            RemComp<LimbParalyzedComponent>(legEntity);
    }
}
