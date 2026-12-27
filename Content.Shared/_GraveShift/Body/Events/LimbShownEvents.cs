// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Part;

namespace Content.Shared._GraveShift.Body.Events;

/// <summary>
/// Raised on a client, on the limb and on the body, when the server's state put a limb into a body. Only for what is
/// shown: the usual events are not raised then, because what they lead to comes from the server too.
/// </summary>
[ByRefEvent]
public readonly record struct LimbShownEvent(EntityUid Body, Entity<BodyPartComponent> Limb);

/// <summary>
/// The opposite of <see cref="LimbShownEvent"/>, also when somebody goes out of sight.
/// </summary>
[ByRefEvent]
public readonly record struct LimbHiddenEvent(EntityUid Body, Entity<BodyPartComponent> Limb);
