# SPDX-License-Identifier: AGPL-3.0-or-later

cmd-checksavedlooks-desc = Converts the looks of all saved characters to the new form without saving anything, and lists the differences.
cmd-checksavedlooks-help = Usage: checksavedlooks
cmd-checksavedlooks-character = { $character } ({ $species }, slot { $slot }, player { $player }):
cmd-checksavedlooks-fault = { $kind ->
    [BrokenList] The list of markings can't be read: { $text }
    [BrokenMarking] A marking can't be read: { $text }
    [BrokenColor] A color can't be read by today's game: { $text }
    [UnknownMarking] There is no such marking: { $text }
    [NoOrgan] No body part of the species has a place for: { $text }
    [WrongStyle] Not a hair or beard style: { $text }
   *[other] { $kind }: { $text }
}
cmd-checksavedlooks-difference = { $kind ->
    [NotTheSameBack] Converted there and back, { $layer }: { $before } becomes { $after }
    [ShownOtherwise] Shown in the game, { $layer }: { $before } becomes { $after }
    [OrderOtherwise] Other order in a round, topmost first, { $layer }: { $before } becomes { $after }
    [EyeColor] Eye color: { $before } becomes { $after }
    [SkinColor] Skin color: { $before } becomes { $after }
   *[other] { $kind }, { $layer }: { $before } becomes { $after }
}
cmd-checksavedlooks-nothing = nothing
cmd-checksavedlooks-error = Can't be converted: { $error }
cmd-checksavedlooks-done = { $all } characters checked, { $different } with differences, { $converted } saved in the new form already. Nothing was changed.
