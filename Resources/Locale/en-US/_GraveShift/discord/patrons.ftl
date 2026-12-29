# The Night Clerk: patron levels for roles on Discord, and what "/clerk check" says about them.
# The names of the levels are in _Goobstation/patrons/patrons.ftl.

clerk-feature-patrons = patron level { $level }

clerk-patrons-check-off = patron perks: switched off for everybody, boosters too, because no role is set. The settings are { $first } to { $last }.
clerk-patrons-check-boosters = Boosters ({ $role }) get the patron level { $level }.
clerk-patrons-check-boosters-none = Boosters would get the patron level { $level }, but there is no role for boosters here yet.
clerk-patrons-check-boosters-off = Boosters get no patron level. The setting is { $setting }.
clerk-patrons-check-count = { $count ->
    [0] Nobody has a patron level through Discord.
    [one] One account has its patron level through Discord.
   *[other] { $count } accounts have their patron level through Discord.
}{ $leaving ->
    [0] {""}
    [one] {" "}One role is gone or lower now. That level ends or drops { $days ->
        [0] at the next look
        [one] a day
       *[other] { $days } days
    } after I saw it.
   *[other] {" "}{ $leaving } roles are gone or lower now. Those levels end or drop { $days ->
        [0] at the next look
        [one] a day
       *[other] { $days } days
    } after I saw it.
}
clerk-patrons-check-failed = patron perks: my last look at the roles went wrong. No level ends until it works again. I try by myself, and the log of the server says why.
