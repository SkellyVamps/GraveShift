# The Night Clerk: the staff menu, with its first page and the choice of a player. The rest is in staff-menu-players.ftl and
# staff-menu-server.ftl. Labels of buttons have up to 80 characters, titles and fields of forms up to 45.

clerk-command-staff = Opens the staff menu, with buttons and lists for the staff commands
clerk-feature-staff-menu = the staff menu

# The message that always stands in the channel for staff commands
clerk-staff-panel = **Staff desk**
    Press a button. What opens is only for your eyes, so several of you can come at once.
    You only see what your rights in the game allow. Nothing happens to anybody before you press "Confirm".
    "/staff" opens the same menu, and all other commands still work.

clerk-staff-start = **Staff desk.** What is it this time?
clerk-staff-back-start = Main menu
clerk-staff-back-player = Back to the player

# Long lists. $list is the text that stands in the list otherwise.
clerk-staff-list-page = { $list } (page { $page } of { $pages })
clerk-staff-list-previous = Previous page
clerk-staff-list-next = Next page
clerk-staff-list-more = I only list 25 here, so there may be more. If yours is missing, type a longer part of the name.

# Choosing a player
clerk-staff-players = Players
clerk-staff-players-text = { $count ->
    [0] Nobody is on the server. You can type the name of somebody who was here before.
   *[other] **Who is it about?** Pick somebody who is on the server now, or type a name. A part of it is enough for whoever was here since the last restart.
}
clerk-staff-players-list = Choose a player
clerk-staff-players-again = Refresh the list
clerk-staff-name = Type a name
clerk-staff-name-field = Name of the game account
clerk-staff-name-hint = The name in the game, not on Discord. A part of it can be enough
clerk-staff-name-close = Nobody is called exactly { $name }. These come close. Pick one, or type another name.

# The card of a player. $player is the line clerk-action-player.
clerk-staff-player = { $player }
    { $here ->
        [true] They are on the server now.
       *[false] They are not on the server now.
    }
clerk-staff-player-again = Refresh
clerk-staff-player-other = Another player
