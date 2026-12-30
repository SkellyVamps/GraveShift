// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._GraveShift.Construction;

/// <summary>
/// Raised on someone who started to craft an item or to build a structure, when the wait is over or was interrupted.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class InitialConstructionDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// Which build this is about, as one person can have several going. Only the server knows the rest of it.
    /// </summary>
    [DataField]
    public int Build;

    private InitialConstructionDoAfterEvent()
    {
    }

    public InitialConstructionDoAfterEvent(int build)
    {
        Build = build;
    }

    public override DoAfterEvent Clone() => new InitialConstructionDoAfterEvent(Build);
}
