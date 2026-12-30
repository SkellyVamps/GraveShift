// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Marks an engine or atmospherics machine, or a pipe. Building, repairing and moving one is Station Systems work
/// instead of Workmanship.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class StationSystemsMachineComponent : Component;
