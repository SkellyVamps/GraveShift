# Map faults for the owner to fix in the map editor

Found on 2026-12-25 from the server log and by reading the map files. Nothing here crashes the server; each gives a warning
when the map loads. No map file was changed. Numbers in brackets are positions, the others are entity numbers.

## Buttons linked to the removed janitor service light

Remove the button or link it to something else.

- amber: (-18.5,0.5) (-22.5,-44.5) (7.5,15.5) (-14.5,-13.5) (-32.5,-38.5) (-32.5,-25.5)
- bagel: (2.5,13.5) (-43.5,-1.5) (12.5,-33.5) (43.5,4.5) (46.5,-24.5) (3.5,-1.5)
- core: (2.95,23.05) (-5.5,-24.5) (24.5,11.5) (47.5,2.5) (62.5,-16.5)
- delta: (8.5,-21.5) (38.5,5.5) (1.5,27.5) (-7.5,-28.5)
- marathon: (22.5,-5.5) (18.5,17.5) (-29.5,40.5) (-16.5,-4.5)
- origin: (27.5,-26.5; two lamps) (47.5,-39.5) (-30.5,-14.5) (-27.5,20.5) (27.5,16.5) (-26.5,-32.5) (-11.5,9.5)
  (-2.5,-21.5)
- shoukou: (16.5,-16.5) (-14.5,-23.5) (-30.5,-19.5) (-39.5,-24.5) (5.5,-25.5) (44.5,-26.5)

## Other wrong links

- chloris: PowerSensor 38085 (99.5,163.5) and 38087 (133.5,69.5) are linked to portable generators; remove those links.
  Check SignalButton 40402 (93.5,44.5) and SignalTimer 40512 (91.5,45.5), linked to valve 40511 (91.5,45.5).
- Ruins/empty_flagship.yml: SignalButton 1233 (62.5,-9.5) has empty links to airlock 383 and blast door 510.
- Shuttles/ShuttleEvent/quark.yml: button 3 (-3.5,6.5) is linked to a damaged RTG generator; remove the link.
- Nonstations/ghostbar.yml: material silo 1364 (19.5,-6.5) has links to lathes that look invalid; check them.

## Delete and place anew

- `_Lavaland/Lavaland/ruin_syndicate_base.yml` (loads every round): paper "No more games" 2 (7.5,-16.4), and the empty romerol
  syringe 5 in locker 4 (6.5,2.5). Both store liquids in the old format.
- Ruins/empty_flagship.yml: CrateEmptySpawner 430 (22.5,-11.5); CrateFilledSpawner 419 (25.5,-9.5), 421 (25.5,-11.5),
  423 (25.5,-12.5), 427 (22.5,-10.5), 428 (22.5,-7.5), 438 (22.5,-13.5), 439 (22.5,-14.5).
- chloris: LootSpawnerMedicalClassy 35911 (19.5,121.5) and 35912 (19.5,120.5).
- shoukou: MaintenanceToolSpawner 9473 (-42.5,10.5) and PlushieSpawner50 11773 (1.5,-19.5).

## Open and save once

These still name objects that were removed. Saving the map in the editor should clear them.

- Load every round: Dungeon/experiment.yml and Dungeon/mineshaft.yml.
- Stations: amber, bagel, barratry, chloris, cog, core, delta, europa, lambda, leonid, loop, marathon, omega, origin,
  serpentcrest, shoukou, submarine, train.
- Others: ghostbar, prospector, emergency_amber, dev_map, the Lavaland fleshlab, the salvage maps ruin-cargo-salvage,
  stationstation and wh-salvage, and the retort_ assault, cburn, chaplain, engineering, janitorial and medical shuttles.

## Extra items

- barratry: the janitor closet 5358 (-50.5,38.5) is filled twice, from its normal contents and from an older list saved in
  the map (extra mops, soap, bags and signs, and a 1% chance of a Mk58 pistol). To take the extra list away, remove
  `StorageFill` from that closet.
