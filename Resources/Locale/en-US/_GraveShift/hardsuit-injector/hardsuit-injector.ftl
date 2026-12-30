# SPDX-License-Identifier: AGPL-3.0-or-later

ent-ActionHardsuitInjectorToggle = Injector compartment
    .desc = Open or close the cartridge compartment of your suit's emergency injector.
ent-ActionHardsuitInjectorInject = Fire suit injector
    .desc = Inject the loaded cartridge into yourself. The cartridge is used up.

hardsuit-injector-slot-name = injector cartridge
hardsuit-injector-slot-closed = The injector compartment is closed.

hardsuit-injector-verb-open = Open injector compartment
hardsuit-injector-verb-close = Close injector compartment
hardsuit-injector-verb-load = Load cartridge into injector
hardsuit-injector-verb-eject = Eject injector cartridge

hardsuit-injector-examine-closed-loaded = Its injector compartment is closed. The status light is [color=green]green[/color]: a cartridge is loaded.
hardsuit-injector-examine-closed-empty = Its injector compartment is closed. The status light is [color=red]red[/color]: no cartridge.
hardsuit-injector-examine-open-loaded = Its injector compartment is open and holds: [color=white]{$cartridge}[/color].
hardsuit-injector-examine-open-empty = Its injector compartment is open and empty.
hardsuit-injector-examine-recycling = The injector is recycling: ready in {$seconds} {$seconds ->
        [one] second
       *[other] seconds
    }.

hardsuit-injector-popup-opened-loaded = You open the injector compartment. It holds: {$cartridge}.
hardsuit-injector-popup-opened-empty = You open the injector compartment. It is empty.
hardsuit-injector-popup-closed = You close the injector compartment.
hardsuit-injector-popup-fired-self = Your suit injects you with the {$cartridge}.
hardsuit-injector-popup-fired-auto = Your suit's emergency injector fires!
hardsuit-injector-popup-fired-others = {CAPITALIZE(THE($wearer))}'s suit hisses as its injector fires.
hardsuit-injector-popup-no-cartridge = The injector clicks. No cartridge is loaded.
hardsuit-injector-popup-recycling = The injector is still recycling ({$seconds} s).
hardsuit-injector-popup-cannot-inject = The injector cannot deliver its dose.
hardsuit-injector-popup-loaded-by-other = {CAPITALIZE(THE($user))} loads a cartridge into your suit.
hardsuit-injector-popup-ejected-by-other = {CAPITALIZE(THE($user))} pulls the cartridge out of your suit.
hardsuit-injector-popup-will-fire = The injector is recycling. It will fire in {$seconds} s.
