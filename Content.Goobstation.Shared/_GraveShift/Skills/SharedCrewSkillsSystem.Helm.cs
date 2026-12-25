// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Mech.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

// Helm: how strongly a shuttle answers its pilot, and how fast a mech walks for the one inside. A shuttle asks for the
// number whenever someone steers. A mech keeps its speed, so it is worked out again when the pilot or their skills
// change.
public abstract partial class SharedCrewSkillsSystem
{
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    private static readonly ProtoId<CrewSkillPrototype> HelmSkill = "Helm";
    private static readonly ProtoId<CrewSkillEffectPrototype> ShuttleHandling = "ShuttleHandling";
    private static readonly ProtoId<CrewSkillEffectPrototype> MechSpeed = "MechSpeed";

    private void InitializeHelm()
    {
        // The game's own systems already listen for things put into a mech and for a pilot taken out of a container.
        // These are the other end of the same two moments.
        SubscribeLocalEvent<MechPilotComponent, EntGotInsertedIntoContainerMessage>(OnPilotInserted);
        SubscribeLocalEvent<MechComponent, EntRemovedFromContainerMessage>(OnRemovedFromMech);
        SubscribeLocalEvent<MechPilotComponent, CrewSkillsChangedEvent>(OnPilotSkillsChanged);
        SubscribeLocalEvent<MechComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMechSpeed);
    }

    /// <summary>
    /// The multiplier on the thrust, turning and braking of someone who steers a shuttle right now. It tells them when
    /// a penalty makes the shuttle weaker, so do not ask for someone who only looks at the console.
    /// </summary>
    public float SteerShuttle(EntityUid pilot)
    {
        var factor = GetFactor(pilot, ShuttleHandling);
        if (factor < 1f)
            OnPenaltyFelt(pilot, HelmSkill);

        return factor;
    }

    private void OnPilotInserted(Entity<MechPilotComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        UpdateMech(ent);
    }

    private void OnPilotSkillsChanged(Entity<MechPilotComponent> ent, ref CrewSkillsChangedEvent args)
    {
        UpdateMech(ent);
    }

    private void UpdateMech(Entity<MechPilotComponent> pilot)
    {
        if (!TryComp<MechComponent>(pilot.Comp.Mech, out var mech) || mech.PilotSlot?.ContainedEntity != pilot.Owner)
            return;

        _movementSpeed.RefreshMovementSpeedModifiers(pilot.Comp.Mech);

        if (GetFactor(pilot, MechSpeed) < 1f)
            OnPenaltyFelt(pilot, HelmSkill);
    }

    /// <summary>
    /// The pilot left, whichever way: climbing out, being pulled out or being teleported.
    /// </summary>
    private void OnRemovedFromMech(Entity<MechComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == ent.Comp.PilotSlotId && !TerminatingOrDeleted(ent))
            _movementSpeed.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnRefreshMechSpeed(Entity<MechComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.PilotSlot?.ContainedEntity is { } pilot)
            args.ModifySpeed(GetFactor(pilot, MechSpeed));
    }
}
