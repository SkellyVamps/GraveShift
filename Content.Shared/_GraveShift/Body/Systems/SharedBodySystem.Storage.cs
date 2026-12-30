// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Shared._GraveShift.Body.Components;
using Content.Shared._GraveShift.Body.Events;
using Content.Shared._GraveShift.Body.Prototypes;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body.Systems;

/// <summary>
/// Where limbs and organs are. All of a body is in official's one container on the body. What hangs on what is told by
/// official's relations, and the slot by <see cref="BodySlotComponent"/>. A limb that is off keeps what hangs on it in a
/// container of its own.
/// </summary>
public abstract partial class SharedBodySystem
{
    /// <summary>
    /// What a severed limb carries, on the limb that all of it hangs on.
    /// </summary>
    public const string SeveredContainerId = "severed_limb";

    [Dependency] private OrganRelationSystem _relations = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityQuery<ParentOrganComponent> _parentQuery = default!;
    [Dependency] private EntityQuery<ChildOrganComponent> _childQuery = default!;
    [Dependency] private EntityQuery<BodySlotComponent> _slotQuery = default!;
    [Dependency] private EntityQuery<BodyPartComponent> _limbQuery = default!;
    [Dependency] private EntityQuery<SurgicalOrganComponent> _organQuery = default!;
    [Dependency] private EntityQuery<SurgicalBodyComponent> _surgicalQuery = default!;

    /// <summary>
    /// More than zero while this system itself moves things, so that it doesn't answer its own changes.
    /// </summary>
    private int _moving;

    private void InitializeStorage()
    {
        // Goob's component, not official's: official's BodySystem already answers these events for its own, and only one may.
        SubscribeLocalEvent<SurgicalBodyComponent, MapInitEvent>(OnNewBody, after: [typeof(InitialBodySystem)]);
        SubscribeLocalEvent<SurgicalBodyComponent, OrganInsertedIntoEvent>(OnShownInBody);
        SubscribeLocalEvent<SurgicalBodyComponent, OrganRemovedFromEvent>(OnTakenFromBody);
        SubscribeLocalEvent<SurgicalBodyComponent, ContainerIsInsertingAttemptEvent>(OnPutInBodyAttempt);
        SubscribeLocalEvent<BodyPartComponent, ContainerIsInsertingAttemptEvent>(OnPutIntoLimbAttempt);
        SubscribeLocalEvent<BodyPartComponent, EntInsertedIntoContainerMessage>(OnPutIntoLimb);
        SubscribeLocalEvent<BodyPartComponent, EntRemovedFromContainerMessage>(OnTakenFromLimb);
        SubscribeLocalEvent<BodyComponent, ComponentStartup>(OnBodyStartup);
        SubscribeLocalEvent<WoundableComponent, ComponentStartup>(OnWoundableStartup);
    }

    // For bodies that don't come from a prototype.
    private void OnBodyStartup(Entity<BodyComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<SurgicalBodyComponent>(ent);
    }

    // On a saved map limbs know what they hang on, but not whose wounds are linked. A new limb hangs on nothing yet.
    private void OnWoundableStartup(Entity<WoundableComponent> ent, ref ComponentStartup args)
    {
        if (_timing.ApplyingState || !_limbQuery.HasComp(ent))
            return;

        // Limbs of one body start in any order.
        if (ParentOf(ent) is { } parent)
            _woundSystem.RestoreWoundLink(parent, ent);

        if (!_parentQuery.TryComp(ent, out var parentComp))
            return;

        foreach (var child in parentComp.Children)
        {
            _woundSystem.RestoreWoundLink(ent, child);
        }
    }

    #region Questions

    /// <summary>
    /// The limb in the middle of the body that all others hang on, usually the chest. Unlike
    /// <see cref="TryGetRootPart"/> it does not complain about something that has no body.
    /// </summary>
    public EntityUid? GetRootPartOrNull(Entity<BodyComponent?> body)
    {
        return _surgicalQuery.CompOrNull(body)?.RootPart is { } root && _limbQuery.HasComp(root) ? root : null;
    }

