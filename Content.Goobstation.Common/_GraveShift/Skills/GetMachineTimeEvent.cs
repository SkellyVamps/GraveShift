// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common._GraveShift.Skills;

/// <summary>
/// What a machine does for the one who started it.
/// </summary>
public enum CrewMachineWork : byte
{
    /// <summary>
    /// A microwave cooks a recipe.
    /// </summary>
    Cooking,

    /// <summary>
    /// An electric grinder grinds or juices.
    /// </summary>
    Grinding,
}

/// <summary>
/// Raised on someone who starts a machine that then works by itself, to change how long it takes. It is not raised when
/// a machine starts without anybody. Handlers multiply <see cref="Multiplier"/>.
/// </summary>
[ByRefEvent]
public record struct GetMachineTimeEvent(CrewMachineWork Work, float Multiplier = 1f);
