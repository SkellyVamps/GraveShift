# The Night Clerk: what all staff commands share. The commands themselves are in commands-server.ftl and commands-players.ftl.
# Cards and refusals are exact. The clerk's tone stays out of anything about bans.

clerk-action-player = { $name }, account { $account }, first seen { $first }, last seen { $last }.
clerk-action-unknown-player = I know nobody called { $name }. Mind the capital letters. Whoever has never been on this server is not in my book.
clerk-action-equal-rights = This person has the same rights as you, or higher ones. From Discord I don't touch them.
clerk-action-oneself = That is about an account of your own. Somebody else has to do it.
clerk-action-limit = { $kind ->
    [Unban] That was your last lifted ban
    [Restart] That was the last time you could end or restart the round
   *[other] That was your last ban, role ban or kick
} from Discord for this hour. The next one is possible in { $minutes ->
    [one] one minute
   *[other] { $minutes } minutes
}, and in the game at any time.
clerk-action-log-error = There was an error, so nobody knows whether it was done. The log of the server says more.
