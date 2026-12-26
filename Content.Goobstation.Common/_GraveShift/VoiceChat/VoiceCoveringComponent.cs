// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// How a voice sounds through this mask or helmet. It says nothing about whether the item covers the mouth, so it can be
/// on every mask and hat: an open one does nothing.
/// </summary>
[RegisterComponent]
public sealed partial class VoiceCoveringComponent : Component
{
    [DataField(required: true)]
    public VoiceCovering Kind;
}
