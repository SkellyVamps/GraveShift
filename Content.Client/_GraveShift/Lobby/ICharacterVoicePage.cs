// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Client._GraveShift.Lobby;

/// <summary>
/// What the character editor has to know about the player's voice chat. It lives in this assembly because the editor cannot
/// see voice chat itself.
/// </summary>
public interface ICharacterVoicePage
{
    /// <summary>
    /// The page with the microphone is open somewhere.
    /// </summary>
    bool Connected { get; }

    /// <summary>
    /// The player has muted their microphone in the game. The page has a mute button of its own, which the game does not know.
    /// </summary>
    bool MicMuted { get; }

    /// <summary>
    /// The player hears no voices at all: deafened, or the volume is zero.
    /// </summary>
    bool HearsNothing { get; }

    /// <summary>
    /// When the player's microphone was last heard at the server, in real time. One that only sends silence does not count.
    /// It is a time because what is said during a slow frame is over again when the next one comes. Null if never.
    /// </summary>
    TimeSpan? LastHeard { get; }

    /// <summary>
    /// The address of the page is known, so that <see cref="Open"/> works.
    /// </summary>
    bool CanOpen { get; }

    /// <summary>
    /// Asks the server for the address of the page.
    /// </summary>
    void RequestAddress();

    void Open();
}
