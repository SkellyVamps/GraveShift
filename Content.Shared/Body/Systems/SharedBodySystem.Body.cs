// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Body.Components; // GraveShift
using System.Linq;
using System.Numerics;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.DragDrop;
using Content.Shared.Gibbing.Components;
using Content.Shared.Gibbing.Events;
using Content.Shared.Gibbing.Systems;
using Content.Shared.Inventory;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Utility;

// Shitmed Change
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Body.Part;
using Content.Shared._Shitmed.CCVar;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Mobs.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Standing;
using Robust.Shared.Network;
using Content.Shared.Rejuvenate;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Content.Shared.FixedPoint;

namespace Content.Shared.Body.Systems;

public partial class SharedBodySystem
{
    /*
     * tl;dr of how bobby works
     * GraveShift - see SharedBodySystem.Storage.cs for where limbs and organs are.
     * - InitialBodyComponent makes all limbs and organs on MapInit, SurgicalBodyComponent names the layout with their slots.
     * - From the root part outwards, every body part can hold other body parts (e.g. arm, hand, etc.) and organs.
     */

    //[Dependency] private readonly InventorySystem _inventory = default!; goob todo marty kill later prob.
    [Dependency] private readonly GibbingSystem _gibbingSystem = default!;
    [Dependency] private readonly SharedAudioSystem _audioSystem = default!;

    // Shitmed Change Start
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly WoundSystem _woundSystem = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly TraumaSystem _trauma = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    // Shitmed Change End

    private const float GibletLaunchImpulse = 8;
    private const float GibletLaunchImpulseVariance = 3;
    private float _medicalHealingTickrate = 2f;

    private void InitializeBody()
    {
        SubscribeLocalEvent<BodyComponent, ComponentRemove>(OnBodyCompRemoved); // GraveShift - the containers are official's now, see SharedBodySystem.Storage.cs
        SubscribeLocalEvent<BodyComponent, StandAttemptEvent>(OnStandAttempt); // Shitmed Change
        SubscribeLocalEvent<BodyComponent, ProfileLoadFinishedEvent>(OnProfileLoadFinished); // Shitmed change
        SubscribeLocalEvent<BodyComponent, IsEquippingAttemptEvent>(OnBeingEquippedAttempt); // Shitmed Change
        SubscribeLocalEvent<BodyComponent, AttemptStopPullingEvent>(OnAttemptStopPulling); // Goobstation

        // Shitmed Change: to prevent people from falling immediately as rejuvenated
        SubscribeLocalEvent<BodyComponent, RejuvenateEvent>(OnRejuvenate);
        Subs.CVar(_cfg, SurgeryCVars.MedicalHealingTickrate, val => _medicalHealingTickrate = val, true);
    }

    private void OnAttemptStopPulling(Entity<BodyComponent> ent, ref AttemptStopPullingEvent args) // Goobstation
    {
        if (args.User == null || !Exists(args.User.Value))
            return;

        if (args.User.Value != ent.Owner)
            return;

        if (!TryComp(ent, out SurgicalBodyComponent? surgicalBody) // GraveShift
            || surgicalBody.LegEntities.Count > 0 || surgicalBody.RequiredLegs == 0)
            return;

        args.Cancelled = true;
    }

    // GraveShift - a body that is taken away and given again starts afresh
    private void OnBodyCompRemoved(Entity<BodyComponent> ent, ref ComponentRemove args)
    {
        // The server tells the client about both.
        if (!_timing.ApplyingState && !TerminatingOrDeleted(ent))
            RemComp<SurgicalBodyComponent>(ent);
    }

    /// <summary>
    /// Gets all child body parts of this entity, including the root entity.
    /// </summary>
    public IEnumerable<(EntityUid Id, BodyPartComponent Component)> GetBodyChildren(
        EntityUid? id,
        BodyComponent? body = null,
        BodyPartComponent? rootPart = null)
    {
        if (id is null
            || GetRootPartOrNull((id.Value, body)) is not { } root
            || !Resolve(root, ref rootPart, logMissing: false))
        {
            yield break;
        }

        foreach (var child in GetBodyPartChildren(root, rootPart))
        {
            yield return child;
        }
    }

