// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.NanoChat;
using Content.Shared._DV.CartridgeLoader.Cartridges;
using Content.Shared.Alert;

namespace Content.Goobstation.Shared._GraveShift.NanoChat;

/// <summary>
/// Raised by the NanoChat program when it builds its window, to be given the contact list and the call.
/// </summary>
[ByRefEvent]
public record struct NanoChatBuildUiEvent(EntityUid Cartridge, EntityUid Loader, EntityUid? Card)
{
    /// <summary>
    /// Null means that there is no list to show.
    /// </summary>
    public List<NanoChatRecipient>? Contacts;

    public NanoChatCallUiState Call;
}

/// <summary>
/// Raised by the NanoChat program when somebody presses one of the call buttons.
/// </summary>
[ByRefEvent]
public readonly record struct NanoChatCallButtonEvent(EntityUid Loader, EntityUid Actor, NanoChatUiMessageType Button, uint? Number, string? Name, string? Job);

/// <summary>
/// Raised by the NanoChat program to have a card's job title cleared if it may not be shown.
/// </summary>
[ByRefEvent]
public record struct NanoChatFilterTitleEvent(EntityUid Card, string? Title);

/// <summary>
/// The alert of a ringing PDA was clicked.
/// </summary>
public sealed partial class NanoChatAnswerAlertEvent : BaseAlertEvent;

/// <summary>
/// The alert of a call was clicked.
/// </summary>
public sealed partial class NanoChatHangUpAlertEvent : BaseAlertEvent;
