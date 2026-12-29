// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.GameTicking;

namespace Content.Goobstation.Server._GraveShift.Updates;

// What players hear, Docs/Designs/auto-update-technical.md, 3.9: one line in the game's chat and in the round's thread on Discord
// (ClerkRoundSystem.AddLine) once an update is ready, one line in the chat at the end screen, and one if it was put off after the first line.
public sealed partial class ServerUpdateSystem
{
    /// <summary>
    /// A copy that takes longer is named to the players.
    /// </summary>
    private static readonly TimeSpan LongCopy = TimeSpan.FromMinutes(3);

    /// <summary>
    /// What an update without a copy takes, roughly.
    /// </summary>
    private const int UsualMinutes = 2;

    /// <summary>
    /// Whether players were told that the server restarts for an update.
    /// </summary>
    private bool _playersKnow;

    /// <summary>
    /// The update is ready, and the server restarts for it.
    /// </summary>
    /// <param name="copy">How long the trial copy took. Null if none is needed. More than 3 minutes are named.</param>
    private void TellReady(UpdateVersion version, TimeSpan? copy)
    {
        // Players don't care which version it is, so one that takes the place of another is no news.
        if (_playersKnow)
            return;

        _playersKnow = true;
        var text = copy > LongCopy
            ? Loc.GetString("server-update-ready-long", ("minutes", ((int) Math.Ceiling(copy.Value.TotalMinutes) + UsualMinutes).ToString()))
            : Loc.GetString("server-update-ready");
        _chat.DispatchServerAnnouncement(text);
        _rounds.AddLine(text);
        if (_ticker.RunLevel == GameRunLevel.PostRound)
            _chat.DispatchServerAnnouncement(Loc.GetString("server-update-round-end"));
    }

    /// <summary>
    /// It was cancelled or is on hold. Says nothing if players have not heard of it.
    /// </summary>
    private void TellPutOff()
    {
        if (!_playersKnow)
            return;

        _playersKnow = false;
        var text = Loc.GetString("server-update-put-off");
        _chat.DispatchServerAnnouncement(text);
        _rounds.AddLine(text);
    }

    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        OnTrialRound(args.New);
        if (args.New == GameRunLevel.PostRound && _order != null && _manager is { Release: not null, Leaving: false })
            _chat.DispatchServerAnnouncement(Loc.GetString("server-update-round-end"));
    }
}
