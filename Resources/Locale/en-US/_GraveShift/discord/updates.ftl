# The Night Clerk: new versions of the server, for staff. Everything here says plainly what is going on.
# The states, warnings and answers themselves are in updates/updates.ftl.

clerk-feature-updates = updates of the server

clerk-update-title-new = New version: { $version }
clerk-update-title = Version { $version }

clerk-update-field-running = Running now
clerk-update-field-download = Download
clerk-update-field-approved = Last approval
clerk-update-field-changes = What changes
clerk-update-field-database = Database
clerk-update-field-settings = New settings
clerk-update-field-built = Where it comes from

clerk-update-size = { $mb } MB
clerk-update-approver = { $name }, { $kind ->
    [Console] in the console
    [Game] in the game
   *[Discord] on Discord
}, { $time }
clerk-update-change = { $type ->
    [Add] **New:**
    [Remove] **Gone:**
    [Fix] **Fixed:**
   *[Tweak] **Changed:**
} { $text }
clerk-update-changes-none = The changelog names no change that players would see.
clerk-update-changes-more = and { $count } more
clerk-update-settings = Your config does not have these yet, so they start with their normal values: { $settings }
clerk-update-careful = **Careful:** { $text }

clerk-update-older = The server runs { $running } now, so this version can't be installed any more.
clerk-update-gone = GitHub does not list this version any more, so it can't be installed.
clerk-update-moved = The messages about updates are in { $channel } now.
clerk-update-goodbye = The server is ending. This version goes in at its next start, if the last checks find nothing wrong.

clerk-update-install = Install
clerk-update-cancel = Cancel the update
clerk-update-link = All changes on GitHub

# The second click
clerk-update-card = Install **{ $version }**? The server runs { $running } now.
    { $built }
    It is downloaded and checked first. Then it goes in after the round, or earlier if the server is empty or restarts. Until then it can be cancelled.
clerk-update-ask-again = That is new since you looked. If you are sure, press "Install" again.

clerk-update-log-install = Install the update { $version }. { $built }{ $warned ->
    [true] {" "}The warning was shown.
   *[false] {""}
}
clerk-update-log-install-short = Install the update { $version }.
clerk-update-log-cancel = Cancel the update { $version }.

# "/clerk check"
clerk-update-check = updates: { $text }
