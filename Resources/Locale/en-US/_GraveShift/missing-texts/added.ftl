# SPDX-License-Identifier: AGPL-3.0-or-later

# Texts that never had an entry: the game showed the raw key or an unlisted plain text, and the log got a warning.

# Goob removed the language name in front of a message on purpose, so this stays empty.
chat-manager-language-prefix = { "" }

# Antagonist roles
roles-antag-mindcontrolled-name = mindcontrolled
roles-antag-mindcontrolled-objective = Help your Master
roles-antag-abductor-victim = Live on after your abduction.

# Central Command jobs
job-name-special-operations-officer = Special Operations Officer
job-description-operations-officer = Send, brief, and direct emergency response teams or other Nanotrasen forces.
job-description-inspector = Inspect the station and report your findings to Central Command.
job-description-deathsquad = Carry out the orders of Central Command, whatever they are.

# Game modes
blob-title = Blob
blob-description = A blob infection threatens to swallow the whole station.
xenomorph-title = Xenomorphs
xenomorph-description = A xenomorph hive is growing on the station.

# Character voices
graveshift-bark-voice-alto = Alto
graveshift-bark-voice-baritone = Baritone
graveshift-bark-voice-bass = Bass
graveshift-bark-voice-tenor = Tenor
graveshift-bark-voice-arachnid = Arachnid
graveshift-bark-voice-lizard = Lizard
graveshift-bark-voice-slime = Slime
graveshift-bark-voice-vox = Vox
graveshift-bark-voice-harpy = Harpy
graveshift-bark-voice-vulpkanin = Vulpkanin
graveshift-bark-voice-squeak = Squeak
graveshift-bark-voice-male-avali = MaleAvali
graveshift-bark-voice-female-avali = FemaleAvali
graveshift-bark-voice-pai = Pai
graveshift-bark-voice-borg = Borg
graveshift-bark-voice-borg-syndie = BorgSyndie
graveshift-bark-voice-durk = Durk
graveshift-bark-voice-impudent = Impudent
graveshift-bark-voice-strong = Strong
graveshift-bark-voice-alien = Alien
graveshift-bark-voice-ethereal = Ethereal
graveshift-bark-voice-moth-squeak = Moth Squeak

# Emotes
chat-emote-name-hoot = Hoot
chat-emote-name-meow = Meow
chat-emote-name-mew = Mew
chat-emote-name-purr = Purr
chat-emote-name-awoo = Awoo
chat-emote-msg-hoot = hoots.
chat-emote-msg-meow = meows.
chat-emote-msg-mew = mews.
chat-emote-msg-purr = purrs.
chat-emote-msg-awoo = awoos.
chat-emote-msg-hiss-calm = hisses.
chat-emote-msg-gnash = gnashes.
chat-emote-msg-boop = boops.
chat-emote-msg-whirr = whirrs.

# Popups
blob-no-using-guns-popup = You can not use guns.
blob-verb-upgrade = Upgrade
intrinsic-voice-modulator-popup-success = Voice changed.
intrinsic-voice-modulator-popup-failure = That name can not be used.
item-cougher-mask = Take off your {$mask} first.
mining-voucher-vendor-unpowered = {CAPITALIZE(THE($vendor))} is unpowered!
ntr-console-invalid-reagent-proto = Unknown reagent: {$reagentId}
revival-contract-no-mind = There is no soul left to bargain for.
ship-gun-class-component-examine-detail = It uses {$processingPower} processing power.

# Windows
gps-window-position-unknown = Unknown
list-view-window-default-title = Selection
portable-generator-ui-power-switch = Power:
portable-generator-ui-switch = Output:
shuttle-console-device-button-1 = Port 1
shuttle-console-device-button-2 = Port 2
shuttle-console-device-button-3 = Port 3
shuttle-console-device-button-8 = Port 4
shuttle-console-network-connect-tooltip = Sends a signal through this port to the devices linked to it.
time-transfer-panel-warning-no-perms = You do not have permission to transfer time.

# Guidebook
entity-effect-guidebook-disarm =
    { $chance ->
        [1] Disarms
        *[other] disarm
    } the target
entity-effect-guidebook-random-polymorph =
    { $chance ->
        [1] Polymorphs
        *[other] polymorph
    } the metabolizer into something else
entity-effect-guidebook-scramble-dna =
    { $chance ->
        [1] Scrambles
        *[other] scramble
    } the person's DNA
reagent-effect-guidebook-mutate-plants = Randomly mutates nearby plants.
reagent-effect-guidebook-scramble-nearby = Scrambles the DNA of people nearby.
