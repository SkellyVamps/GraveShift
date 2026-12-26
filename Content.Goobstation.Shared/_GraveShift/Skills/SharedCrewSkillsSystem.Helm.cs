// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Mech.Components;
using Content.Shared.Mech.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

// Helm: how strongly a shuttle answers its pilot, and how fast a mech walks for the one inside. A shuttle asks for the
// number whenever someone steers. A mech keeps its speed, so it is worked out again when the pilot or their skills
// change.
public abstract partial class SharedCrewSkillsSystem
{
    [Dependency] private MechSystem _mech = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private VehicleSystem _vehicle = default!;

    private static readonly ProtoId<CrewSkillPrototype> HelmSkill = "Helm";
    private static readonly ProtoId<CrewSkillEffectPrototype> ShuttleHandling = "ShuttleHandling";
    private static readonly ProtoId<CrewSkillEffectPrototype> MechSpeed = "MechSpeed";

    private void InitializeHelm()
    {
        // The game's own systems already listen for this on the mech and on the vehicle.
        SubscribeLocalEvent<MovementSpeedModifierComponent, VehicleOperatorSetEvent>(OnPilotChanged);
        SubscribeLocalEvent<VehicleOperatorComponent, CrewSkillsChangedEvent>(OnPilotSkillsChanged);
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

    /// <summary>
    /// A pilot got in, or left, whichever way: climbing out, being pulled out or being teleported.
    /// </summary>
    private void OnPilotChanged(Entity<MovementSpeedModifierComponent> ent, ref VehicleOperatorSetEvent args)
    {
        if (HasComp<MechComponent>(ent) && !TerminatingOrDeleted(ent))
            UpdateMech(ent, args.NewOperator);
    }

    private void OnPilotSkillsChanged(Entity<VehicleOperatorComponent> ent, ref CrewSkillsChangedEvent args)
    {
        if (_mech.TryGetMech(ent, out var mech))
            UpdateMech(mech, ent);
    }

    private void UpdateMech(EntityUid mech, EntityUid? pilot)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(mech);

        if (pilot is { } user && GetFactor(user, MechSpeed) < 1f)
            OnPenaltyFelt(user, HelmSkill);
    }

    private void OnRefreshMechSpeed(Entity<MechComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_vehicle.GetOperatorOrNull(ent.Owner) is { } pilot)
            args.ModifySpeed(GetFactor(pilot, MechSpeed));
    }
}