    /// <summary>
    /// What is in a slot of a limb. Found by the name of the slot, because official's category is the same for all limbs or
    /// organs of one kind, and a body can have several of those.
    /// </summary>
    private EntityUid? ContentOf(EntityUid limb, string slot, bool organ)
    {
        if (!_parentQuery.TryComp(limb, out var parent))
            return null;

        foreach (var child in parent.Children)
        {
            if (_slotQuery.TryComp(child, out var place) && place.Organ == organ && place.Slot == slot)
                return child;
        }

        return null;
    }

    /// <summary>
    /// What a limb hangs on, or the limb an organ is in.
    /// </summary>
    private EntityUid? ParentOf(EntityUid uid)
    {
        return _childQuery.CompOrNull(uid)?.Parent;
    }

    /// <summary>
    /// Whether somebody reaches something, if at least one of the two is in a body or in a severed limb. Null if neither is.
    /// All of a body is in one container, but its limbs and organs are not in reach of each other or of something that
    /// lives in there, such as a xenomorph larva. That reaches only the limb it is in, and what it holds itself.
    /// </summary>
    public bool? CanReachInBody(EntityUid user, EntityUid target)
    {
        var userIn = HeldByBody(user, out var userHolder);
        var targetIn = HeldByBody(target, out var targetHolder);
        if (!userIn && !targetIn)
            return null;

        return user == target || userHolder == target || targetHolder == user;
    }

    /// <param name="uid">What may be in a body.</param>
    /// <param name="holder">The limb it hangs on or is in. Otherwise whatever contains it, if anything.</param>
    private bool HeldByBody(EntityUid uid, out EntityUid? holder)
    {
        holder = null;
        if (!Containers.TryGetContainingContainer((uid, null, null), out var container))
            return false;

        holder = container.Owner;
        if (container.ID is not (BodyComponent.ContainerID or SeveredContainerId))
            return false;

        holder = ParentOf(uid) ?? holder;
        return true;
    }

    /// <summary>
    /// The container for everything that belongs to this limb: the one of its body, or the one of the severed limb.
    /// </summary>
    private BaseContainer HolderOf(EntityUid limb)
    {
        if (_limbQuery.CompOrNull(limb)?.Body is { } body && TryComp(body, out BodyComponent? bodyComp) && bodyComp.Organs is { } organs)
            return organs;

        while (ParentOf(limb) is { } parent)
        {
            limb = parent;
        }

        return Containers.EnsureContainer<Container>(limb, SeveredContainerId);
    }

    /// <summary>
    /// The severed limb that holds this limb or organ. Null if it lies around by itself or is in a body.
    /// </summary>
    public EntityUid? GetSeveredHolder(EntityUid uid)
    {
        return Containers.TryGetContainingContainer((uid, null, null), out var container) && container.ID == SeveredContainerId
            ? container.Owner
            : null;
    }

    /// <summary>
    /// The limbs and organs that a severed limb holds. Empty while it is part of a body.
    /// </summary>
    public IReadOnlyList<EntityUid> GetHeldBySevered(EntityUid limb)
    {
        return Containers.TryGetContainer(limb, SeveredContainerId, out var held) ? held.ContainedEntities : Array.Empty<EntityUid>();
    }

    /// <summary>
    /// All limbs and organs that go along with a limb, each behind the one that it hangs on.
    /// </summary>
    private List<EntityUid> Carried(EntityUid limb)
    {
        return _relations.AllChildren(limb).Select(child => child.Owner).ToList();
    }

    /// <summary>
    /// The limb in the named slot of another limb.
    /// </summary>
    public bool TryGetPartInSlot(EntityUid parent, string slotId, [NotNullWhen(true)] out EntityUid? part)
    {
        part = ContentOf(parent, slotId, false);
        return part != null;
    }

    /// <summary>
    /// The name of the slot a limb has on its parent limb. False if it does not hang on that limb.
    /// </summary>
    public bool TryGetSlotOfPart(EntityUid parent, EntityUid part, [NotNullWhen(true)] out string? slotId)
    {
        slotId = null;
        if (ParentOf(part) != parent || !_slotQuery.TryComp(part, out var place) || place.Organ)
            return false;

        slotId = place.Slot;
        return true;
    }

