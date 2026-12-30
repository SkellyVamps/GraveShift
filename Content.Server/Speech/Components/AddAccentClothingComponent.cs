// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Speech.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server.Speech.Components;

/// <summary>
///     Applies accent to user while they wear entity as a clothing.
/// </summary>
/// <remarks>
///     Goobstation - official replaced this with <c>relayAccent: true</c> on the accent components themselves,
///     kept for Goob accents that aren't <see cref="Content.Shared.Speech.Components.BaseAccentComponent"/>s
///     (animal/wizard accents, streetpunk, ...).
/// </remarks>
[RegisterComponent]
public sealed partial class AddAccentClothingComponent : Component
{
    /// <summary>
    ///     Component name for accent that will be applied.
    /// </summary>
    [DataField("accent", required: true)]
    public string Accent = default!;

    /// <summary>
    ///     What <see cref="ReplacementAccentPrototype"/> to use.
    ///     Will be applied only with <see cref="Content.Shared.Speech.Components.ReplacementAccentComponent"/>.
    /// </summary>
    [DataField("replacement")]
    public ProtoId<ReplacementAccentPrototype>? ReplacementPrototype;

    /// <summary>
    ///     Is that clothing is worn and affecting someones accent?
    /// </summary>
    public bool IsActive = false;
}
