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
clerk-staff-modes-text = **Which game mode should come next?** Pick one to read what it does. Nothing is set by that.
    A mode counts for one round, and players see it as secret until that round is over.
# What stands in a closed list, up to 150 characters. A kind only has several lists if there are more than 25 modes of it.
clerk-staff-modes-list = { $kind ->
    [Mixed] Mixed: several threats, often picked by the game
    [Threat] One main threat, or a fixed pair
    [Calm] Calm or special: no antagonists at the start
   *[All] All game modes
}{ $lists ->
    [1] {""}
   *[other] {" "}(list { $list } of { $lists })
}
clerk-staff-modes-missing = { $count ->
    [one] One mode does
   *[other] { $count } modes do
} not fit in here. "/round mode" finds all of them.
clerk-staff-modes-other = Other game modes

# The page about one mode. What it does stands in game-modes.ftl, and the numbers of players come from the game.
# It must never say whether the mode is set or played.
clerk-staff-mode-title = **{ $mode }**
clerk-staff-mode-no-text = I have no description of this mode yet.
clerk-staff-mode-players = **Players:** { $needed ->
    [0] there is no minimum
    [one] at least one should be ready at the start
   *[other] at least { $needed } should be ready at the start
}{ $limited ->
    [true] , and it is meant for at most { $most }
   *[false] {""}
}. { $players ->
    [0] Nobody is
    [one] One is
   *[other] { $players } are
} on the server now{ $fit ->
    [few] , which is too few
    [many] , which is too many
   *[good] {""}
}.
clerk-staff-mode-set = Set for { $which ->
    [this] this round
   *[next] the next round
}

clerk-staff-bunker-close = Keep new players out
clerk-staff-bunker-open = Let new players in
clerk-staff-levels = Roleplay level
clerk-staff-levels-text = **Which roleplay level should the next rounds have?** It is set to "{ clerk-level-mode }" now. The round that is running stays as it is.
