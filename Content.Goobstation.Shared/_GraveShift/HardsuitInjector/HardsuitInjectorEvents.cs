// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.HardsuitInjector;

/// <summary>
/// Raised on the suit when its wearer uses the "injector compartment" action.
/// </summary>
public sealed partial class HardsuitInjectorToggleActionEvent : InstantActionEvent;

/// <summary>
/// Raised on the suit when its wearer uses the "fire suit injector" action.
/// </summary>
public sealed partial class HardsuitInjectorInjectActionEvent : InstantActionEvent;

/// <summary>
/// Raised on the suit when somebody other than the wearer finishes opening or closing the compartment.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class HardsuitInjectorToggleDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// The state the compartment should end up in.
    /// </summary>
    public bool Open;

    public HardsuitInjectorToggleDoAfterEvent(bool open)
    {
        Open = open;
    }

    public override DoAfterEvent Clone() => this;
}
