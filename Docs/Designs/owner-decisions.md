# Owner decisions, 2026-12-22 (binding; they override any different default in the design files)

## Hardsuit injector
- D1 suits: Medical, security and command suits (design's recommended set).
- D2 special suits: response teams AND Syndicate suits get it.
- D3 start loaded: medical-type and special-forces suits start with an adrenaline cartridge; others empty.
- D4 recycle: 60 seconds.
- D5 any autoinjector cartridge fits (sabotage allowed, admin-logged).
- D6 supply: add 4 adrenaline cartridges to the NanoMed Plus inventory; no cargo crate.
- D7 rescue reload: fires when at least 10 seconds have passed since the suit's last shot.

## Station goal event
- frequency: every round (schedulers may roll it; safety net fires it otherwise). Never more than once per round.
- timing: middle (from minute 15; safety net at a random minute between 25 and 45).
- min crew: 5 players.
- tracking: tracked by the game. reward: 15000 credits.
- visibility: announce to everyone; paper at the Captain's fax (fallback to another station fax).
- difficulty: moderate (targets as designed, one scaling setting).

## Document printer
- D1 supply: everywhere from the start (HoP locker flat-pack, board printable at round start, 1500 cargo crate).
- D2 access: anyone may print any form.
- D3 printed wording is locked (only blanks, tick boxes, signatures, stamps change).
- D4 both joke forms included.
- D5 date: shift number, station clock, real date plus 1000 years.
- D6 house style: Last Light with roster touches.
- D7 look: recoloured (amber-tinted) fax machine sprite.

## Merits and demerits ("Service Record"), 2026-12-22
- D1 hours: merits only. The seven command jobs drop their hour requirements (`game.role_timer_override = GraveShiftMeritHeads`).
- D2 job lock: on from day one (`graveshift.merits.gate` true). A gated job stays open while fewer than 3 players qualify.
- D3 thresholds: command at 5 / 8 / 12, plus Warden, Atmospheric Technician, Chemist and Salvage Specialist at 3 in their own department.
- D4 budgets: standard (heads 3 merits and 2 demerits; Captain and Head of Personnel 4 and 2; at most 3 of each received per round; same giver to same player within 7 days: 2 merits, 1 demerit).
- D5 minimum crew: 5 living crew.
- D6 Station AI: yes, small budget (1 merit and 1 demerit per round).
- D7 antagonist rounds: everything counts (nothing is struck).
- D8 extras: build both the command exam (module C) and the department audit (module B; needs its short design pass first).
- Not yet answered: the 28 "things players will notice" defaults in section 9.1 of the design (it grew from 15 with the two extras). Built with the design's defaults until answered. Two of them came up in review and want a decision:
  - Department inspector and the bridge: built WITHOUT Command access (department doors and maintenance only), because that access also works the communications console and the teleporter console. Say so if the inspector should be able to enter the bridge.
  - Command exam and modified clients: built as an open-book, honour-system check; a modified game client can read off the right answers. Say so if it must resist that (a design change: answers kept on the server).
