# Upstream sync: review list

A running list for the official SS14 + Goob merge on branch `claude/practical-ritchie-wt9twk`.
Each entry is a judgement call made during the merge. Defaults follow the agreed rules:
- Goob systems and voice chat stay.
- Official's newer sprites win where art is the only difference.
- On real gameplay disagreements, pick a sensible balance and list it here for review.

## Decisions you already made (applied)

| Topic | Decision | Where |
|---|---|---|
| Food nutrition | Goob ("cooked food more useful") | food prototypes |
| Gorilla thresholds | Goob (120/220 + slow on damage) | animals.yml |
| Mouse destruction | Goob (100) | animals.yml |
| Cargo atmos prices | **Official** (600/500/1000/1800/2600/4200). Goob's water vapour canister kept at official's 2600 | cargo_atmospherics.yml |
| TEG power factor | Goob (1.75) | teg.yml |
| Lone ops event | Goob (dynamic mode cost/chaos) | events.yml |
| Syringe gun | Already researchable in Goob ("Medical Defense", Goob's own syringe + rapid syringe guns), so no change | _Goobstation research |
| VGRoid asteroid | **Official**: re-enabled | Stations/base.yml |
| Knuckle dusters | Already in game via Goob's own copies (plain, brass, QM, syndicate, stun), so no change | _Goobstation gloves.yml |
| Space Law | Goob's degree-based law kept | ServerInfo/Guidebook |
| Scar markings | Combined: Goob species + official species; small eye scars (Goob's ported copies) get official's species too | scars.yml, FractalSector/Head.yml |
| Estoc | Official bundle (rifle + 2 mags) priced for Goob's TC economy: 74 TC (60 + 2×7), no discount (Goob has no "veryRareDiscounts") | uplink_catalog.yml |
| Thieving gloves | Goob (30 TC in traitor uplink) | uplink_catalog.yml |
| Raid suit stamina | Goob (0.4) | hardsuits.yml |
| Maps / map pool | Goob | Resources/Maps, Maps/Pools |
| Aloxadone / ethanol (later month) | Goob | reagents |
| Nuke ops rule | Goob | NukeopsRuleSystem.cs |

## Known flaky tests (not caused by the merge content)

The full integration suite is run every month. When only these tests fail, they are rerun on their own.
If they pass, the month counts as green.
- `SpawnAndDeleteAllEntitiesInTheSameSpot`: an intermittent engine physics error ("An item with the same key has already been added. Key: Fixture"). It started with the v299 engine.
- `SpawnAndDeleteEntityCountTest`: the client sometimes deletes Goob's `WallStain` (Funkystation) one tick late. This is worth a proper fix later.

## Judgement calls made overnight (review these)

_Added month by month below._
