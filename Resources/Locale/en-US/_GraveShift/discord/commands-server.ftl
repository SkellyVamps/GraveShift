# The Night Clerk: who is online, the round and the server. Part of the staff commands.

# Discord allows 100 characters for a description.
clerk-command-online = Shows who is on the server, with the staff first
clerk-command-round-start = Starts the round out of the lobby
clerk-command-round-end = Ends this round, with its closing scores
clerk-command-round-restart = Opens a new lobby at once, without closing scores
clerk-command-round-mode = Sets the game mode of the next round
clerk-command-server-announce = Says something to everybody on the server
clerk-command-server-bunker = Opens or closes the server for new players
clerk-command-server-roleplay = Sets the roleplay level for the next rounds

clerk-option-mode = Name of the game mode
clerk-option-announcement = What everybody will read
clerk-option-bunker = Yes keeps new players out, no lets them in
clerk-option-level = Light, medium, or as the week says
clerk-option-level-light = Light
clerk-option-level-medium = Medium
clerk-option-level-schedule = By schedule

# Something required was left out, which Discord should not allow
clerk-server-incomplete = There is a hole in that form. Fill it in again.

# "/online"
clerk-online-title = On the server: { $count }
clerk-online-staff = **Staff ({ $count })**
clerk-online-players = **Players ({ $count })**
clerk-online-none = Nobody.
clerk-online-staff-line = { $name }{ $titled ->
    [true] , { $title }
   *[false] {""}
}{ $hidden ->
    [true] , hidden
   *[false] {""}
}{ $away ->
    [true] , away from the keyboard
   *[false] {""}
}
clerk-online-more = { $names } { $count ->
    [one] and one more
   *[other] and { $count } more
}
clerk-online-waiting = { $count ->
    [one] One more is at the door or in the queue.
   *[other] { $count } more are at the door or in the queue.
}

# "/round start"
clerk-roundstart-card = Start round { $round } now? { $ready } of { $players } players are ready.
clerk-roundstart-no-lobby = There is no lobby now, so there is nothing to start.
clerk-roundstart-done = Round { $round } is running. So much for the quiet.
clerk-roundstart-failed = The round did not start. The log of the server says why.
clerk-roundstart-log = starts round { $round }

# "/round end"
clerk-roundend-card = End round { $round } now? It has been running for { $time }, { $empty ->
    [true] and nobody is here. The next lobby opens when somebody arrives, or with "/round restart".
   *[false] with { $players ->
        [one] one player
       *[other] { $players } players
    } here. They get the closing scores, and the next lobby opens by itself a little later.
}
clerk-roundend-no-round = No round is running, so there is nothing to end.
clerk-roundend-done = Round { $round } is over. { $empty ->
    [true] The next lobby opens when somebody arrives, or with "/round restart".
   *[false] The next lobby opens by itself.
}
clerk-roundend-failed = The round did not end. The log of the server says why.
clerk-roundend-log = ends round { $round }

# "/round restart"
clerk-roundrestart-card = { $level ->
    [PreRoundLobby] Close the lobby of round { $round } and open a new one? A game mode that was set for this round is gone then.
    [PostRound] Round { $round } is over. Open the next lobby now, without waiting?
   *[InRound] Stop round { $round } now and open a new lobby? There will be no closing scores. With "/round end" there are.
} Players here: { $players }.
clerk-roundrestart-done = Done. This is round { $round } now.
clerk-roundrestart-server = There was an update waiting, so the whole server restarts. I will be back with it.
clerk-roundrestart-log = restarts at round { $round }

# "/round mode". Other staff can be playing, so what goes into the staff log must not name the mode.
clerk-mode-unknown = There is no game mode called { $mode }. Take one from my list.
clerk-mode-choice-disabled = { $mode }, switched off
clerk-mode-late = The round has started or is about to. Ask me again, so that we both mean the same one.
clerk-mode-card = Play { $mode } in { $which ->
    [this] the round of this lobby
   *[next] the next round
}? After that round the usual mode comes back.
    On Discord only you see this. Players see it as secret until the round is over.
clerk-mode-disabled = **It is switched off in the settings of the server.** You can play it all the same.
clerk-mode-few = **It needs at least { $needed } players, and { $players ->
    [0] nobody is
    [one] one is
   *[other] { $players } are
} here now.** If too few are ready at the start, the game may play another mode instead.
clerk-mode-many = **It is meant for at most { $most } players, and { $players } are here now.**
clerk-mode-done = { $mode } it is, for { $which ->
    [this] the round of this lobby
   *[next] the next round
}. I did not tell anybody.
clerk-mode-log = sets the game mode of { $which ->
    [this] the round of this lobby
   *[next] the next round
}
clerk-mode-done-log = It is set, and players see it as secret. Only the admin log of the game names the mode.

# "/server announce"
clerk-announce-empty = There is nothing to read in that.
clerk-announce-card = Say this to everybody on the server?
    > { $text }
clerk-announce-done = { $players ->
    [0] I have said it. There was nobody to hear it.
    [one] I have said it to one player.
   *[other] I have said it to { $players } players.
}
clerk-announce-log = announces: { $text }

# "/server bunker"
clerk-bunker-card = { $state ->
    [closed] Close the server for new players? Whoever first came less than { $age } ago, or has played less than { $time } here, can't join then. Staff always can.
   *[open] Open the server for new players again?
}
clerk-bunker-automatic = { $state ->
    [closed] The settings say that it opens again by itself when staff are in the game.
   *[open] The settings say that it closes again by itself when no staff are in the game.
}
clerk-bunker-already = { $state ->
    [closed] The server is closed for new players already.
   *[open] The server is open for new players already.
}
clerk-bunker-done = { $state ->
    [closed] The door is shut for new players.
   *[open] The door is open for new players again.
} After a restart of the server, the config file counts.
clerk-bunker-log = { $state ->
    [closed] closes the server for new players
   *[open] opens the server for new players again
}

# "/server roleplay". $mode is what was chosen, $level is what a new round would get now.
clerk-level-mode = { $mode ->
    [light] always light
    [medium] always medium
   *[schedule] by schedule
}
clerk-level-card = Set the roleplay level of the next rounds to "{ clerk-level-mode }"? This round stays as it is: { $current }.
clerk-level-already = It is set to "{ clerk-level-mode }" already.
clerk-level-done = The setting is now "{ clerk-level-mode }". A new round opened now: { $level }. This round stays as it is: { $current }. After a restart of the server, the config file counts again.
clerk-level-log = sets the roleplay level of the next rounds to "{ clerk-level-mode }"
