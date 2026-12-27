// SPDX-License-Identifier: MIT

using Content.Server.Mind;
using Content.Shared.Species.Components;
using Content.Shared.Body.Events;
using Content.Shared.Whitelist;
using Content.Shared.Zombies;
using Content.Server.Zombies;
using Robust.Shared.Prototypes;

namespace Content.Server.Species.Systems;

public sealed partial class NymphSystem : EntitySystem
{
    [Dependency] private MindSystem _mindSystem = default!;
    [Dependency] private ZombieSystem _zombie = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NymphComponent, OrganRemovedFromBodyEvent>(OnRemovedFromPart);
    }

    private void OnRemovedFromPart(EntityUid uid, NymphComponent comp, ref OrganRemovedFromBodyEvent args)
    {
        if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(args.OldBody))
            return;

        if (!ProtoMan.TryIndex<EntityPrototype>(comp.EntityPrototype, out var entityProto))
            return;

        if (!_whitelist.CheckBoth(args.OldBody, comp.Blacklist, comp.Whitelist)) // Goobstation - Shitmed event uses OldBody
            return;

        // Get the organs' position & spawn a nymph there
        var coords = Transform(uid).Coordinates;
        var nymph = SpawnAtPosition(entityProto.ID, coords);

        if (HasComp<ZombieComponent>(args.OldBody)) // Zombify the new nymph if old one is a zombie
            _zombie.ZombifyEntity(nymph);

        // Move the mind if there is one and it's supposed to be transferred
        // GraveShift - the brain may already have taken the mind out of the body, depending on which system hears of it first
        if (comp.TransferMind == true
            && (_mindSystem.TryGetMind(uid, out var mindId, out var mind)
                || _mindSystem.TryGetMind(args.OldBody, out mindId, out mind)))
            _mindSystem.TransferTo(mindId, nymph, mind: mind);

        // Delete the old organ
        QueueDel(uid);
    }
}
