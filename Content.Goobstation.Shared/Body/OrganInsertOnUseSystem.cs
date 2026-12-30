using Content.Shared._Shitmed.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Interaction.Events;

namespace Content.Goobstation.Shared.Body;

public sealed partial class OrganInsertOnUseSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<OrganInsertOnUseComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<OrganInsertOnUseComponent, TryRemoveOrganEvent>(OnTryRemoveOrgan);
    }

    private void OnTryRemoveOrgan(Entity<OrganInsertOnUseComponent> ent, ref TryRemoveOrganEvent args)
    {
        if (ent.Comp.PreventRemoval)
            args.Cancelled = true;
    }

    private void OnUseInHand(Entity<OrganInsertOnUseComponent> ent, ref UseInHandEvent args)
    {
        args.Handled = true;
        foreach (var (uid, component) in _body.GetBodyChildrenOfType(args.User, ent.Comp.PartType))
        {
            // GraveShift: the body system knows where organs are
            if (!component.Organs.TryGetValue(ent.Comp.SlotId, out var organSlot) ||
                !_body.TryGetOrganSlotContent(uid, organSlot.Id, out var organ))
                continue;

            if (organ != null && !_body.TryRemoveOrgan(organ.Value))
                continue;

            if (!_body.ForceInsertOrgan(uid, ent.Owner, organSlot.Id))
                continue;

            return;
        }
    }
}
