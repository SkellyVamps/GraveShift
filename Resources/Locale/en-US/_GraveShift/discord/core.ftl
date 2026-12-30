# The Night Clerk: answers that belong to no single feature. Dry, tired, polite, short. No exclamation marks, no emoji.

clerk-unknown = I have no form for that.
clerk-error = That did not work, number { $number }. Staff can find it in the log under that number.
clerk-need-link = I don't know who you are in the game. Link your account first, then ask me again.
clerk-need-confirm = Your link is not confirmed yet. Type "clerkconfirm" in the game's console, then I will take your orders.
clerk-denied = That needs the right "{ $right }", and your account does not have it. I only keep the door.
clerk-denied-any = That needs one of these rights, and your account has none of them: { $rights }.
clerk-banned = There is a server ban on an account of yours, or on your computer. Until it is gone, your rights as staff do not count here.
clerk-wrong-channel = Not in here. Staff business goes into the staff channel.
clerk-too-fast = One thing at a time. Come back in a moment.
clerk-stopped = Staff actions from Discord are switched off. Only "clerkstart" in the game opens the desk again.
clerk-same-choice = Discord does not tell me if you choose the same again. Choose something else first, or leave this page and come back.
clerk-no-log = My staff log does not work, and I do nothing for staff that I can't write down. The command "/clerk check" says what is wrong.

# The second click
clerk-confirm-yes = Confirm
clerk-confirm-no = Cancel
clerk-confirm-cancelled = Nothing happened. I like those best.
clerk-confirm-gone = That paper is too old, or somebody has used it already. Ask me again.
clerk-confirm-foreign = That is not your paper. Ask me yourself.
clerk-confirm-round = That was meant for another round. I did nothing.
clerk-confirm-error = That did not work, number { $number }. Some of it may have happened, so look before you ask again. Staff can find the number in the log.

# Below a refusal, for whoever has filled in a form
clerk-typed = You had written:
    { $text }
clerk-typed-again = Write it again

# The staff log. $who is one of the two lines below.
clerk-log-staff = { $name } ({ $discord }, account { $account })
clerk-log-stranger = { $discord } (not linked)
clerk-log-used = { $who } used "{ $command }".
clerk-log-before = { $who }, "{ $command }": { $what }
clerk-log-after = { $who }, "{ $command }", result: { $what }
clerk-log-refused = { $who }, "{ $command }"{ $known ->
    [true] : { $asked }
   *[false] {""}
}, refused: { $what }

# The stop switch
clerk-console = The server console
clerk-stop-notice = { $name } has stopped all staff actions from Discord. Only "clerkstart" in the game allows them again.
clerk-start-notice = { $name } has allowed staff actions from Discord again.
clerk-stop-done = The desk is closed. No staff action from Discord works until somebody types "clerkstart" in the game.
clerk-stop-already = It was closed already. Only "clerkstart" in the game opens it again.
clerk-stop-remembered = Staff actions from Discord are still stopped, since before this start of the server. Only "clerkstart" in the game allows them again.
clerk-stop-unreadable = The file "{ $file }" in the server's data folder can't be read. To be safe, staff actions from Discord are stopped. "clerkstart" in the game allows them again.
clerk-stop-not-kept = The file "{ $file }" can't be written into the server's data folder, so the next restart will end this stop. Type "clerkstop" again once that is repaired.
cmd-clerkstop-desc = Stops everything that staff do and look up from Discord, at once and for everybody.
cmd-clerkstop-help = Usage: clerkstop
    If somebody's Discord account was stolen, they should also type "clerkconfirm off" before you use "clerkstart".
    Admin help, admin chat and everything for players go on. A restart of the server changes nothing. "clerkstart" takes it back.
cmd-clerkstop-done = Staff actions from Discord are stopped.
cmd-clerkstop-already = Staff actions from Discord were stopped already.
cmd-clerkstart-desc = Allows staff actions from Discord again after "clerkstop".
cmd-clerkstart-help = Usage: clerkstart
cmd-clerkstart-done = Staff actions from Discord are allowed again.
cmd-clerkstart-already = Staff actions from Discord were allowed already.
cmd-clerkstart-stuck = Staff actions from Discord stay stopped: the file "{ $file }" in the server's data folder can't be deleted. Repair that, then type "clerkstart" again.

