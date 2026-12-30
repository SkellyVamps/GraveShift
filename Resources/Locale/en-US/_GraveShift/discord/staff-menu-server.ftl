# The Night Clerk: the page of the staff menu for the round and the server. The cards and answers after each button are in
# commands-server.ftl. Labels of buttons have up to 80 characters, titles and fields of forms up to 45, hints up to 100.

clerk-staff-server = Round and server
clerk-staff-back-server = Back to round and server
clerk-staff-server-again = Refresh

# Whoever reads this can be playing, so it must never name the game mode.
clerk-staff-server-text = **Round and server.** { $level ->
    [PreRoundLobby] Round { $round } is still in the lobby.
    [PostRound] Round { $round } is over.
   *[InRound] Round { $round } has been running for { $time }.
}

# $mode is explained at clerk-level-mode
clerk-staff-server-settings = { $closed ->
    [true] The door is shut for new players.
   *[false] The door is open for new players.
} Roleplay level of the next rounds: { clerk-level-mode }.

clerk-staff-online = Who is online
clerk-staff-announce = Announcement
clerk-staff-announce-field = What everybody will read
clerk-staff-announce-hint = It goes to everybody on the server, on one line

clerk-staff-round-start = Start the round
clerk-staff-round-end = End the round
clerk-staff-round-restart = Restart the round
clerk-staff-modes = Next game mode
clerk-staff-modes-text = **Which game mode should come next?** It counts for one round, and players see it as secret until that round is over.
clerk-staff-modes-list = Choose a game mode

clerk-staff-bunker-close = Keep new players out
clerk-staff-bunker-open = Let new players in
clerk-staff-levels = Roleplay level
clerk-staff-levels-text = **Which roleplay level should the next rounds have?** It is set to "{ clerk-level-mode }" now. The round that is running stays as it is.
