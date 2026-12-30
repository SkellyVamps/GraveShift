// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Marks a medical bed. Someone buckled to one counts as a patient, so Patient Care also speeds up injecting them.
/// Stasis beds and operating tables count without it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CrewSkillMedicalBedComponent : Component;
