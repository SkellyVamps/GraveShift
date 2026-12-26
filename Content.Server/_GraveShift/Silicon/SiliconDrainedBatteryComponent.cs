// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._EinsteinEngines.Silicon.Charge;
using Robust.Shared.Timing;

namespace Content.Server._GraveShift.Silicon;

/// <summary>
/// The steady drain that a battery powered silicon puts on this battery, which is either its own or a power cell in it.
/// It is on the battery, so a silicon with both can never drain the wrong one.
/// </summary>
/// <remarks>
/// Only the server knows it, so a client may show the battery of an IPC without the drain. Nothing reads it there.
/// </remarks>
/// <remarks>
/// <see cref="SiliconChargeSystem"/> claims the drain again in every tick and takes this component off once nobody did.
/// That covers death, ghosting, a removed cell and a deleted silicon without a case for each.
/// </remarks>
[RegisterComponent, UnsavedComponent, Access(typeof(SiliconChargeSystem))]
public sealed partial class SiliconDrainedBatteryComponent : Component
{
    /// <summary>
    /// The drain in watts that is part of the battery's charge rate.
    /// </summary>
    [ViewVariables]
    public float DrainRate;

    /// <summary>
    /// The tick in which a silicon last used this battery.
    /// </summary>
    [ViewVariables]
    public GameTick LastClaimed;

    /// <summary>
    /// When a changed drain may be applied next. The rate is networked, so it does not follow every small change.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextRateUpdate;
}
