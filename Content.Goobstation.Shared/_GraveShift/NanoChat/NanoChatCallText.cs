// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.NanoChat;

namespace Content.Goobstation.Shared._GraveShift.NanoChat;

/// <summary>
/// Texts that the server's notices and the call buttons share.
/// </summary>
public static class NanoChatCallText
{
    /// <summary>
    /// The reason why no call can be made, as a locale id.
    /// </summary>
    public static string GetBlock(NanoChatCallBlock block)
    {
        return block switch
        {
            NanoChatCallBlock.SwitchedOff => "nanochat-call-block-off",
            NanoChatCallBlock.NoCard => "nanochat-call-block-card",
            NanoChatCallBlock.NoServer => "nanochat-call-block-server",
            _ => "nanochat-call-block-signal",
        };
    }

    /// <summary>
    /// The reason why a call button is off, in words. Null if it works.
    /// </summary>
    public static string? GetRefusal(NanoChatCallUiState call)
    {
        if (call.Phase != NanoChatCallPhase.None)
            return Loc.GetString("nanochat-call-refused-own-call");

        return call.Block == NanoChatCallBlock.None ? null : Loc.GetString(GetBlock(call.Block));
    }
}