    // Goobstation start
    public IEnumerable<(EntityUid Id, BodyPartComponent Component)> GetVitalBodyChildren(
        EntityUid? id,
        BodyComponent? body = null,
        BodyPartComponent? rootPart = null)
    {
        if (id is null
            || GetRootPartOrNull((id.Value, body)) is not { } root
            || !Resolve(root, ref rootPart, logMissing: false))
        {
            yield break;
        }

        foreach (var child in GetBodyPartChildren(root, rootPart))
        {
            if ((int) (child.Component.PartType & BodyPartType.Vital) != 0)
                yield return child;
        }
    }
    // Goobstation end

    public IEnumerable<(EntityUid Id, SurgicalOrganComponent Component)> GetBodyOrgans(
        EntityUid? bodyId,
        BodyComponent? body = null)
    {
        if (bodyId is null || !Resolve(bodyId.Value, ref body, logMissing: false))
            yield break;

        foreach (var part in GetBodyChildren(bodyId, body))
        {
            foreach (var organ in GetPartOrgans(part.Id, part.Component))
            {
                yield return organ;
            }
        }
    }

    /// <summary>
    /// Returns all body part slots for this entity.
    /// </summary>
    /// <param name="bodyId"></param>
    /// <param name="body"></param>
    /// <returns></returns>
    public IEnumerable<BodyPartSlot> GetBodyAllSlots(
        EntityUid bodyId,
        BodyComponent? body = null)
    {
        if (GetRootPartOrNull((bodyId, body)) is not { } root)
        {
            yield break;
        }

        foreach (var slot in GetAllBodyPartSlots(root))
        {
            yield return slot;
        }
    }

    public virtual HashSet<EntityUid> GibBody(
        EntityUid bodyId,
        bool gibOrgans = false,
        BodyComponent? body = null,
        bool launchGibs = true,
        Vector2? splatDirection = null,
        float splatModifier = 1,
        Angle splatCone = default,
        SoundSpecifier? gibSoundOverride = null,
        // Shitmed Change
        GibType gib = GibType.Gib,
        GibContentsOption contents = GibContentsOption.Drop,
        List<string>? allowedContainers = null,
        List<string>? excludedContainers = null)
    {
        var gibs = new HashSet<EntityUid>();

        if (!Resolve(bodyId, ref body, logMissing: false))
            return gibs;

        if (TryGetRootPart(bodyId, out var root) && TryComp(root.Value.Owner, out GibbableComponent? gibbable)) // ShitMed - TryGet
            gibSoundOverride ??= gibbable.GibSound;

        // GraveShift - before the limbs go: what is in a hand falls together with it
        var items = HasComp<InventoryComponent>(bodyId) ? _inventory.GetHandOrInventoryEntities(bodyId).ToArray() : [];

        var parts = GetBodyChildren(bodyId, body).ToArray();
        gibs.EnsureCapacity(parts.Length);
        foreach (var part in parts)
        {
            // GraveShift - what is in the limb or hangs on it drops first, it used to be inside
            if (gibOrgans || contents != GibContentsOption.Skip)
                DropChildren(bodyId, part.Id, ref gibs, splatDirection, splatModifier, splatCone);

            _gibbingSystem.TryGibEntityWithRef(bodyId, part.Id, gib, contents, ref gibs, playAudio: false,
                launchGibs: true, launchDirection: splatDirection, launchImpulse: GibletLaunchImpulse * splatModifier,
                launchImpulseVariance: GibletLaunchImpulseVariance, launchCone: splatCone,
                allowedContainers: allowedContainers, excludedContainers: excludedContainers);
        }

        var bodyTransform = Transform(bodyId);
        foreach (var item in items) // GraveShift
        {
            if (TerminatingOrDeleted(item))
                continue;

            SharedTransform.DropNextTo(item, (bodyId, bodyTransform));
            gibs.Add(item);
        }
        _audioSystem.PlayPredicted(gibSoundOverride, bodyTransform.Coordinates, null);
        return gibs;
    }