# "/clerk". Discord allows 100 characters for a description.
clerk-command-clerk-check = Shows what works and what is missing: channels, roles and the bot's rights
clerk-command-clerk-stop = Stops all staff actions from Discord at once. Only the game can allow them again
clerk-command-clerk-panels = Posts the messages with buttons again
clerk-command-clerk-roles = Makes the roles of the bot that do not exist yet

clerk-feature-log = the staff log
# A feature that has several channels, and which one is meant
clerk-feature-in = { $feature } in { $channel }
clerk-channel-fault = Out of order: { $feature }. { $fault }
clerk-channel-works = In order again: { $feature }.
clerk-fault-number = The setting { $setting } holds no number of a channel.
clerk-fault-missing = There is no such channel, or I can't see it. The setting is { $setting }.
clerk-fault-kind = The channel in { $setting } has to be { $kind ->
    [Forum] a forum
    [Thread] a thread
   *[other] a text channel
}.
clerk-fault-rights = I am missing these rights: { $rights }.

clerk-check-channel = { $feature }: { $channel }
clerk-check-channel-fault = { $feature }: { $fault }
clerk-check-channel-off = { $feature }: switched off, the setting { $setting } is empty.
clerk-check-channel-unknown = { $feature }: Discord did not tell me. Ask again in a minute.
clerk-check-channel-wants = { $feature }: it runs, but I could do more with these rights: { $rights }.
clerk-check-role = { $feature }: { $role }
clerk-check-role-off = { $feature }: no role is set in { $setting }.
clerk-check-role-missing = { $feature }: there is no role with the number in { $setting }.
clerk-check-staff-channel = staff commands: { $channel }
clerk-check-staff-channel-missing = staff commands: there is no channel { $channel }, or I can't see it. The setting is { $setting }.
clerk-check-staff-channels-off = staff commands: refused everywhere, the setting { $setting } is empty.
clerk-check-roles-missing = { $count ->
    [one] One role is missing: { $roles }. The command "/clerk roles" makes it.
   *[other] { $count } roles are missing: { $roles }. The command "/clerk roles" makes them.
}
clerk-check-host = { $count ->
    [one] This host has no entry in the permissions panel: { $names }.
   *[other] These hosts have no entry in the permissions panel: { $names }.
} They should get one: while they are away, their rights do not count here, and after a restart I may not know that they are hosts.
clerk-check-actions-on = Staff actions from Discord are allowed.
clerk-check-owners = owners of the server, for whom these limits don't hold: { $owners }
clerk-check-limit = { $limit ->
    [0] { $kind ->
        [Ban] There is no limit for bans, role bans and kicks
        [Unban] There is no limit for lifted bans
       *[Restart] There is no limit for ending and restarting the round
    } from Discord. The setting is { $setting }.
   *[other] { $kind ->
        [Ban] Bans, role bans and kicks from Discord together
        [Unban] Lifted bans from Discord
       *[Restart] Ending and restarting the round from Discord
    }: up to { $limit } per person and hour.
}
clerk-check-ooc = The setting { $setting } passes on chat without looking at who writes. Leave it empty.

clerk-panels-none = There is no message with buttons to hang up.
clerk-panels-off = "{ $panel }": switched off, the setting { $setting } is empty.
clerk-panels-posted = "{ $panel }": hangs in { $channel } again.
clerk-panels-failed = "{ $panel }": I could not post it in { $channel }. The command "/clerk check" says why.

clerk-roles-complete = All my roles exist, and I can hand them out.
clerk-roles-too-high = My own role has to stand above these, or I can't hand them out: { $roles }.
clerk-roles-card = { $count ->
    [one] I will make one role: { $roles }.
   *[other] I will make { $count } roles: { $roles }.
}
clerk-roles-made = { $count ->
    [0] All roles were there already.
    [one] I have made one role: { $roles }.
   *[other] I have made { $count } roles: { $roles }.
}
clerk-roles-forbidden = Discord does not let me make roles. I am missing the right "Manage Roles".

# Rights on Discord, as Discord calls them
clerk-permission-ViewChannel = View Channels
clerk-permission-SendMessages = Send Messages
clerk-permission-SendInThreads = Send Messages in Threads
clerk-permission-CreateThreads = Create Public Threads
clerk-permission-ManageThreads = Manage Threads
clerk-permission-ManageMessages = Manage Messages
clerk-permission-ManageRoles = Manage Roles
clerk-permission-ManageChannels = Manage Channels
clerk-permission-EmbedLinks = Embed Links
clerk-permission-ReadHistory = Read Message History
clerk-permission-MentionEveryone = Mention Everyone
