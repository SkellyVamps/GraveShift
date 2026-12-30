// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// The player used the button that switches their voice disguise. The button exists on their own client only, so this is
/// never raised on the server.
/// </summary>
public sealed partial class VoiceDisguiseActionEvent : InstantActionEvent;
