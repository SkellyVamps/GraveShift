// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Prototypes;

namespace Content.Server.GameTicking;

// What players may read about the game mode before the round is over.
public sealed partial class ServerGameTicker
{
    /// <summary>
    /// The decoy that <see cref="CurrentPreset"/> was set with. <see cref="Decoy"/> can belong to the mode of the next round by now.
    /// </summary>
    private GamePresetPrototype? _currentDecoy;

    /// <summary>
    /// The mode to show to players: that of this round, or of the next one while none is taken for this round, or the decoy that
    /// stands in for it. Every text for players that names the mode before the end of the round uses this.
    /// </summary>
    /// <remarks>
    /// It is set in one go, because the status page reads it from another thread and must never see the mode without its decoy.
    /// </remarks>
    public GamePresetPrototype? ShownPreset { get; private set; }

    private void UpdateShownPreset()
    {
        ShownPreset = CurrentPreset != null ? _currentDecoy ?? CurrentPreset : Decoy ?? Preset;
    }

    /// <summary>
    /// A mode that was played, as players may know it. The last one belongs to this round while it is running. A hidden mode with a cooldown
    /// would otherwise be missing from the vote for a mode, and so give itself away.
    /// </summary>
    private string GetShownHistory(int index)
    {
        return RunLevel == GameRunLevel.InRound && index == _presetHistory.Count - 1 && _currentDecoy != null
            ? _currentDecoy.ID
            : _presetHistory[index];
    }
}
