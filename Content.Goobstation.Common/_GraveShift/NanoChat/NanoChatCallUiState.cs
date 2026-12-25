// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Common._GraveShift.NanoChat;

/// <summary>
/// The call a person is in, as their own PDA shows it.
/// </summary>
[Serializable, NetSerializable]
public enum NanoChatCallPhase : byte
{
    None,
    Outgoing,
    Incoming,
    Active,
}

/// <summary>
/// Why no call can be made from a PDA.
/// </summary>
[Serializable, NetSerializable]
public enum NanoChatCallBlock : byte
{
    None,
    SwitchedOff,
    NoCard,
    NoServer,
    NoSignal,
}

/// <summary>
/// How a card appears to others in the contact list.
/// </summary>
[Serializable, NetSerializable]
public enum NanoChatListing : byte
{
    NoCard,
    NoName,
    Hidden,
    TitleHidden,
    Listed,
}

/// <summary>
/// What NanoChat shows about calls and about the viewer's own entry in the contact list.
/// </summary>
/// <param name="OtherName">Name on the card of the other person in the call.</param>
/// <param name="OtherJob">Their job title, if it may be shown.</param>
[Serializable, NetSerializable]
public readonly record struct NanoChatCallUiState(
    NanoChatCallPhase Phase,
    string? OtherName,
    string? OtherJob,
    NanoChatCallBlock Block,
    NanoChatListing Listing,
    string? ListedName,
    string? ListedJob);
