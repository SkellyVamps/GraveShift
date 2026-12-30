// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Radio;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// The radio channels that make a radio a voice disguiser. The game reads the entry <see cref="Default"/>.
/// </summary>
[Prototype]
public sealed partial class VoiceDisguiserChannelsPrototype : IPrototype
{
    public static readonly ProtoId<VoiceDisguiserChannelsPrototype> Default = "Default";

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public HashSet<ProtoId<RadioChannelPrototype>> Channels = new();
}
