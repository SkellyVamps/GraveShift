// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Factory;
using Content.Server._GraveShift.Construction; // GraveShift
using Content.Server.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.Maths;

namespace Content.Goobstation.Server.Factory;

public sealed partial class ConstructorSystem : SharedConstructorSystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private StartableMachineSystem _machine = default!;

    private EntityQuery<ActiveDoAfterComponent> _activeQuery;

    public override void Initialize()
    {
        base.Initialize();

        _activeQuery = GetEntityQuery<ActiveDoAfterComponent>();

        SubscribeLocalEvent<ConstructorComponent, MachineStartedEvent>(OnStarted);
        SubscribeLocalEvent<ConstructorComponent, InitialConstructionEndedEvent>(OnConstructionEnded); // GraveShift
    }

    private void OnStarted(Entity<ConstructorComponent> ent, ref MachineStartedEvent args)
    {
        // can't start if it's already building something
        if (_activeQuery.HasComp(ent))
            _machine.Failed(ent.Owner);
        else
            Construct(ent);
    }

    private void Construct(Entity<ConstructorComponent> ent)
    {
        var uid = ent.Owner;
        if (ent.Comp.Construction is not {} id)
        {
            _machine.Failed(uid);
            return;
        }

        _machine.Started(uid);

        var proto = Proto.Index(id);
        // GraveShift - no longer waits here, OnConstructionEnded is told when it is done
        var started = proto.Type switch
        {
            ConstructionType.Structure => _construction.TryStartStructureConstruction(uid, id, OutputPosition(ent), Angle.Zero),
            ConstructionType.Item => _construction.TryStartItemConstruction(id, uid),
            _ => throw new ArgumentOutOfRangeException(nameof(proto.Type), proto.Type, null)
        };

        if (!started)
            _machine.Failed(uid);
    }

    // GraveShift
    private void OnConstructionEnded(Entity<ConstructorComponent> ent, ref InitialConstructionEndedEvent args)
    {
        if (args.Built != null)
            _machine.Completed(ent.Owner);
        else
            _machine.Failed(ent.Owner);
    }
}