    /// <summary>
    /// The name a person's hand has while this limb is that hand.
    /// </summary>
    public static string GetHandName(BodyPartComponent hand)
    {
        return hand.ParentSlot?.Id ?? string.Empty;
    }

    /// <summary>
    /// What is in the named organ slot of a limb, null if it is empty. False if there is no such slot.
    /// </summary>
    public bool TryGetOrganSlotContent(EntityUid part, string slotId, out EntityUid? organ)
    {
        organ = null;
        if (!_limbQuery.TryComp(part, out var limb) || !limb.Organs.ContainsKey(slotId))
            return false;

        organ = ContentOf(part, slotId, true);
        return true;
    }

    #endregion

    #region Putting in and taking out

    /// <summary>
    /// Puts a limb or organ, with all that it carries, into a slot of a limb. All or nothing.
    /// </summary>
    private bool PutInto(EntityUid parent, EntityUid child, string slot, bool organ, bool force = false)
    {
        if (parent == child || ContentOf(parent, slot, organ) != null || Carried(child).Contains(parent))
            return false;

        var holder = HolderOf(parent);
        if (!force && !MayPutInto(child, holder))
            return false;

        // Leaves its old place first, with everything that belongs to that.
        if (ParentOf(child) != null)
        {
            if (!Containers.TryGetContainingContainer((child, null, null), out var old) || !Containers.Remove(child, old))
                return false;
        }

        // Not everything in an organ slot is an organ, for example a xenomorph larva.
        EnsureComp<OrganComponent>(child);
        EnsureComp<ChildOrganComponent>(child);
        EnsureComp<ParentOrganComponent>(parent);
        SetSlot(child, slot, organ);

        var carried = Carried(child);
        _moving++;
        try
        {
            _relations.Relate(parent, child);
            var done = Containers.Insert(child, holder, force: force);
            for (var i = 0; done && i < carried.Count; i++)
            {
                done = Containers.Insert(carried[i], holder, force: true);
            }

            if (!done)
            {
                _relations.Orphan(child);
                if (holder.Contains(child))
                    Containers.Remove(child, holder, force: true);
                TakeAlong(child, carried);
                return false;
            }
        }
        finally
        {
            _moving--;
        }

        Linked(_limbQuery.CompOrNull(parent)?.Body, parent, child, slot);
        return true;
    }

    private bool MayPutInto(EntityUid child, BaseContainer holder)
    {
        _moving++;
        try
        {
            return Containers.CanInsert(child, holder);
        }
        finally
        {
            _moving--;
        }
    }

    // What leaves a limb in a body, such as an animal in the chest cavity, looks for the next container outwards. That must
    // not be the one with all the limbs and organs: nobody could get it out of there.
    private void OnPutInBodyAttempt(Entity<SurgicalBodyComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID != BodyComponent.ContainerID || ent.Comp.Layout == null || _moving > 0)
            return;

