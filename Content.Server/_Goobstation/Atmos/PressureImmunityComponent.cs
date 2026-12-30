// SPDX-License-Identifier: MIT

// Goobstation - official replaced PressureImmunityComponent with a status effect (#43667).
// Goob keeps the component because a lot of Goob content adds/removes it directly; it now feeds
// RefreshPressureImmunityEvent through PressureImmunitySystem.
// ReSharper disable once CheckNamespace
namespace Content.Server.Atmos.Components;

[RegisterComponent]
public sealed partial class PressureImmunityComponent : Component
{
}
