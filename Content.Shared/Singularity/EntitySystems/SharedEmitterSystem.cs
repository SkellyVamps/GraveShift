// SPDX-License-Identifier: MIT

using Content.Shared.Database;
using Content.Shared.Lock;
using Content.Shared.Popups;
using Content.Shared.Singularity.Components;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.Singularity.EntitySystems;

public abstract partial class SharedEmitterSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private LockSystem _lock = default!;

    [SubscribeLocalEvent]
    private void OnGetVerb(Entity<EmitterComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null)
            return;

        if (_lock.IsLocked(ent.Owner))
            return;

        if (ent.Comp.SelectableTypes.Count < 2 || !TryComp<NetworkPoweredAmmoProviderComponent>(ent, out var ammoProvider))
            return;

        foreach (var type in ent.Comp.SelectableTypes)
        {
            var proto = ProtoMan.Index(type);

            var v = new Verb
            {
                Priority = 1,
                Category = VerbCategory.SelectType,
                Text = proto.Name,
                Disabled = type == ammoProvider.Prototype,
                Impact = LogImpact.Medium,
                DoContactInteraction = true,
                Act = () =>
                {
                    ammoProvider.Prototype = type;
                    Dirty(ent, ammoProvider);
                    _popup.PopupEntity(Loc.GetString("emitter-component-type-set", ("type", proto.Name)), ent.Owner, ent.Owner);
                },
            };
            args.Verbs.Add(v);
        }
    }

    // GraveShift: lets Goob's diode disc upgrade change what an emitter fires.
    public void SetBoltType(Entity<NetworkPoweredAmmoProviderComponent?> ent, EntProtoId bolt)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.Prototype = bolt;
        Dirty(ent);
    }
}
