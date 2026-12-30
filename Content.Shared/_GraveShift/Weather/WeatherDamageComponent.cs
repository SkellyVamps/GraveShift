// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage;
using Content.Shared.Weather;
using Content.Shared.Whitelist;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._GraveShift.Weather;

/// <summary>
/// Makes a weather status effect hurt living mobs that are out in it.
/// Used together with <see cref="WeatherStatusEffectComponent"/>. Nothing is hurt while the weather fades in or out.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WeatherDamageComponent : Component
{
    /// <summary>
    /// Damage dealt to every exposed mob at each update.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier Damage = default!;

    /// <summary>
    /// Mobs that match this take no damage.
    /// </summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>
    /// How long to wait between two updates.
    /// </summary>
    [DataField]
    public TimeSpan UpdateDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// When to deal damage next.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