    // GraveShift
    private void DropChildren(EntityUid outer, EntityUid limb, ref HashSet<EntityUid> gibs, Vector2? direction, float modifier, Angle cone)
    {
        if (!_parentQuery.TryComp(limb, out var parent))
            return;

        foreach (var child in parent.Children.ToArray())
        {
            _gibbingSystem.TryGibEntityWithRef(outer, child, GibType.Drop, GibContentsOption.Skip, ref gibs, playAudio: false,
                launchDirection: direction, launchImpulse: GibletLaunchImpulse * modifier,
                launchImpulseVariance: GibletLaunchImpulseVariance, launchCone: cone);
        }
    }

    // Shitmed Change Start

    public virtual HashSet<EntityUid> GibPart(
        EntityUid partId,
        BodyPartComponent? part = null,
        bool launchGibs = true,
        Vector2? splatDirection = null,
        float splatModifier = 1,
        Angle splatCone = default,
        SoundSpecifier? gibSoundOverride = null)
    {
        var gibs = new HashSet<EntityUid>();

        if (!Resolve(partId, ref part, logMissing: false)
            || part.Body is not null)
            return gibs;

        DropChildren(partId, partId, ref gibs, splatDirection, splatModifier, splatCone); // GraveShift
        _gibbingSystem.TryGibEntityWithRef(partId, partId, GibType.Gib, GibContentsOption.Drop, ref gibs,
                playAudio: true, launchGibs: true, launchDirection: splatDirection, launchImpulse: GibletLaunchImpulse * splatModifier,
                launchImpulseVariance: GibletLaunchImpulseVariance, launchCone: splatCone);

        if (HasComp<InventoryComponent>(partId))
        {
            foreach (var item in _inventory.GetHandOrInventoryEntities(partId))
            {
                SharedTransform.AttachToGridOrMap(item);
                gibs.Add(item);
            }
        }
        _audioSystem.PlayPredicted(gibSoundOverride, Transform(partId).Coordinates, null);
        return gibs;
    }

    /// <summary>
    /// [Woundmed]
    /// Behavior for burning a part away.
    /// If is root will destroy whole body lol
    /// </summary>
    public virtual EntityUid? TryBurnPart(Entity<BodyPartComponent> part,
        bool destroyWholeIfRoot = true)
    {
        if (part.Comp.Body is not { } bodyUid)
            return null;

        // TODO reminder: remember if rootpart is deleted that breaks everything rn btw
        // so basically todo fix destroyWholeIfRoot = false
        if (IsPartRoot(bodyUid, part) && destroyWholeIfRoot)
        {
            foreach (var item in _inventory.GetHandOrInventoryEntities(bodyUid))
            {
                SharedTransform.DropNextTo(item, bodyUid); // kill yourself
            }
            QueueDel(bodyUid);
            return bodyUid;
        }
        else
        {
            DropSlotContents(part);
            QueueDel(part);
            return part;
        }
    }

    private void OnProfileLoadFinished(EntityUid uid, BodyComponent component, ProfileLoadFinishedEvent args)
    {
        if (!HasComp<HumanoidAppearanceComponent>(uid)
            || TerminatingOrDeleted(uid)
            || !Initialized(uid))
            return;

        foreach (var part in GetBodyChildren(uid, component))
            TryNoteOwner(uid, (part.Id, part.Component)); // GraveShift - the limb has its looks already

        _humanoid.MarkProfileLoaded(uid); // GraveShift
    }

    private void OnStandAttempt(Entity<BodyComponent> ent, ref StandAttemptEvent args)
    {
        if (TryComp(ent, out SurgicalBodyComponent? surgicalBody) // GraveShift
            && surgicalBody.LegEntities.Count < surgicalBody.RequiredLegs)
            args.Cancel();
    }

