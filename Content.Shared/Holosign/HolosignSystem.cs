// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Physics; // Goobstation
using Content.Shared.PowerCell;
using Content.Shared.Storage;
using Content.Shared.Tag; // Goobstation
using Robust.Shared.Map; // Goobstation
using Robust.Shared.Network;
using Robust.Shared.Physics.Components; // Goobstation

namespace Content.Shared.Holosign;

// GraveShift: upstream #41569 moved this to Shared and made it predicted; Goob's placement blocking is kept.
public sealed class HolosignSystem : EntitySystem
{
    [Dependency] private readonly PowerCellSystem _powerCell = default!;
    [Dependency] private readonly INetManager _net = default!;

    // Goobstation start
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly TagSystem _tag = default!;

    private EntityQuery<PhysicsComponent> _physicsQuery;
    // Goobstation end

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HolosignProjectorComponent, BeforeRangedInteractEvent>(OnBeforeInteract);
        SubscribeLocalEvent<HolosignProjectorComponent, ExaminedEvent>(OnExamine);

        _physicsQuery = GetEntityQuery<PhysicsComponent>(); // Goobstation
    }

    private void OnExamine(Entity<HolosignProjectorComponent> ent, ref ExaminedEvent args)
    {
        // TODO: This should probably be using an itemstatus
        // TODO: I'm too lazy to do this rn but it's literally copy-paste from emag.
        var charges = _powerCell.GetRemainingUses(ent.Owner, ent.Comp.ChargeUse);
        var maxCharges = _powerCell.GetMaxUses(ent.Owner, ent.Comp.ChargeUse);

        using (args.PushGroup(nameof(HolosignProjectorComponent)))
        {
            args.PushMarkup(Loc.GetString("limited-charges-charges-remaining", ("charges", charges)));

            if (charges > 0 && charges == maxCharges)
            {
                args.PushMarkup(Loc.GetString("limited-charges-max-charges"));
            }
        }
    }

    private void OnBeforeInteract(Entity<HolosignProjectorComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled
            || !args.CanReach // prevent placing out of range
            || HasComp<StorageComponent>(args.Target)) // if it's a storage component like a bag, we ignore usage so it can be stored
            return;

        // Goobstation start - don't place onto another holosign or a solid obstacle
        var mapCoords = _transform.ToMapCoordinates(args.ClickLocation);
        IEnumerable<EntityUid> look = _map.TryFindGridAt(mapCoords, out var grid, out var gridComp)
            ? _map.GetAnchoredEntities((grid, gridComp), mapCoords)
            : _lookup.GetEntitiesInRange(mapCoords, 0.1f);
        foreach (var entity in look)
        {
            if (_tag.HasTag(entity, ent.Comp.HolosignTag))
                return;

            if (!_physicsQuery.TryComp(entity, out var physics) || !physics.CanCollide || !physics.Hard)
                continue;

            if ((physics.CollisionLayer &
                 (int) (CollisionGroup.Impassable |
                        CollisionGroup.LowImpassable |
                        CollisionGroup.MidImpassable |
                        CollisionGroup.HighImpassable)) != 0)
                return;
        }
        // Goobstation end

        if (!_powerCell.TryUseCharge(ent.Owner, ent.Comp.ChargeUse, user: args.User, predicted: true)) // if no battery or no charge, doesn't work
            return;

        if (ent.Comp.PredictedSpawn || _net.IsServer)
        {
            var holosign = PredictedSpawnAtPosition(ent.Comp.SignProto, args.ClickLocation);
            Transform(holosign).LocalRotation = Angle.Zero;
        }

        args.Handled = true;
    }
}