        // A new body is put together by official's system. Bodies that the client got from the server are never new.
        if (ent.Comp.Ready || !IsClientSide(ent) && _net.IsClient)
            args.Cancel();
    }

    private void OnPutIntoLimbAttempt(Entity<BodyPartComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == SeveredContainerId && _moving == 0)
            args.Cancel();
    }

    /// <summary>
    /// Puts what hangs on a severed limb into the limb.
    /// </summary>
    private void TakeAlong(EntityUid limb, List<EntityUid> carried)
    {
        if (carried.Count == 0)
            return;

        var own = Containers.EnsureContainer<Container>(limb, SeveredContainerId);
        _moving++;
        try
        {
            foreach (var uid in carried)
            {
                if (!Containers.Insert(uid, own, force: true))
                    Log.Error($"{ToPrettyString(uid)} could not go with {ToPrettyString(limb)}.");
            }
        }
        finally
        {
            _moving--;
        }
    }

    private void SetSlot(EntityUid child, string slot, bool organ)
    {
        var place = EnsureComp<BodySlotComponent>(child);
        place.Slot = slot;
        place.Organ = organ;
        Dirty(child, place);

        // Official's system adds the hand with this name as soon as it is in the body.
        if (!organ && TryComp(child, out HandOrganComponent? hand))
            hand.HandID = slot;
    }

    /// <summary>
    /// Everything a limb or organ in a new place leads to. The link between the wounds comes last, also for limbs that
    /// are off.
    /// </summary>
    private void Linked(EntityUid? body, EntityUid? parent, EntityUid child, string slot)
    {
        if (body is { } bodyUid)
        {
            if (_limbQuery.TryComp(child, out var part) && slot.Contains(GetSlotFromBodyPart(part)))
            {
                AddPart(bodyUid, (child, part), slot);
                RecursiveBodyUpdate((child, part), bodyUid);
            }

            if (_organQuery.TryComp(child, out var organ) && slot.Contains(organ.SlotId))
                AddOrgan((child, organ), bodyUid, parent ?? bodyUid);
        }

        if (parent is { } parentUid)
            _woundSystem.AddWoundableToParent(parentUid, child);
    }

    private void OnTakenFromBody(Entity<SurgicalBodyComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (_timing.ApplyingState)
        {
            // Only what the client shows. Everything else comes from the server.
            if (_limbQuery.TryComp(args.Organ, out var part))
            {
                var ev = new LimbHiddenEvent(ent, (args.Organ, part));
                RaiseLocalEvent(args.Organ, ref ev);
                RaiseLocalEvent(ent, ref ev);
            }

            return;
        }

        if (_moving == 0)
            Unlinked(ent, args.Organ);
    }

    // The client got a limb from the server, for example because somebody came into sight.
    private void OnShownInBody(Entity<SurgicalBodyComponent> ent, ref OrganInsertedIntoEvent args)
    {
        if (!_timing.ApplyingState || !_limbQuery.TryComp(args.Organ, out var part))
            return;

        var ev = new LimbShownEvent(ent, (args.Organ, part));
        RaiseLocalEvent(args.Organ, ref ev);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnTakenFromLimb(Entity<BodyPartComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == ent.Comp.ContainerName)
        {
            // This will remove the chest burst action.
            _insideBodyPart.RemovedFromPart(args.Entity);
            _woundSystem.RemoveWoundableFromParent(ent, args.Entity);
            return;
        }

        if (args.Container.ID == SeveredContainerId && !_timing.ApplyingState && _moving == 0)
            Unlinked(null, args.Entity);
    }

    private void OnPutIntoLimb(Entity<BodyPartComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ent.Comp.ContainerName)
            return;

        // This gives a mob in somebody's chest an action to burst out.
        _insideBodyPart.InsertedIntoPart(args.Entity, ent);
        _woundSystem.AddWoundableToParent(ent, args.Entity);
    }

    /// <summary>
    /// Everything that a limb or organ leads to that has left its place, however that happened.
    /// </summary>
    private void Unlinked(Entity<SurgicalBodyComponent>? body, EntityUid uid)
    {
        var parent = ParentOf(uid);
        var slot = _slotQuery.CompOrNull(uid)?.Slot ?? string.Empty;
        var limb = _limbQuery.CompOrNull(uid);
        if (body is { } surgical && surgical.Comp.RootPart == uid)
        {
            surgical.Comp.RootPart = null;
            Dirty(surgical);
        }

        if (parent != null)
            _relations.Orphan(uid);

        var bodyGoes = body is { } old && TerminatingOrDeleted(old);
        if (limb != null && !bodyGoes)
        {
            var carried = Carried(uid);
            if (TerminatingOrDeleted(uid))
            {
                // What hangs on it is deleted with it, the outermost first.
                carried.Reverse();
                foreach (var child in carried)
                {
                    if (!TerminatingOrDeleted(child))
                        Del(child);
                }
            }
            else
            {
                TakeAlong(uid, carried);
            }
        }

        if (limb is { Body: { } bodyUid } && slot.Contains(GetSlotFromBodyPart(limb)))
        {
            RemovePart(bodyUid, (uid, limb), slot);
            RecursiveBodyUpdate((uid, limb), null);
        }

        if (_organQuery.TryComp(uid, out var organ) && slot.Contains(organ.SlotId))
            RemoveOrgan((uid, organ), parent ?? uid);

        if (parent is { } parentUid)
            _woundSystem.RemoveWoundableFromParent(parentUid, uid);
    }

    /// <summary>
    /// Takes a limb or organ out of where it is, with all it carries.
    /// </summary>
    private bool TakeOut(EntityUid uid, bool reparent = true, bool force = false)
    {
        return ParentOf(uid) != null
               && Containers.TryGetContainingContainer((uid, null, null), out var container)
               && Containers.Remove(uid, container, reparent: reparent, force: force);
    }

    /// <summary>
    /// Takes a limb off without asking whether that is allowed and without putting it anywhere, for a limb that is
    /// deleted right after. False if it does not hang on anything.
    /// </summary>
    public bool ForceDetachPart(EntityUid part)
    {
        return TakeOut(part, reparent: false, force: true);
    }

    /// <summary>
    /// Puts something into an organ slot without asking whether it may go there. The slot has to be empty.
    /// </summary>
    public bool ForceInsertOrgan(EntityUid part, EntityUid organ, string slotId)
    {
        return _limbQuery.TryComp(part, out var limb) && limb.Organs.ContainsKey(slotId) && PutInto(part, organ, slotId, true, force: true);
    }

    /// <summary>
    /// Takes an organ out and puts something else in its place, which does not have to be an organ.
    /// </summary>
    public bool ReplaceOrgan(EntityUid organ, EntityUid replacement)
    {
        return ParentOf(organ) is { } parent
               && _slotQuery.TryComp(organ, out var place)
               && place.Slot is var slot
               && TakeOut(organ)
               && PutInto(parent, replacement, slot, true);
    }

    #endregion

    #region New bodies

    /// <summary>
    /// Official's system has put everything into the body and related it. This gives each its slot and tells everybody,
    /// from the middle outwards, in the order in which bodies were always made.
    /// </summary>
    private void OnNewBody(Entity<SurgicalBodyComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Ready)
            return;

        ent.Comp.Ready = true;
        if (ent.Comp.Layout is not { } layoutId || !TryComp(ent, out BodyComponent? body) || body.Organs is not { } organs)
            return;

        var layout = Prototypes.Index(layoutId);
        var root = organs.ContainedEntities.FirstOrDefault(uid => ParentOf(uid) == null && IsMadeFrom(uid, layout.Organs[layout.Root]));
        if (!_limbQuery.TryComp(root, out var rootPart))
        {
            if (organs.Count > 0)
                Log.Error($"{ToPrettyString(ent)} has no {layout.Root}.");
            return;
        }

        SetSlot(root, GetSlotFromBodyPart(rootPart), false);
        ent.Comp.RootPart = root;
        Dirty(ent);
        Linked(ent, null, root, GetSlotFromBodyPart(rootPart));

        var firstNames = new HashSet<string>();
        var names = new HashSet<string>();
        var frontier = new Queue<(ProtoId<OrganCategoryPrototype> Category, EntityUid Limb)>();
        SettleOrgans(ent, layout, layout.Root, root);
        frontier.Enqueue((layout.Root, root));
        while (frontier.TryDequeue(out var current))
        {
            var limb = current.Limb;
            foreach (var (slot, category, prototype) in layout.GetLimbs(current.Category))
            {
                if (Unplaced(limb, prototype) is not { } child || !_limbQuery.TryComp(child, out var part))
                {
                    Log.Error($"{ToPrettyString(ent)} has no {category}.");
                    continue;
                }

                GiveSlot(limb, (child, part), slot);

                var hand = CompOrNull<HandOrganComponent>(child);
                if (hand != null)
                    firstNames.Add(hand.HandID);
                SetSlot(child, slot, false);
                if (hand != null)
                {
                    names.Add(slot);
                    // Official's system names hands after their prototype, so a second one of the same kind had no name to take.
                    _hands.AddHand(ent.Owner, slot, hand.Data);
                }

                Linked(ent, limb, child, slot);
                SettleOrgans(ent, layout, category, child);
                frontier.Enqueue((category, child));
            }
        }

        foreach (var name in firstNames.Except(names))
        {
            _hands.RemoveHand(ent.Owner, name);
        }

        EnsureComp<SurgeryTargetComponent>(ent);
    }

    private void SettleOrgans(EntityUid body, BodyLayoutPrototype layout, ProtoId<OrganCategoryPrototype> category, EntityUid limb)
    {
        foreach (var (slot, organCategory, prototype) in layout.GetOrgans(category))
        {
            if (Unplaced(limb, prototype) is not { } organ)
            {
                Log.Error($"{ToPrettyString(body)} has no {organCategory}.");
                continue;
            }

            TryCreateOrganSlot(limb, slot, out _);
            SetSlot(organ, slot, true);
            Linked(body, limb, organ, slot);
        }
    }

    /// <summary>
    /// Makes sure that a limb has the slot for another one, and tells the other one that this is its slot.
    /// </summary>
    private void GiveSlot(EntityUid parent, Entity<BodyPartComponent> limb, string slot)
    {
        var partSlot = new BodyPartSlot(slot, limb.Comp.PartType, limb.Comp.Symmetry);
        if (_limbQuery.TryComp(parent, out var parentPart))
        {
            // The slots in the prototypes have no side, and a slot without one would take a right limb on the left.
            parentPart.Children[slot] = partSlot;
            Dirty(parent, parentPart);
        }

        limb.Comp.ParentSlot = partSlot;
        Dirty(limb);
    }

    private bool IsMadeFrom(EntityUid uid, EntProtoId prototype)
    {
        return Prototype(uid)?.ID == prototype.Id;
    }

    // Two of the same kind on one limb are alike, so it doesn't matter which one goes where. Official's category can't tell them apart.
    private EntityUid? Unplaced(EntityUid limb, EntProtoId prototype)
    {
        if (!_parentQuery.TryComp(limb, out var parent))
            return null;

        foreach (var child in parent.Children)
        {
            if (!_slotQuery.HasComp(child) && IsMadeFrom(child, prototype))
                return child;
        }

        return null;
    }

    /// <summary>
    /// Goes through what a body should have, from the middle outwards, and makes the organs that are missing.
    /// </summary>
    /// <param name="ent">The body.</param>
    /// <param name="limbs">Whether to make missing limbs too. Without this, what belongs into those is left out.</param>
    /// <param name="present">Called for each organ that is still there.</param>
    private void Restore(Entity<SurgicalBodyComponent> ent, bool limbs, Action<EntityUid>? present = null)
    {
        if (ent.Comp.Layout is not { } layoutId || GetRootPartOrNull(ent.Owner) is not { } root)
            return;

        var layout = Prototypes.Index(layoutId);
        var frontier = new Queue<(ProtoId<OrganCategoryPrototype> Category, EntityUid Limb)>();
        frontier.Enqueue((layout.Root, root));
        while (frontier.TryDequeue(out var current))
        {
            var limb = current.Limb;
            foreach (var (slot, _, prototype) in layout.GetOrgans(current.Category))
            {
                if (ContentOf(limb, slot, true) is { } there)
                {
                    present?.Invoke(there);
                    continue;
                }

                TryCreateOrganSlot(limb, slot, out _);
                var made = PredictedSpawnAtPosition(prototype, new EntityCoordinates(ent, Vector2.Zero));
                PutInto(limb, made, slot, true, force: true);
            }

            foreach (var (slot, category, prototype) in layout.GetLimbs(current.Category))
            {
                if (ContentOf(limb, slot, false) is not { } child)
                {
                    if (!limbs)
                        continue;

                    child = SpawnAttachedTo(prototype, new EntityCoordinates(ent, Vector2.Zero));
                    GiveSlot(limb, (child, Comp<BodyPartComponent>(child)), slot);
                    PutInto(limb, child, slot, false, force: true);
                }

                frontier.Enqueue((category, child));
            }
        }
    }

    #endregion
}
