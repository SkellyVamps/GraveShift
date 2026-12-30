// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using Content.Shared.Radio;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// A voice-only channel inside a radio channel. Everyone whose radio can talk on <see cref="Parent"/> can use it, and
/// hears it while it is their primary or secondary channel. It goes through the same telecommunications as its parent.
/// </summary>
/// <remarks>
/// Radio channels and voice-only channels are named by plain strings in the voice code, so an id must never be the id
/// of a radio channel too. Start it with "Voice".
/// </remarks>
[Prototype]
public sealed partial class VoiceChannelPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// The radio channel it belongs to. Not called "parent" in YAML, which is prototype inheritance.
    /// </summary>
    [DataField("radioChannel", required: true)]
    public ProtoId<RadioChannelPrototype> Parent;

    /// <summary>
    /// Shown next to the name. Without one it shows the icon of <see cref="Parent"/>.
    /// </summary>
    [DataField]
    public ProtoId<JobIconPrototype>? Icon;

    /// <summary>
    /// Position under its radio channel, lowest first.
    /// </summary>
    [DataField]
    public int Order;

    [ViewVariables]
    public string LocalizedName => Loc.GetString(Name);
}

/// <summary>
/// The icon a radio channel shows in the voice panel. The id is the radio channel's id.
/// </summary>
[Prototype]
public sealed partial class VoiceRadioIconPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public ProtoId<JobIconPrototype>? Icon;

    /// <summary>
    /// Used when no job icon fits.
    /// </summary>
    [DataField]
    public SpriteSpecifier? Sprite;
}