    private void OnBeingEquippedAttempt(Entity<BodyComponent> ent, ref IsEquippingAttemptEvent args)
    {
        if (!TryComp(args.EquipTarget, out SurgicalBodyComponent? targetBody) // GraveShift
            || targetBody.Layout == null
            || HasComp<BorgChassisComponent>(args.EquipTarget))
            return;

        if (TryGetPartFromSlotContainer(args.Slot, out var bodyPart)
            && bodyPart is not null)
        {
            var bodyPartString = bodyPart.Value.ToString().ToLower();
            var layout = Prototypes.Index(targetBody.Layout.Value); // GraveShift
            var hasPartConnection = layout.HasSingleLimb(bodyPart.Value); // GraveShift

            if (hasPartConnection
                && !GetBodyChildrenOfType(args.EquipTarget, bodyPart.Value).Any())
            {
                _popup.PopupEntity(Loc.GetString("equip-part-missing-error",
                    ("target", args.EquipTarget), ("part", bodyPartString)), args.User, args.User);
                args.Cancel();
            }
        }
    }

    private void OnRejuvenate(EntityUid ent, BodyComponent body, ref RejuvenateEvent args)
    {
        RestoreBody((ent, body)); // Goobstation
    }

    // Goob edit start
    public void RestoreBody(Entity<BodyComponent?> entity)
    {
        if (!Resolve(entity, ref entity.Comp, false))
            return;

        var ent = entity.Owner;
        var body = entity.Comp;

        // GraveShift start
        if (!_surgicalQuery.TryComp(ent, out var surgicalBody)
            || surgicalBody.Layout == null
            || GetRootPartOrNull(ent) == null)
            return;

        Restore((ent, surgicalBody), true, organ =>
        {
            foreach (var modifier in Comp<SurgicalOrganComponent>(organ).IntegrityModifiers)
            {
                _trauma.TryRemoveOrganDamageModifier(organ, modifier.Key.Item2, modifier.Key.Item1);
            }
        });
        // GraveShift end

        if (_trauma.TryGetBodyTraumas(ent, out var traumas, bodyComp: body))
            foreach (var trauma in traumas)
                _trauma.RemoveTrauma(trauma);

        foreach (var bodyPart in GetBodyChildren(ent, body))
        {
            if (!TryComp<WoundableComponent>(bodyPart.Id, out var woundable))
                continue;

            var bone = woundable.Bone.ContainedEntities.FirstOrNull();
            if (TryComp<BoneComponent>(bone, out var boneComp))
                _trauma.SetBoneIntegrity(bone.Value, boneComp.IntegrityCap, boneComp);

            _woundSystem.TryHaltAllBleeding(bodyPart.Id, woundable);
            _woundSystem.ForceHealWoundsOnWoundable(bodyPart.Id, out _);
        }
    }
    // Goob edit end

    /// <summary>
    /// Gets all child body parts of this entity that have component T, including the root entity if it has component T.
    /// </summary>
    public IEnumerable<(EntityUid Id, BodyPartComponent BodyPart, T Component)> GetBodyChildrenWithComponent<T>(
        EntityUid? id,
        BodyComponent? body = null,
        BodyPartComponent? rootPart = null)
        where T : IComponent
    {
        if (id is null
            || GetRootPartOrNull((id.Value, body)) is not { } root
            || !Resolve(root, ref rootPart, logMissing: false))
        {
            yield break;
        }

        foreach (var child in GetBodyPartChildrenWithComponent<T>(root, rootPart))
        {
            yield return child;
        }
    }

    /// <summary>
    /// Returns all body part components for this entity including itself that have component T.
    /// </summary>
    public IEnumerable<(EntityUid Id, BodyPartComponent BodyPart, T Component)> GetBodyPartChildrenWithComponent<T>(
        EntityUid partId,
        BodyPartComponent? part = null)
        where T : IComponent
    {
        if (!Resolve(partId, ref part, logMissing: false))
            yield break;

        var query = GetEntityQuery<T>();

        // Check if the current part has the component
        if (query.TryGetComponent(partId, out var component))
            yield return (partId, part, component);

        foreach (var slotId in part.Children.Keys)
        {
            if (ContentOf(partId, slotId, false) is not { } child || !_limbQuery.TryComp(child, out var childPart))
                continue;

            foreach (var value in GetBodyPartChildrenWithComponent<T>(child, childPart))
            {
                yield return value;
            }
        }
    }

    // Shitmed Change End
}
