# SPDX-License-Identifier: AGPL-3.0-or-later

# Entries that official renamed or removed while code or windows kept from Goob still ask for them.
# Without an entry the player sees the raw key and the log gets a warning. The wording is the last one these entries had.

# Lobby and mirrors
humanoid-profile-editor-name-random-button = Randomize
humanoid-profile-editor-randomize-everything-button = Randomize everything
magic-mirror-window-title = Magic Mirror
job-description-brigmedic = Fight in the rear of the security service, for the lives of your comrades! You are the first and last hope of your squad. Hippocrates bless you.

# Cargo
cargo-console-cooldown-count = Cannot order more than one { $product } at a time.
cargo-console-cooldown-active = Orders for { $product } cannot be placed for another { $timeCount } { $timeUnits }.

# Chemistry and medical
chem-master-window-unknown-reagent-text = Unknown reagent
injector-component-injecting-user = You start injecting the needle.
crew-monitoring-user-interface-job = Job:

# Light replacer
comp-light-replacer-no-lights = It's empty.
comp-light-replacer-has-lights = It contains the following:
comp-light-replacer-light-listing = {$amount ->
    [one] [color=yellow]{$amount}[/color] [color=gray]{$name}[/color]
    *[other] [color=yellow]{$amount}[/color] [color=gray]{MAKEPLURAL($name)}[/color]
}

# Mechs and borgs
mech-verb-enter = Enter
mech-verb-exit = Remove pilot
mech-no-enter = You cannot pilot this.
mech-eject-pilot-alert = {$user} is pulling the pilot out of the {$item}!
borg-deconverted = Your laws override your old allegiances. You are no longer part of your former faction.

# Mob state filter
mob-state-Alive = Alive
mob-state-Critical = Critical
mob-state-Dead = Dead

# Weapons, manuals and uplink
# A popup shows colour tags as text, so this has the wording of gun-set-fire-mode-popup.
gun-set-fire-mode = Changed to {$mode}
cqc-fail-used = {CAPITALIZE(THE($manual))} is already used.
teleport-action-popup-cant-see = You cannot see the destination.
guardian-activator-empty-invalid-creation = The injector is spent.
guardian-activator-empty-examine = [color=#ba1919]The injector is spent.[/color]
traitor-role-uplink-pen-code =
    Spin your pen to the combination [color = lightgray]{$code}[/color] to unlock your uplink.
    The degrees represent rotation angles. The uplink locks automatically when closed.

# Cosmic cult
cosmiccult-announce-tier2-progress = An unnerving numbness prickles your senses.
cosmiccult-announce-tier2-warning = Scanners detect a notable increase in Λ-CDM! Rifts in realspace may appear shortly. Please alert your station's chaplain if sighted.

# Changeling devour
changeling-devour-attempt-failed-rotting = This corpse has only rotted biomass.
changeling-devour-attempt-failed-protected = This victim's biomass is protected.
changeling-devour-begin-windup-self = Our uncanny mouth reveals itself with otherworldly hunger.
changeling-devour-begin-windup-others = { CAPITALIZE(POSS-ADJ($user)) } uncanny mouth reveals itself with otherworldly hunger.
changeling-devour-begin-consume-self = The uncanny mouth digs deep into its victim.
changeling-devour-begin-consume-others = { CAPITALIZE(POSS-ADJ($user)) } uncanny mouth digs deep into { POSS-ADJ($user) } victim.
changeling-devour-consume-failed-not-dead = This body yet lives! We cannot consume it alive!
changeling-devour-consume-complete-self = Our uncanny mouth retreats, biomass consumed.
changeling-devour-consume-complete-others = { CAPITALIZE(POSS-ADJ($user)) } uncanny mouth retreats.
changeling-paused-map-name = Changeling identity storage map

# Guidebook
reagent-effect-guidebook-create-entity-reaction-effect =
    { $chance ->
        [1] Creates
        *[other] create
    } { $amount ->
        [1] {INDEFINITE($entname)}
        *[other] {$amount} {MAKEPLURAL($entname)}
    }
reagent-effect-guidebook-ignite =
    { $chance ->
        [1] Ignites
        *[other] ignite
    } the metabolizer
