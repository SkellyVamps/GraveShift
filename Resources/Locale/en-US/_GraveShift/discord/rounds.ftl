# The Night Clerk: rounds, their threads and the ping for a new lobby. Dry, tired, polite, short. No exclamation marks, no emoji.

clerk-feature-rounds = rounds
clerk-feature-lobby-ping = the ping for a new lobby

# The role on Discord, and what Discord's audit log says when it changes
clerk-lobby-role = New Lobby
clerk-lobby-role-reason = Asked for it with the button

# The message with the button for this role
clerk-lobby-panel = I can ring for you when a new lobby opens. Use the button to get on the list, and again to get off it.
clerk-lobby-panel-staff = There is a bell for new lobbies, but staff hand out its role themselves. Ask them.
clerk-lobby-button = Ring me
clerk-lobby-role-given = You are on the list. I will ring when a lobby opens.
clerk-lobby-role-taken = You are off the list. Sleep well.
clerk-lobby-role-missing = The bell is broken. Staff can find out why with "/clerk check".
clerk-lobby-role-later = Discord is not picking up. Try again in a minute.

# The message of a round. $round is its number.
clerk-round-thread = Round { $round }
clerk-round-title-lobby = Round { $round }: lobby
clerk-round-title-running = Round { $round }: running
clerk-round-title-over = Round { $round }: over
clerk-round-title-early = Round { $round }: ended early
clerk-round-title-summary = Round { $round }: how it went

clerk-lobby-ping = The lobby is open. Coffee is whatever was left in the pot.
clerk-round-lobby-thread = The thread below talks with the lobby. It closes when the round starts.
clerk-round-running = The shift is running. The thread stays locked until it is over.
clerk-round-empty = Nobody here. The clock has stopped.
clerk-round-over = The shift is over. The thread is open until the next lobby.
clerk-round-over-empty = The shift is over and everybody has left. The next lobby opens when somebody arrives.
clerk-round-closed = That shift is over and filed.
clerk-round-ended-early = This shift stopped without paperwork. There was a restart.

clerk-round-field-players = Players
clerk-round-field-map = Map
clerk-round-field-time = Round time
clerk-round-field-roleplay = Roleplay
clerk-round-field-alert = Alert level
clerk-round-field-mode = Game mode
clerk-round-field-antagonists = Antagonists
clerk-round-field-outcome = Outcome

clerk-round-no-map = Not chosen yet
clerk-round-time = { $hours ->
    [0] { $minutes } min
   *[other] { $hours } h { $minutes } min
}

# The summary in the thread. No names of players.
clerk-round-summary = I counted twice. These are the numbers.
clerk-round-summary-short = Nobody handed in the results. This is all I have.
clerk-round-no-mode = None
clerk-round-mode-secret = { $mode }: { $picked }
clerk-round-no-antagonists = None that I know of
clerk-round-antagonists = { $objectives ->
    [0] { $name }: { $count }
   *[other] { $name }: { $count }, with { $done } of { $objectives } objectives reached
}
