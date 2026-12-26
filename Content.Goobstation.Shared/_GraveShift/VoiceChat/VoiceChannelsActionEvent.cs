// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// A cyborg, the station AI or a ghost used the button that opens the Headset channels panel. The button exists on their
/// own client only, so this is never raised on the server.
/// </summary>
public sealed partial class VoiceChannelsActionEvent : InstantActionEvent;
