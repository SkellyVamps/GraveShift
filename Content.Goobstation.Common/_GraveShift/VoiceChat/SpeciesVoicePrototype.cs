// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// The light touch a species adds to the voice.
/// </summary>
[Serializable, NetSerializable]
public enum VoiceSpeciesColour : byte
{
    None,
    Hiss,
    Flutter,
    Woody,
    Chitter,
    Buzz,
    Wobble,
    Rasp,
    Chirp,
    Airy,
    Purr,
    Growl,
    Thin,
    Chest,
    Shaggy,
    Stout,
    Wet,
    Hollow,
    Twilight,
    Synthetic,
    Trill,
}

/// <summary>
/// Which touch a species has. A species without one of these has none.
/// </summary>
[Prototype]
public sealed partial class SpeciesVoicePrototype : IPrototype
{
    /// <summary>
    /// The id of the species.
    /// </summary>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public VoiceSpeciesColour Colour;
}
