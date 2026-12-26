// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Vehicle.Components;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.Vehicles;

/// <summary>
/// GraveShift - What Goob's vehicles have on top of official's <see cref="VehicleComponent"/>: horn, siren, engine sound,
/// breaking down, an overlay and drawing over the rider. Was Goob's own vehicle component.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VehicleExtrasComponent : Component
{
    /// <summary>
    /// GraveShift - The operator while the vehicle can run. Nobody drives a vehicle without its key, even with an operator.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Driver;

    [ViewVariables]
    public EntityUid? HornAction;

    [ViewVariables]
    public EntityUid? SirenAction;

    public bool SirenEnabled = false;

    public EntityUid? SirenStream;

    /// <summary>
    /// What sound to play when the driver presses the horn action (plays once)
    /// </summary>
    [DataField]
    public SoundSpecifier? HornSound;

    /// <summary>
    /// What sound to play when the driver presses the siren action (loops)
    /// </summary>
    [DataField]
    public SoundSpecifier? SirenSound;

    /// <summary>
    /// If they should be rendered ontop of the vehicle if true or behind
    /// </summary>
    [DataField]
    public VehicleRenderOver RenderOver = VehicleRenderOver.None;

    /// <summary>
    /// prevent removal of the key when there is a driver
    /// </summary>
    [DataField]
    public bool PreventEjectOfKey = true;

    /// <summary>
    /// if the Vehicle is broken
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsBroken;

    /// <summary>
    /// The entity prototype to spawn as an overlay on the driver.
    /// </summary>
    [DataField]
    public EntProtoId? OverlayPrototype;

    /// <summary>
    /// The currently active overlay entity, so we can delete it on unbuckle. Only known to the server.
    /// </summary>
    [ViewVariables]
    public EntityUid? ActiveOverlay;
}

[Serializable, NetSerializable, Flags]
public enum VehicleRenderOver
{
    None = 0,
    North = 1,
    NorthEast = 2,
    East = 4,
    SouthEast = 8,
    South = 16,
    SouthWest = 32,
    West = 64,
    NorthWest = 128,
}
