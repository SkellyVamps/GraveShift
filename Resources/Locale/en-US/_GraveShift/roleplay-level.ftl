# SPDX-License-Identifier: AGPL-3.0-or-later

roleplay-level-name = { $level ->
    [medium] Medium roleplay
   *[light] Light roleplay
}

# Lobby
roleplay-level-lobby-fact = Rules
roleplay-level-tooltip = { $level ->
    [medium] Medium roleplay means you stay in character and act like your character really would.
   *[light] Light roleplay means you still play a character, but the round is more relaxed.
}

# Added to the tooltip and to the rules while the level depends on the day.
roleplay-level-schedule-weekend = The server is light on weekdays and medium at weekends.
roleplay-level-schedule-days = The server is medium on { $days } and light on the other days.
roleplay-level-day = { $day ->
    [Monday] Monday
    [Tuesday] Tuesday
    [Wednesday] Wednesday
    [Thursday] Thursday
    [Friday] Friday
    [Saturday] Saturday
   *[Sunday] Sunday
}

# Top of the rules
roleplay-level-rules = { $level ->
    [medium] [bold]This round is [color=#F2A33A]medium roleplay[/color] (MRP).[/bold] All the rules below apply.
   *[light] [bold]This round is [color=#F2A33A]light roleplay[/color] (LRP).[/bold] All the rules below apply, except the one marked "MRP Only". { $schedule ->
        [yes] That one applies only on medium roleplay days.
       *[no] That one applies only at medium roleplay.
    }
}
roleplay-level-rules-fixed = The level is set when the lobby of a new round opens, and it stays the same until that round is over.

# Next to a rule marked "MRP Only"
roleplay-level-medium-rule = { $level ->
    [medium] [color=#F2A33A]Applies now:[/color] this round is medium roleplay.
   *[light] [color=#8C96A6]Does not apply now:[/color] this round is light roleplay. { $schedule ->
        [yes] The rule applies only on medium roleplay days.
       *[no] The rule applies only at medium roleplay.
    }
}

# Said to everyone when a round starts
roleplay-level-round-start = { $level ->
    [medium] This round is medium roleplay.
   *[light] This round is light roleplay.
}

# Posted on Discord when new rounds change to another level
roleplay-level-discord-title = { $level ->
    [medium] New rounds are now medium roleplay
   *[light] New rounds are now light roleplay
}
roleplay-level-discord-text = { $level ->
    [medium] Stay in character, and act like your character really would. All rules apply now, including the one marked "MRP Only".
   *[light] You still play a character, but rounds are more relaxed. All rules apply, except the one marked "MRP Only".
}
roleplay-level-discord-running = { $level ->
    [medium] The current round stays medium roleplay until it is over.
   *[light] The current round stays light roleplay until it is over.
}

# Admin command
cmd-roleplaylevel-desc = Shows the roleplay level of this round and what a new round would get.
cmd-roleplaylevel-help = Usage: roleplaylevel
cmd-roleplaylevel-current = This round: { $level }
cmd-roleplaylevel-next = A new round opened now: { $level }
cmd-roleplaylevel-setting = Setting: { $mode }. Medium days: { $days }. Time there: { $day }, { $time } ({ $zone }).
cmd-roleplaylevel-no-days = none
