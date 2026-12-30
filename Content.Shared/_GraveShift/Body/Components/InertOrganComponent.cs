// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared._GraveShift.Body.Components;

/// <summary>
/// An organ that is in the body and drops when somebody is gibbed, but does nothing yet: ears and the appendix.
/// Wounds don't damage it and nobody who takes one organ of a body gets it instead of one that matters.
/// Take this off an organ as soon as it gets a use.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class InertOrganComponent : Component;
