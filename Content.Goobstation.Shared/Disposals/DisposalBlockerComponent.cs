// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared.Disposals;

/// <summary>
/// A disposal pipe that only lets entities leave through its first exit, blocking travel the other way.
/// GraveShift: moved to shared for official's predicted disposals (was a server-side DisposalTransitComponent).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DisposalBlockerComponent : Component;
