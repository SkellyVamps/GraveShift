// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Shared._GraveShift.Temperature;

/// <summary>
/// Brings a body that a power chilled back to the temperature it had before. See <see cref="BodyRewarmingSystem"/>.
/// </summary>
[RegisterComponent, Access(typeof(BodyRewarmingSystem))]
public sealed partial class BodyRewarmingComponent : Component
{
    /// <summary>
    /// The temperature, in kelvin, at which the body has recovered.
    /// </summary>
    [DataField]
    public float TargetTemperature;

    /// <summary>
    /// False while the power still has to finish chilling the body.
    /// </summary>
    [DataField]
    public bool Warming;

    /// <summary>
    /// Time until the next step, in seconds.
    /// </summary>
    [DataField]
    public float NextStep = 1f;

    /// <summary>
    /// Seconds until this gives up, so that somebody who keeps losing heat isn't kept warm forever.
    /// Every use of a power starts it again.
    /// </summary>
    [DataField]
    public float TimeLeft;
}
