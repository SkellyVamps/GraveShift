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

## Review decisions (2026-12-20, item by item)

Your answers on every judgement call made up to March 2026. "Applied" means changed in the branch now; "Kept" means the merge already had it that way.

| Topic | Decision | Status |
|---|---|---|
| Silicon law 8 | **Official wording**: crew means a valid station job icon. Nuclear operatives moved to "Not crew"; syndicate icons listed as non-station icons | Applied (RuleS8DefaultCrewDefinition.xml) |
| Holosigns | Goob: one per tile, extra clicks do nothing | Kept |
| Vent critter events | Goob's trickle style and chaos scores; official's new mixed horde event added alongside | Kept |
| Estoc rifle | Goob (light rifle rounds, burst 10, 0.8 wield speed) | Kept |
| Medicines (bicaridine etc.), gauze, blood packs | Goob | Kept |
| Tricordrazine and Omnizine | Goob | Kept |
| Lavaland and asteroid mob health | Goob | Kept |
| Armour values | Goob | Kept |
| Wizard rule | Goob (no official wizard's den, no round-start wizard) | Kept |
| Chaplain books | Goob's bluespace scripture beacon with all books | Kept |
| Energy shotgun | Goob (grand-theft item, ammo selector) | Kept |
| Bulldog shotgun drums | Goob: security techfab can print them (official made them emag-only) | Kept |
| "Die a glorious death" weight | Goob (0.05), hijack stays on | Kept |
| HoS playtime | Goob (5h) | Kept |
| Paramedic belt | Goob's hypospray kit | Kept |
| Chemical synthesis kit | Goob (payload, timer, stimulant syringe) | Kept |
| Syndimov circuit kit ID | **Official's adaptive syndicate ID card** | To apply when official #46301 arrives (late 2026 month) |
| Boxer and Zookeeper ID cards | Stay removed | Kept |
| Coloured towels | Items stay on maps; no towel loadouts | Kept |
| Visitor shuttles | Goob (kept for dynamic-mode reinforcements) | Kept |
| Gravity grenades | Goob | Kept |
| Accents (pirate, cowboy, Italian, dwarf) | Goob | Kept |
| C4 sticking, moth book eating, vox emote sounds, regal rat insulation | Goob | Kept |
| Mining hardsuit helmet name | **Official** ("mining hardsuit helmet") | Applied (hardsuit-helmets.yml) |
| Lobby screen | Goob's for now; use official's per-screen credit format in the rebrand | Rebrand phase |

### Follow-up projects after all months are merged

In this order unless you say otherwise:
1. **Warnings as errors:** clean up compiler warnings, then turn `TreatWarningsAsErrors` back on in `MSBuild/Content.props`.
2. ~~**Solution access:** convert Goob systems that read reagent solutions directly to the chemistry API, then restore official's access lock.~~ No longer needed: official removed the lock in its April 2026 solutions refactor.
3. ~~**Predicted batteries.**~~ Done 2026-12-26: they came with the final merge, and Goob's battery features were repaired to match.
4. ~~**Research "Rediscover" button** (#32931).~~ Dropped (owner, 2026-12-26): official took it out again after two weeks, and our console shows the whole technology tree, so there is nothing to reroll.
5. ~~**Defibrillator test:** write a Shitmed-aware version of official's revive test and un-skip it.~~ Done 2026-12-26, see "Body repairs, 2026-12-26".
6. ~~**Vulpkanin:** move to official's Vulpkanin species, porting Goob's extras onto it.~~ Done 2026-12-28, see "Vulpkanin with official's body".
7. **Body system:** move Shitmed (surgery, wounds, limbs) onto official's new body system ("Nubody"). This is the largest of these and unblocks the official content that is currently skipped or converted.
8. **Rebrand** to "The Grave Yard Shift" (see `Docs/Branding/graveyard-shift-concepts.md`), keeping Goob's patron features for your own Patreon or admin hand-outs.
9. ~~**Admin help name links and AFK ping.**~~ Done: the name links on 2026-12-25, and on 2026-12-26 writing in admin help counts as activity, as in official.
10. ~~**Guardian (holoparasite):** move Goob's server guardian, including the magical lamp, onto official's shared guardian code (official moved it in June 2026).~~ Done 2026-12-26, see "Guardians (follow-up 10)".
11. ~~**Old-format overrides:**~~ Done in April (you chose "Now, before May"). See the Month 12 review decisions.
12. ~~**Vehicles:** port official's vehicle system (keys, new wheelchair and janicart, vehicle-driven mechs) onto Goob's mechs and vehicles.~~ Done 2026-12-26, see "Vehicles (follow-up 12)".
13. ~~**Voice picker.**~~ Done 2026-12-26: the voice chosen in the character editor decides emote sounds.
14. ~~**Antag selection:** move to official's rewritten selection (#43191), keeping Goob's fairness.~~ Done 2026-12-26, see "Antagonist selection (follow-up 14)".
15. ~~**Weather.**~~ Done 2026-12-26: Goob's weather runs on official's entity-based weather.
16. **Integrated voice fork features (last, after everything is current):** bring over the work on `SkellyVamps/space-station-14`, branch `feature/integrated-voice`: radio channel selection for voice, the who-is-talking list and its visual effects, voice range selection and keybind, and showing the source a voice comes from.

**Original features to design and build ourselves (chosen 2026-12-21, after the merge).** These are inspired by features seen on Imperial Space. Imperial's code, text and art are all rights reserved, so nothing is copied or ported: each is designed from the behaviour described in `Docs/imperial-feature-inventory.md` and built on our own code, names, numbers and art.

17. **Voice radio:** two voice channels at once, per-ear routing, PDA calls, and voice carried through holopads and station announcements. The settings live in a PDA app and open by pressing E on the equipped headset (no extra tab at the top of the screen). Builds on Goob's voice chat and on follow-up 16.
18. **Job-based skills:** skills by job that affect guns, machines, chemistry and piloting, learned from the library or from a teacher.
19. **Document printer:** a printer with ready-made forms.
20. **Merits and demerits:** role progression by points that other players award or take away (our take on a social-progression system; named merits and demerits).
21. **Station goals as a random event** that can trigger at most once per round.
22. **Hardsuit injector:** an emergency injection compartment in hardsuits.


## Known flaky tests (not caused by the merge content)

The full integration suite is run every month. When only these tests fail, they are rerun on their own.
If they pass, the month counts as green.
- `SpawnAndDeleteAllEntitiesInTheSameSpot`: an intermittent engine physics error ("An item with the same key has already been added. Key: Fixture"). It started with the v299 engine.
- Test-pool shutdown errors ("CleanReturnAsync: Unexpected state" or a crash in `TestPair.DisposeAsync`): seen once each on `ConstructionComponentValid` and `ValidateMobThresholds("SantaClaus")` in March. Both passed when rerun.
- `AllRecipeIngredientsMakeRecipe` (seen once, on `RecipeMuffinCherry`, 2026-12-25): "Channel is not connected" from the engine while a test pair is put away. The same test passed in the four other runs on the same code.
- `VoiceOptionsTabTest.TheButtonOpensThePanel` (seen once, 2026-12-25): failed in a run of 1,503 tests without saying which check. It passed in the three other runs on the same code, one of them the same group. The cause is not known; it may be the fixed wait for the server to tell the client that voice is on.
- `VoicePanelTest.OnlyTheWornHeadsetOpensTheWindow` (seen now and then, 2026-12-25): most likely an earlier test on the same client had left the voice panel open, as `VoicePanelServerTest` activates a worn headset and never closed it. The failure could not be repeated on demand. Every voice test with headsets now closes the panel when it ends (`VoiceTuningGameTest`).
- `SpawnAndDeleteEntityCountTest`: the client sometimes deletes Goob's `WallStain` (Funkystation) one tick late. This is worth a proper fix later.

## Judgement calls made overnight (review these)

_Added month by month below._

### Month 3: official through 2025-07-31 (142b57599c)
- **Goob kept on gameplay:**
  - Medicine values (Goob's limb-damage-era buffs to bicaridine, sigynate, lacerinol, puncturase and others) vs official's July rebalance.
  - Lavaland mob health (space cobra 70, asteroid mobs 350, carp variants).
  - Gauze/blood-pack values.
  - Raid/armour coefficients.
- **Goob kept on systems:**
  - Goob's own wizard rule (official's wizard's-den rule left out).
  - The chaplain's bluespace scripture beacon (official's per-book loadouts left out).
  - Goob's pest-event table.
  - Goob's emote-blocking event, thrown-melee event name and action-grant slot restriction.
- **Art taken from official:**
  - Engineering and CE hardsuit helmets: new sprites plus official's light-layer setup. Goob's species versions (vulpkanin, feroxi, hydrakin, synth) were renamed to the new scheme so they still show up. **Check them in-game.**
  - Vox sprites (hair, parts, tattoos, displacement), pins, syndicate hardsuit, emergency EVA, janitor cart, bolt-action rifle, and the new pressure regulator pump sprites. Goob-only states are kept in each folder.
- **Dropped:** the kill tome and a MIDI soundfont, both of which official added in July and later removed. Pipe colouring stays on Goob's Server-side code, which matches official's current layout.
- 227 conflicted files already had ≥90% of official's July changes through Goob's own ports, so Goob's version was kept. Another 82 had nothing missing that still exists in official master.

### Month 4: official through 2025-08-31 (5ee093b13d)
- **Official's new Changeling antagonist (Aug 2025) left out.** Goob had already commented it out ("Goob DO N O T") in favour of Goob's own, much larger Changeling. Its code, prototypes, locale and action sprites were dropped. The changeling start sound stays because Goob uses it.
- Everything else official changed this month was either already in Goob (479 of 522 conflicted files) or Goob-specific: Oni gun restriction, Goob cloning, Goob's traitor reinforcement ordering, Goob's commented wizard.

### Month 5: official through 2025-09-30 (be3c7c5ce4)
- **Official's Vulpkanin species (Sept 2025) left out in favour of Goob's own Vulpkanin.** Goob already ships a full Vulpkanin species (DeltaV-derived, under `_DV`), and had commented out official's references ("Goob, not yet"). Official's parallel species, body, markings, name lists, voice sounds and marking sprites were removed so the two don't clash (230 files).
  - **Kept from official's Vulpkanin work** because they fit Goob's species too: Vulpkanin versions of clothing and helmet sprites, smokeable and creampie overlays, eye-tattoo and underwear sprites, and the Vulpkanin satin underwear marking (Goob had no satin).
  - Official's Vulpkanin plushie in the arcade prize list is commented out, because Goob deliberately removed that plushie.
  - **Your call:** if you'd rather move to official's Vulpkanin (it's maintained upstream and will keep getting sprites), that's a larger swap that can be done as its own step later.
- **Duplicates removed** where official added things Goob already had: syndicate ID cards (commander, corpsman, operative), astro faux-tile and circuit-floor lathe recipes, and Vulpkanin underwear markings and their text.
- The syndicate hardsuit helmet's combat-mode dog sprite was lost in the sprite merge and has been restored.
- Leftover conflicts all kept Goob's side: species text, cargo, skin colours, gloves, cloning, clothing layer hiding (Goob's `HideClothingLayerClothing`), drinks, food sequences, tattoos, chat text, suits, vending machines, displacement maps, emotes.

### Month 6: official through 2025-10-31 (1f38a34217)
- **Entity effects / chemistry rework (#40580):** Goob had already ported official's new effect system, so nearly every conflict was Goob's version plus Goob additions (Feroxi/Hydrakin breathing, Plasmaman and cybernetic lungs, Shitmed polymorph damage, Goob's reaction relay). Goob's side kept.
- **New ID card art taken from official (#40414):** every card now shows a department stripe and its job icon. Goob's extras on each card are kept (shredder state, card pickup and drop sounds, DeltaV mining points and NanoChat). Goob-only cards keep their own art. **Check a few cards in-game**, especially Quartermaster, Chaplain, Bartender, Botanist, Librarian and Musician, which use Goob's indentation style and were grafted separately.
- **Chaplain: Goob's holy books kept.** Official removed the Tanakh and Satanic Bible (#39698); Goob's bluespace scripture beacon still offers both, so their sprites were restored.
- **Goob kept on gameplay:**
  - Energy shotgun stays a grand-theft item with Goob's ammo selector (official made it plain security contraband).
  - The emagged autolathe doesn't gain official's shotgun magazines (Goob's list kept).
  - Topical medicine stacks keep Goob's `BaseTopicalStack`.
  - Wizard stays disabled in round-start game modes, as Goob had it.
  - Goob's ethanol and alcohol values (as agreed).
- Patrons list: Goob's kept. Duplicates removed: puddle slip code, hand pickup events, the cancer mouse ghost-role text.
- New check added to every month from here: any sprite reference pointing at a missing sprite state or sheet is caught before commit (none new this month).

### Month 7: official through 2025-11-30 (04c5406e20)
- **Taken from official:** suffocation now ignores armour resistances (#41556), added on top of Goob's Shitmed suffocation changes.
- **Goob kept:**
  - Traitor objective weights: official made "die a glorious death" four times as likely (0.05 to 0.2); Goob's 0.05 kept, with Goob's hijack objective still on.
  - Lobby screens and lobby UI: official reworked lobby backgrounds (artist credits per screen). Goob's lobby kept, since the rebrand will replace lobby art anyway. Official's format is worth revisiting during the rebrand.
  - Wizard objectives stay commented out as Goob had them. README and Patrons stay Goob's until the rebrand.
- **Not ported yet:** official's predicted batteries (#41379, #41600 and related). Goob's battery code doesn't have the `PredictedBattery` component, so the stun baton, stun prod and mech construction keep the plain `Battery`. Later months may lean on this more; I'll note each time it comes up. (Came with the final merge; see "Battery repairs" below.)
- Official deleted the old basic hardsuit helmet sprites (#41490), which nothing used; Goob's leftover Hydrakin image in that folder went with them.

### Month 8: official through 2025-12-31 (e9932ec0ea)
- **Taken from official:** inventory "stored" sprites for ties and the hydroponics hoe, hatchet and spade, combined with Goob's Shitmed surgery components on the hatchet. Also official's December fixes and sprites that merged cleanly.
- **Skipped for now: the research console's "Rediscover" reroll button (#32931).** Its client half merged but the shared, server and layout halves conflict with Goob's research code. All of it was left out; porting it properly is a self-contained follow-up.
- **Goob kept:**
  - Caseless rifle magazines, heavy rifle magazines and the pistol speed loader. Official deleted these items and their tags as unused (#41366), but Goob uses them (including the WSPR rifle). Their tags and sprites were restored, and official's migration entries that would replace them on maps were not applied.
  - Melee hit handling (Goob's Martial Arts combo hook) is equivalent to official's fix.
  - Official's Changeling store catalog came in again and was removed, as in month 4.
- Migration table: official's four debug-machine renames were added; everything else stays Goob's.
- Duplicates removed: stun hand-drop event, space ninja admin verb, UI-open trigger subscription, chemical jugs, sticky hand, double military survival tanks, debug hitscan guns.

### Month 9: official through 2026-01-31, split around the body-system rework
From January 2026 on, Goob's own upstream had not synced official, so conflicts here are new to both sides.

**The big decision: official's new body system ("Nubody") is left out, and Goob's Shitmed stays.** Official replaced its body, organs and character-appearance code in January 2026:
- Nubody (#42419)
- Visual Nubody (#42476), the humanoid appearance and markings refactor
- Fix sexed organs (#42554)
- Metabolism stages (#42172), which replaces metabolism groups

Goob's surgery, wounds, limb damage, consciousness and organ systems (Shitmed) are built on the old body model, and Goob's upstream never took Nubody either. These four commits are recorded as merged without taking their changes, so later merges don't re-apply them. Everything around them merges normally.
- **Your call:** this keeps Goob's medical gameplay intact, but official content written for Nubody (new species, organs, some markings and reagents) will keep needing conversion or exclusion in later months. Moving to Nubody would mean porting Shitmed onto it, a large project of its own.

#### Segment 1: official through 2026-01-16 (before Nubody)
- **Taken from official:**
  - The new cryo pod UI (#41850), with gas, beaker and health readouts. It is ported onto Goob's cryo code, keeping Goob's patient-waking and container fix. The cryo window uses official's new health panel, so official's `HealthAnalyzerUiState` was added alongside Goob's own analyzer message.
  - The camera monitor's map view.
  - Official's new gibbing system for things that aren't bodies.
  - The ninja ID card.
- **Goob kept:**
  - The handheld health analyzer: Goob's Shitmed window with per-limb damage.
  - Body gibbing goes through Shitmed's `GibBody` (organs drop, the limbs that held them are destroyed) in the recycler, gib action, magic, destructibles and FTL crushes.
  - Health examine text, CentComm gear id (`CentcomGear`; official renamed it to `CentcommGear`), and the CentComm salvage corpses.
  - Boxer and Zookeeper ID cards stay removed, as Goob had them.
- **Test marked as skipped:** official's new `DefibrillatorTest.KillAndReviveTest`. It assumes official's total-damage death threshold, but under Shitmed damage is capped per body part and death comes from consciousness, so it can't pass as written. It is marked `[Ignore]` with that reason rather than deleted. ~~**Worth writing a Shitmed-aware version.**~~ Done 2026-12-26, see "Body repairs, 2026-12-26".
- Duplicates removed: admin anomaly scanner, floor decoration base, planet floor base, syndicate medicine duffel.
- The chameleon projector's sprite metadata now matches official's new single-frame icon.

#### Segment 2: official through 2026-01-20 (before Visual Nubody)
- **Taken from official:**
  - Medical round-start equipment rebalance (#42423): lockers, medical vendor, belts, ChemDrobe and MediDrobe reorganised, merged with Goob's extra items. Gloves now come with each medical job's starting gear instead of a loadout choice. Goob's virologist gets latex gloves to match, and Goob's brigmedic keeps its white gloves.
  - Medical loadouts moved into their own files, with Goob's additions carried over: animals, plasmaman envirosuits, chemist hats, senior physician clothes, MJ outfits, messenger bags and Delta-V water vapour tanks. Eyewear became official's general Glasses group, except for the CMO, who keeps Goob's medichem HUD with no eyewear choice.
  - Shock reagents: official's new electrocution fields added on top of Goob's shock chances. Goob's narcotics timings stay.
  - China Lake: official's base (no wielding) with Goob's name and execution blacklist.
  - Weapon briefcases (normal and small) and the Magic 8-Ball.
- **Goob kept:**
  - **Tile stacking.** Official reverted its tile-stacking feature (#38898) in this range; Goob keeps it, so that revert was not applied.
  - The syndicate box contents (no syringe) and Goob's tourniquet count.
  - Job time requirements (HoS stays 5h; official lowered it to 3h).
  - Coats, armour, winter coats (Goob's modsuit hood), and grenades.
  - Goob's single-weapon uplink listings; official's new single C-20r and Estoc text was a duplicate and was dropped.
  - **Paramedic belt:** Goob's hypospray kit (hypo, saline, bicaridine, dermaline and atropine cartridges, crew monitor) instead of official's new bottle-based emergency belt. Official's version didn't leave room for Goob's kit.
  - **Coloured towels** stay as items, because Goob's maps place them. Official deleted them along with the playtime-unlocked towel loadouts; only the loadouts are dropped here.
- **Taken from official, adjusted:**
  - Official's coat rework makes coats take more room in bags. The regular syndicate lobbying bundle uses official's new contents, with the flag inside the coat. Goob's Dualetta bundle and the plasmaman lobbying bundle got one more column of briefcase space so their contents still fit.
  - Official's coat rework also gave the HoS and warden armoured winter coats a pocket container; it is declared next to Goob's hood so both work.
  - Official's new secure weapon cases (Hushpup, C-20r, Bulldog, Estoc, China Lake) are available as entities. Goob's uplink still sells its own duffel bundles.
- **Dropped with official:** the senior-physician loadout timers (moved to a role-timer file), the nitrile glove loadout and the playtime-unlocked towel loadouts.
- Duplicates removed: the CMO's master loadout and the timer-grenade base (Goob's copy kept).

#### Segment 3: official through 2026-01-20 (before Fix sexed organs)
- **Tile stacking:** official re-added tile stacking ("attempt 2", #42543), a cleaner version of the feature Goob had kept. Official's version now replaces Goob's copy of attempt 1; Goob's RCD refund and Shitmed explosion-damage changes are kept on top.
- **Taken from official:** medibot do-after and improvements (Goob's check that medibots ignore stealthed people is kept), inflatable inflation, the examine verb for insulated gloves, the magic mirror UI fix, and NPC range-check inversion.
- **Adapted:** official made the "sex changed" event pass by reference; Goob's appearance code and voice system were updated to match.
- **Left out:** official's humanoid profile voice test. It tests a Nubody-only system that GraveShift doesn't have; Goob's voice update on sex change already covers the same case.

#### Segment 4: official through 2026-01-22 (before Metabolism stages)
- **Taken from official:**
  - **Cargo console redesign** (#34052). Goob's cargo UI (Goob PR #4780) was a port of an early draft of this same official redesign, so official's finished version replaces it. Goob's separate "funds transfer" balance label wasn't in official's final layout and is gone; transfers still work.
  - Feedback popups: a Feedback button in the escape menu, placed after Goob's voice chat and achievements buttons.
  - Physics-driven grappling hooks, simpler hands UI code, the spray painter colour picker and palettes, the switch button control, and character editor style fixes (Goob's hull-styled character list is kept).
  - Power consumers rebalance (machines draw more power while working), including lathes, merged with Goob's lathe automation and sounds.
  - Thief objective: steal HUD glasses (replacing beer goggles), alongside Goob's IPC battery-collection objective. HUDs gain a shared base, which Goob's syndicate HUDs now use.
  - Constructable defib cabinets, force-prying crit borgs, RCD plating name and fixes, the bagel update, the aloe cream stored sprite (Goob's 15-count stack kept), and grinder/mixer audio fixes.
  - Removed the "Fuck Lizards" crayon decal and took the resprited "Lizard Power" decal, as official did.
- **Goob kept:**
  - Clothing that hides hair, ears and similar layers keeps Goob's humanoid code. Official's fix (#42553) and its tests are written for Nubody.
  - Vox tattoo marking categories and the markings-picker text.
  - Towels: official's migration that deletes the coloured towels isn't applied, because GraveShift keeps them.

#### Segment 5: official through 2026-01-31
- **Taken from official:**
  - **Cyborg crew indicator** (#37038): borgs see a green border on crew, which turns yellow when their laws change. Job icons now come from official's job-status system; Goob's humanoids, IPCs and silicons were given the new component, and Goob's Obra Dinn hologram removes it as before. The silicon rule 8 guidebook page uses official's wording plus Goob's examples.
  - Job plushies moved from character loadouts to a small chance in each job's locker, as official did; Goob's pet loadouts stay.
  - Ghost types, health analyzer reactivation, the "Lizard Unhappy" sounds, the Opporozidone instarot fix, doors closing on clown webs, feedback popups for uplink changes, hold-to-attack option, vote and sandbox window fixes, emergency shuttle ID-rename fix, and admin logs for evac calls and criminal status changes. Goob's "Extreme" log level for shuttle calls is kept.
  - Traitor uplink tweaks: the Estoc is nukie-only and boxing gloves are now rigged gloves. Goob's passenger listing points to official's blue rigged gloves.
  - The scram implant now teleports between a minimum and maximum distance. Goob's 1000-tile maximum is kept, with official's 10-tile minimum.
  - New items and fixes in bonfires and fireplaces (Goob's crafting kept), the baguette disarm malus, and a jammer predicted on the client.
- **Goob kept:**
  - **Visitor shuttles.** Official removed all "unknown shuttle" visitor events and their maps (#41915). Goob's dynamic mode uses them for reinforcements, so the maps, event tables, scheduler and Goob's Secret+ event code are kept as they were.
  - **Lobby and character profile code.** Official's character preview control (#41252) and its removal of the character-profile interfaces (#42661) are built on Nubody's appearance system and are left out.
  - Gravity grenade tuning, the crowbar's Shitmed surgery role, the gas-leak gas list (Goob's /tg/ gases), Goob's insulated and atmos locker extras, and the job highlight words (official's extra keywords added, in Goob's quoting style).
  - The packaging tool and CI packaging workflow.
- **Decided:** rule 8 reworded to official's meaning (see "Review decisions").

### Month 10: official through 2026-02-28

- **Taken from official:**
  - Optical thermal scanners (sold in the engineering vendor) and a thermal vision overlay for admins.
  - Slat floor tiles and decals, the remade "Vegan Meatball" salvage wreck, building animations on techfabs, and conveyors that stack items.
  - Predicted holoprojectors (#41569). Goob's rule that stops you placing a holosign on another holosign or a wall is kept on top.
  - The RCD can place hull tiles in space, borgs can pry by default, and normal bots repair gradually like borgs.
  - Bar signs glitch when hit by an EMP, emitters warn when interfered with, and ammonia and nitrous oxide damage scale with the amount of gas.
  - Hand labeler blacklist (Goob's print sound kept), the AI can read paper, the Identity Mask updates an equipped agent ID's name, and chaplains can choose a custom name.
  - Reporter press fedora and press vest as unlockable loadout items, next to Goob's bodycam outfit.
  - Paradox clones keep their voice and pronouns. The syndicate ID card gets the syndicate job icon.
  - The new lizard laugh sound (its credit line now matches the new file).
  - Gas filters: official's fix (only stop when both outputs are full) combined with Goob's rule for inline filters.
- **Goob kept:**
  - **Damage format.** Official removed damage "groups" from data files (#43049) and changed the damage code to match. Goob's wounds, surgery and healing values use groups throughout, so Goob's damage code stays. Official's data entries that it rewrote as plain damage types still work and came in where Goob hadn't changed them; where Goob had its own values (healing packs, medicines, foods, drinks), Goob's are kept.
  - **Body-system changes.** Every February official change built on its new body system is left out: the markings clean-up and documentation, the split of the character editor, profile species checks, organ marking rebuilds, predicted metabolism, Vulpkanin sulfur blood organs and tail wagging, and blood metabolising in the bloodstream. Official's skin-colour precision fix did come in, because it doesn't depend on the body system.
  - **Accents and dwarves.** Official removed the pirate, cowboy and Italian accent traits and renamed the dwarf accent to "scottish" (then partly reverted both). Goob keeps all of its accents, the dwarf accent and its own Scottish accent trait.
  - **Xenoborgs.** Goob's own Xenoborgs game rule and its xenoborg lathe costs are kept. Official's new crystal material cost and its copy of the rule are left out.
  - **Serpentcrest.** Official added the Serpentcrest station; Goob already has its own copy, which stays.
  - The Flap emote, the vox animated tails and the artifact crusher text were already in Goob, so official's copies were dropped. Official's new "start crushing" verb text was added to Goob's file.
  - Goob's C4 can still stick to items, Goob's book-eating for moths, Goob's vox emote sounds, and Goob's regal rat insulation.
  - Goob's predicted-random helper (official switched it to a different random type).
- **Your call:**
  - **Warnings as errors.** Official now fails Release builds on any compiler warning (#42983). Goob's code has hundreds of existing warnings, so this is switched off in `MSBuild/Content.props`. Turn it on once the warnings are cleaned up.
  - **Solution access.** Official locked reagent solutions so only the chemistry system may touch them. Many Goob systems read solutions directly, so other code can still read them and call methods on them; writing to them still has to go through the chemistry system. Two Goob systems (wraith defile and floor cleaner) were changed to use the official API.
  - **Holosign stacking.** Official lets you place the same holosign on one tile again (to refresh it), and its new test checks that. Goob blocks placing a holosign where one already is. Goob's behaviour is kept and the test now checks that a second click on the same tile does nothing and uses no charge.

### Month 11: official through 2026-03-31

- **Taken from official:**
  - **Atmospherics moved to shared code** (#42989), with YAML-defined gas flammability (#43165). Later months build on this. Goob's extra gases were converted to the new gas format, and their short names now live on the gas prototypes instead of a hard-coded list.
  - **Vent hordes** (#43047): the new "random critter horde" event came in. Goob's existing vent-critter events (slimes, snakes, spiders, clown spiders, mice, snails) keep their Goob/DeltaV tables, chaos scores and weights instead of becoming hordes.
  - **Ion laws in YAML** (#42629). Goob's five extra ion laws (maximise/minimise a thing, remake one area into another) were ported to the new system as `ionLaw` prototypes, and Goob's law-generation caller now uses official's API.
  - Random spawners converted to entity tables (altars, salvage loot, posters and paintings). Goob's extra altars, crusher variants, salvage hardsuit crates and posters were added into official's new tables.
  - Predicted reagent grinder (Goob's automation parent kept), the cryo pod UI showing whether the patient is damaged, the jukebox API (Goob's quieter volume kept), door-remote whitelist tags (next to Goob's sniper penetration), nested entity effects, DoAfter error tolerance, a database section in the dev config (next to Goob's voice chat setting), heat distortion shader, holy light on bible healing, tech disk resprite and price changes, flatpack and borg charger fixes, Reach and Exo map fixes, server API bans, and curly quotes in chat.
- **Left out (official refactors that would break Goob code):**
  - **Weather entities** (#41427): Goob's weather system stays.
  - **Damageable decoupling** (#43103): same reason as February's damage-format change; Goob's damage code stays. The cryo pod's new "has damage" check uses Goob's damage component instead.
  - **Hairless species save fix** (#43170): built on official's body system.
  - **Single cargo orders delivered in parcel wrap** (#40834): it rewrote cargo orders around products, which breaks Goob's pirate ransom orders and order cooldowns. Cargo works as before.
  - **Pinpointer clean-up** (#42463): code-only tidy-up. Goob rewrote the pinpointer for multi-target tracking, so Goob's version stays.
- **Goob kept (gameplay):**
  - **Estoc rifle.** Official made it as accurate as a standard rifle and removed its movement slowdown (#43038). Goob's version (light rifle rounds, burst rate 10, its own spread and 0.8 wielded speed) is kept, to match the uplink bundle you chose.
  - **Tricordrazine and Omnizine.** Official stopped Tricordrazine healing in crit and removed its radiation/toxin healing (#43293). Goob's values (heals under 100 total damage, its own type split, Omnizine's pain suppression) are kept, as with the other chem balance.
  - Goob's grinder appearance refresh was dropped, since official's predicted grinder now updates its own visuals.
  - **Vent critter event names:** official renamed the slime, snake, spider and clown-spider events to "...Horde". Since Goob's trickle versions are kept, their Goob names are restored so Goob's event director still schedules them.
  - **Xenoborg crystal:** official reverted its xenoborg crystal material and extractor machine in March, so xenoborg recipes went back to plain materials. Goob's swapped steel/plasteel cost on the heavy xenoborg is kept.
  - **Ambuzol pills:** official's fix adds a "Digestion" metabolism that only exists in its new body system. Under Goob's body system pills already reach the blood, so that part was left out.
  - **Vulpkanin gauze:** official's new Vulpkanin gauze markings duplicate Goob's own (ported from Starlight) and use the new body system's format, so official's copies were dropped.
- **Map tests:** official's map tests now check every map file. Goob's old test skipped its hidden `.`-prefixed backup maps and didn't check Goob's own maps for "do not map" items. The hidden backups are skipped again. Four Goob maps are whitelisted so they stay unchanged: Goob's Meta and Chloris (janitorial bomb suit closet), Origin (cat ears) and the Instigator shuttle event (EXP-320g "Friendship"). **Your call later:** remove those items from the maps instead, if you'd rather.
- **New critter horde event** given Goob dynamic-mode values (chaos score 10, neutral, like mouse migration).
- **Engine and code adaptations:** guidebook entry names are now translation keys, so Goob's 12 guide pages got keys with the same English names. Goob's TEG nodes took official's new node signatures; the TEG power factor you chose is unchanged. Goob's supermatter console, Lavaland, cryo pod, vent crawling, cosmic cult and station-metric code were pointed at atmos types that moved to shared code. Three atmos overlays use the map system because engine v299 removed `IMapManager`.
- **Your call:**
  - Decided: vent critter events keep Goob's style (see "Review decisions"). The helmet is now named "mining hardsuit helmet" as official has it.


### Month 12: official through 2026-04-30 (0019e3f733)

- **Taken from official:**
  - **Solutions refactor** (#43412), as you chose. Solutions are now their own entities, defined with `- type: Solution` and shared parent templates such as `SolutionFood` and `SolutionTank`.
    - **Food values:** where official rewrote a food Goob had retuned, Goob's amounts were re-applied on official's new scale: each reagent was multiplied by Goob's value divided by official's old value. Goob's snacks keep Goob's exact amounts.
    - **Goob containers:** about 1,500 still use the old format, which official keeps loading through a compatibility layer. Goob's vials were moved to the new format in the April review.
    - **Compatibility bug fixed:** after converting an old-format container, official's layer deleted the new solution manager instead of the old component. Official no longer uses the old format, so it never hit this. Goob would have lost the contents of every old-format container, so it is fixed here.
    - **Goob code converted:** about 20 Goob systems that read solutions through the old component now use the new one (changeling biomass, footprints, rocket chair, vending previews, health analyzer chem list, puddle chaos metric and others). Goob's footprints and rocket chair keep a small helper that ensures a solution with a capacity.
    - Pills are now 20u; Goob's canisters hold 15.
    - The follow-up to lock solution access is no longer needed: official removed that lock itself.
  - **Temporary blindness as a status effect** (#43705). All Goob callers were converted: martial arts, heretic, wizard spells and traps, changeling, shadowlings, infection, narcotics and others. Goob's "blind people can't see sight-only speech" rule now works through the new effect.
  - **Equip event field renames** (#43444): the equip-attempt events' `Equipee`/`Unequipee` field is now `User`, and the equipped/unequipped events' `Equipee` is now `EquipTarget`. Updated across Goob's code.
  - **Gas canister and tank rewrite** (#43281): Goob's canisters and tanks use the renamed fields (`air`, `releasePressure`).
  - **Generic target system** (#43554): official's new target picker uses Goob's alive-humans check, so Goob's targeting rules still apply.
  - Also: accent systems reworked for status-effect relays (#43666), blood solutions set up in shared code, "kill the AI" traitor objective (#43462) at Goob weight 0.25, paradox clone fix, and official's April migrations.
- **Left out:**
  - **Universal uplink codes** and the shared store rewrite (#38712, #43485, #43501): Goob keeps its own uplink preference system.
  - **Official changeling** code, assets, and its edits to shared files (voice mask, ensnaring, pulling, chameleon, inventory relay): Goob has its own changeling.
  - Damage split/Injurable, antag selection rewrite and its follow-ups: same reasons as earlier months.
- **Goob kept:**
  - **Space worldgen:** official deleted it as unused (#43428). Goob's core config turns worldgen on, so it stays.
  - Goob's airlock close sound, its commented-out detective and web vests, and its syringe (with syringe-gun ammo) over official's new mini syringe.
  - Magnet pickup: Goob's version, plus official's slot and active-hand options so the cyborg ore bag works.
- **Engine and code adaptations:**
  - Goob registered the entity whitelist and tag systems as plain services for its interaction verbs. That no longer works under engine v299, so the verbs now get the whitelist system from the entity system manager.
  - Duplicate server copies of components official moved to shared were removed: trade station, stuttering, slurred and revolutionary converter.
  - Official's flash now carries a revolutionary-converter marker. Goob's converter component has the same name but needs settings, and Goob's flashes already convert through Goob's revolution rule, so the marker was dropped from the flash.
  - Official merged the empty-bottle file (`trash_drinks.yml`) into the drink files and gave the empty bottles the names Goob's old file used. The old file was removed; its Goob extras moved onto official's bases: bottles still shatter on a thrown hit, and large cartons still recycle into cardboard.
  - Official renamed the meteor and space-dust rules (dropping `GameRule` from their names) and the pain-numbness effect. Goob's game director, event groups and disease effects were updated to the new names.
  - About 25 Goob foods and medicines hold more than official's new size templates allow (Goob's larger amounts). Each now has its own capacity raised to fit, so the amounts are unchanged.
  - Official's refactor left the tiny pig-in-a-blanket inheriting a full meal's 40 nutriment. It now has its own 12 nutriment + 2 vitamin (Goob's 6 + 1 on the doubled meal scale).
  - **Judgement call:** the guidebook's Chemicals overview page now links to its ten group pages instead of also listing every reagent. With Goob's extra reagents, that page went past the UI's per-frame update limit; every reagent is still on its group page.
  - **Your call:** the disaster pizza crate (Goob kept it; official removed it) stays at 1800 credits but now holds 7 pizzas instead of 16. Doubled pizza nutriment made 16 pizzas sell for about 3800, which the cargo test flags as free money.
  - Goob's plasma and water-vapor tanks have no pressure-damage overlay sprites, so they skip official's new tank overlay layers.
  - About 57 Goob items override an official parent's contents using the old solution format. Goob's contents still win; the loader now logs this quietly instead of warning. Converting them is listed as a follow-up.
  - Small client fixes: cream-pie and wound visuals no longer log errors for mobs or test dummies without those sprite layers.
  - Jugs stay Goob's Normal size (official made them Large), so Goob's chem bags can still carry them.
  - Official's new tag list on the cleanade dropped the grenade tags, so it no longer fit grenade belts. The tags are back.
  - Goob's potassium-iodide-style radiation protection still uses the old damage modifier set that official deleted, so that set was restored.
  - The nukie spider's venom and the volatile organ's battery clashed with solutions official's parents now provide; they were moved onto the new format. The volatile organ keeps Goob's 15u riggable battery (your call).
  - **Your calls from the April review:** Goob's uplink setup stays (no universal codes); space worldgen stays; the Chemicals guidebook page links to its group pages; pig in a blanket stays at 12 + 2; jugs stay Normal size.
  - **Old-format conversion (your call: before May):** 147 Goob items that set their contents in the old format on top of an official parent now use the new `Solution` format.
    - **Real bugs found and fixed:** official renamed several solutions, so these Goob items kept their contents in a solution nothing reads:
      - 9 Goob medipens (Stasizium, CentComm stimpack, Ambuzol, Ambuzol+, Romerol, advanced combat, Omnizine, survival, luxury) held their drugs in `pen`, but the injector reads `hypospray`. They would have injected nothing.
      - Goob's vials (and its gold, silver, uranium, Tirimol, Omnizine, Syriniver and lazide vials) used `beaker`, so drinking, spilling and the empty-trash check read an empty `drink` solution. They now use `drink`, like official's vials.
      - The salicylic acid, oxandrolone and holy water jugs, the Blueshield Flippo lighter and the abductor welder are now in the solution their parents read.
      - The styptic crystal, ashwood and wood sticks/planks and the entropy mote now grind from official's `composite` solution.
    - **Kept in the old format on purpose:** the mouse (food plus a melee solution), the syndicate cigarette's extra ground solution, the ash and pale flowers (eaten from `food`, which official's material parent doesn't provide) and the volatile organ's food. They load fine through the compatibility layer.
    - **Not ours to fix:** official's lighters and Arabian lamp refill into `Welder`, but the welder fuel solution is `welder`, so refilling them may not work. This is in official's code and should be reported upstream.
  - Metabolizers now create their solutions at map init (as official does) instead of component init, so unspawned organs don't save stray entities.

### Month 13: official through 2026-05-31 (2e35342b7b)

- **Taken from official:**
  - **Butchering, slicing and logs united** (#36895). Official deleted the old "sharp" and "butcherable" components: butchering, slicing food and chopping logs now all use a tool quality (Slicing or Sawing) on `ToolRefinable`.
    - All of Goob's items were moved over: 72 butcherable mobs and parts, 24 sharp weapons, 2 sliceable foods (flamin' hot cotton pizza, freedom cheese) and 2 logs (nevcotta, ashwood). Mobs hung on a meat spike keep using the spike as before.
    - Goob code that checked for "sharp" now checks for the Slicing quality: skinning, taking a supermatter sliver, botany harvesting, makeshift ("ghetto") surgery and the biomass reclaimer. Goob's butchering hook (achievement, dropping slotted items) is raised by the new system.
    - **Judgement calls:** the surgical saw, the lollychop and the bone axe were "sharp" in Goob but had no Slicing quality, so it was added to keep them able to butcher. The phoron sabre keeps its parent's Ignition quality alongside Slicing. Like official's logs, Goob's two logs now need a Sawing tool.
    - **Judgement call:** the DeltaV cheek pouch used "sharp" to keep blades out; with that gone, it now only blocks living things.
  - **Disposals rewrite** (official moved tubes, holders and units to shared, predicted code). Goob's disposal signal ports, fillbot and achievements use the new API.
    - Goob's one-way **disposal blocker** pipe was rebuilt on the new tube system: everything leaves through its first exit. Worth a quick in-game check.
    - Goob's "flush faster on power" and insert-sound option were dropped; official now throttles insert sounds itself.
  - **Engine-side code generation for dependencies** (fields no longer read-only, systems are `partial`), applied across Goob's code.
  - **Objective issuers became prototypes.** Goob's antagonists (heretic, changeling hivemind, blob, gangs, cosmic cult, shadowlings, slasher, slaughter demons, abductors and others) each got an issuer prototype using their existing text, in `_Goobstation/Objectives/issuers.yml`. Round-end text is unchanged.
  - **Sheep** (official re-added them): given Goob's cow setup (simple mob with a ruminant body) since official's version uses the new body system.
  - Also: holopad rework, beam and implanter code moved to shared, chat system split into partial files (Goob's announcement, private API and utility code moved into the matching files), linked telephones now stored as plain entities (voice chat updated), official's new hot lighter (burns your hand while lit), mini gravity generator (uncharged variant), stackable conveyor belts, new chainsaw sounds (Goob's chainsaw weapons now use them), biogen ammonia, new escape-menu button styling.
- **Left out:**
  - **Antag selection rework** (antag specifiers): Goob's antag selection stays, as in earlier months. Its two new tests were removed and the antag spawner stays on Goob's version.
  - **Official changeling's "escape with identity" objective:** Goob has its own changeling.
  - Damage split (`Injurable`): same as earlier months; official's new uses were folded back into `Damageable`.
  - Files official rewrote again before December (botany, biomass reclaimer, antag selection and some others) kept Goob's version this month; the later months bring official's final versions. Only the parts needed to compile and work were ported now.
- **Goob kept:**
  - Space Law (your choice), the Vulpkanin plushie stays removed, wizard objectives stay commented out (Goob's wizard), the spear stays unbreakable, and toilet fishing.
  - The heretic ritual tag on conveyor belt assemblies (official deleted the tag; it was re-added in `_Goobstation/tags.yml`).
  - Goob's syndicate "blood-red" flippo (with its fuel settings), now with official's green light.
  - Biogenerator: Goob's dylovene, phalanximine, diethylamine and egg recipes alongside official's ammonia.
- **Engine and code adaptations:**
  - Engine v299 needs space-separated `StyleClasses` in UI files; the escape and main menus were updated.
  - Official's main menu picks a random background; the plasma station one was removed because Goob doesn't have the Plasma map.
  - Official now validates food flavours. Three Goob foods named flavours that never existed: the caviar tins now taste "fishy" and "salty", the lunacake "sweet".
  - **Judgement call, conveyor sprite:** official's belt animation now uses new state names that Goob's Frontier sprite doesn't have, so belts would not draw. Conveyor belts now use official's sprite. Nothing used Goob's curved-belt states.
  - **Pizza crate (your call, 2026-12-21):** official now puts a plastic knife in every pizza box, which let the crate fill the 2,000-credit knife bounty for less than it cost. You chose 4 pizzas at 1,800.
  - Official's quark visitor shuttle now starts with a filled hyronalin canister. With Goob's 15-pill canisters plus the 3 pills already on the map it overflowed, so Goob's version of that map is kept.
  - Exo's job list stays Goob's. Official added a Psychologist and moved one cadet slot to an officer, but that relies on official's edit to the map file, and Goob's Exo map is kept.
  - A Lavaland syndicate ruin and the test map still mentioned Goob's old "sharp" component; those leftover lines were removed.
  - Official renamed the disposal unit's container. Goob's factory automation (fillbots and machine linking) looked for the container by its old name, so every map with a disposal unit failed to load. It now creates the container if it is missing.
  - Official's new wanted-menu officer lookup and identity API are used by Goob's wanted menu and xenobiology bounty console.

### Month 14: official through 2026-06-30 (d15d16651f)

- **Taken from official:**
  - **System clean-up:** every entity system now gets the prototype manager and component factory from the base class, so their private copies were removed across Goob's code too. Old random-number and prototype-ID helpers official deleted were replaced the same way in Goob code (fishing, gang spray cans, Lavaland ruins, gateways, drop pods and others).
  - **Tabletop games moved to shared code.** Goob's server copies were removed. Goob's limit of 10 holograms per board was moved onto the new shared code: it shows a popup ("The board refuses to hold any more holograms.") and still alerts admins.
  - **Dead chat toggle:** official's admin button and setting now drive dead chat. Goob's RMC `setdchat` command still works and now flips the same setting, so there is one switch instead of two.
  - **Chat follow button** (click a name in chat to follow as a ghost), with its options-menu checkbox, combined with Goob's message merging.
  - **Admin panel:** AFK timers on the server tab, and the player panel shows both Goob's account age and official's account creation date. Official's custom-vote logging and its database migration are in.
  - **Construction menu history and favourites.** Goob's factory constructor screen was updated to the new menu.
  - **Butchering fixes:** official's butcherable mobs and clothing now take their slicing setup from shared parents. Goob's space kangaroo keeps its own parents (no animal base).
  - **Ambient music** moved to per-area marker components. Goob's machines (operating table, computers, vending machines) keep their Goob parts and gain the new markers.
  - **Directional arrows** on turnstiles, recyclers and the TEG now share one indicator. The old TEG arrow code was removed and the arrow art credits moved with the sprite.
  - **Warp targets use whitelists** (#40758): ninja bombing targets and the wizard's teleport scroll now only pick station beacons marked for them. The old "ghost-only warp" blacklist is gone.
    - **Cosmic cult (your call):** the DeltaV effigy objective picked targets the same way as the old ninja blacklist. It now uses whitelist-style targeting with its own tags (`CosmicEffigyTarget` and `CosmicEffigyTargetBlacklist`). The general station beacon carries the new target tag, so effigies start out targeting the same beacons as ninjas, and the two can be split by moving tags.
  - **Mob night vision** (#39403): space mobs, dragons and xenos can see a little in the dark.
    - **Judgement call:** Goob already has a component with the same name, the toggleable green goggle effect. Official's faint version was renamed "low-light vision" so both work: Goob's goggles and mobs keep theirs, and official's faint effect comes through its mob parent.
  - Also: toggleable-clothing verbs use translated text, explosion resistance now stacks with armour modifiers, test fixtures moved to official's new style.
- **Left out:**
  - **Admin-help name links and AFK ping:** Goob's admin help (bwoink) system is heavily customised, so official's clickable "quick info" names were skipped.
  - **Shared guardian (holoparasite) code:** official moved guardians to shared code. Goob's server guardian (including its magical lamp) was kept at first. (Since 2026-12-26 guardians run on official's code, see "Guardians (follow-up 10)".)
  - **Guardian deck:** official renamed the magical lamp activator; Goob's magical lamp stays. (Since 2026-12-26 the spellbook sells both.)
  - GitHub workflows stay Goob's, and Space Law and the xenoarchaeology effect list stay Goob's (official only reordered that list).
- **Goob kept:**
  - Explosion damage still works Goob's way. The new tolerance code is in, but Goob ignores armour resistances there, as it did before.
  - Goob's armour values (web vest coefficients and 0.35 explosion resistance), toilet fishing, and Goob's modsuit clothing toggles.
- **Engine and code adaptations:**
  - Engine v299.2.1 removed the map manager that a test helper still listed; the unused field was dropped.
  - The recipe manager is now an entity system; its old start-up hook was removed from the server.
  - Official's new arrow indicator is client-only, so it was added to the server's ignore list.
  - Official's changeling has its own "kill" objective group with the same ID as Goob's; official's was renamed so both stay.
  - License headers were restored on two YAML files (recycler, TEG) after the merge dropped them.
  - **AFK system:** the merge had kept Goob's copy of the AFK system, even though Goob never changed it, so official's AFK rework (admin AFK timers, instruments and UI clicks count as activity) was missing. Official's version is now in. Two other untouched files (chemistry guide data, sandbox) were brought up to date the same way.
  - **Construction menu crash:** closing the construction menu while disconnecting crashed the client, because the placement system (an entity system since engine v299) was already gone. Official's later fix was applied early.
  - **Origin map:** official took the construction setup off pre-placed toilets. Goob's Origin map still had a leftover setting on one toilet, which stopped the map loading; the stray lines were removed.
  - **Duplicate map migrations:** four debug power-machine renames were listed twice in the migration file, which stopped every map loading. The duplicate block was removed.
  - **ID card expiry test:** official's new June test sets an absolute expiry of 2 seconds, which has already passed on a long-running test server. Official fixed the test later (#44567); that one-line test fix was applied early.

### Review of earlier months (2026-12-21)

You asked for a review of all earlier merge work. Two checks were run across every month merged so far (official through June 2026):
- **Files Goob never changed:** compared with official, these should match exactly. 103 differ; nearly all trace to documented decisions (the `Injurable` damage split, the damage format, the body system, antag selection, Goob's weather, uplink, Vulpkanin and worldgen, parcel-wrapped cargo, Goob's GitHub templates).
  - **Fixed:** the plain web vest had missed official's resprite (#43486); it now matches the elite and merc vests, keeping Goob's Resomi variant.
- **Files Goob changed:** official's changes were merged three-way against each file. 518 overlap with Goob's own edits and need no action unless you want a section revisited; 68 would merge cleanly. Most of those are documented exclusions too.
  - **Fixed:** official's T-ray scanner modes (#43161, April) had not come over. They are in now, with Goob's recycle values and its Funkystation toggle action kept.
  - **Fixed (reported by the owner):** meson goggles showed cables and pipes while held but not while worn, and their on/off button did nothing. Official's scanner only looks in hands and pockets, and the goggles had no `ItemToggle`, where the on/off state now lives. Every worn slot counts again, as in Goob, which also repairs the modsuit's t-ray module. The goggles start switched off, as in Goob.
  - A handful of small official additions looked missing (admin anomaly scanner, satchel of administration, mothroach AI, jump-boot lathe recipe, armoury rifle crate, headset radio relay event, pull-throw timing). You chose to add them, but a closer check showed Goob already has every one, just placed differently in its files, so nothing was added. The only real gap was official's "ignored presets" setting (#43757), which has since come over.
- **Engine v297 → v299 notes checked:** no fixture is missing a shape (now required), the placement system change is handled, and component and event order is now fixed by the engine, which the full test suite exercises.
- Context7 was used for the engine and SS14 docs, but its copy of the engine release notes stops around v295, so the engine's own release notes in the repository were used for v297 to v299.

### Decisions from the 2026-12-21 review

- Pizza crate: 4 pizzas at 1,800 (applied).
- Butchering: the surgical saw, lollychop and bone axe keep the Slicing quality; Goob's logs need a sawing tool (kept).
- The four Goob maps with "do not map" items stay as they are and stay whitelisted in the map test.
- Mob night vision: both kept (Goob's goggle vision and official's faint low-light vision for mobs).
- Admin help name links and AFK ping: added to the follow-up list.
- Dead chat: one switch, official's setting, which Goob's command also flips.
- Cosmic cult effigies: their own beacon tags (applied).
- Small official additions: already present in Goob, so nothing was added.

### Month 15: official through 2026-07-31 (75b83a3eb4)

426 official commits. Conflicts in 421 files were resolved file by file; the solution builds with 0 errors and the YAML linter is clean.

**Came over (highlights):** the station teleporter network (#32134), the machine damage rework (machines get their own destructible bases), the Injurable/damage split, the Bible system moved to shared code, low-light vision for mobs, the crate and cargo reorganisation (#42712: emergency EVA crate, janitorial and space tabs), the Wall component replacing the Wall tag (#45008), muting as a status effect, speech sounds on actions, coin tossing, new name datasets, the recycler/industrial grinder resprite, and assorted balance and bug fixes that Goob never touched.

**Kept Goob's instead (official left out):**
- **Vehicles:** official's new vehicle system (keys, vehicle-driven mechs, new wheelchair and janicart) conflicts with Goob's mechs and vehicles. Left out; Goob's mech code was restored. (Since 2026-12-26 vehicles and mechs run on it.)
- **Uplink catalogue split:** official only split the catalogue into several files (137 duplicate listings, nothing new), so Goob's single catalogue stays.
- **Body system (Nubody):** organ relations, detachable organs, official changeling metabolism, the Hivarol toxin that only works on official's changeling, and the related tests were left out.
- **Gateway:** official turned the gateway into a station teleporter. Goob's expedition gateway (used by Lavaland) keeps the `Gateway` id; official's version is kept as `GatewayStationTeleporter`.
- **Guardian deck** listing, which needed the guardian port. (In since 2026-12-26.)
- **Smart corgi:** official removed it; restored at your request (see the decisions below).
- Goob values kept where both changed the same thing, as in earlier months: popups' timing, suicide damage type, cloning, head-rev mindshield, bag of holding and launcher sizes, spear, fire axe, bolas, rusted walls, atmos fire suit, wizard rod, xenoartifact cooldown, gyroscope and thruster durability, Marathon and Snowball player counts, the Goob map pool.

**Fixes made so July works with Goob:**
- About 70 Goob entities lost their damage container when official moved damage into the new machine bases; each was given the matching destructible base or its own `Damageable`, so nothing became indestructible. The four that remain indestructible match official.
- Goob armour that used the old hooded-coat base keeps a non-edible copy of it; official's coats moved to an edible jacket base.
- Goob's 64 walls and wall checks (wall stains, revenant shockwave, heretic rust, aristocrat, experimental teleporter) now use the Wall component.
- Goob warp points (supermatter, bingle pit, leviathan, star gazer, blob core, cosmic cult) got locale text, because official made warp names locale IDs.
- Goob prototypes using renamed crates, coin sprites, death-commando names and the moved recycler sprite were updated.
- Goob objectives that set no target filters work again (empty condition list, as before).
- Official's new screech effect took the `EffectScreech` id; the Shadowling's is now `EffectScreechShadowling`.
- 40 pairs of heating/cooling coefficients became official's single `coefficient` (the better of the two values kept).
- The Goob bark voice picker and official's voice picker had the same label key; the bark one is now "Bark voice".
- The resin from Goob's atmos resin got the smoothing key official now requires; lightning effects got the fixture shape the engine requires.
- **Syringes:** Goob's base syringe still used the old solution format, so official's prefilled syringes (bicaridine, saline, ephedrine and the rest) injected nothing. It now uses official's injector solution, and Goob's 10 prefilled syringes (pax, poisons, painkillers, heroin, microplastics) were converted to match. The cancer mouse's uranium was moved back into the mouse's food solution.
- **Labels:** official made item labels locale keys. Goob's pre-labelled items got keys in `_GraveShift/labels.ftl`.
- **Destruction thresholds:** official made a child's thresholds add to its parent's. Where that doubled Goob's wrecks or drops, the shared part now sits on the parent and the child adds only its own: gas canisters (one wreck each), the laughter and slaughter demon vials, the gunbot (diamond drop moved off the base so the nukebot keeps its own), and the indestructible syndicate windoor (now Godmode).
- The basic security helmet's alt version, Goob's M90GL carbine sprite, the resin membrane's window base and the DeltaV emergency boxes (items official removed) were fixed after the July renames.
- Two more Goob maps place "do not map" items (Serpentcrest and the nukie planet, a weh auto-injector) and were added to the map-test whitelist with the others you chose to keep. Official's Sushi map places a removed Goob plushie, which now maps to nothing.
- When a Goob temporary mind is deleted, bodies that still remember it as their last mind forget it (it crashed the server otherwise).
- The station-records search no longer builds strings in a way the client sandbox forbids.
- Official now sets an entity's heat capacity from its mass when it spawns. Spider webs and Lavaland's pale moss got that value written into their prototypes, and four Goob blob tiles were marked as not map-saveable (like the blob core), so the map-save test passes. Correction, 2026-12-26: official had also moved the bodies' own numbers to a new, 71 times larger scale, and the merge kept the old ones on our species. See "Body temperature, 2026-12-26".
- The admin satchel got official's Colossal item size, to match the larger items it can now hold.
- **Tests adapted to Goob:** the stun baton test now checks Goob's baton (stamina per hit times its light-attack multiplier, two charges per hit, delayed knockdown) and gives the test grid gravity, because official now refuses knockdowns while weightless. Official's rigged-baton test deleted the baton before injecting it and passed only because the plasma poisoned the bystander. It now injects the baton.

**Notes from the merge (no action needed unless you want a change):**
- Mobs with their own destruction thresholds now also inherit the mob base's 400-blunt gib threshold.
- Secure crates now break at 50 damage instead of 75; vials take 3 blunt when they land.
- Cryoxadone now works below 273 K (was 213 K) and warms the patient; Goob's extra cryo effects stay at 213 K.
- Winter boots: Goob's cold buff kept as `coefficient: 0.4`, which also slows heat transfer.
- Admin satchel took official's larger size.
- The profile voice picker from official has no effect in game yet; Goob's emote sounds still come by sex.
- Ash trees also drop a log, and ashwood ore boxes break at 100 into planks; official has similar doubled drops of its own.

### Decisions from the July review and the pre-August audit (2026-12-21)

Every judgement call in this file was re-read before August. No two answers contradict each other; three later answers replace earlier ones (pizza crate, head-rev mindshield, map pool) and are marked below.

**July:**
- Vehicles: Goob's kept; official's port added to the follow-up list. (Ported 2026-12-26, mechs included.)
- Armour crate: 1,750 (official).
- Map pool: Goob's pool plus official's Sushi and Tram2 (replaces "Goob's pool unchanged").
- Nitrogen internals crate: left out, as in official.
- Secure crates: back to Goob's 75 damage (the crate bases were split so the 50 threshold no longer applies to them).
- Popup timing: Goob's.
- Head revolutionary given a mindshield: official (the implant is destroyed and the head rev keeps converting). Replaces the earlier "Goob's kept".
- Cryoxadone: left as merged (healing from 273 K, Goob's extra effects below 213 K).
- Smart corgi: restored with its inventory, polymorph and CorgiJuice.
- Security helmet: Goob's hide/show-hair fold instead of official's visor.
- Voice picker: stays visible; wiring it up is on the follow-up list.
- Xenoartifact activate cooldown: Goob's 30 s.

**Audit (calls that had never been asked):**
- Corporeal revenant: official (collides like a small mob and is stopped by ghost barriers).
- Smart fridge and gyroscope: 300 damage. Both now carry their own threshold instead of the shared 175 one. Note: the gyroscope's old Goob entry listed 300 but really broke at 100, so 300 is sturdier than before.
- Thrown vials: left as is (survive one throw).
- Cheek pouch: blades are refused again (anything with the Slicing tool quality).
- Antag selection: port later, keeping Goob's fairness weighting (follow-up 14, done 2026-12-26).
- Parcel-wrapped single cargo orders (#40834): left out for good.
- Weather: port later (follow-up 15).
- Changeling: Goob's only.
- Disposal units: Goob's speed flush restored (an engaged, pressurised unit flushes the moment power returns).
- Cargo funds tab: the account balance is shown there again.
- Emagged autolathe shotgun magazines (answered "official" in the first review, but never applied): applied now. The uranium and tranquilizer magazines join when their recipes arrive in a later month.

**Still yours to check in game:** hardsuit helmet sprites on non-human species, ID card sprites, the one-way disposal blocker pipe.


### Month 16: official through 2026-08-31 (8bf0961e5a)

374 official commits. Conflicts were resolved file by file; the solution builds with 0 errors and the YAML linter is clean. The integration test run is still being finished.

Tests: all 4,269 integration tests pass. The count is lower than July's 7,347 because official folded about 3,000 per-entity construction checks into a single test (#45179), not because tests were dropped.

**Came over (highlights):** the first batch of the "Respritening" (#44857: new tile art, tile items split into their own files, the airlock overhaul and the map updates that go with it), the full structures rebalance (#44755: furniture, containers and machines get shared health bases and material-based damage modifiers), the botany refactor (#44576: plants are now entities instead of seed prototypes), the hunger and thirst refactor into one "satiation" system (#34166), the animal production refactor (#45019: eggs, milk and wool), predicted forensics (#40693), the item slot refactor (#45284), the vending machine refactor (#44896), the first part of the device network refactor (#44346), clumsiness as a status effect (#45262), the stun baton split into generic parts (#44870), predicted light replacers with a radial menu (#40636), the damage overlay moved to a system (#45165), blink and the katana dash unified into one teleport action (#45041), pressure immunity as a status effect (#43667), the jumpsuit and jumpskirt reorganisation (#44834), the hardsuit helmet, hardhat and fire helmet light rework (#45101), xenoarchaeology triggers as entities (#45608) plus the artifact lamp and new triggers, a large set of xenoborg additions (the xenoborg crystal material, new modules, rocket and guided missile, nanite gun, oil gun, bio knife, EMP resistance), defibrillators usable on anything (#45062), postboards, scrolling text screens, the communications console rework, drinking from sinks, the structure aligner, directional window corners, a neck slot for monkeys and kobolds, Strawberry Ice, shorter power outages that only hit the main grid, passive regeneration pausing for 5 seconds after damage, the job weight rework (#45056), admin remarks notifications, new options (max FPS, audio device, mute when unfocused), engine updates up to 289.0.0, and assorted balance and bug fixes that Goob never touched.

**Kept Goob's instead (official left out):**
- **Changeling:** official's changeling additions this month (regenerative stasis, the new objectives, the changeling chemicals driven by satiation) were left out, as decided in the audit ("Goob's only"). The official changeling line was not added to the All At Once preset either; Goob's own Changeling rule is already there.
- **Vehicle office chairs:** official's rideable office chairs need official's vehicle system. Goob's rolling office chairs (on Goob's vehicle system) stay. Official's new container-vehicle entry code and its mech changes (#45354) were left out for the same reason. (Since 2026-12-26 the chairs and mechs run on official's system.)
- **Hivarol and Tacitic acid:** left out (Hivarol only works on official's changeling, as noted in July).
- **Body system (Nubody) pieces:** the humanoid profile component, the ruminant animal base, starting hands on the monkey, the organ-relayed vomiting and the species check in the store all stay on Goob's body code.
- **Antag selection rewrite:** official's new `antagSpecifier` blocks (wizard, xenoborgs) were dropped then; they came with the port of 2026-12-26 (follow-up 14).
- **Weather:** Goob's weather drawing and weather prototypes stay (the port is on the follow-up list).
- **Camera monitor:** Goob's map-based camera monitor window stays; official only changed the subnet selector, which Goob's window does not have.
- **Coloured jumpsuits:** Goob's own per-colour sprites stay; all other Goob uniform changes (51 jumpsuits, 34 jumpskirts) were carried into official's new files.
- **Plant chemistry:** Goob's values for aloe, lily, poppy (heroin), the tomato and berry mutations and the cherry sprite.
- **Mouse hunger:** Goob's slow decay (0.04) and starting value of 15, as `GoobMouseHunger`. The duck bot and the mouse egg sack keep Goob's timings and costs and do not lay automatically for players.
- **Forensics:** Goob's DNA freshness ("N minutes ago" on the scanner printout) and the scent system, moved onto official's predicted forensics.
- **Clown marker:** clumsiness itself is now official's status effect, but Goob's `Clumsy` component stays as the "this is a clown" marker for the clown car and the lawbringer. Traitor clowns still lose their clumsiness, and the scurret keeps its own clumsy sound.
- **Light replacer:** Goob's glass recycling (old bulbs count towards a new light tube) on official's predicted version.
- **Stun weapons:** EMP still switches them off.
- **Pressure immunity:** Goob content still uses the old component, so it was kept and wired into official's new status effect check.
- Goob values kept where both changed the same thing, as in earlier months: slime, skeleton, gingerbread and zombie damage modifiers, the armour-pierce flags on species, the DeltaV Vulpkanin modifier set, thrown floor tiles (damage and embedding), the chat popup style and outline, the faxed paper keeping its own paper type, the M90GL carbine, the paramedic void helmet sprite, the wooden chair tag, and Goob-only values official did not touch (revenant essence and overload, fire stack cap, throw speed).

**Fixes made so August works with Goob:**
- **Damage containers:** official's new structure, tile, window, wall and plant files use an `Injurable` component that this fork does not have. Each was folded back into Goob's `Damageable`, including the shared structure health base everything else now relies on.
- **Hunger and thirst:** every Goob and fork species, animal, implant and antagonist that used the old Hunger and Thirst components was moved to the new satiation system, with Goob's special cases in a new file (`_Goobstation/Body/Satiation/satiation.yml`). Goob species got the starving and parched slowdown back, which official now only gives through its own body base. Removing hunger from someone (devil, changeling, ghoul, implants) no longer leaves the slowdown behind. The ten reagent files still using the old "satiate hunger/thirst" effects were converted.
- **Satiation NPC preconditions:** the hungry and thirsty checks used by animal AI were fixed to match the new system.
- **Goob reagents moved to Goob metabolism groups:** Romerodone, Pax, Strawberry Ice, Hydroxysomnolene and Xenoborg oil.
- **Botany:** Goob's and the forks' seed prototypes (strange berries, bluespace tomato, spaceshroom, mango) became plant entities in the new format, and Goob's plant bot, harvest achievement, almanac blade and spaceshroom growth were connected to the new shared botany code.
- **Egg laying:** the duck bot and the mouse egg sack use official's new production components. Producers that spawn their own kind (mice making mice) no longer break the update loop.
- **Item slots:** Goob's and Lavaland's additions (insert and eject delays, light-blocking slots, slot priority, emptying on butchering or reclaiming) were moved onto official's rewritten system, and about 20 Goob callers were updated to the new calls.
- **Device network:** entity faxing, suit sensors (with Goob's command tracker flag), the borg transponder, signal sending and the network jammer were moved to official's typed messages. Goob's shutdown fix (one deleted device list no longer stops the rest disconnecting) was kept.
- **Vending machines:** Goob, Frontier and Lavaland vending machines had their screen states and hit-to-dispense settings moved to official's new components, and the DeltaV shop vendor got its own visual states. The Salvage vendor client was fixed.
- **Stun weapons:** the stun baton, stun prod, stasis baton and Blueshield mace use official's generic parts with Goob's values, so a hit takes charge only once.
- **Damage overlay:** official's version reads components this fork lacks; it now uses Goob's consciousness and pain values.
- **Teleport:** Goob's "teleport blocked" check now sits in official's shared teleport action, so it covers blink and the katana dash. Goob's chrono blink and the admin blink use the new action.
- **Xenoarchaeology:** Goob's four gas triggers (BZ, Nitrium, Healium, Pluoxium) were converted to official's new entity format.
- **Uniform paths:** Goob prototypes and the janitor-maid smite pointing at the old jumpsuit sprite paths were updated. Six species jumpsuit sprites were moved to the renamed Jumpsuits and Jumpskirts folders.
- **Sprite metadata repairs:** malign walls and windows, the xenoborg crystal, the chasm, the access breaker, projectiles, borg chassis and screens.
- **Helmets:** official's helmet-light rework expects a new sprite layout. Goob helmets that still use the old layout were given a legacy-look base (new file `Resources/Prototypes/_Goobstation/Entities/Clothing/Head/base_clothinghead.yml`), so their lights look as they did before.
- **Rock veins:** Goob's and Lavaland's rock veins (bluespace crystal and gibtonite) were rewritten for official's new self-smoothing rock walls; the vein now only adds its overlay.
- **Chairs and furniture:** official moved furniture health onto new shared bases. Goob's rolling office chairs take the new base and lost their own extra thresholds so nothing is doubled.
- **Names:** official moved the brackets of generated names into the text files; Goob's drone name format got its brackets back.
- **Ghost examine:** "Died N minutes ago" on ghosts, dropped by accident in the April merge, is back through official's shared code.
- **Melee screen shake:** after official split the hit check, Goob's shake would have fired on zero-damage hits; it was moved back inside the damage check.
- **Map migrations:** `LightReplacerEmpty` now maps to the light replacer and `OrganSkeletonPersonHead` to the skeleton head.
- **Ghost bar map:** a legacy biome decal loader was added for it.
- **Goob Changeling rule:** given a Dynamic-mode cost of 100.
- **Licence headers:** nine headers lost in the merge were restored.
- **Tests adapted to Goob:** the stun baton test reads the charge use from the new components (a light attack costs two charges).

**Your August decisions (2026-12-21):**
- Clockwork/brass set, bananium door, floor and statue, and the metal door: follow official (removed; maps convert them).
- Fland and Oasis maps: removed.
- Neurotoxin drink: left removed.
- Defibrillator: official's shared version plus Goob's parts (Shitmed damage spread, the consciousness fix, no delay multiplier). It now shocks living targets.
- Altars: official health (80), with drops scaled down to match Goob's cheaper altar recipes.
- Structure durability: official values (canisters 140, mail cart 100, chairs 40, station anchor 400).
- Blink: official (no speech or clothing checks).
- Heretic Void ice walls: now snow rock.
- Hunger and thirst: official's slower rates, with Goob species rescaled in proportion.
- Janitor service light: removed (maps drop it).
- Bluespace tomato: now gives bluespace tomato seeds.
- ChemVend: Goob's fast ejection kept.

**Judgement calls to review (not yet asked):**
- Altar drop amounts: wooden altars drop 0 to 1 plank and 0 to 1 cloth (official 1 to 5 and 1 to 3), steel altars 1 to 3 steel and 0 to 1 cloth, the bananium altar 0 to 1 bananium (official 1 to 3), so breaking an altar never returns more than Goob's recipe cost.
- Cargo prices raised because official made the secure crate itself worth 300 instead of 75 (#45417), so six Goob orders sold for more than they cost: singularity containment and emitter crates 550 each (Goob had 350 and 500), seed restock 3,850 (official 3,750), robotics restock 1,870 (was 1,700), medical and science biosuit crates 870 (were 800). Each is the smallest price that stops the free-money loop.
- Xenoborg deflector field projector: it is cell-powered like official's, because Goob's holofan uses DeltaV's charge system and has no cell.
- Goob Changeling in Dynamic mode at cost 100.
- Legacy helmet look: Goob helmets keep the old light style instead of being redrawn for official's new layout.
- Access breaker art.
- Deathsquad helmet.
- Job weights.
- Bio knife adapted to Goob metabolisers.
- Defibrillator `CanDefibCrit` dropped.
- Wraith component rename.
- Lavaland kinetic projectiles.
- Xenoborg heavy recipe taken from official: Goob had swapped it to 1,000 steel and 2,000 plasteel, but every xenoborg recipe now costs the new xenoborg crystal (100 for the heavy), so Goob's swap no longer fitted.
- Kept as Goob: the fax printing the sent paper's own type, thrown tile damage (2 blunt, steel 5, can embed), zombie damage modifiers (2 times blunt, piercing, slash and heat), and stun weapon light attacks costing extra charge (baton and Blueshield mace 2 times, prod 1.5 times).
- ItemSlots behaviour: two Goob oddities were not carried over. Inserting by hand now counts as handled when it succeeds, and ejecting from a slot with a delay starts an eject timer (Goob's code started an insert timer there, which looked like a typo).


### Month 17: official through 2026-09-30 (989c2caf16)

307 official commits. Conflicts were resolved file by file; the solution builds with 0 errors.

**What came over (highlights):**
- **Engine and structure:** the round manager (GameTicker) and the game rules moved to shared code (#45834), rule grids (#46116) and station-wide sounds (#46120) too; admin smites became prototypes (#45550); all status icons are one kind, plus a "new player" label over first-time players (#44709); action requirements (#46029); codewords tied to the antag role instead of the mind (#46167); announcement signatures split from the text (#46111); predicted spawn-on-use items (#45955) and movement sprites (#45930); the cargo order and telepad clean-ups; byte-order marks removed from every file. Official's engine went to 291; this tree's engine was already newer.
- **Gameplay:** the crew-sided stuns rebalance (#45823, #45886, #46041, #46207); accuracy and recoil values for pistols, SMGs and rifles (#42891); weapon structural damage (#45998); shield adjustments (#45510); bola changes (#45869); truncheon and telescopic shield moved to tier 2 research (#45348); the nuclear option buff (#46209) and the stronger China Lake (#45748); Service split from Civilian (#45511) and a Task Force department for ERT, CBURN and Death Squad (#45699); minimum job slots on the maps (#46075); giant spider variants with new venoms (#46156); the dragon's shark (#45759); a night vision status effect and the Nyctalon drug (#45775); zombies keep their hands but are too clumsy to hold anything (#45721); disposal units that tag their contents (#45613); cargo telepads linked to several consoles (#44936); salt and pepper (#45098); watering plants directly (#45931); injectable monkey cubes (#45500); wheelchairs in the medical techfab (#44989); a Mosin crate (#45763); a teargas recipe (#45850); electrified critical machines (#45400); a bolt signal on doors (#44940); shuttle docks toggled by device link (#45734); standardised EVA storage access; cryopod, Opporozidone and Aloxadone tweaks (#45452, #45948); the energy bow nerf (#44138); a heart attack smite (#45837); and assorted balance and bug fixes that Goob never touched.
- **UI:** clickable names in chat (#45375), a ghost typing indicator (#46053), black text outlines (#45717), one standard separator and the style migrations (#45820, #45888, #45889, #45891), the attribution window upgrade (#45523), a Report Bugs button (#45807), guide links on jobs (#45686), automatic chat highlights for more jobs (#45527), weather sounds following the ambience slider (#45880).
- **Art:** the Respritening's new closets, lockers, wall lockers and wardrobes (#46189), the suit storage and `cardboard_special` sprite splits, floor tile contrast, two new posters, and official's prune of unused sprites (#46237).
- **Maps:** official's Snowball, Sushi and Tram2 updates and the tram evac shuttle. The Exo and CentComm map files are unchanged from August (Goob's), so official's Exo science rework did not land; the other official station maps are not in this tree.

**Structural changes:**
- **GameTicker:** official split it into a shared `GameTicker` with `ServerGameTicker` and `ClientGameTicker` on top. Goob's edits (round history, last words and damage at round end, the in-game info text, the join queue numbers in the server status, the 20-second preload) were carried onto the new files, and Goob's own partial files were re-homed as `ServerGameTicker.Goob.cs`, `ServerGameTicker.DisabledPresets.cs`, `ServerGameTicker.PresetCooldowns.cs` and `ClientGameTicker.Goob.cs`. The old server and client copies were deleted, and about 35 Goob server files now ask for `ServerGameTicker`.
- **Game rules:** `GameRuleSystem` is shared. Goob's station helpers live in a new `GameRuleSystem.Goob.cs`, 15 Goob rule systems were updated to the new signatures, and the nukeops, revolution, traitor and zombie rules are now a shared part plus a `Server...RuleSystem` part. Goob's traitor uplink choice (PDA, pen or implant) sits in `ServerTraitorRuleSystem.Goob.cs`; official's uplink codes stay out.
- **Antag selection:** now an abstract shared `AntagSelectionSystem` (helpers and events, with Goob's event shapes) plus `Content.Server/Antag/ServerAntagSelectionSystem.cs`, which holds Goob's selection logic unchanged (playtime-since-last-roll weighting, preference and fallback pools, late-join odds). Official's selection rewrite was left out then and came on 2026-12-26 (follow-up 14). The client has an empty stand-in.
- **Codewords:** the codeword prototypes and system are shared (official's layout). Goob's way of picking words (a random word list first, then a word) was ported into it; the old server, client and role-codeword systems were deleted.
- **Other moves handled the same way:** station and station-spawning systems, use delays, the shuttle component, status icon prototypes (Goob's contraband, curse, disease and infection icons became plain status icons), 24 Goob windows moved to the new separator, and Goob's extra smites converted to prototypes (ice cube; super bonk stays host-only through a new `requiredFlags` field; four extra omni-accents). The MisandryBox smites stay on their own code.

**Left out and why:**
- **Official Changeling:** Goob's is kept ("Goob's only", audit decision). Left out this month: midround and "foreign invader" changelings (`SpaceChangelingSpawn`), the `ChangelingMeteor` polymorph, the fleshtomb store generator code, the headslug relay, official's `Armblade` and its `Changeling` game rule (same id as Goob's). `ArmbladeDull` was kept because official's forced-armblade smite uses it; it is built on Goob's arm blade.
- **Hivarol:** the recipe change was dropped (no Hivarol here).
- **Antag selection rewrite, uplink codes, Nubody body pieces, vehicles, weather, parcel wrap:** left out as in earlier months. Two independent fixes inside those areas were kept: weather volume follows the ambience slider, and static objects cannot be parcel-wrapped.
- **Official's `MobSharkDragon`:** Goob already defines it (ghost role raffle, Dragonmind), so official's copy is commented out.
- **Malign walls and windows:** deleted as in official (nothing used them; maps migrate).
- **Xenoborgs in Dynamic mode:** official's new entry is commented out because Goob's Xenoborgs rule has no Dynamic cost (see HELD 15).
- **Cargo container products:** not taken; cargo orders keep Goob's format (fixed price, per-product cooldown), which pirate ransom needs. **Exo Psychologist slot:** not added (see HELD 31).
- **Old spider ids:** official renamed the giant spiders. Goob prototypes were renamed to match, map migrations were added, and Goob's spider edits (vent crawling, language, night vision, regeneration) were re-applied to the new spider files.

**Decisions already answered by the owner this month:**
- **Stun tools:** official's rebalance. Disabler bolts slow the target and deal 8 stamina; the SMG disabler's stunning bolt deals 9 (the SMG itself fires official's slowing bolt, 4 stamina plus a slow, and the 9 is used by the spread shot); beanbags 27; the stun baton and stun prod 23 stamina per hit, with official's on-hit and on-throw components. Goob's baton extras (15 plus 40 over time, four times on a light attack, extra charge per light attack, delayed knockdown, the 2.5-second swing lock) were removed.
- **Ghost chat:** official's clickable names. The old follow button is gone (its options checkbox no longer does anything).
- **Dragon rifts:** Goob's 24-second spawns (official 30) with official's spawn table (shark weight 0.15 against carp 1, about 13%; Goob's was a flat 15%).

**Fixes made to get it building and linting:**
- **Airlocks:** the airlock fixture shape was brought forward from official's later fix (#47008), because this tree's newer engine requires the full fixture.
- Duplicate `guides` key in `salvage_specialist.yml` removed (Goob's list kept).
- Duplicate locale id `flavor-base-earthy` removed from the Frontier file; official now defines it.
- **Ghost cosmetics:** `GhostCosmeticsSystem` now listens to the general "player attached" event, because official's new-player label system took the subscription it used and two cannot share it.
- The client's ignore entries for `codewordFaction` and `codewordGenerator` were removed, since those prototypes are shared now.
- Official's `Resources/Audio/Effects/Changeling` sounds (with `attributions.yml`) were restored: the Paracusia sound collection uses them.
- `HardlightToxin` (the energy crossbow's poison): metabolism group `Bloodstream` changed to Goob's `Poison`. Nyctalon went under Goob's `Narcotic` the same way.
- `PinkSlimeExtract` given `mutationTable: RandomPlantMutations`, which official's botany follow-up made required.
- 47 SPDX licence headers that the merge had silently dropped were restored.
- **Mob bases:** official's new radiation and gib bases were emptied where Goob's mob base already carries the same thresholds, so nothing triggers twice.
- **Night vision status effect:** pointed at this fork's low-light vision component.
- Goob plushies (23) were re-parented to official's sized plushie bases so they keep their secret stash; the wizard gear uses brown sandals (official removed the wizard shoes); Goob alerts follow the moved exclamation sprite.
- `publish.yml` was put back to Goob's version (the merge had re-enabled official's changelog push steps).
- **Tests:** `StunBatonTest` was replaced with official's September version, because the stun rebalance legitimately changed the behaviour (5 hits to stun, 1 charge per hit); it keeps this fork's damage reading and test gravity. `RetractableItemActionTest` had its id constant pointed at this tree's `ActionRetractableItemArmBlade` (the pre-rename id; test logic unchanged). The test pool got official's `TestStation` constant back.
- **Found by the test run:** the poll booth's alert icon pointed at a sprite official moved (now `Effects/exclamation.rsi`); Goob's vent-critter event spawned its creatures when the rule ended, which now also happens when a round is cleaned up, so it no longer spawns into a map that is being deleted; the test suite's 20-minute safety limit can be raised with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES` (default unchanged), because official's new per-event scheduler test (one station load per event, about 180 events here) makes a full run take longer than 20 minutes on a 4-core machine.

**HELD for the owner (not yet decided):** each is a place where Goob and official disagree and one was picked so the merge could finish.
1. **Job slot minimums (#46075).** The two numbers on a map job now mean "minimum filled first at round start, maximum". In the tree: Goob's maximums, official's minimums, 0 for Goob-only jobs, and NT Representative, Blueshield and Station AI at [1, 1], which makes them required round-start roles. Side effect: every slot is open at round start (Goob's old "2 now, 3 later" entries no longer hold one back). Keep, use official's smaller maximums, or make those three [0, 1]?
2. **Stamina regeneration.** Goob: 5 per second, starting 5 seconds after the last hit. Official: 3 per second after 3 seconds. In the tree: Goob's. Official's new stun numbers were tuned for official's regeneration, so between hits a target here recovers faster once the pause is over, and stuns are weaker than on official. Keep Goob's or take official's?
3. **Makeshift bola.** Goob: 2 seconds for a helper to remove, 3.5 to break out, slows to 70%. Official: 1.5, 2 and 65%. In the tree: Goob's. (The security bola is the same on both sides.)
4. **Goob-only stun variants kept their own numbers:** stasis baton 75 stamina per hit; energy-gun disabler bolt 33; syndicate disabler bolt 27; Blueshield baton 15 plus 45 over time, five times on a light attack, with delayed knockdown. Both bolts now also carry official's slow, because they are built on the disabler bolt. The advanced disabler and the mech disablers fire the standard bolt, so they took official's 8 plus slow automatically, with their own costs per shot. Rescale these to official's level, or leave them?
5. **`Civilian` or `Service`.** Official's Civilian is now only Passenger and Visitor. Goob's janitorial and catering drop-pod events were moved to Service. Still on Civilian: the game director's department for infestation, mess, hunger and thirst, and two Goob airlock entries. Move those to Service too?
6. **Welding mask view.** Goob's own darkening overlay is kept; official's new image overlay (#39434) was not added, since both together would darken the screen twice. Keep Goob's or switch?
7. **Cryo chemicals.** Cryoxadone is as decided in July, except that it now heats less (60,000, official). Aloxadone: Goob's stronger heal now works anywhere below freezing instead of below 213 K, and it warms the patient (official's change). Opporozidone: works below freezing instead of below 150 K, and warms. Keep, or restore the 213 K and 150 K limits?
8. **Gun spread kept as Goob's:** Estoc (30 to 45 degrees; official 21 to 32), Lecter (Goob's fire rate 5 with official's new recoil values added), C-20R (Goob's one-handed version on the base SMG spread; official's new wielded values not applied), WT550 (Goob's nerf: fire rate 5, slower recovery).
9. **Shark health.** Goob 150 (Lavaland) against official 100; the salvage shark also stays 150 (official 82). In the tree: Goob's.
10. **Behonker.** Gibs at 400 blunt through Goob's mob base (official's new 600 not taken); Goob's refine results kept.
11. **Plastitanium walls.** Radiation blocking 10 (Goob) against 5 (official). In the tree: Goob's.
12. **Zombie outbreak earliest start.** Goob 60 minutes; official lowered its own from 90 to 45. In the tree: 60.
13. **Zombie round end.** Official moved this code to a new server file. Goob's edits have been ported onto it: the early outbreak announcement with its sound, the violet alert sound when the shuttle is called, and counting people off the station (on the shuttle) in the "everyone is a zombie" check. One difference remains: Goob called the shuttle directly, official now uses a configurable round-end behaviour (shuttle call with a set time by default). Official's is in the tree. Keep official's configurable behaviour, or go back to Goob's plain shuttle call?
14. **Wizard in Dynamic mode.** Official enabled Wizard and the midround wizard; Goob keeps both disabled. In the tree: disabled.
15. **Dynamic mode contents.** Xenoborgs are commented out (Goob's rule needs a cost; official uses 100). Official also moved midround events into the Dynamic rule itself, so Goob-only events (blob, abductors, goblins and others) are not in Dynamic's list; Goob's own director presets are untouched. Add them, or leave Dynamic as official's?
16. **Nukeops round end.** Goob: all operatives alive counts as a minor win straight away, all dead only makes an announcement, war bonus by Goob's formula, no bonus for reinforcements, no roster or disk-location lines. Official: its round-end behaviour setting, a flat war bonus, disk location text. In the tree: Goob's.
17. **Revolution round end.** Goob: announcements and "enemies of the revolution", no automatic shuttle call when command loses, evac blocked at 35%. Official: calls the shuttle and ends the rule. In the tree: Goob's.
18. **Secret mode picking (CanPick).** Goob skips a preset only when a rule in it is short of players and set to cancel, and honours the disabled-presets setting. Official: a plain minimum player count. In the tree: Goob's.
19. **Bureaucratic error event.** Goob changes 40% of jobs by one slot either way, never below 1. Official changes 20 to 30% by up to minus 3 or plus 5, or closes all but one. In the tree: Goob's.
20. **Vent critters and spider events.** Goob/DeltaV: one announced vent with a count scaled to players, and its own weights and timings. Official: spawns at every vent. In the tree: Goob's, using official's new spider ids.
21. **Event scheduler timings.** Kept Goob's: first event within a fixed 120 seconds of the minimum (official has a setting), the event speed-up, the repeat-delay multiplier, and "time zero ignores earliest start". Taken from official: an event is no longer blocked just because the same one is still running.
22. **Forced rules skip the new ignored-presets setting.** The game director, SecretPlus and the admin "make antag" verb add rules with force, so official's new `game.ignoredpresets` setting does not filter them. Keep (they always spawn what they picked), or respect the setting?
23. **Ended game rules.** Official now strips the game-rule component from a rule when it ends (the "ended" marker is gone). Taken. Goob code that looks rules up after they end (round-end text, ransom and pirate loops, blob) no longer sees them; not yet checked in play.
24. **AdvancedRiotControl research.** Official moved it to tier 2; taken, with Goob's Terminus unlock. Goob's tier 1 ExplosiveTechnology still requires it, so a tier 1 node sits behind a tier 2 one (it still unlocks; only the labels look odd). Move it back to tier 1, or move the explosives node?
25. **Zombie hands.** Official's "zombies keep hands but are clumsy, uncuffed, hands emptied" was taken (Goob had not touched it). Say if Goob's handless zombies are wanted back.
26. **Emagged recycler.** Official's fix taken: it no longer also deletes the item after damaging or gibbing it. Goob's chemical spill on gib stays.
27. **China Lake bundle.** Official's 3 blast and 5 frag rounds plus Goob's 2 slug rounds; the description now says 10. Blast rounds keep Goob's explosion type with official's new strength.
28. **Service worker playtime.** Goob's 7.5 hours kept (official 0.5), now counted in Service instead of Civilian.
29. **Departments.** HECU operative moved from Command and Central Command to the new Task Force department; Party Maker from Civilian to Service; ERT, CBURN and Death Squad are no longer in Command (official). Anything keyed on Command membership stops applying to them.
30. **Smites.** Super bonk host-only (Goob; official lets any Fun admin use it). The omni-accent keeps Goob's four extras but lost its 1-in-8 backwards roll. The maid smite uses official's clumsy status effect. The vomit-organs smite uses official's list (heart, lungs, stomach, liver, kidneys) instead of everything but the brain. Official's vulpkanin and stinky smites were added.
31. **Exo Psychologist slot.** Not added: the Exo map here is still Goob's August file and has no psychologist spawn point.
32. **Scram implant range.** Goob 10 to 1,000 tiles; official changed its own to 15 to 50. In the tree: Goob's.
33. **Poison and brute pens.** Goob's Monover and Bicaridine mix kept over official's Stellibinin and Polypyrylium.
34. **Shields.** Disarm penalty stays Goob's 1 (official 0.6). The energy shield now uses the shared shield base, so it gains Goob's shield bash and always-on disarm penalty. Official's other shield numbers were taken.
35. **Spiders.** Clown spider venom stays Goob's CrapoToxin (official: Laughter); spider regeneration stays Goob's (cap 89). Official's lower bite damage was taken. The nukie spider's Lexorin venom now sits on its venom solution.
36. **Random station tile.** Goob picks only on the station's main grid; official spreads across all station grids. Goob's kept, and it now also applies to official events.
37. **Wheelchair recipe.** Goob's (500 plastic, 500 steel) kept; official's techfab copy (500 steel, 300 plastic) dropped as a duplicate.
38. **ERT gear.** Goob's prefilled belts kept; official's truncheon-to-backpack move applied only where Goob still had a belt list.
39. **Round preload.** Goob's 20 seconds (Lavaland) against official 15. In the tree: 20.
40. **Speak-on-action.** With official's new speak chance, a failed roll also skips Goob's spell-invocation heal (the default chance is 1, so nothing changes unless a prototype lowers it).
41. **Names and text:** "Deathsquad Operative" kept, "CBURN Officer" taken; Space Law stays Goob's entry under official's new guidebook place; two windows show a visible divider where an invisible spacer was.

**Still yours to check in game:** the smite menu (prototype smites and Goob's code smites should share one category), clickable names in Goob's language chat lines, and the custom lawboard divider.

- **More fixes from the test run:** six NTR job-unlock events have weight 0 (only ever started by name), so the new scheduler test now checks they are never picked; ten Goob shuttle events (ERT, CBURN, Deathsquad, HECU, prospector, alien tourist) moved from the retired "preloaded grid" method to loading their shuttle file directly, as official did for its own (a shuttle can now be called more than once per round); `TokenAncientRogueKingSpawn` was parented to a ghost-role spawner instead of a game rule (an old Goob slip) and is now a proper rule; the vent-critter event no longer ends itself while it is being added; the five fireball spell lines official added were missing.
- Tests: full run 4,341 of 4,461 passed before the test process ran out of memory near the end (the new scheduler test loads about 180 stations). Of the real failures, 22 were fixed and re-run green. Two are carried into the next merge: `TestAllConcurrent` (official's vent-horde rule ends itself while being added on the test map) and `ReviveBuckledTest` (a patient buckled to a bed is not dead after lethal damage). The linter is clean.

### Owner decisions, 2026-12-21 (answers to the September HELD list and the final merge)

Applied to the tree on 2026-12-21 after the final merge built (details and follow-up questions under "Decisions applied" below):
1. **Job slots:** use official's maximum job counts wherever official defines them (September HELD 1).
2. **Stamina regeneration:** take official's (3 per second after 3 seconds) (HELD 2).
3. **Goob-only stun weapons** (stasis baton, energy-gun disabler bolt, syndicate disabler bolt, Blueshield baton): rescale to match official's rebalance, about two thirds of current stamina damage (HELD 4).
4. **Welding mask overlay:** undecided; the owner wants to see both before choosing (HELD 6).
5. **Cryo chemicals:** restore the cold limits: Aloxadone below 213 K, Opporozidone below 150 K (HELD 7).
6. **Zombies:** keep as merged (clumsy hands, outbreak no earlier than 60 minutes); zombie shuttle call keeps official's configurable round-end behaviour (HELD 12, 13, 25).
7. **Dynamic mode:** add Goob's midround events to Dynamic and enable the Wizard there (HELD 14, 15).
8. **Nukeops and revolution round end:** take official's configurable round-end behaviour (HELD 16, 17).
9. **Bureaucratic error:** take official's. **Vent critters:** keep Goob's single announced vent (HELD 19, 20).
10. **Departments and research:** move the remaining Civilian uses to Service; move Goob's ExplosiveTechnology node to tier 2 alongside AdvancedRiotControl (HELD 5, 24).
11. **Scram implant:** keep Goob's 10 to 1,000 tiles (HELD 32).
12. **Hike map:** add to the rotation (same compatibility pass as Sushi and Tram2).
13. **Service borg modules:** keep the mix (Prying, Service, Clowning, Botany, Cooking, Lollypop).
14. **Santa anomaly and trap:** festive season only (official).
15. **Cargo request list and teleport actions:** keep official's (approved orders visible; no line-of-sight requirement).
16. **Puddles:** switch to official's smooth-joining puddles.
17. **Paramedic suit:** add official's siren with its power cell.
18. **Wizard robes:** all wizard robes count as real wizard clothing (official).
19. **Forced game rules** keep bypassing the ignored-presets setting; audit and fix Goob code that reads finished rules (HELD 22, 23).

Not asked, kept as Goob's deliberate values per the standing pattern: HELD 3, 8, 9, 10, 11, 18, 21, 28, 33 to 39, and the vending stock, mob health, gun and gadget values listed in the final-merge notes.
- Welding mask view (asked with a rendered comparison): official's `ImageOverlay` (large dimmed window) on the welding mask and scrap helmet; Goob's `WeldingMaskOverlay` with the large clear window (`weldingOverlayWeak.png`) kept on the welding gas mask. To apply once the merge builds.

## Final merge: official master to 2026-12-21 (commit 8c5631dd3f3)

Merged in one step from the September base (989c2caf16) at the owner's direction ("jump to the most up to date version"): 776 official commits. Work-in-progress commit 777871ee307 builds in Release and passes the YAML linter; integration tests are run after the owner decisions above are applied.

### How it was done
- 421 files had conflicts. They were resolved by 31 parallel helpers working to one brief and each batch was reviewed by a second helper. Goob's systems were kept (damage model, Shitmed body and metabolism groups, vehicles, mechs, antag selection, uplink, weather, world generation, Goob's Changeling); official's features were layered on top.
- 117 files that official moved or deleted between October and December still carried Goob edits. Six helpers ported those edits to official's new locations (device network and linking, power and fire, medical and kitchen, mobs, UI, prototypes) and removed the stale copies. Their per-file notes are summarised under "Kept Goob values" below.

### What came over (main groups)
- Engine 299.2.1 content updates: placement manager rework, `CreateVariants` prototype variants (used for the three pipe layers), station events and game ticker pieces moved to shared code.
- Atmos and power: pipe layers on all atmos devices, ContainerAir for cryopods, disposal holders and entity storage, predicted APC interaction, network-powered ammo for emitters. (TEG rework not taken: Goob's TEG is kept, as decided earlier.)
- Mechs: Goob's mech system is kept. Official's mech changes in this range (equipment radial menu, standard damage and breakage, power use while moving) were taken only where they touch code Goob still shares with official; the radial menu itself did not come over. To be revisited with the vehicle and mech port (follow-up). (Done 2026-12-26: mechs run on official's system with Goob's numbers, and the radial menu is in.)
- Medical and chemistry: cryo chemical changes (cold limits restored per decision 5), DNA imprinting reagents (Miniozine, Ragorium), defibrillator charge fix, health severity helpers.
- Security and antags: space ninja kill-limit objective and nanostraps, DAGD uplink additions, zombie item attacks, genpop locker logs.
- Cargo, science, service: tech disk alt-click printing, artifact trigger changes, packaged lights technology, service borg plant analyzer, custom burger and taco fixes, envelope spawns.
- UI: localised instrument style names, round-join panel in character setup, radial menu styling, map vote changes, viewport snapping.
- Maps: official's updates to its maps (conveyor corners, Sushi, Tram2, Hike, Exo, Bagel, CentComm and others) for maps this fork carries.
- Many "stop dirtying constantly" networking fixes and test additions (borg hand tests, event scheduler test).

### Fixes made to get a clean build and lint (all Goob-side adaptations)
- `DamageDealtEvent`: official's newer systems listen for this event. Goob's damage model now also raises it whenever damage changes, so official code (do-after interruption, crawling, light bulbs, chameleon projector) works without rewriting each listener. `GetTotalDamage` and `GetDamagePerGroup` were added to Goob's damage API for the same reason.
- Pain overlay helper uses fixed Brute and Burn groups, because Goob has no `InjurableComponent`.
- Melee hit targets are a set in official now: Goob code that took "the first target" or a list was adapted (backstab, table slam, multihit, martial arts, illusion, combat do-after, heretic blade, tail lash, reverse bear trap, hypospray block, abductor gizmo).
- ID card lookups return an entity now: amber alert, contraband detector, radio job icons, signature, mining points and the heretic access-removal effect were adapted.
- Diode disc upgrade sets the emitter's bolt through a new `SharedEmitterSystem.SetBoltType`, because official moved the bolt onto the emitter's ammo provider.
- Slasher door-jacking checks `WeldableSystem.IsWelded` (official removed `DoorState.Welded`).
- Goob's `ParticleEmitter` component is registered as `GoobParticleEmitter`, because official added a component with the same name (used for jetpack trails). Goob's confetti and explosion effects were updated to the new name.
- Cosmic cult radio channel frequency changed from 77777 to 7777: frequencies are 16-bit since official's device network rework.
- New official technology PackagedLights was given a place (1,2) in Goob's research tree, which needs a position for every node.
- `StealTarget.stealGroup` is a list in official; 115 Goob entries were converted.
- Instrument style names on Goob instruments (harpy, IPC, squackroach, modsuit helmets, cassettes) became locale ids, as official now requires; names added in `Resources/Locale/en-US/_Goobstation/instruments/swappable-instruments.ftl`.
- 214 official locale messages that had been lost in conflict resolution were restored from official (files for excluded content, such as official's Changeling and Vulpkanin, were left out).
- Three food-sequence names official deleted but Goob still uses were kept in a Goob locale file.
- New official reagents were mapped to Goob's metabolism groups: SolarOil to Food, Miniozine and Ragorium to Medicine, the four shakes to Drink.
- Shotgun rack sound: official added one; Goob's (Mono) rack sound was already set on the same entry and is kept.
- The generic arm blade action (`ActionRetractableItemArmBlade`) was restored: official moved it into its Changeling folder, which is excluded here, but official's retractable-item test and system still use it.
- 10 license headers dropped during conflict resolution were restored. All credit lines that changed match official's own edits or deletions.

### Left out
- Official's Changeling antagonist and its store (Goob's Changeling is kept), official's TEG rework, official's Vulpkanin species (Goob's own Vulpkanin is kept; moving to official's is follow-up 6), parcel wrap, and the other systems listed at the top of this document as Goob-owned.

### Owner decisions, 2026-12-21 (follow-ups raised while applying the list above)

- Command roles on Goob-only maps: leave as is (NT Representative, Blueshield, Station AI stay required there).
- Hike: add the Goob-only jobs (NT Representative, Blueshield, Brigmedic), and edit the map so they spawn in the correct area.
- Higher official job counts (6 security officers on Exo and Marathon, 2 cyborgs on Packed): keep official's.
- Santa anomaly cores: festive season only (random core spawners and the core crate).
- Baton grenade: Goob's extra over-time stamina scaled down (80 + about 33).
- Polymer baton, Betty, Marlen, Terminus: stamina scaled to about two thirds.
- Felinid/Tajaran stamina limit: keep 75.
- Wizard clothing: all official (witch hat counts; MagiVend and map robes stay real).
- Nukeops war bonus: all official (40 TC per uplink, reinforcement uplinks included).
- Calmops, Honkops, CalmRevs: no automatic shuttle call.
- Xenoborgs in Dynamic: keep on.
- Syndimov circuit kit: add to Goob's uplink at official's price.

### Follow-up decisions applied

- **Baton grenade:** Goob's extra over-time stamina `overtime` 50 to 33 on `BulletGrenadeBaton` (official's 80 instant stamina unchanged). File: `Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/Explosives/explosives.yml`.
- **Stamina weapons** (brute damage unchanged):
  - Polymer baton (`PolymerBaton`): stamina 15 to 10. File: `Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Melee/security.yml`.
  - Betty (opened state): stamina 75 to 50. Same file.
  - Marlen (opened state): stamina 75 to 50. File: `Resources/Prototypes/_Goobstation/NTR/fun.yml`.
  - Terminus: stamina 30 to 20. File: `Resources/Prototypes/_EinsteinEngines/Entities/Objects/Weapons/Melee/terminus.yml`.
- **Santa anomaly cores:** `AnomalyCoreSanta` and `AnomalyCoreSantaInert` went from always available to festive season only, using the same `HolidayCondition` (`FestiveSeason`) official puts on the Santa anomaly and trap. Weights are unchanged (0.4 in the spawner tables, 1 in the crate tables). Files: `Resources/Prototypes/_Goobstation/Entities/Markers/Spawners/Random/anomaly_core.yml` (tables `RandomAnomalyCoreTable`, `RandomAnomalyCoreInertTable`) and `Resources/Prototypes/_Goobstation/Catalog/Fills/Crates/fun.yml` (tables `RandomAnomalyCoreEnchantTable`, `RandomAnomalyCoreInertEnchantTable`).
- **Witch hat:** `ClothingHeadHatWitch` went from no `WizardClothes` component to having it, as on official. `ClothingHeadHatWitch1` is unchanged because official does not put the component on it; Goob's `ClothingHeadHatWitchReal` already had it through the wizard base. File: `Resources/Prototypes/Entities/Clothing/Head/hats.yml`.
- **Nukeops war bonus:** `WarTcAmountPerNukie` 100 to 40 (`Content.Shared/GameTicking/Rules/Components/NukeopsRuleComponent.cs`), and Goob's "no bonus for reinforcement uplinks" check was removed, so every operative uplink on the outpost gets the bonus (`Content.Server/GameTicking/Rules/ServerNukeopsRuleSystem.cs`). The `NukeOpsReinforcementUplink` tag stays on the reinforcement radio but nothing reads it now. The nuclear operatives guidebook page now says 40 extra telecrystals instead of 200 (`Resources/ServerInfo/Guidebook/Antagonist/Nuclear Operatives.xml`).
- **Calmops, Honkops, CalmRevs:** round-end behaviour went from `ShuttleCall` to `Nothing`, so no evac shuttle is called automatically. File: `Resources/Prototypes/_Goobstation/GameRules/roundstart.yml`. Normal Nukeops and Revolutionary keep the shuttle call.
  - Official's revolutionary rule has no setting for this (the shuttle call is fixed), so a `roundEndBehavior` field was added to the rule, default `ShuttleCall` (`Content.Shared/GameTicking/Rules/Components/RevolutionaryRuleComponent.cs`, used in `Content.Server/GameTicking/Rules/ServerRevolutionaryRuleSystem.cs`). In CalmRevs the win announcement, "enemies of the revolution" and the rule ending still happen as on official; only the shuttle call is skipped. The unused `shuttleCallTime: 300` was dropped from CalmRevs (300 seconds is also the default).
- **Syndimov circuit kit:** new listing `UplinkSyndimovCircuitKit`, 8 TC, Disruption category, not sold on nukeops uplinks, using official's existing name and description text. File: `Resources/Prototypes/_Goobstation/Catalog/uplink_catalog.yml`. Official's discount (down to 6 TC) is left out because this fork has no "usualDiscounts" category.
  - **Your call:** 8 TC is official's number, where a traitor has 20 TC. Goob's prices are roughly five times official's (Goob's custom law board costs 50 TC), so 8 TC is very cheap here; the scaled price would be about 40 TC.

### Owner decisions, 2026-12-21 (third round, raised by the test-fix helpers)

- Telecrystal amounts taken from official are scaled to Goob's economy (about 5x): Syndimov circuit kit about 40 TC, nukeops war bonus about 200 TC per uplink (reinforcement uplinks included, as official).
- Cak and bread dog: keep official's living versions.
- EMT belt: restore the wider list (wrench, spray bottle, hand labeler allowed again) on top of official's list and Goob's own items.
- Hike bridge lockers: keep them; guide for editing the map written at Docs/Mapping/hike-editing-guide.md.
- CalmRevs: the revolution rule keeps running after command falls (no shuttle call, rule not ended).
- "The Final Battle" and "One Against All": keep the mono jukebox copies; event music stays stereo.
- Sounds converted to mono fade with distance, except the cosmic cult god summon and the space whale's appearance sound, which play station-wide.
- Decided without asking (minor): VendorMalfunction chaos score 20 (same as the mimic vendor rule); only ClothingHeadHatWitch counts as wizard clothing, as official; PackagedLights keeps official's prerequisites; RadioHost not added to Hike.

### Third-round decisions applied

- **Syndimov circuit kit:** `UplinkSyndimovCircuitKit` cost 8 TC to 40 TC. File: `Resources/Prototypes/_Goobstation/Catalog/uplink_catalog.yml`. The name and description text do not state a price, so no locale change.
- **Nukeops war bonus:** `WarTcAmountPerNukie` 40 to 200 TC per operative uplink (`Content.Shared/GameTicking/Rules/Components/NukeopsRuleComponent.cs`). Reinforcement uplinks still get it, as on official. Guidebook text "40 extra telecrystals each" to "200 extra telecrystals each" (`Resources/ServerInfo/Guidebook/Antagonist/Nuclear Operatives.xml`). No locale string states the amount.
- **EMT belt:** `ClothingBeltMedicalEMT` whitelist gained the tags `Wrench` and `Spray` and the component `HandLabeler` (what the medical belt allows and official dropped), on top of official's list and Goob's entries. File: `Resources/Prototypes/Entities/Clothing/Belt/job.yml`. The filled variant is unchanged and every item in it is on the list.
- **CalmRevs:** with `roundEndBehavior: Nothing` the revolutionary rule went from "no shuttle call, but rule ended when command falls" to "no shuttle call and the rule keeps running" (the win announcement and the enemies-of-the-revolution marking still happen, as before the merge). Normal Revolutionary is unchanged: shuttle call, rule ends. Only CalmRevs sets `Nothing` on this rule. Files: `Content.Server/GameTicking/Rules/ServerRevolutionaryRuleSystem.cs`, comment only in `Content.Shared/GameTicking/Rules/Components/RevolutionaryRuleComponent.cs` and `Resources/Prototypes/_Goobstation/GameRules/roundstart.yml`.
- **Cosmic cult god summon sound:** went from positional (`EmitSoundOnSpawn` on `MobCosmicGodSpawn`, mono file) to station-wide: played by the monument when the finale completes, to everyone on its station and everyone who can see it, through the new `CosmicFinaleComponent.GodSummonSound` field marked `[AllowStereo]`. `god_summon.ogg` is the stereo original again and its attribution note is back to the original text. Files: `Content.Server/_DV/CosmicCult/Components/CosmicFinaleComponent.cs`, `Content.Server/_DV/CosmicCult/MonumentSystem.cs`, `Resources/Prototypes/_DV/CosmicCult/Mobs/cosmicgod.yml`, `Resources/Audio/_DV/CosmicCult/god_summon.ogg`, `Resources/Audio/_DV/CosmicCult/attributions.yml`. A `MobCosmicGodSpawn` spawned by hand (admin) is now silent.
- **Space whale appearance sound:** `leviathan-appear.ogg` went from being played to the targeted player only (`PlayEntity`) to a global play for everyone on that player's map, which is the station's map (`PlayGlobal` with a map filter). The file stays stereo. File: `Content.Goobstation.Server/SpaceWhale/StationProximity/StationProximitySystem.cs`.

### Test-fix notes, final merge (2026-12-21)

- Merge slip found and fixed: git's rename detection had written the old breathing test map over `Textures/Markers/Waypointers/waypointer_action.rsi/action_icon_off.png`. The icon is official's again and `Maps/Test/Breathing/3by3-20oxy-80nit.yml` is restored for Goob's LungTest.
- Goob's `LungTest.AirConsistencyTest` now measures the starting air after a full atmos pass (as official's own LungTest does) instead of a hardcoded 100.
- Actions are granted on map init instead of component init in 17 Goob systems (official now logs an error otherwise).
- Goob computers use official's `ComputerVisuals` layers; cak and bread dog got Goob-style bodies.
- Official's StereoTest: positional Goob sounds converted to mono (originals kept out of the repo), global ones marked `[AllowStereo]`.
- `GameTicker`: a rule that ends itself while being added is no longer started (official bug hit by VentHordeRule); `ReviveBuckledTest` sets body-part damage for Goob's body model.
- IconSmooth: a shader on corner/edge smoothing is applied to each layer (official set it on a layer that does not exist); fixes the hierophant arena wall.
- `BaseCustomLawboard`: `abstract: True` corrected to `true`. Slaughter Demon guidebook page uses the renamed `ClothingHeadHatWizardBlue`.
- Maps: 101 saved fax `destinationAddress` names removed from 10 maps; origin's three multitools lose their saved device list; one welded door converted (asteroid-base); `StealthOnMove` removed from the Dev map; `DrinkShakeEmpty -> DrinkGlass` and `ClothingHeadPerformerWig -> ClothingHeadVirtualSingerWig` added to migration.yml; emergency_gear's four emergency suits converted to Goob's toggleable-clothing container format.
- Status effects: three files in `Content.Shared/StatusEffectNew` brought back in line with official (start time was not set).
- Mystery candy bowl: follows official's bowl (a storage, 15 lollipops) instead of a take-one bin; on the five retort shuttles the CentComm lollipop that was saved inside the bin now lies beside the bowl.
- Known and left as official has it: saved locker air (`EntityStorage.air`) and device-side `deviceLists` in maps are ignored by the new code.
- Result on this state: `dotnet build --configuration Release` 0 errors; YAML linter no errors; Content.IntegrationTests 6,568 passed, 0 failed, 4 skipped (6,418 main + 42 + 36 + 76 event-scheduler cases).

## Official master to cb2b29f75c2 (2026-12-21, eight commits after the final merge)

- Merged: hotfix bug fixes (#47383), stable-to-master hotfix (#47408), Marathon and Tram2 map fixes (#47407, #47406), firearm shooter admin-log search fix (#47403), stable backport (#47414).
- **Engine pointer not taken.** Official's tip points RobustToolbox at v297.0.4: the stable backport merge carried the stable branch's engine pointer into master (#47410). Official's own content at that tip uses engine APIs that only exist in v299 (for example `PlacementSystem`), so the client does not compile against v297.0.4. This branch stays on v299.2.1 (97a1f89ea85), which is what the tip's content needs. Re-check when official corrects its pointer.
- Conflicts (4), all resolved keeping Goob's structure with official's fix applied:
  - `AtmosAlertsComputerSystem.cs`: same line on both sides.
  - `ConstructionSystem.Initial.cs`: official's new location/angle validation applied inside Goob's `TryStartStructureConstruction` (returns false instead of returning void).
  - `MaterialStorageSystem.cs`: official's new range/UI check on material ejection plus Goob's tag check and Frontier's magnet switch-off.
  - `ProjectileSystem.cs`: Goob's server class is empty (logic lives in `PredictedProjectileSystem`); official's admin-log fix was applied there instead.
- Official's Marathon fixes landed in `Resources/Maps/.marathon.yml` (official's copy, disabled here). Goob's own Marathon (`Resources/Maps/_Goobstation/marathon.yml`) is a different file and did not receive the cryosleep/vent/glass fixes.
- Tram2: detective slots 2 to 1, as official.
- Result on this state: build 0 errors; YAML linter no errors; Content.IntegrationTests 6,568 passed, 0 failed (6,418 main with 4 not run, plus 42 + 36 + 76 event-scheduler cases).
- Tests reported as skipped, for the record: `StationPowerTests` (Goob marked the fixture Explicit before this work), `InnateToolTest`, `FindBadPrototype`, `MouseMoveOverTest` (Explicit), `TestProperty` and `SpawnAndDirtyAllEntities` (ignored by official), `StoreDiscountAndRefundWithClient`, `KillAndReviveTest` (ignored here, follow-up 5; runs again since 2026-12-26), `MaterialSpawnLoopTest("ReagentGrinderIndustrial")` (official's own "cannot reclaim" skip), and `TestSprayingSpaceCleaner`, which is inconclusive because one of official's setup assumptions does not hold here. That last one should be looked at: it may point at a real difference in Goob's spray or puddle code.

## Review of the owner's map commits and follow-up fixes (2026-12-22)

Seven independent reviewers plus a cross-check went through the owner's six commits (8c8a6bf929e..7c19dfa1734: tile
variants, Hike bridge, vehicle saving, Goob jobs on Exo/Sushi/Tram2/Snowball, three crash fixes). Every commit does what
its message says; nothing was lost by the saves. Fixes made afterwards, all cross-checked by a second agent:

- Forensic scanner / network configurator / node scanner: shared code opened a predicted UI on the server (debug assert,
  server crash in Debug builds). Now `predicted: _net.IsClient` (commit ca0403038cd).
- Exo floor trim: official replaced rotatable Exo corner/trim tiles with fixed ones; our older maps kept rotation bytes
  the renderer ignores. Converted to the dedicated tiles: exo.yml 323 cells, _Goobstation/exo.yml 323, emergency_exo.yml
  18, _Goobstation/core.yml 6. FloorExoHull rotations left alone, as official.
- UseDelaySystem.TryResetDelay: no debug assert on entities that are not map-initialized (mapping maps). Covers prying,
  switches, storage, welders etc., not only the tool case the owner fixed.
- bar_sign.yml: 27 `*AlignTile` bar sign prototypes were a merge leftover (official removed them, migration renames them).
  Removed.
- migration.yml: removed entries that converted or deleted prototypes this fork keeps: SpawnVehicleATV/Motobike, the
  official #41366 magazine/speed-loader lines (SpeedLoaderPistolHighVelocity back to Goob's value), the basalt and
  bananium rock family and WallRockAndesite (about 3,270 map entities were turned into plain rock on load),
  DefaultStationBeaconVirology. 58 other keys that are still live prototypes are listed in the reviewers' notes and were
  left alone (benches, old magazines, tacos, etc.; mostly Goob's own).
- Snowball: 8 dead janitor service-light buttons and frames removed; 55 of 56 lost office chairs/wheelchairs restored
  from official's copy (one belongs to a ruin Goob's copy lacks). Owner decision: restore.
- Core: 41 of 44 lost office chairs restored. Not restored: CE and CMO desk chairs (Goob put command holopads on those
  tiles) and one at a reception desk Goob replaced. Owner decision: restore.
- Sushi: NTR and Blueshield lockers and spawn points moved from the public bridge lobby into the command meeting room
  (owner decision).
- Hike: the bridge fax (FaxMachineCaptain) is named "Bridge" (owner decision).
- PostMapInitTest: Snowball, Core and Box re-enabled in GameMapsInCurrentPool (all three are in DefaultMapPoolGoob).
- Result: build 0 errors, YAML linter 0 errors, 6,575 integration tests, 0 failed, 4 skipped (unchanged set).

Left for the owner (not changed): Snowball has 3 ShaftMiner spawn points without a job slot and no parallax/map light
on its map entity; Snowball device lists were not re-synchronized (`synchronizedevicelists` before the next save);
Submarine is listed twice in the test list; five unused tile aliases inherited from official point at nothing.

## GraveShift-original features: decisions (2026-12-22)

Designs and the owner's answers are in Docs/Designs/ (hardsuit-injector-final.md, station-goal-final.md,
document-printer-final.md, owner-decisions.md). All were designed from behaviour descriptions only.

### Hardsuit injector, station goal event, document printer: built (2026-12-22)

- Written from the designs in Docs/Designs/ with the owner's answers; each implementation was checked against its
  design by a second agent before the first build. Reviewer fixes: the injector's rescue reload could be repeated to
  beat the 10-second gap (now one shortening per shot); the "Midnight Buffet" goal no longer counts bagels, miso soup
  and birthday cakes, which vendors and cargo crates supply without cooking; the printer could return paper twice when
  deconstructed mid-print.
- Existing files touched (all marked GraveShift): hardsuit/softsuit prototypes (injector parent), NanoMed Plus inventory
  (4 adrenaline cartridges), HoP locker fill (flat-packed printer), circuit lathe pack, guidebook entries, the event
  tables in GameRules/events.yml and roundstart.yml, and three Starlight rich-text tag handlers used by printed forms.
- Result: build 0 errors, YAML linter 0 errors, 6,627 integration tests (52 new). One new test failed in the full run
  (it deliberately sent a bad console command, which the test console host always reports as a failure); that check was
  removed from the test and all 47 feature tests pass on the rebuilt tree. Not play-tested in a running game: see
  Docs/claude-handoff.md for what to try.

## Forensics: DNA time stamps (2026-12-22)

Owner request ("fix it") after a read-through of the forensics code found that Goob's "freshness" time on blood DNA
never survived. Goob's own tree has the same fault.

- `DnaData.Clone()` did not copy the spill time, and every solution split or transfer clones its reagent data, so blood
  in puddles always carried time zero. The Bloodtrak then answered "Blood sample is too dry" once the server had been up
  for eight minutes, and the forensic scanner showed the server's uptime as the age. `Clone()` now copies the time.
- The scanner used the clock components of the age (`TimeSpan.Seconds` / `.Minutes`), so "minutes ago" started again
  from zero every hour. It now shows whole seconds or whole minutes; one formatter serves the window and the printout.
- Judgement call: DNA left by touch (eating and drinking, cigarettes, syringes, implanters, vomit, gibs, autosurgeons)
  was stored with time zero, so it too showed the uptime. It is now stamped with the time it was left. Blood DNA whose
  spill time is not known (blood that went from a body into a container without being spilled) is stamped when it
  reaches a container or a wall; in a puddle it is listed without an age.
- Judgement call: a forensics component keeps one entry per DNA string, with the newest time (melee hits already did
  this). Without it, stamped entries would list the same DNA once per sip or per splash.
- Not changed: Bloodtrak's cooldown (its code sets a delay length but never starts the delay), and blood spilled from a
  container that was filled straight from a body still cannot be tracked (no spill time).
- New test: `Content.IntegrationTests/Tests/_GraveShift/Forensics/DnaFreshnessTest.cs`.
- Result: build 0 errors, YAML linter 0 errors, 6,631 integration tests (4 new), 0 failed, 4 skipped (unchanged set).
  Not play-tested in a running game.

## Merits and demerits: design and decisions (2026-12-22)

Design in `Docs/Designs/merits-demerits-final.md`, made from a short behaviour description only (four code maps, three
independent proposals, one synthesis, two critics, one revision: 26 review findings, 25 applied or answered). The
owner's eight answers are in `Docs/Designs/owner-decisions.md`. Not built yet. Still open: the 15 player-visible
defaults in section 9.1, and the short design pass for the department audit.

## Merits and demerits: built (2026-12-22)

Built from `Docs/Designs/merits-demerits-final.md`: the service record core, the command exam and the department
audit. Not committed yet; not play-tested in a running game.

Owner answers (2026-12-22, also in `Docs/Designs/owner-decisions.md`):

- D1 hours: merits only. The seven command jobs drop their playtime requirements; every other job keeps them.
- D2 job lock: on from day one. A gated job stays open to everyone while fewer than 3 players qualify.
- D3 thresholds: command at 5 / 8 / 12 (department heads in their own department / Head of Personnel total / Captain
  total), plus Warden, Atmospheric Technician, Chemist and Salvage Specialist at 3 in their own department.
- D4 budgets: standard (heads 3 merits and 2 demerits per round; Captain and Head of Personnel 4 and 2; at most 3 of
  each received per round; same giver to same player within 7 days: 2 merits, 1 demerit).
- D5 minimum crew: 5 living crew; the round must be 10 minutes old.
- D6 Station AI: yes, with a small budget (1 merit and 1 demerit per round).
- D7 antagonist rounds: everything counts; nothing is struck.
- D8 extras: both built, the command exam and the department audit.

Judgement calls made while building and in review (each is also in section 11.2 of the design):

- The department inspector's ID carries no Command access. The design's YAML listed it, against the design's own
  wording ("ordinary department doors and nothing more"); with it a raffled ghost role could have used the
  communications console (announcements, alert level, calling and recalling the evacuation shuttle) and the teleporter
  console. The inspector therefore cannot enter the bridge. Whether they should is for the owner.
- The command exam is an honour-system reading check. The answer key ships in the game's text files and the order of
  the answers is sent to the client, so someone with a modified client can pass every time. This is what the design
  specified; nothing was built against it. Making it resist a modified client would be a design change (key and answer
  texts kept on the server). For the owner.
- A hand-in of the exam is refused while the service record is switched off, and the open attempt is kept.
- While a hand-in is being written to the database no new attempt is given out. Without this a modified client could
  skip the 30-minute wait after a fail on a real database.
- The offer of the inspector role is not withdrawn while a raffle for it is running, so a ghost who joins in the
  offer's last seconds still gets the role if they win.
- The number shown for an audit verdict ("Recorded for N crew", the round-end line) is the number of entries stored,
  not the number of crew in the department; an account the database does not know gets no entry.
- The exam has 25 questions, not 24 as the design's text said (its own question list always had 25).
- Two of the feature's own earlier tests each gained one set-up line when the exam was added (`exam_required` false
  in `MeritClientTest` and `MeritCommandTest`); their assertions are unchanged. No test outside the feature was
  changed.

Still open for the owner: the 28 player-visible defaults in section 9.1 of the design (15 for the core, 7 for the
exam, 5 for the audit, 1 added in review), among them the two questions above (bridge access for the inspector, and
whether the exam must resist a modified client).

## Merits defaults, exam wording, DNA stamps, engine connect crash: owner answers (2026-12-22)

Item numbers refer to `Docs/pending-decisions.md`.

| Item | Answer |
|---|---|
| 1, default 2 (round-end listing) | Merits public, demerits private (as built) |
| 1, default 5 (demerit life) | 30 days (as built) |
| 1, default 6 (standing floor) | -3 (as built) |
| 1, default 13 (round delay) | 10 minutes (as built) |
| 1, default 18 (exam retry) | 30 minutes (as built) |
| 1, default 20 (exam in the lobby) | **Change:** add a Service Record button to the lobby |
| 1, default 23 (audit rate) | As built |
| 1, default 27 (audit verdict) | **Change:** only the department head receives the merit or demerit |
| 1, the other 20 defaults | Accepted as built |
| 2, exam wording | Ship as written |
| 3, DNA time stamps | Keep for all sources |
| 4, committing | Play-test first on `test/overnight-recommended`; merge and push afterwards |
| 6, engine connect crash | **Change:** ship the client setting workaround (`net.happy_eyeballs_delay`); no engine patch |

To build: the lobby button, the head-only audit verdict, the client setting default.

## Lobby button, head-only audit verdict, client connect setting: built (2026-12-22)

The three changes the owner chose in the section above, built on `test/overnight-recommended`. Judgement calls:

### Lobby Service Record button (merits default 20)

- One marked element in `Content.Client/Lobby/UI/LobbyGui.xaml` (a Goob-restyled official file): a `CommandButton`
  named `ServiceRecordButton` in the header row of the right-hand panel, before "Links", with `Command="merits"`.
  No code-behind was added, so the button and the console command are the same code path
  (`MeritsCommand` -> `MeritClientSystem.ToggleWindow`). The lobby menu's Achievements entry already works this way.
- Placed in the header, not under "Observe": the Ready/Observe block is re-parented into the character editor while
  that is open, and a third button there would change the editor's layout.
- `Content.Client` cannot reference `Content.Goobstation.Client`, so the XAML carries the command name as text;
  `MeritLobbyTest` asserts it equals `MeritsCommand.Name`.
- Text: new keys `merits-lobby-button` ("Service Record") and `merits-lobby-button-tooltip`; `merits-lock-exam` (the
  locked job's tooltip) and the guidebook page now name the button and keep the command.
- Not checked in a running game: the look of the header row with five buttons at narrow window widths.

### Audit verdict: the department's head only (merits default 27)

- `MeritSystem.AuditReceivers` now returns only minds whose job the rules prototype's `heads` table names for the
  audited department (the table that already decides who may record entries for whom), instead of every mind whose
  primary department it is. Service therefore goes to the Head of Personnel. Nothing else in the write path
  changed: still outside every budget, per-round cap and pair limit.
- Edge cases, each decided for the simplest rule that holds up (full list in the design, 2.17.1 item 5, and in
  `Docs/pending-decisions.md`): no head -> the verdict is announced, nothing is recorded, and the announcement,
  the inspector's answer and the round-end line say so; a dead, departed or ghosted head still receives it; a head
  who joined under 10 minutes before the verdict or was turned into a cyborg gets nothing (existing rules, kept);
  two accounts that both held the head's job each get it; acting heads do not count; the Captain never receives
  one (Command is not audited).
- A department without a head can still be drawn for an audit. Not changed: it is the behaviour the owner was
  shown; the alternative (only draw departments with a head) is noted in `Docs/pending-decisions.md`.
- `MeritAuditRuleComponent.Heads` is new (how many heads the verdict was meant for), so that "no head" and "head
  found but the entry could not be stored" are told apart.
- Announcement text now says where the entry goes, so crew do not read a reprimand of the department as a demerit
  for each of them. Four locale keys are new; `merits-audit-ok` and `merits-audit-roundend` changed from
  "N crew" to wording about the head.
- Tests: every `MeritAuditTest` case that asserted whole-department entries was rewritten for the new behaviour,
  none was dropped. `CommendWritesOneRowPerAccount` became `CommendWritesRowForHeadOnly`. New:
  `NoHeadRecordsNothing` (both verdicts), `DeadOrGoneHeadStillReceives`, `ServiceVerdictGoesToHeadOfPersonnel`,
  `EveryAuditedDepartmentHasOneHeadJob`. Tests that only needed "someone in the department who would get an entry"
  now use a Chief Engineer where they used an engineer, so their "nothing was recorded" assertions still mean
  something.
- Design updated: 2.17, 2.17.1, 2.17.4, 2.17.8, 2.17.9, 5.10, 9.1 items 20 and 27, 11.2 items 17 and 18.

### Client connect setting: `net.happy_eyeballs_delay` default 5 seconds (engine connect crash)

- Engine CVar `CVars.NetHappyEyeballsDelay` = `net.happy_eyeballs_delay`, float, **seconds**, `CLIENTONLY`, engine
  default `0.025`. Read in `RobustToolbox/Robust.Shared/Network/NetManager.ClientConnect.cs` (`CCHappyEyeballs`) and
  `HappyEyeballsHttp.ParallelTask`; the engine was not modified.
- How it is used: the first address (IPv6 when the host name has one) is tried at once. The second (IPv4) is
  started when the delay runs out with the first attempt still undecided, or as soon as the first attempt fails. In
  both cases `ParallelTask` continues after `ConfigureAwait(false)` and calls `AttemptConnection` on a thread-pool
  thread, where `_netPeers.Add` races the main thread's `foreach` in `ProcessPackets`.
- So a larger delay does not remove the race. It removes the *occasion* for it for every player whose first
  address answers within the delay: no second attempt, no off-thread `Add`. Players whose first address is dead or
  slow are as exposed as before (one off-thread `Add` per connect).
- Chosen value: **5 seconds**. One resend of the first attempt's opening packet happens at 3 seconds
  (`net.handshake_interval`), so 5 lets a single lost packet be repeated and answered; the first attempt gives up
  by itself after 15 seconds (`net.handshake_attempts` 5), so IPv4 still starts well before that. Cost: a player
  with a dead IPv6 route waits 5 seconds per connect before IPv4 is tried (was 25 ms).
- Implemented as the codebase already overrides engine defaults (`Content.Shared/Entry/EntryPoint.cs` uses
  `IConfigurationManager.OverrideDefault` for the fake-lag CVars): new
  `Content.Goobstation.Client/_GraveShift/Network/ClientNetworkDefaults.cs`, called from
  `Content.Goobstation.Client/Entry/EntryPoint.cs` `PostInit` (three marked lines). `OverrideDefault` changes only
  the default, so a player's config file, `--cvar` or console value wins.
- Test: `ClientNetworkDefaultsTest.ClientDefaultIsRaised`.
- **The engine bug itself remains** and is not reported upstream yet; the report text is in
  `Docs/pending-decisions.md`, section 6.1. When an engine update fixes it, remove `ClientNetworkDefaults` (the test
  pins the engine's default at 0.025 so that an engine-side change is noticed).
- The simulation driver's own workaround (connecting to `127.0.0.1`) is separate and was not touched.

### Test for the `ESForcedFacingSystem` round-restart fix

- New `Content.IntegrationTests/Tests/_GraveShift/ForcedFacing/ForcedFacingDeletionTest.cs`. The fault was a Debug
  assert ("add a component to a terminating entity"); the required checks run in Release, where there is no such
  assert and the faulty add passes silently. The test therefore does not wait for an exception: it listens on
  `IEntityManager.ComponentAdded` and fails if any component is added to an entity that is already terminating
  while a mob in combat mode with a forced-facing component is deleted (directly and through the delete queue).
- Checked that the test means something: with the guard taken out for one build, all three cases failed in Release
  ("NoRotateOnMoveComponent on Urist McHands ... while it was being deleted"); the guard was then put back
  byte-identical and they pass.

### Checks run for this section

- `dotnet build --configuration Release`: 0 errors. YAML linter: no errors.
- `dotnet test Content.IntegrationTests ... NUnit.Where="test =~ GraveShift"` (all 161 GraveShift tests, the 25
  audit cases among them): 160 passed; the one failure was the new `ClientNetworkDefaultsTest` asking the server
  for a client-only CVar (a mistake in the test, corrected), which then passed on its own run together with the
  forced-facing and lobby tests (5 of 5). The test host stayed between 5.3 and 7.1 GB throughout.
- The full `Content.IntegrationTests` suite was not run for this section, on the owner's instruction to test only
  the new work. Nothing was looked at in a running game.

## Merits: limits per person, viewing records, reassignment: owner answers (2026-12-22)

Owner request: limits should be per person per round instead of a budget per giver ("if the entire team does a good
job, you give the best 3 merits, and everyone else 1, and if someone just sat at the bar the whole shift they get a
few demerits"), and authorities should be able to look at other people's records in the PDA app.

| Question | Answer |
|---|---|
| Who may open another crew member's record in the PDA app | Authorities only: heads their own department; Captain, Head of Personnel and Station AI everyone |
| Giver budgets per round | Removed |
| Merit limit | 3 per person per round, separate for each giver |
| Demerit limit | 3 per person per round, separate for each giver |
| One entry per giver per receiver per round | Removed (a giver may give one person up to 3 of each) |
| Shared receiver cap of 3 per round from all givers | Removed (replaced by the per-giver limit) |
| 7-day limit for the same giver and receiver | Removed |
| Station AI | Same limits as everyone (replaces the earlier small budget, D6) |
| Moving someone to another department | Both: a job change at the ID card console moves them, and Head of Personnel, Captain and AI get an Assign department control in the app |
| Entries after a move | Count toward the new department; earlier entries stay where they were |

This replaces answer D4 (budgets) and D6 (AI budget) above. Not asked, kept as built unless the owner says otherwise:
the rule that a merit cannot be given to someone who gave the giver a merit in the last 72 hours.

## Merits: limits per person, viewing records, reassignment: server side built (2026-12-22)

Built from the owner's answers above: the server, the shared messages, the data and the tests. The PDA and lobby
window for it is the next step; the client only compiles against the new messages.

### Edit to an official file: `Content.Server/Access/Systems/IdCardConsoleSystem.cs`

Two blocks in `TryWriteToTargetId`, each marked `GraveShift`, nothing else in official code:

1. Before the job is looked up: remember the job the card stood for before this write (the station record's job
   if the card has a record, else the job stored on the card, else none).
2. After the job has been written to the record or the card, and before the access checks (which can return
   although the job is already written): raise `IdCardJobWrittenEvent(card, previousJob, newJob, actor)`.

The service record listens to that event; the console knows nothing about merits. A write that names no job, or
a job that does not exist, raises nothing. On an upstream change to that method, keep the two blocks around the
job write.

### Judgement calls

| Call | Chosen | Why |
|---|---|---|
| Who is moved by a console write | Only the owner of the card a character spawned with | A blank or copied card, or a job title typed by hand, must move nobody |
| A card whose station record is gone | The first write moves nobody and is logged; the next job change moves the owner | The console's window sends its default job with every save, so such a write says nothing about a transfer |
| Heads, Captain, AI | Never moved, by either path; a write to their own card is logged | Open question Q5 |
| A card written to a head's job | The owner is moved into that department and gets no authority | Authority comes from the job a character joined as |
| Wait after a move | A department head waits `min_round_minutes` before recording for someone moved into the department; station-wide authorities do not; no wait after a restore. **Removed by the owner on 2026-12-22, see "Merits: owner answers to the seven questions"** | Open question Q6; stops walking a friend through departments |
| Notice to the moved person | Console: names nobody. Assign control: names the assigner | A stolen ID must not unmask its user |
| Second character of an account | Only the newest can be opened | Two roster lines must not show one history |
| What others are shown | Entries that count; no lapsed, voided or struck entries, no exam results, no admin name or note | Open question Q7 |
| Record opened | The owner is not told; `merits_stats` counts views | Open question Q7 |
| Removed limits | Replaced by admin alerts and two commands, not by new limits | Owner answers above |

Open questions Q1 to Q7 are listed with their switches in `Docs/pending-decisions.md`. Three of the switches are
settings added for that purpose and are off or on as the design's default says: `graveshift.merits.hard_floor`
(off), `graveshift.merits.console_demotes` (off), `graveshift.merits.moved_in_wait` (on).
**Since the owner's answers of 2026-12-22 the defaults are: `hard_floor` off, `console_demotes` on,
`moved_in_wait` off.** See "Merits: owner answers to the seven questions" below.

### Things the tests settled

- A station AI that joins the way players do (brain spawned into a core by the game) records entries, opens
  records and assigns: `MeritViewTest.StationAiViewsAndAssigns`.
- The spawn card is found for crew at spawn time: every console test moves a really spawned character.
- No existing test relied on roster tokens starting at 1 after a round restart.

### Not done here

- The window (amount buttons, the record panel, the Assign control) and its client tests.
- `Docs/Designs/merits-demerits-final.md` still describes budgets; it is to be rewritten with the window.
- Nothing was looked at in a running game. A deleted setting left in a live server's config was not tried.

## Merits: limits per person, viewing records, reassignment: window and documents built (2026-12-22)

The client side of the section above, with the guidebook page and the design document. No official or Goob file
was touched for it: every change is in `Content.Goobstation.Client/_GraveShift/Merits`, the merit locale file,
the guidebook page, the merit tests and `Docs`.

### What was built

- **Crew records tab** (it was "Issue"): one column that scrolls. Top to bottom: the limit line ("Per crew member,
  each shift: up to 3 merits and 3 demerits from you."), the crew list, the picked person's record, "Given by you
  this shift: 1 of 3 merits, 0 of 3 demerits.", the form (Merit or Demerit, amount, reason, note, "Record it"), the
  Assign department control, and the answer line.
- **No budgets anywhere.** A name on the list gets the tail "+2 / -0" once this giver has given them something, and
  "moved from Engineering" when they were reassigned.
- **Amount:** one button per point up to the limit (1, 2, 3). Those above what is left for the picked person are
  greyed out; 1 is picked to begin with and again after each entry and each new name. With nothing left "Record
  it" is greyed out and a line says "You have given them all 3 merits this shift."
- **The picked person's record** opens above the form when a name is picked: "Fetching the record...", then their
  department, "Command exam: passed" when it is, standing, progress toward the jobs that need standing, and the
  history. A department head is told "Showing Engineering only." and sees no total and only that department's
  gates. After the giver's own entry, and after a move, the record is fetched again without a click. It is cleared
  the moment the person leaves the list (moved out of the department, round over), when the name is let go, and
  when the window closes.
- **Assign department** (Head of Personnel, Captain, AI): a drop-down with "Back to (their own department)" first
  when the person is assigned elsewhere, then the other departments, and the button "Assign". It is not offered
  for a picked head. The answer ("(name) now counts toward Medical.", or why not) appears in the answer line.
- **My record** gets a first line "Entries this shift count toward: Medical (moved from Engineering)" when the
  player has a department this round.
- **Station AI:** nothing separate. Its action button opens the same window, so it has the list, the records and
  the Assign control.

`MeritClientSystem` holds the one open record (`ViewToken`, `Viewed`, `ViewStatus`), asks again 0.6 s after a
"busy" answer, drops an answer for a name that is no longer picked, and clears the record when its owner leaves
the roster, on round restart and on leaving the game. The server pushes no record by itself: the client asks
again, through the server's full check, when the roster says that the picked person's department or the giver's
own numbers changed.

### Judgement calls

1. The amount goes back to 1 after every entry and every newly picked name.
2. The Assign control offers the person's own department only as "Back to ...", never a second time in the list.
3. The record panel shows "Command exam: passed" only when it is; it never says "not passed" (an authority is not
   shown exam failures).
4. A department head's panel has no "Total" line: they are shown one department, and a total of one would mislead.
5. When two service record windows are open at once (the PDA program and the `merits` window) they share one open
   record: picking a name in one makes the other let go of its own.
6. A closed window lets go of the picked name; reopening starts with nobody picked.
7. The answer line is now a wrapping text line, because the new answers are long and a PDA is narrow.
8. One new text: `merits-view-exam-passed` ("Command exam: passed").

### The seven open questions (owner is being asked)

**Answered 2026-12-22**, see "Merits: owner answers to the seven questions" below. The table is kept as it was
put to the owner; its "Built now" column is out of date for Q3 (now on) and Q6 (now off).

| | Question | Recommendation | Built now (the default) | Where to change it |
|---|---|---|---|---|
| Q1 | **Job thresholds.** 3 (senior jobs), 5 (heads), 8 (Head of Personnel) and 12 (Captain) were set for about one merit every other round. With 3 per giver per person a liked regular reaches a senior job in one round, a head job in two, and Captain in one round if four givers agree. Raise them? | Keep them for the play-test, look at `merits_stats` and `merits_pairs` after two weeks, and if the gates mean too little double them (6 / 10 / 16 / 24) | Unchanged: 3 / 5 / 8 / 12 | The `standing:` number on each gate line of `Resources/Prototypes/_GraveShift/Merits/rules.yml` (the test `MeritRulesPrototypeTest.DefaultsMatchOwnerDecisions` pins them and changes with them) |
| Q2 | **Should the floor of -3 be real?** Today -3 is only how the number reads; the sum underneath keeps falling. With up to 3 demerits per giver per round one giver can bury a player (ten rounds are -30), who then reads -3 for a month whatever they earn. | Make it real when a demerit is recorded: refuse a demerit that would take that department's sum below -3, with "Their standing in (department) is already as low as the record goes." No change to stored data | Off: arithmetic unchanged. Admins see the true sum in `merits_show` and get an alert at 9 demerit points from one giver in a round | Setting `graveshift.merits.hard_floor` (true = the recommendation; as built it only judges receivers who are connected) |
| Q3 | **Should a head who is demoted at the ID card console lose the right to record entries and open records?** Today authority follows the job a player joined as, so a fired head whose ID was taken can still give -3 to every member of the department and read their records until the round ends. | Yes: the console can take authority away but never grant it (a head whose own spawn card is rewritten to another job stops being an authority until it is written back) | No change: the joined job decides | Setting `graveshift.merits.console_demotes` (true = the recommendation; can be flipped during a round) |
| Q4 | **"Captain, Head of Personnel and AI for everyone": does that include people who cannot receive entries?** As built they open everyone who can receive, the six heads included. Nobody can open the Captain's, the AI's or a cyborg's record in the app. | Keep it that way (those records get no entries in a round; admins have `merits_show`) | Openable = can receive | The one commented condition in `CanView`, `Content.Goobstation.Server/_GraveShift/Merits/MeritSystem.Viewing.cs`. Not a minutes change: such a person has no department in the record, so widening it needs one |
| Q5 | **Heads, Captain and AI are never moved**, by the console or the Assign control: a Chief Engineer whose card is rewritten to Medical Doctor stays the head of Engineering in the Service Record. Right? | Yes, together with Q3 (a demoted head then loses authority but is still not turned into an ordinary member of another department) | Never moved. The Assign control is not offered for them | `IsMovable` in `MeritSystem.Reassignment.cs` (one condition for both paths); the window follows through `MeritClientSystem.IsAuthorityJob` |
| Q6 | **The 10-minute wait.** A department head cannot record an entry for someone moved into their department less than 10 minutes ago (Captain, Head of Personnel and AI can). Nobody asked for it; it stops a friend being walked through several departments to collect 3 merits from each head. | Keep it | On, 10 minutes (the existing `graveshift.merits.min_round_minutes`) | Setting `graveshift.merits.moved_in_wait` (false = no wait) |
| Q7 | **What an authority may read.** The reason, the note and the name of whoever recorded each entry; not lapsed demerits, not entries an admin voided, not exam failures. A department head sees only their own department's entries and standing of a crew member; Captain, Head of Personnel and AI the whole record. The person is not told their record was opened. | As designed | As designed | `ViewableRows` in `MeritSystem.Viewing.cs`, the single place that hides rows and blanks admin names and notes; the head's department filter is there too |

### Tests

New in `MeritClientTest`: `PickingANameShowsTheirRecord`, `TwoQuickSelectionsShowTheSecond`,
`AssignControlOnlyForAssigners`, `MovedCrewLeavesThePanel` (the window's half of
`MeritViewTest.OldHeadLosesTheRecordAfterAMove`) and `AiActionOpensCrewRecords`. Changed:
`IssueFormAsksForACrewMember` looks the answer line up as a rich-text label (the control changed type; the
assertions are the same). `MeritRulesPrototypeTest.LocaleIsComplete` also checks the one new text. No test was
removed, skipped or weakened.

Checks run for this section: Release build of the whole solution 0 errors; YAML linter "No errors found"; merit tests
(`test =~ Merit`) 174 of 174 passed in 20 m 23 s; the other GraveShift tests (`test =~ GraveShift and
test !~ Merit`) 57 of 57 passed. The merit tests now run a little over the test project's 20-minute limit for one
run (`PoolManagerTestEventHandler`): two earlier runs were cut off there (6 and 13 tests failed in set-up with
"Pool manager has not been initialized", none on an assertion), and the passing run was made with the existing
switch `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`. Run the merit tests with that variable set, or in two parts.
The full integration suite was not run.

### Not done here

- Not looked at in a running game (no live or simulated-client testing, as instructed): how the Crew records tab
looks at a PDA's width and how tall it gets, and pressing the amount buttons, "Record it" and "Assign" by hand.
The tests send what those buttons send. A deleted setting left in a live server's config was not tried.
- `Docs/Designs/merits-demerits-final.md` was rewritten where the three answers changed it (sections 1.2 to 1.4,
  2.4 to 2.6, 2.9 with new 2.9.1 to 2.9.3, 2.11, 2.12, 4, 5, the notes on D4 and D6, 9.1 items 29 to 53, and the
  new 11.3). Its copies of the locale file and of the guidebook page (2.14, 2.15) were not re-copied; a note there
  says that the files are authoritative and lists what changed.
- Nothing was committed.

## Merits: fixes after the independent review (2026-12-22)

No official or Goob file was touched: `IdCardConsoleSystem.cs` is unchanged since the two marked edits, and
`PoolManagerTestEventHandler.cs`, `CLAUDE.md` and the engine are as they were. Details for players are in
`Docs/pending-decisions.md`, "Fixes after the independent review"; the design document has a new 11.4.

### Judgement calls

1. A move tells the moved person only when that player is that character now; otherwise nobody is told in chat
   (the window is still refreshed). The alternative, a line naming the earlier character, was not taken: the
   player cannot act on it.
2. A head who uses the ID card console to transfer someone gets the same one line as the other head. The console
   path still names nobody.
3. A card that stands for a job the console cannot list (`setPreference: false` without
   `overrideConsoleVisibility`) is treated like a card with no job: the first write moves nobody, the next does.
   This also means a deliberate first change away from such a job at the console moves nobody; the Assign control
   does it.
4. `merits_void` restoring an entry of the running, unsettled round reopens it (Pending, or Flagged under the
   antagonist rule) instead of filing it. This follows the agreed rule that nothing counts before round end. The
   answer text changed from "is now filed" to "is restored".
5. The settle log line reads "N entries filed (...), M other entries filed (audit verdicts), K struck".
6. Text for a switched-off kind: "Recording merits is switched off on this server." (`merits-issue-off`).
7. Not changed: `CanAssign` still requires an authority as well as a job in `assigners` (see the other document).
8. Not changed, owner's call: the 20-minute limit of the test project against merit tests that now take 21 m 26 s.

### Tests

Release build of the whole solution: 0 errors. YAML linter: "No errors found in 74279 ms." Merit tests
(`test =~ Merit`, `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`): 178 of 178 passed, 21 m 26 s. Other GraveShift tests
(`test =~ GraveShift and test !~ Merit`): 57 of 57 passed, 40 s. Four tests added and two extended; none removed,
skipped or weakened. The full integration suite was not run.

## Merits: owner answers to the seven questions, and what was built for them (2026-12-22)

### Answers

| | Question | Answer | Effect |
|---|---|---|---|
| Q1 | Job thresholds | Keep 3 / 5 / 8 / 12 | None |
| Q2 | A real floor of -3 | Display only | `graveshift.merits.hard_floor` stays `false` |
| Q3 | Demotion at the ID card console | Yes: the demoted head loses the right to record entries, to open records and to assign; the console can take authority away but never grant it; writing the card back to the head job restores it | Default of `graveshift.merits.console_demotes` changed from `false` to `true` |
| Q4 | Opening people who cannot receive | Not asked | Stays as built |
| Q5 | Heads, Captain and AI are never moved | Not asked | Stays as built |
| Q6 | The 10-minute wait for a head after a move into their department | Remove it | Default of `graveshift.merits.moved_in_wait` changed from `true` to `false` |
| Q7 | What an authority may read | Not asked | Stays as built |

### What changed

- `Content.Goobstation.Shared/_GraveShift/Merits/MeritCVars.cs`: the two defaults and the comments on the three
  switches. Both stay settings.
- `Content.Goobstation.Server/_GraveShift/Merits/MeritSystem.Reassignment.cs`, `OnIdJobWritten`: when a
  demotion or a write-back takes effect, one Medium admin log line and one chat line to the head. Comments in
  `MeritSystem.cs` and `MeritSystem.Viewing.cs` no longer call the questions open. No rule was added: recording,
  opening records, assigning and the authority state sent to the client were already behind `TryGetAuthority`,
  and the write-back already restored them.
- `Resources/Locale/en-US/_GraveShift/merits/merits.ftl`: two new texts, `merits-demote-notice` and
  `merits-demote-restored`; a comment on `merits-issue-fail-moved` (kept for the non-default setting). No key
  removed.
- `Resources/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml`: the ten-minute sentence removed, a
  sentence that the new head records at once, a sentence that no ID card makes anyone a head, and a new section
  "Demotion".
- `Resources/Prototypes/_GraveShift/Merits/rules.yml`: the comment above the gates (Q1 answered: unchanged).
- No official or Goob file was touched for this. No map, no database change.

### Judgement calls

| Call | Chosen | Why |
|---|---|---|
| Is the demoted head told | Yes, one chat line that names nobody, and one when restored; only to a player who is that character now | Otherwise the only sign is a tab that disappears. Same shape as the existing console notice |
| What "written back to the head job" means | The job the character joined as, on the card they spawned with | Any other reading would let the console grant authority, which the owner ruled out. Another head's job does not restore |
| Admin log | One Medium line for the demotion, one for the write-back, after the existing Low line | Admins could not otherwise see why a head stopped recording |
| Demoted head as a receiver | Not moved; can be given entries by another head of their department if there is one | Follows from "no authority"; Q5 (never moved) was not asked and stays |
| Department audit | Still answers to the head who joined as one, demoted or not | Not asked; the same as for a head who died or left |
| Flipping `console_demotes` during a round | Windows update, nobody is told in chat | The chat line belongs to the write, not to the setting |
| The refusal texts | Unchanged: "You have no authority to record entries.", "That record is not open to you.", "That crew member cannot be assigned." | The chat line explains the cause; the answers stay uniform |

### Tests

New, all at the default settings: `MeritAssignTest.DemotedHeadLosesAuthorityUntilWrittenBack` (a Chief Engineer:
recording, opening and the authority state refused, not moved, told once, never restored by another job, restored
by the write-back), `MeritAssignTest.DemotedAssignerCannotAssignUntilWrittenBack` (Head of Personnel and
Captain: Assign refused, then restored), `MeritAssignTest.HeadRecordsForNewlyMovedAtOnce` (no wait after a console
move or an Assign move), `MeritClientTest.DemotedHeadLosesCrewRecords` (a real client: the Crew records tab and
the open record go without a request, the client's own view and issue messages are refused, the write-back brings
the tab back).

Changed so that the non-default side is set by the test itself, every assertion kept:
`MeritAssignTest.HeadsAreNeverMoved` (`console_demotes` off), `MeritAssignTest.ConsoleDemotesSwitch` (off, then
flipped on during the round), `MeritAssignTest.MovedInWaitForHeads` (`moved_in_wait` on, then flipped off). The
pins of the two defaults changed with them (`DefaultsMatchOwnerDecisions`, `ConsoleDemotesSwitch`,
`MovedInWaitForHeads`). `MeritRulesPrototypeTest` also pins the two new texts and the guidebook wording. None
removed, skipped or weakened.

Checks: Release build of the whole solution 0 errors; YAML linter "No errors found in 75499 ms."; merit tests
(`test =~ Merit`, with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`) 182 of 182 passed in 21 m 26 s (178 before, four
new). The other GraveShift tests and the full integration suite were not run for this change, and nothing was
tried in a running game.

## Merits: fixes after the review of the Q3 and Q6 change (2026-12-22)

Reviewers read the change above and reported six findings. What was done with each:

| Finding | Outcome | What changed |
|---|---|---|
| A demoted head whose station record went missing afterwards (Clerical Error event, cryostorage, admin erase) could not be restored by the write-back: the card then names no previous job and the handler returned early | Fixed | `MeritSystem.Reassignment.cs`: for a mind that joined as an authority the Q3 branch (`OnAuthorityJobWritten`) now runs before the early returns. A write of the job the mind joined as restores a demoted head whatever the card stood for before |
| A head whose station record is gone could be "demoted" at the console and keep everything, with no sign to anyone | Fixed in part, rest is a question for the owner (below) | A job other than the console window's default job, written to such a card, was picked by hand and now demotes at once. The default job (Passenger) still demotes nobody, because the window sends it with every save of such a card, a rename included; the admin log line for it is now Medium and says that nobody lost any authority |
| A crew member whose brain is built into an AI core becomes a station-wide authority and an assigner (not from this change, not a console path) | Not changed; question for the owner (below) | Nothing |
| The two chat lines did not match: every demoted head was told about "assign departments", and a restored Head of Personnel or Captain was not told that Assign is back | Fixed | `merits.ftl`: both texts take `assigner` and name assigning only to a job listed under `assigners` in the rules; the restore line names the same rights as the demotion line |
| `console_demotes` switched off during a round while a head is demoted was not tested | Fixed (test only) | `MeritAssignTest.ConsoleDemotesSwitch` now also switches it off while the head is demoted (authority, state, roster and recording are back at once) and on again |
| "No test removed" cannot be proven from `git diff HEAD` | Nothing to change | The seven test methods missing against HEAD belong to the earlier removal of budgets (`Docs/Designs/owner-decisions.md`), not to this change |

### Judgement calls

| Call | Chosen | Why |
|---|---|---|
| A head's card with no station record, written to a job that is not Passenger | Demotes at once | The owner's answer to Q3 is that a head demoted at the console loses the rights. The window never sends such a job by itself, so it was chosen |
| The same card written to Passenger | Demotes nobody; one Medium admin log line; a later write to another job demotes | The server cannot tell it from a rename. A rename must never demote a head |
| The head's own job written to a card with no record, head not demoted | Nothing, one Low log line | Nothing to take, and the console never grants |
| Where the default job is known to the server | `MeritSystem.ConsoleDefaultJob`, compared by a test with the client window's private `_defaultJob` | The client field cannot be referenced from server code |
| Chat lines | Department head: "...you cannot record service record entries or open crew records." Head of Personnel, Captain: "..., open crew records or assign departments." The restore lines mirror them | Wording inside the agreed notice |

### Open with the owner

1. **A head's card with no station record, written to Passenger.** Today this takes nothing away (see above); the
   person at the console has to write any other job to demote. Should the default job demote too? It would mean
   that renaming such a card, or changing its access, demotes the head as well.
2. **A crew member built into an AI core** has their job changed to Station AI by the game and so becomes a
   station-wide authority and an assigner here, although they did not join as one. Their old ID card can then
   demote the AI at the console, and a demoted head built into a core stays demoted. Should a crew member who
   becomes the AI this way have the AI's rights in the service record?

### Tests

New: `MeritAssignTest.DemotedHeadIsRestoredAfterTheRecordIsGone` (the real console: demoted with a record, record
removed, written back: authority, roster, state, both chat lines, both log lines), `MeritAssignTest.HeadCardWithoutRecord`
(the real console, three heads without a record: Passenger demotes nobody and logs Medium, a later change demotes;
the head's own job does nothing; a hand-picked job demotes at once and the write-back restores; the server's
default job equals the client window's). Extended, every earlier assertion kept: `ConsoleDemotesSwitch` (the
switch-off transition), `DemotedHeadLosesAuthorityUntilWrittenBack` (a department head's line does not name
assigning), `DemotedAssignerCannotAssignUntilWrittenBack` (the Head of Personnel is sent exactly the two assigner
lines), `MeritRulesPrototypeTest` (both variants of both texts). None removed, skipped or weakened.

Checks: Release build of the whole solution 0 errors; YAML linter "No errors found in 74769 ms."; merit tests
(`test =~ Merit`, with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`) 184 of 184 passed in 21 m 57 s (182 before, two new). The other
GraveShift tests and the full integration suite were not run for this change, and nothing was tried in a running
game.

## Test time limit and client download: owner answers (2026-12-22)

- **Test time limit.** The merit tests alone now take about 21 minutes, past the test project's 20-minute total limit.
  Owner's answer: keep the default at 20 and document the setting. `CLAUDE.md` (Checks) now says to set
  `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES` before `dotnet test`. `PoolManagerTestEventHandler.cs` is unchanged.
- **Client download.** The owner's server sits behind a relay, so players download the client from the GitHub release
  instead of from the game server (the repository is public). `.github/workflows/graveshift-release.yml` has a
  `client_download` choice (`github` default, `server`); with `github` it publishes `SS14.Client.zip` and writes a
  `build.json` (download address, hash, version, fork id, engine version) into the server zip. Not run yet.

## Power solver crash on a freed APC battery (2026-12-22)

- **What crashed.** The owner's Debug server died seconds into a round on Sushi (restarted from Dev with a forced
  map) with `KeyNotFoundException` in `BatteryRampPegSolver.ValidateNetworkGroups`, reading a battery id from a
  network's `BatterySupplies`, right after a small explosion.
- **Cause.** Official code, from upstream "Predict Apc interaction" (#46895); not a GraveShift or Goob edit, and
  upstream master still has it. `ApcNet.RemovePowerProvider` only dropped an APC's cached battery if it could look the
  battery component up again. When an APC entity is deleted that component is already gone, so the battery stayed in
  `ApcNet.Apcs` and the next reconnect put its freed id back into the solver's network. Normally the node group is
  remade first and the old net is skipped; while an explosion is being processed node group updates are paused
  (`explosion.node_sleep`), so the old net is reconnected and the solver throws. Any APC deleted during an explosion
  does it (destroyed by it or not). Release and Tools builds do not die: the power update throws and is skipped every
  tick until the explosion ends, with an error logged per tick.
- **Fix.** `ApcNet.RemovePowerProvider` removes the battery by owner, with no lookup. Marked `GraveShift`. No
  behaviour choice or balance number involved.
- **Hardening after review.** Taking only `PowerNetworkBatteryComponent` off a live APC, SMES or substation (nothing
  in the code does it; an admin can) freed the id and queued no reconnect, so the id stayed in the network and the
  solver threw; a later node group remake then threw in `PowerNet.AddCharger`/`AddDischarger` and
  `DoReconnectPowerNet`. Now `PowerNetSystem.BatteryShutdown` takes the id out of the battery's linked networks
  before freeing it (new non-throwing `GenIdStorage.TryGet` in `PowerState.cs`), `PowerNet.AddCharger`/`AddDischarger`
  and `DoReconnectPowerNet` tolerate a missing battery component, and `DoReconnectApcNet` drops a cached battery
  that is no longer running (no log; it is only reached after such a removal). All marked `GraveShift`. The same
  component-only removal of a consumer, supplier or APC receiver is not hardened.
- **Round restart.** Not the cause: the test restarts from Dev into forced Sushi with explosions still running and
  the ticks after the restart were clean before the fix; only the explosion phases failed. The owner reports no
  battery blew up; what exploded, and which APC was deleted while it was being processed, seconds into the owner's
  round is not known, so the link to that incident is inferred from the code and the stack trace. If the crash comes
  back on a Debug build with this fix, it is a different path.
- **Tests.** New `Tests/_GraveShift/Power/`: `PowerNetBatteryRemovalTest` (every prototype with a network battery,
  deleted, queue-deleted and destroyed by damage, with node group updates running and paused; a real multi-tick
  explosion centred on an APC, an SMES and a substation, all three relying on the APC next to the device being
  destroyed; only the battery component removed, at once and deferred, from an APC, an SMES and a substation, then
  the nets remade), `PowerNetRoundRestartTest` (Dev, explosions, forced restart into Sushi, explosions; asserts the
  selected map and the loaded station each time) and the test-only `PowerSolverProbeSystem`, which checks every id
  in every network right before the solver runs. The first five fail without the `ApcNet` fix and the three
  component-removal cases fail without the hardening. Release build 0 errors;
  `test =~ Power or test =~ Apc or test =~ Battery or test =~ Explosion or test =~ NodeGroup` 128 of 128 passed in
  Release, and the eight new tests also pass in Debug. The full integration suite was not run for this change.
  Worth reporting upstream.

## Standing points rebuild of the Service Record: owner answers (2026-12-22)

Answers given by the owner on 2026-12-22 to the sixteen questions in `Docs/Designs/standing-points-design.md`:

1. Seats nobody qualifies for: the job is OPEN TO EVERYONE that round (not the playtime fallback). A player with the points still gets it first.
2. Late heads: round-start holders plus the first person to take a seat that was empty until then.
3. Station AI: gate the AI job (Command 200, Synthetics 200, Security 100) with the same rule as answer 1.
4. X: fixed at round start, never less than 1.
5. Antagonist undo: only changes received while that character was an antagonist.
6. Points an antagonist gave: their deductions are undone at round end; their awards stand.
7. Passenger and Visitor: earn nothing.
8. Audit numbers: accepted as proposed (+2 / 0 / -2 / -4 / 0; report 5 minutes after the order; verdict 2 minutes plus 2 per later report, up to 10).
9. Auditor power: at most 3 audits a round; a report that takes points away counts only when an admin accepts it; others go through.
10. Auditor access: full access.
11. Job moves: accepted as proposed.
12. Old safeguards: off by default (0 minutes, 1 crew), settings kept.
13. Dropping below a threshold mid-round: keep the job for that round.
14. Overturning the Captain or AI: the Head of Personnel may too, with their single overturn.
15. Total gain per round: no cap; admin alert at 25.
16. Badges: existing department sign sprites.

Earlier the same day: use the wiki's numbers; points gate only the command jobs plus Warden, Atmospheric Technician, Chemist and Salvage Specialist (and now the AI); existing jobs only; drop the command exam; keep the ghost-role inspector, restyled as a CentCom representative, with an audit console.

17. THE EXAM IS KEPT (owner, later on 2026-12-22; this overrides every part of this document that says the exam is removed, including section 1 "Deleted: the exam, completely", build stage 1 and the test deletions). It works as the behaviour file describes: it is needed for Captain, Head of Personnel, the five department heads and the station AI (not for Warden, Atmospheric Technician, Chemist or Salvage Specialist); it is offered in the Service Record once the player has the points for at least one of those jobs; one pass covers all of them and is never retaken; the existing question pool, 10 questions with 8 to pass, and the 30-minute retry stay. In a round where a seat is open to everyone because no ready player qualifies, neither points nor the exam are needed. A pass or fail must be stored in the new storage, since the old entry table that held exam rows is dropped. The authority powers of a head do not depend on the exam separately: whoever holds the seat under the rank rules has them.

## Standing points rebuild: judgement calls made during the build (2026-12-23)

Made while building, not decided by the design. Say so if any should be different; questions that need an answer
are in `Docs/pending-decisions.md`.

| Call | Chosen |
|---|---|
| Names kept | The `Merits` folder, `Merit*` classes, `graveshift.merits.` settings and admin log type |
| Edits outside our folders | A counters row in the character editor's job tab (`HumanoidProfileEditor`), and `EnsureDiskSpace` in `CartridgeLoaderSystem.Programs.cs` so the Crew Ledger fits on a full PDA; both marked GraveShift |
| Who counts for "a ready player qualifies" | Only loaded accounts with the job switched on in the character they readied with; a job ban does not count. Before round start nothing is locked |
| Record of another person | Officers see the last 50 entries; voided entries and entries undone at a round end stay with their label (design 2.6, owner 2026-12-23); a department head sees their own department only; an admin correction shows no admin name, the owner's own record included |
| Round-end summary | Lists points awarded and marks undone ones; deductions are not read out (the earlier "awards public, penalties private" answer was kept) |
| Request limits | Record view: one per 0.5 s. Job change: one per 2 s. State, change and overturn requests: 30 per 5 s per player |
| Right-click option | Removed by the owner on 2026-12-23, with its window and field permission |
| Audit | A department is audited at most once a round; a department named in `merits_audit` applies to the first order only; verdicts are announced to everyone; the shuttle flies with `FTLToCoordinates` to the chosen non-priority dock (the design named `FTLToDock`); the rule runs until the auditor is gone and no verdict waits |
| Auditor | Role name "CentCom Auditor", access groups `AllAccess` plus `CentralCommand`, terminal in the pocket using the sprite of Goob's handheld fax |
| Guidebook | "Service Record" rewritten in our own words from the built rules; it states that the station AI asks for points like the other gated jobs |
| Who puts a job on points | Only a player job assignment could give it to: role requirements and playtime, whitelist, ban and a pre-selected antagonist role are checked (final review) |
| Author record not loaded | A change is refused with the "could not be stored" message, because the 48 hour limit cannot be checked |
| `merits_audit <department>` | If the drawn auditor belonged to that department, it is not used for them (another is drawn if one is eligible) and the admins are told once by admin log and chat alert (design 6.3 says never their own) |
| Auditor shuttle | Ghosts do not count as aboard; an empty shuttle is looked for once a second; a shuttle that ends up at a priority dock leaves at once |
| Gain alert at 25 | Counts officers' changes and audit points; admin corrections are not counted |


## Standing points: owner answers (2026-12-23)

1. The right-click "change standing points" option is removed. Points are changed only from the PDA Crew Ledger.
2. The station AI job no longer needs 5 hours as a cyborg: the same rule as the other gated jobs.
3. The character editor keeps a point-gated job selectable and shows a note: the points needed, the player's own,
   and that without them they get the job only in a round where no qualified player takes it.
4. Entries undone at a round end and entries voided by an admin are both visible, with a label, to officers who may
   see that history and to the person.
5. Each ready player counts for one gated job only: their highest-priority one that they could be assigned.
6. An award an antagonist officer overturned is restored at round end, under the setting for an antagonist's
   deductions.
7. A department named in the audit command never overrides that the auditor's own department is not drawn.
8. An overturn is refused unless the person the decision concerns is one the overturning officer may view. So the
   Head of Personnel cannot overturn a decision about the Captain or the AI, and can still overturn a decision the
   Captain or AI made about crew they may view.

Calls made while building these answers. Say so if any should be different.

| Call | Chosen |
|---|---|
| Order of a player's gated jobs | The priority the player set; a round-start seat only breaks a tie between equal priorities; then the order of `rules.yml` (most senior first). Owner answer on S14, 2026-12-23 |
| Lobby note | Shown under every point-gated job, met or not, with an exam sentence when the exam is still needed. The character editor no longer locks a priority because of points; the late-join list still does |
| Antagonist overturn | Follows `antag_given`: "deductions" restores an overturned award, "all" also an overturned deduction, "stand" neither. A restored decision that is to be undone for its own receiver is marked undone instead. A crashed round's overturns are taken back at the next round start |
| "May view" for an overturn | The same test as opening the record: the character the account's record is shown under. People who left or ghosted stay viewable, so their decisions can still be overturned; a receiver since made into a cyborg or AI core, or whose mind is deleted, cannot be opened and so cannot be overturned about. The test is per account: a later character of the same account decides |

## Standing points: further owner answers (2026-12-23)

1. The limit of one author on one receiver within 48 hours counts what was ASKED for, not what the change moved
   after the counter limits or a later recount. As built, an overturned change keeps counting; an undone or voided one
   is not counted (open question S18 in `Docs/pending-decisions.md`).
2. An antagonist who writes a job onto their own ID card at the console changes the card (title, icon, access)
   only: the station record and the Service Record keep the old job and department, nothing else happens to them,
   and an admin log line says so. Everyone else, and an antagonist writing another card, is as before.
3. When more qualified ready players count for a gated job than it has round-start seats, the extra ones count for
   their next gated job, so that job stays reserved for a runner-up. A player still reserves one job at most.
4. Accepted: "may view" for an overturn is per account, so a former Captain who rejoins the same round as an
   ordinary crew member can have the earlier decision overturned by the Head of Personnel.
5. Confirmed as built: a demoted Captain or AI is an ordinary member; the ID card console stays free (no overturn,
   no job move); moving someone who is in no department stays console only; the record portrait is unchanged.

Calls made while building these answers. Say so if any should be different.

| Call | Chosen |
|---|---|
| 48 hours: which entries count | As before: Applied and Overturned entries count, Undone and Voided ones do not |
| Round pools and the per-employee limit | Unchanged: they count what a change moved when it was made (in memory, never recounted); a change still on its way counts what was asked |
| `merits_pairs` | Unchanged: it sums what was moved; only its code comment changed |
| Who keeps a contested seat | The one who set it higher; among equals the one with fewer gated jobs left after it; then the lowest account id |
| Seats | All stations' round-start slots added up; a job no station has a slot for still keeps one player, as before |
| "Own card" for an antagonist | The card the operator's character joined with, and any card linked to that character's own station record (owner answer on S16, 2026-12-23) |
| Guidebook | One sentence on runners-up added. The sentence that a job written to your own card moves you was left as it is, so the antagonist case is not advertised |

## Standing points: third set of owner answers (2026-12-23)

The numbers in brackets are those the questions had in `Docs/pending-decisions.md`.

1. (S14) The job a ready player counts for is their highest-priority gated job, even if it has no seat at round
   start. A round-start seat only breaks ties between equal priority, then the order of the rules.
2. (S15) Accepted as built: a contested seat goes to the lowest account id when all else is equal; the server does
   not search for the choice that reserves the most jobs.
3. (S16) The antagonist card-only rule covers any ID card in the antagonist's own name: any card linked to their own
   station record, replacement cards included, not only the card they joined with.
4. (S17) Accepted as built: only a current antagonist's own-card write is held back; a former antagonist's write
   moves them as usual.

Fixes from an independent verification and the calls made with them. Say so if any should be different.

| Call | Chosen |
|---|---|
| Station record key of "own card" | Remembered when the character spawns; the service record's spawn handler now runs after the station records' |
| Card an antagonist wrote to themselves, later saved with no job | The record keeps its title, also against a title typed by hand (open question S19). The name is written |
| The record's job changes (console write or Crew Ledger move) | The console shows the record's job again for every card linked to that record, replacement cards included |
| Named audit department replaced | An admin alert in chat as well as the log line, once per auditor |
| Auditor's reward line | Hidden from other rank holders like the report lines; the account and admins see it. The point itself still shows in the Command counter |
| Crew Ledger roster | One line per account: the newest character that can receive points. An earlier character drops off the list, even if the newest one is out of the viewer's reach |
| Cutting long names and reasons | One shared helper that never splits a surrogate pair |

## Standing points: fourth set of owner answers (2026-12-23)

The numbers in brackets are those the questions had in `Docs/pending-decisions.md`.

1. (S8) Accepted as built: the auditor's shuttle leaves 3 minutes after docking if empty and 10 minutes at the
   latest; a report is 40 to 1000 characters.
2. (R1) Accepted as built: writing Passenger at the ID card console onto a head's card that has no station record
   does not demote.
3. (S18) A change that was undone or voided still counts against its author's 48-hour limit for that person, for
   the amount asked. Built on 2026-12-24.
4. (S19) On an ID card console save with no job picked, the station record takes the card's title only when that
   save changes the card's title. This holds for every card, a card an antagonist wrote to themselves included.
   Built on 2026-12-24.

Calls made while building S18 and S19 (2026-12-24). Say so if any should be different.

| Call | Chosen |
|---|---|
| S18, admin reports | `merits_given` totals and `merits_pairs` still leave undone and voided points out, so they can show less than the limit has used |
| S19 with the Service Record switched off | The rule holds as well: it is a rule of the ID card console |
| What counts as a changed title | The title shown on the card before and after the save, without spaces at the ends. Clearing a custom title makes the card fall back to its preset title, and the record takes that one |
| Antagonist admin log line | Written only for saves with a job picked, since a title-only save now reaches the record |
| Guidebook | One sentence added: overturned, undone and voided points still count toward the 48-hour limit |

## Live play-test of the three GraveShift features (2026-12-24)

One Release server (Box, sandbox) and four clients (two with a rendered window under a virtual display, two headless)
were run in the cloud container and driven by keyboard and mouse. The server log had no errors in either session.

- Station goal: `stationgoal send random` issued Rainy Day Fund; the station-wide announcement appeared for every
  client; the stamped directive arrived at the Captain's fax; its text, stamp and live status strip (examine) were
  correct; firing the event rule a second time did not replace the goal; `stationgoal send` by an admin does replace it.
  Completion and the 15000-credit payout were not exercised live (covered by the integration tests only).
- Document printer: window, categories, form list, ID tick box and Print worked; the printed SEC-02 form carried the
  station name, shift number, date +1000 years and the printer's name and job; a fill-in blank, a tick box and a
  signature button all worked without a pen.
- Hardsuit injector: both action buttons were granted on equip; manual injection consumed the cartridge and started
  the cooldown; the wearer could reload through the open compartment; the suit fired by itself on entering critical
  condition; a second player opened the worn suit's compartment through the verb (the wearer was warned), loaded a
  cartridge, and the suit fired it about ten seconds later.
- Bug found and fixed: every action button whose icon was still written as `icon:` / `iconOn:` on the Action component
  was blank (335 actions in 70 files: Goob's, the other forks' and our two injector actions). Official's action icon
  refactor (#44681) moved the icon to the action entity's Sprite component and removed those fields; the YAML linter
  does not report the leftover fields. All 335 were converted mechanically to Sprite layers mapped to
  `enum.ActionVisuals.Icon` / `IconToggled`, the same form official uses; fifteen actions that carried a duplicate
  plain Sprite ("for guidebook") had it folded into the new one. Verified in the client on the moth wing-dash action.

## Which tests to run (owner's decision, 2026-12-24)

"Simplify all test going forward so they are only testing what is necessary". Each change runs only the tests it can
affect; the whole suite is kept for engine updates and merges from official or Goob. No test was removed.

## Voice step 1, talking modes (2026-12-24)

The owner's answers are in `Docs/Designs/voice-and-exam-notes.md`; the build plan is
`Docs/Designs/voice-step1-plan.md`. The choices of the plan's section 6 follow its recommendations.

Judgement calls made during the build, for review:

| Topic | Choice |
|---|---|
| Phones, holopads, radio loudspeakers | Matched only inside their range (no listener margin), so a copy the client would play silently cannot replace the radio or a shout. Departs from plan 2.4 |
| Station AI | The fallback position is also sent for a far shout from a camera |
| Megaphone | The label reads "Megaphone" in the shout colour (tooltip: shout distance); the range circle is hidden while speaking into it |
| Whisper circle | Full strength whenever speaking and not blocked, radio included |
| Range circle switch | No options-menu entry; only the `voice.range_circle` setting. "Controls" has the key entry |
| Speaker colours | The existing speaker line and list use the mode colours (whisper #3D7BE0, talk #EDEDED, shout #F2994A) |
| Wording | Key entry "Voice Talking Mode (Talk, Shout, Whisper)"; tooltip "Your voice carries {range} tiles in person. Press {key} to change."; the voice chat news page rewritten for the key, label and circle |

A live server with an old saved config can still hold `voice.shout_range` 15 or `voice.dynamic_range` true.

## Voice step 1b, walls, doors and air (2026-12-24)

The owner's answers: walls block voice completely; closed doors and windows let some through, muffled and over a
shorter distance; in vacuum voice needs a radio. Critical and sleeping listeners hear as before. The outline is section
5 of `Docs/Designs/voice-step1-plan.md`; the propagation code and values are ported from the owner's other fork (MIT).

Judgement calls made during the build and review, for the owner to confirm or change:

| Topic | Choice |
|---|---|
| Door and window values | As the other fork (airlock 3/0.7, glass airlock 2/0.55, high security 6/0.9, firelock 3/0.75, shutter 4/0.8, window 2.5/0.6, reinforced 3.5/0.7; extra tiles / muffling). Blast doors block. A whisper practically never passes a closed door or window |
| Values the fork did not have | Windoor 1.5/0.45, inflatable door 2.5/0.65, plastitanium window 3.5/0.7, plastic flaps 1/0.35, smart fridge 2.5/0.6, flock door and window as airlock and window, xeno resin doors 3/0.7, diagonal cosmic window as a window, holofans, energy gate and tiny fans let sound pass |
| Secret doors | Sound like walls, so they do not give themselves away. Inflatable walls, force walls, blob tiles and rock block too |
| Pressure | Silent below 10 kPa, full from 70 kPa. The volume is the speaker's factor times the listener's, as in the fork: two people in a 40 kPa room hear each other at about a quarter volume |
| Radio instead of faint voice | Someone on the speaker's channel gets the radio copy when thin air would leave under a quarter of the in-person volume (under about 40 kPa with both in the same air). Others still hear the faint voice |
| Containers | Never block; they shorten the reach (body bag 1, closet 1.5, crate and disposal unit 2, cryo pod 2.5, mech 0.5 tiles), but someone about 1.5 tiles off still hears |
| Vacuum and containers | Judged by the air around the outermost container, so a spacewalking mech pilot is silent in person |
| Loudspeakers in vacuum | A radio or phone speaker you carry is heard anywhere; intercoms and others' devices in vacuum are silent. Phones and holopads pick nothing up through vacuum |
| Radio microphones | Handheld radios and intercoms with the microphone on still pick up by their own listen rules, walls and vacuum ignored. Settled in step 4a (2026-12-25): they hear by the same rules as ears, see "Voice step 4a" |
| Station broadcast | A recipient who would hear the speaker muffled or quieter gets the clear broadcast instead |
| Around corners | Only over the floor of one grid. Between grids, or off grid, the voice goes in a straight line. On a station grid, a gap with no floor tile does not carry sound |
| Station AI | Listens at its eye, or through the nearest camera when the eye is over a wall, closed door or airless tile |
| Standing in flaps or a holofan | The air of a neighbouring tile counts, so the person is not silent |
| Range circle and wording | The circle shows the open-floor distance and does not bend at walls; the label tooltip and news page say "over open floor" and describe walls, doors, containers and vacuum |

Server settings added: `voice.acoustics` (on; off restores distance only), `voice.min_pressure`, `voice.full_pressure`,
`voice.default_barrier_penalty`, `voice.default_barrier_muffle`. The voice frame message changed, so client and server
must be updated together. Not yet heard by ear: the muffling strength, and the server cost with many speakers.

## Department exams (2026-12-24)

Built from `Docs/Designs/department-exams-draft.md`. How to edit an exam: `Docs/editing-exams.md`. Not yet play-tested
in a running game.

Owner's decisions (2026-12-22 and 2026-12-24, see also `Docs/Designs/voice-and-exam-notes.md`):

- Department heads sit only their own department's exam: Security (Head of Security), Engineering (Chief Engineer),
  Medical (Chief Medical Officer), Science (Research Director), Cargo (Quartermaster).
- Captain, Head of Personnel and station AI sit only the command exam. It keeps the id `Default`, so passes stored
  earlier stay valid as command exam passes.
- Every other job that needs points (Warden and so on) needs points only.
- Each exam: 10 questions drawn, 8 right to pass, 30 minutes before another try, a pass is permanent, offered once the
  account has the points for a job that needs that exam. Not needed where a job is open to everyone for the round.
- Question review: M8 (internal bleeding) dropped. Se6: a search on green alert without suspicion needs a signed and
  stamped warrant from the Captain or Head of Personnel. The exams are good as they are.
- The exams must be easy for the owner to edit later.
- An exam that cannot be loaded (broken file, or no usable question): its jobs need points only until it is fixed, and
  the server writes a warning to its log. Nobody is locked out by a typing mistake.

Judgement calls made while building. Say so if any should be different.

| Call | Chosen |
|---|---|
| Where the texts live | One file per exam with questions and answers in plain text, no locale keys; the server sends the texts with each attempt |
| Bad numbers in a file | Questions drawn are held between 1 and the usable count, the pass mark between 1 and the number drawn |
| Incomplete or repeated questions | Left out of the draw |
| Editing during an open attempt | The attempt keeps the texts, answer order and pass mark it was drawn with |
| Reporting mistakes | Question mistakes by the YAML linter (file and line); all mistakes by `MeritExamPrototype.Problems()` and a server log warning |
| Who is told of a passed exam in a crew record | Captain, Head of Personnel and AI: every passed exam. A department head: the command exam and exams of jobs that need their department's points |
| Admin command | `merits_exam <player> <pass\|reset> [exam]`; without an exam it is the command exam |
| Storage | `gs_exam` gains an `exam` column, one row per account and exam. Undoing the migration deletes the department exam rows |
| Wording and layout | Tab title "Exams"; one block per exam with name, question count, status, Start button and "Needed for: <jobs>" |

Players who passed the command exam earlier must pass their department's exam before they qualify as that department's
head again.

## Contradicting guidebook rules (2026-12-24)

The owner decided the six rules listed in `Docs/guidebook-corrections.md`: implant warrants from the Captain or Head of
Security; processing 10 minutes, 5 on blue or higher; brig cut to 10 minutes with the permanent brig possible above 20
stacked; refusing a legal search is Failure to Comply at any level; scientists' grenades on red as on blue; the Research
Director's harmful chemicals on red only for Security. No exam answer changed.

The exam migration was also run on a scratch Postgres 16 database (2026-12-24): a pass stored before it stayed, as a
command exam pass, and a second row for the same account and exam is refused.

## Service Record tests share servers (2026-12-24)

Each Service Record test used to make a server and a client of its own, about a minute each. They now take a pair from
the pool like other tests. The checks themselves are the same.

- `TestPair.ClearStanding` (`Content.IntegrationTests/Pair/TestPair.GraveShift.cs`) empties the four standing tables,
  the open exam attempts and the test copy of the admin log each time a pair is recycled, while no player is connected.
  One marked line in `TestPair.Recycle.cs` calls it. The round restart already clears the rest.
- `MeritGameTest` fails a test at once if its player starts with points, history or exams, and empties the client's
  chat history first.
- The seven tests that rewrite exam files keep a server of their own (`PsOwnServer`), because no round restart puts
  prototypes back. A new test that changes prototypes needs the same.
- A test must not assume a round number: it keeps counting on a shared server.

## Job skills: owner's answers (2026-12-24)

The owner asked to start job skills (follow-up 18) while the voice steps wait for a play-test. Their fourteen answers are
at the top of `Docs/Designs/job-skills-design.md` and are binding. The behaviour summary in
`Docs/Designs/job-skills-behaviour.md` was written in our own words from the public wiki, whose published numbers the
owner allows (2026-12-22); no Imperial code, text or art was opened.

The design was brought into line with those answers on the same day. Its judgement calls are listed in section 14 of that
file. One of them needs the owner: answer 8 gives the chance of a hacking explosion but not its strength, so a small blast
without hull damage is set as a provisional value in the settings.

### Step 1, foundation: judgement calls (2026-12-24)

Step 1 gives every character a skill record and its finished numbers. No activity uses them yet.

- The four levels are fixed in code, their names are in the locale file and their numbers in `skill_effects.yml`. An
  effect is shown in the character window only once it is marked `inUse`, so the window promises nothing the game does
  not do yet. The chat line at the start of a job is already sent.
- Penalties are off until the crew of a round has been looked at for the first time. The two-look rule applies after
  that; a changed setting counts at once.
- Crew are connected players whose own living body joined in a job marked `crew`: no cyborg, AI, visitor or response
  team. A level borrowed through a job move is only Familiar and never makes a specialist.
- An abductee is an antagonist role in the code but a victim in play, so being picked as one gives no hidden training.
  The hidden training ends when the last antagonist role is removed.
- A character without a job set, such as an operative, counts as Familiar in everything besides the hidden training.
- `skills_reset` restores the starting set and the lessons. It does not undo a job move or hidden training.
- The settings for the hacking blast exist but do nothing until the hacking step; the strength is still the owner's call.

### Steps 2 and 3, timed work and surgery: judgement calls (2026-12-25)

Timed work changes its length in one place, by an explicit list of action types
(`SharedCrewSkillsSystem.TimedWork.cs`). An action that is not on the list is never touched. Surgery uses the better of
the job's own speed and the skill, never both.

- Building means a construction step that leads away from the start of its graph. Steps that also lead away but pry or
  wreck something (cutting a fence, prying up a conveyor, prying plating off an airlock) get no bonus. The one real
  building step lost to this is the prying step of the blast door.
- On a marked engine or atmospherics machine Station Systems replaces Workmanship. Taking such a machine apart or
  unanchoring it has the penalty and no bonus. Marked are pipes, everything with pipe layers, gas miners, portable
  scrubbers, space heaters, air sensors, the particle accelerator, the antimatter engine and the thermoelectric engine.
  Gas canisters, air alarms and the parts of the singularity and tesla engines other than the accelerator are not.
- Repairing yourself, as a synthetic can, counts as Workmanship: the table gives repairs no condition.
- A patient for an injection is someone else who is down, critical, dead or on a medical bed, stasis bed or operating
  table. Healing items for synthetics have their own action and are not affected.
- Slicing counts for anything edible, small animals included. Large bodies count on the spike only, and only when dead.
- Rolling dough and similar crafting through construction graphs is Workmanship, not Galley Craft.
- The line that explains a penalty comes when the action starts, at most every 30 seconds for each skill.
- The sparks of a welder now last as long as the action, whatever shortens or lengthens it.
- A skill that is only partly in use says so in the character window, and the guide page names examples (cooking,
  harvesting, making pills, cutting wires). The line goes away by itself once every effect of the skill is `inUse`. The
  skill descriptions name the whole of the agreed work; the effect line of Galley Craft leaves cooking out until the
  microwave uses the skill.
- The agreed penalty texts name a handbook and a trained colleague as teachers. Neither can teach before step 8, so
  until then the texts only say what the penalty does, and the window does not show the lessons left. Step 8 puts both
  back.

### Step 4, guns: judgement calls (2026-12-25)

- The penalty is for real guns that are carried or mounted on a mech. Guns of ships, turrets, and creatures that shoot by
  themselves have none, whoever fires them.
- Besides the exemptions of the design (mining tools, anomaly particle guns, grappling guns, syringe guns, water guns,
  toys) these have none either, because they are not real guns: spray nozzles, the resin launcher, the particle
  decelerator, the nail gun, pie and pneumatic cannons, wands and staves, crushers, and the melee weapons that can
  also shoot (holy claymore, Terminus, cosmic scythe). They carry the marker `CrewSkillToolGun`.
- The cap gun that is loaded with real bullets (`RevolverCapGunFake`) counts as a real gun, although it is based on the
  toy. The harmless cap gun has no penalty.
- Disablers, tasers, energy crossbows, dart guns, flare guns and launchers do count as real guns.
- The line that explains the penalty comes with a shot, at most every 30 seconds, and not for a gun that never strays.
- Bows have the penalty and the nail gun does not (owner, 2026-12-25).

### Step 5, shuttles and mechs: judgement calls (2026-12-25)

- The skill changes how strongly a shuttle pushes, turns and brakes. Its top speed stays the same for everyone.
- A shuttle flown from a remote console uses the skill of the person at that console.
- A mech changes its walking speed only. Drifting without gravity and the time to climb in stay as they were.
- The line that explains the penalty comes when an Unfamiliar pilot steers a shuttle (not when they only look at the
  console) and when they get into a mech, or when their skills change while they sit in one. It comes at most every 30
  seconds, as for the other skills.

### Step 6, machines: judgement calls (2026-12-25)

- The work of a machine counts for whoever pressed its button. A microwave started by a signal and a grinder in auto mode
  take the normal time.
- The microwave is faster only when it cooks a recipe. Heating something without one always takes the time that was set,
  because a shorter time would heat it less.
- The grinder sounds higher when it is faster, as an upgraded one already does.
- The waste is 10% of what goes into the pills or the bottle, taken from the same source, or whatever is left there. The
  line that explains it comes only when something was really wasted.
- The chance for an extra item is rolled once for each harvest and gives at most one item. A harvest that gives nothing
  stays empty, and a plant that harvests itself gives the normal number.
- The artifact loses the same for everyone; only the credited points change. The console shows the bonus on a line of its
  own. Its "Total Research" had always said 0 and now says what is credited.
- The line for Compounding now names the waste as well as the slowness.
- The effect line of Galley Craft names cooking again, which steps 2 and 3 had left out.

### Step 7, hacking mishaps and engine controls: judgement calls (2026-12-25)

- A mishap follows every successful cut or pulse with a tool, whatever the wire does, and on everything with wires: doors,
  machines, bombs, synthetics. When the wire destroys the thing, nothing more happens.
- A door that is open bolts open. The explosion counts at the place of the thing with the wires.
- If the explosion is switched off by its setting, its 10% become "nothing happens". They do not become bolts.
- With a strength above 1 the chances can add up to more than 100%. The emag and the explosion then keep theirs.
- The emag result does what a real emag or access breaker would do at that moment, with sparks if it does something at
  once. An airlock without power stays shut, but loses its access list like with a real access breaker, so anyone can use
  it once the power is back. On the console of a docked emergency shuttle it starts the 10 seconds of a real emag, and the
  shuttle leaves early if the person stands still for them. The admin log then says that nothing happened at once.
- Within a quarter of a second after a cut, further cuts by the same person can bolt or shock with the usual 60%, but
  cannot explode or act like an emag. Nobody is that fast by hand. It stops a modified client from sending hundreds of cuts
  at once, which would add up to one large explosion and an almost certain emag.
- The line that explains the penalty says that cutting and pulsing can go wrong. It already comes when an Unfamiliar
  person opens the panel, at most every 30 seconds.
- The engine warning comes at every first press and not only every 30 seconds, because it explains why nothing opened. It
  is kept for one engine at a time. Within its ten seconds the window can be closed and opened again without another.
- A particle accelerator without power warns first and says on the second press that it has no power. Its wires panel has
  no warning of its own.
- **Open question:** the strength of the explosion (4 in total, at most 2 on a tile) is provisional. The design expected at
  most 30 damage. Measured on a human: about 45 on the exact tile, because Goob's `explosion.vital_multiplier` (1.5) also
  counts, 11 beside a machine, and none beside a closed airlock, which takes the 30 itself.

### Step 8, lessons and handbooks: judgement calls (2026-12-25)

- A bookshelf holds a handbook in one case out of five, any of the eleven with the same chance. The design gives no
  number. **Open question:** is that the right chance?
- The handbooks crate costs 1,000, like the other book crate of cargo (the guidebooks crate costs 1,300).
- The handbooks of the four everyday skills exist, but nobody starts below Familiar in those, so they teach nothing unless
  an administrator lowered a level. The Librarian's three handbooks are always different ones, of any skill.
- Everything goes by the character's own visible level: a level borrowed from a job move is no step taken, and hidden
  training neither lets anyone teach nor shows in a lesson.
- A pupil has 30 seconds to answer. The question is always asked, and for a useless lesson it says why and cannot be
  accepted, so the teacher cannot tell the cases apart by how fast the answer comes. For someone who refuses all lessons
  the neutral line comes after 3 to 8 seconds.
- "Teach..." is shown only for people who are connected, awake and not cuffed, because everyone can see that anyway.
  Animals and other bodies that do not show a missing player when examined are never offered a lesson: the menu would
  otherwise tell a changeling in animal form, or any other player, from the animals around it.
- One offer at a time for each pupil; the minute between offers counts from the offer, whatever comes of it.
- The teacher's player must be connected and in that body for the whole lesson, like the pupil's. A lesson ends at once
  when the teacher's body is gone or turned into something else. Studying ends when another mind takes over the body.
- Being hurt interrupts studying, not a taught lesson. Side by side means the same tile or one that touches it, corners
  included. Skills, tools and body parts do not change the time of a lesson.
- "Refuse all lessons" cannot be taken back by the player. `skills_reset` clears it, and the waiting time too.
- The round-end line names everyone who shares the highest number. It is left out when nobody taught.
- Job moves come from the crew ledger and the ID card console alike. The person gets no extra chat line about skills: the
  message about the move is there already, and the Skills window shows the new levels. A move to a job without skills
  (a cyborg's) lends nothing.
- A borrowed level looks like any other Familiar in the window. A lesson counts from the own level, so the first lesson in
  a borrowed skill leads to Familiar, which then stays after the job.

### Step 9, apprentices: judgement calls (2026-12-25)

- Which work a colleague helps with is a mark in `skill_effects.yml` (`apprentices: true`): work on engine and atmospherics
  machines, mixing and grinding by hand, and lab work. There is no setting for it, because the design lists none.
- The penalty is only lifted, never turned into a bonus. It counts when the work starts: a colleague who leaves halfway
  does not make it longer, and one who arrives does not make it shorter.
- "Right next to" is the same rule as for lessons: the same tile or one that touches it, corners included. A wall or
  window between the two does not matter, because the design speaks of tiles only.
- Anyone visibly trained helps, whether they belong to the crew or not. Their player must be connected and in that body: an
  empty body or one whose player looks through a drone does not count.
- Somebody inside a locker, a mech or another container does not help and is not helped. Someone in hiding would
  otherwise be noticed. For the same reason nobody helps while disguised by a chameleon projector, while any cloak works
  on them (also when it is hardly noticeable at that moment), or in the body of an animal.
- The server looks once a second, as designed, so the first second beside a colleague can still have the penalty.
- The Skills window then says that someone right next to you is trained, without a name. There is no popup.

### Solved: the explosion after spawning (2026-12-25)

- In a few test runs something exploded shortly after the test crew spawned and killed them. The source was the plasma
  internals tank that plasmamen start with: 1.5 litres at 1,667 kPa, over its limit of 1,520 kPa, so it burst after a few
  seconds, in the real game too. It now holds the same plasma in 2.5 litres, like the double tanks of the other gases
  (1,000 kPa). `GasTankPressureTest` checks every tank.

## Warnings clean-up and engine: owner's answers (2026-12-24)

- The clean-up starts right after the first part of job skills, before the guns step. Warnings are fixed, not hidden.
- The engine goes from 299.2.1 to 299.3.1 first, as its own step with the whole test suite.
- Engine warnings that remain are left to official. No engine fork.
- Starting point, from the owner's release log without repeats: 2,432 warnings. Ours 10, Goob and other forks 1,436,
  official 841, engine 145.
- YamlDotNet needs 18.1.2 or newer; the engine still pins 18.1.0, so our own projects set it themselves.
  The server and the launcher load the engine's copy, so only an engine update removes that one for good.

### Engine 299.3.1 (2026-12-24)

- Whole test suite on the new engine: 7,024 passed, 1 failed, 4 skipped as before.
- The failure was not the engine: `TestEventScheduler("ParadoxCloneSpawn")` gave its only player a random species, and
  an IPC is never an antagonist target (Goob), so the event ended itself. The test now makes sure there is a target;
  checked by forcing the IPC case.

### Warnings clean-up (2026-12-25)

- Warnings in our own projects went from 2,261 to about 200. No warning was hidden and no test was weakened.
- Left: about 160 from the old status effect system (next step), and 38 that need a redesign or a data change: solutions
  looked up by name (9), old storage fill data (8), `Component.Owner` (4), font prototypes (4), async do-afters (3),
  station records selection (3), missing base calls (4) and never-filled fields (2) that are probably real bugs, a custom
  body serializer (1). Engine warnings are left to official.
- UI clean-up code moved from `Dispose` to entering and leaving the UI tree. Two faults found in review were fixed:
  icons in old chat lines, and preview characters left behind by the escape menu's character window.
- Checks: 6,587 tests of the main suite, 282 merit tests, then after joining the newer work 156 random events and 503
  tests around the overlap; YAML linter clean. The windows were checked by reading, not in a running client.
- Bugs that were there before are listed in `Docs/older-bugs-found.md`.


## Old status effect system removed (2026-12-25)

Goob and official code used two status effect systems side by side. The old one gave about 160 warnings and is now
deleted; everything uses official's new one. The aim was that nothing plays differently.

- `StatusEffectReceiver` on a mob holds the list of effects it can get, as the old component did. The converted effects are
  `GraveShiftStatusEffect...` in `Resources/Prototypes/_GraveShift/StatusEffects/`, and code names them through
  `TimedStatusEffects`. Effects that did nothing before still do nothing.
- Durations, refreshing, adding, immunity and the alert's cooldown were compared with the old system and kept. Two marked lines
  in official's `StatusEffectsSystem` keep a converted effect that is renewed at the moment it ends.
- **Changed on purpose:** cloning someone during a timed effect no longer stops that effect's component being cloned for
  everyone for the rest of the round; the guidebook reads "adrenaline" where it showed a raw key; shocks and jitter
  with a duration of zero no longer start an effect (damage is unchanged).
- Handlers that could never run were removed. What they were meant to do is in `Docs/older-bugs-found.md`.
- One voice test failed because the previous test's radio sound was still arriving; the tests now wait for it to end.

## Meson goggles tint (2026-12-25)

- The green tint is Goob's and comes on with the scanner. Owner: "make it a player setting".
- Built as a checkbox in the Accessibility tab, on by default; without it the goggles still scan (`graveshift.goggle_tint`).

## Merit-based jobs (2026-12-24)

Not yet play-tested in a running game.

Owner's decisions:

- Every job needs standing points or is open to everyone. No job asks for playtime, the unused ones included.
- The numbers come from the public wiki table. The owner's own: Virologist Medical 110, Shaft Miner open to everyone,
  Nanotrasen Representative Command 150 and the command exam.
- Open: Passenger, the four assistants, Cargo Technician, Shaft Miner, every Service job except Head of Personnel, and
  Psychologist, Reporter, Tram Driver and Radio Host. The number of places on each station did not change.
- Playtime for antagonist roles, ghost roles and starting items stays.
- A job with several places is open to everyone until three ready players qualify for it.
- The Service Record always shows the Exams section with every exam, the jobs each is for and either the start button,
  "passed", the wait or exactly what is missing. Who may sit an exam did not change.
- The page got too long, so the exams are a drop-down that starts closed. Its heading says how many are passed and how
  many can be taken now. The result of the last attempt stays in sight below it.
- New icon for the Service Record: the personnel file. The Crew Ledger keeps its icon.

The numbers and the three are in `Resources/Prototypes/_GraveShift/Merits/rules.yml` (`gates`, `qualifiedToLock`).

Judgement calls made while building. Say so if any should be different.

| Call | Chosen |
|---|---|
| Two places | Both must be claimed by qualified players: the limit is three or the number of places, whichever is lower |
| What counts as a place | The most a job can have at round start, all stations added up (second number in the station's list) |
| Players of a job that stays open | They count for their next job, so their points are not wasted. Jobs are given up one at a time, the one with the fewest interested players first. At the end each is tried again and put on points if every job still reaches its number |
| Late join | The decision of the round start stands. A job that was open stays open to late joiners; one on points shows what is missing |
| Order of the jobs | Heads, station AI, Nanotrasen Representative and Blueshield Officer, then by department, Cyborg last |
| "Next job" line | A job counts only for the department it asks the most points of, so 0 Medical points show Medical Doctor and not Captain |
| Mark "(lacks the points)" for a department head | Speaks of their own department's points only. Otherwise the Brigmedic would tell a Head of Security about Medical points |
| Crew Ledger moves | Unchanged: a job may be given to someone without its points, and the list marks it |
| Age and species rules | Kept: 21 years for Blueshield Officer and Nanotrasen Representative, no Felinids in the ten jobs that had that rule |
| Official `Reduced` requirement set | Kept as an empty entry, because it only gave the Captain hours back |
| `GraveShiftMeritHeads` and `graveshift.merits.replace_hours` | Removed. A server config that still names them must drop those lines |
| Closest job of an exam | The one with the fewest points missing in total |
| Exam that cannot be taken yet | The start button stays, switched off, with the reason as its tooltip. Someone who must wait and also lacks points is told both |

Tests that changed what they expect: `MeritExamTest` and `MeritClientTest` asserted that an exam is hidden until it can
be taken; they now assert that all are listed and only the right ones can be started. The test for a player who cannot
be given a job uses the age rule, since no job has a playtime rule any more.

## NanoChat contact list and calls (2026-12-24)

Not yet play-tested in a running game. Design and all judgement calls: `Docs/Designs/nanochat-calls.md`.

Owner's decisions:

- NanoChat lists everyone by itself, with only name and job title. Antagonist titles are never shown. The button to hide
  yourself stays, and so does the private text chat.
- A call button works while the common radio channel works.
- Like a phone: only you hear the other person, people beside you still hear your own voice.
- Without a microphone, or with voice chat off, the call still connects and what is typed in normal chat reaches the
  other person as call text.

Told to the owner and open to change: dead people stay listed, custom titles show as typed, agent cards are listed like
crew, ringing stops after 30 seconds, and speech on the radio key stays out of the call.

## Obsolete solutions, construction and criminal records code (2026-12-25)

Not decided by the owner yet. Official has no replacement for any of the three, so these are our own.

| Call | Chosen |
|---|---|
| Solutions created by name | Created from solution prototypes (`_GraveShift/Entities/Objects/solutions.yml`). Things that can be eaten or are filled at random list their solution themselves |
| Old `SolutionContainerManager` data | Still read, and official's obsolete mark stays, so one compiler warning about it is left. 138 prototypes and some station maps use the old format. Removing the warning means moving those prototypes to the new format. For 25 things (mice, the syndicate cigarette, and the organs of cake cats, bread dogs and banana people) the old data currently hides a newer list, so moving them needs an answer to which of the two is right. Converted since then, see "Answers of 2026-12-25 as built" |
| Crafting and starting a structure | An ordinary do-after with an event in place of the awaited one. Skills still do not change its length, as before |
| Admin ghosts and others whose actions take no time | Crafting now finishes at once. Before, it never finished |
| Criminal records console | The selected person is shown at once instead of after the server's answer. The selection is still shared by everyone at the console |

## Old container fills moved to entity tables (2026-12-25)

Not decided by the owner yet. 144 containers and 54 use-in-hand items now use official's `EntityTableContainerFill` and
`SpawnTableOnUse`, with the same items, amounts and chances as before.

| Call | Chosen |
|---|---|
| Unwrapping a lollypop, lunacake, mochicake or mooncake | Only the snack goes in the hand, as before (`pickupLastOnly`, our small addition to official's component) |
| Order of the items in bags, boxes and belts | Written largest first, the order the old code put them in |
| `StorageFill` in the Barratry and wizard den map files | Still read, by a small component of ours, until those maps are saved without it |

## Other results of clearing the compiler warnings (2026-12-25)

Not decided by the owner yet.

| Call | Chosen |
|---|---|
| Abductor console, abductor camera console and the wraith's Defile reagent list | The windows were never marked as open, so the close calls in them did nothing. Now the window closes after teleporting, completing an experiment, or picking a beacon or reagent, and an open abductor window follows changes such as a new target |
| Codeword papers on maps that load before the round, such as the registry at Central Command | Still say "no known codewords" (or list fake words) for the whole round. Only the log warning is gone. Showing the round's real codewords there would let Central Command recognise traitors, so that is the owner's choice |

## Errors and warnings in the server log (2026-12-25)

Collected from four rounds on Box, Cog, Origin and Delta with one server and one client, and checked again on Delta.

- Fixed: ore veins without room (71,570 lines; now one line per piece or chunk, the ore itself is unchanged), old decal parts
  removed while starting, codewords asked for too early, the jammer's excluded frequencies not reaching clients.
- 112 missing texts added. 40 are texts official removed while kept Goob code still asks for them; 72 never existed and
  have our own short wording (`added.ftl`): voice names, emotes, antagonist roles, Central Command jobs, windows, popups.
- Map faults are listed in `Docs/map-faults.md` for the owner; no map file was changed.
- Not fixed: the rat king event has no cost for the Dynamic mode (see `Docs/pending-decisions.md`), and one warning about the pet
  Paperwork when a map is deleted, seen once.
- Two warnings were left in our own projects at that time: the old solution format and `CosmicGlyphSystem`. Both have an answer below.
- Warnings now stop a Release build in our own projects, with official's list of exceptions. Checked: a
  full build, a test warning that did stop the build, packaging for Linux and Windows, and starting the Linux package.

## Owner's answers of 2026-12-25

| Question | Answer |
|---|---|
| Voice on the Common channel | On by default |
| Second talk key | We pick a free key as its default. Later the same day: also Alt+M (M is the primary talk key), beside Mouse 4 |
| Explosion of a hacking mishap | Stays as built |
| Untrained penalty for bows and the nail gun | Bows yes, nail gun no |
| Skill handbooks: one filled bookshelf in five, crate for 1,000 | Keep |
| Stun protections that never worked (Hulk, Rust heretic, Spellblade shield, Realignment) and Ninjutsu's Dirty Kill | Repair all |
| Wraith's Haunt | Flashes everyone nearby |
| Older bugs | Fix the changeling screech, the floor decals of Lavaland ruins, the outer clothing penalty popup and the clown car animation |
| Cosmic glyph: how many cultists it needs | Shown on examine to cult members only |
| Old solution format | Convert; where two lists differ, the newer one wins (syndicate cigarette: 15 nicotine, no omnizine) |
| Traitor codewords at Central Command | The real ones, sent by fax to Central Command only, at a random moment 30 to 40 minutes into the round |
| Rat king event in the Dynamic mode | Cost 10 |
| Mime assassin | Gets both implants (freedom and death acidifier) |
| Admin help on Discord | Bring back official's links to earlier messages |
| Admin help window, name links | Only words of four letters or more |
| Abductor and wraith windows closing after a choice, admin ghosts finishing crafting at once | Keep both |
| Dart monkey cube | Gets its unwrap sound |
| Engine crash report | Not posted |
| What comes next | Voice step 3, the disguiser, without waiting for the play-test of the panel |

## Answers of 2026-12-25 as built

The syndicate cigarette, the mice, the clown car, the name links, the glyph and the derelict cyborgs changed again the same
day: see "Second round as built" at the end of this file.

What was built from the table above, and the calls made on the way. Not yet looked at in a running game with players.

Checked: the Release build, the YAML linter, the tests that these changes can affect, and one server round on Box without
players, whose log had no errors. In that round the codeword fax, moved forward to the second minute, was printed once by a fax
machine on the real Central Command map. Not checked: links against the real Discord, and the full test suite.

Players and antagonists:

| Subject | As built |
|---|---|
| Bows | Shots of untrained people stray 30% wider, as with guns. The nail gun, tools and toys stay as before |
| Hulk, Rust heretic standing on rust, Realignment | Stop stuns, paralysis and knockdowns. Lying down on purpose and falling from loss of power still work |
| Spellblade shield | Stops stuns and paralysis, but not a plain knockdown, slipping, or the delayed knockdown of the blueshield's mace: it was written against stuns only |
| Rust Charge | Stops every kind of falling, but not stuns. A fall that it stops no longer turns into a stun |
| Becoming immune while stunned | The stun runs on but cannot get longer. Realignment is the exception: it ends a running stun |
| Dirty Kill | Stuns a target who is already down for 7 seconds (its existing number), but no longer than the knockdown has left. It adds no knockdown, so nobody can be kept down forever |
| Haunt | Flashes everyone with eyes within its old range of 3 tiles, except the wraith. Flash protection does not help, as before |
| Changeling screech | Shakes the screens of the players nearby, not the changeling's own. All three meaty sounds can play |
| Cosmic glyph | Only cult members see how many people it needs; crew and ghosts do not |
| Outer clothing penalty | The message shows only if the clothing did damage |
| Clown car | Switching fire mode plays the fold-out or fold-in animation and the two sounds the car already had, and it folds in when the driver leaves. No button for it has ever existed and none was added, so players do not see it yet |
| Mime assassin | Starts with the freedom and death acidifier implants. It was the only role that named the injecting tools instead of the implants |
| Dart monkey cube | Makes the unwrap sound |
| Rat king event | Costs 10 in the Dynamic mode and can be chosen there. The derelict cyborg event has a related fault and still cannot be chosen: it is a list inside the list, whose price is not read. Official has the same |

Server, voice and admin:

| Subject | As built |
|---|---|
| Voice on Common | On by default. Goob's own presets goobSigma and goobDiadem still switch it off. A server whose own config file says `radio_common = false` keeps it off |
| Second talk key | Alt+M (M alone is the primary channel), and also Mouse 4, a button on the side of the mouse: no other default uses either, and the mouse button can be held while moving and aiming. The panel shows and changes the first one. A key that a player already set stays |
| Codeword fax | One stamped paper at a random moment 30 to 40 minutes in, to one `FaxMachineCentcom` on Central Command's own grid (some stations and shuttles have that machine too). Nothing goes over the fax network. It is tried once per round, and also sent in rounds without traitors, so it does not tell whether there are any. Settings: `graveshift.codeword_fax.enabled`, `.min_minutes`, `.max_minutes` |
| Codeword registry paper | Says that the words follow by fax. With the fax switched off it keeps the old text. Papers with made-up words are unchanged |
| Admin help on Discord | All three links are back, also for a custom address that answers like Discord. Otherwise messages go out without links and a warning is logged. A failed or late answer from Discord no longer costs other players their links or stops the relay for a player, and after a change of the address nothing links to the old one. Webhook addresses are taken out of server answers before those are logged |
| Admin help window, name links | Words shorter than `ahelp.quick_info_start_word_size` (4) start no link. The links are not shown at all today, because nothing calls official's code for them; switching them on is a follow-up |

Old solution format:

- All 138 prototypes use the new format. Compared with inheritance resolved, exactly 25 things changed what they hold, all by
  the answer that the newer list wins:

| Thing | Before | Now |
|---|---|---|
| Syndicate cigarette | 10 nicotine and 30 omnizine, 5 more omnizine when ground | 15 nicotine |
| 10 mice | 3 uncooked protein, 3 mouse bites | 15 uncooked protein |
| Cancer mouse | 5 uncooked protein, 10 uranium | The same, with more room (30 instead of 15) |
| 4 cake cat organs | 5 uncooked protein | 7.5 nutriment, 1.25 vitamin, 1.25 sugar |
| 4 bread dog organs | 5 uncooked protein | 12.5 nutriment, 1.25 protein |
| 5 banana people organs | 5 uncooked protein | 8 nutriment, 2 vitamin, 5 banana juice |

- Maps were not changed. 15 map files still have the old data, which our small `MapSolutionsComponent` reads under the old name.
  Official's obsolete component and its loader are deleted; if a later merge brings a conflict in those two files, keep them
  deleted. No CS0612 warning is left in our own projects.
- The old loader emptied a container whose saved liquid had the same name as the one of its prototype. Ours copies the liquid
  first, so such containers on maps now load full.
- Things that only had the old format now also count in the chemistry guide's list of what can be ground, and in prices worked
  out from prototypes.

The floor decals of Lavaland ruins are now copied to the planet together with the tiles. Older faults that were
found on the way and left alone are in `Docs/older-bugs-found.md`; the questions for the owner are in `Docs/pending-decisions.md`.

## Second round of answers of 2026-12-25

| Question | Owner's answer |
|---|---|
| Syndicate cigarettes | Official's mix: 10 nicotine and 20 omnizine |
| Clickable player names in the admin help window | Switch them on, only for words of 4 letters or more |
| Clown car cannon | Add a button for the driver that folds it out and in, only for show |
| Derelict cyborg event in Dynamic mode | Repair it, so that it can be chosen; its cost of 45 stays |
| Rat king event | Keep the difference: 15 players in Dynamic, 30 in the other modes |
| Haunt | Flash protection does not help against it |
| Cosmic glyph | A cult leader who is alone sees the real, lower number |
| Mice | Put the 3 mouse bites back, beside the 15 protein |

### Second round as built (2026-12-25)

Checked: the Release build, the YAML linter and the tests that these changes can affect. The name links, the info popup, the
player's view without links and the clown car's button were also looked at in a running game. Not checked: the full test suite, the
real Discord, and the Dynamic chances in real rounds.

Data and antagonists:

| Subject | As built |
|---|---|
| Syndicate cigarettes | 10 nicotine and 20 omnizine, as official has it, in a cigarette with room for 30 (Goob's others have room for 25). Smoked at the usual speed it lasts about 10 minutes. Grinding gives 10 and only 5, Goob's limit, so a pack cannot be turned into a cheap bottle of healing |
| Who gets them | The syndicate pack and the blueshield's pack, which inherits its contents. Syndicate monkeys and kobolds also start with one such cigarette in the mouth (`SyndicateOperativeGearMonkey`). The text and the price of 5 telecrystals are unchanged |
| Mice | 15 uncooked protein and 3 mouse bites, room for 30. Exactly the ten mice that had bites before; the cancer mouse never had any |
| Derelict cyborgs in Dynamic | Two checks could not read a list inside the list: the price and "once per round". Both now can, and so does the check for the delay between runs, which had the same fault |
| Price of a list | That of its most expensive entry, so Dynamic can always pay for what it picks. All six cyborg events cost 45 |
| "Once per round" for a list | A list counts as one rule: all runs of its entries together. An event that ends itself at once, because there is no station to come to, does not count, as with every other event |
| Limits of the cyborg entry | Unchanged: weight 25, 20 players, 30 minutes. The hostile assault cyborg is one of the six (15 parts in 100), as in the other modes. Goob's separate syndicate cyborg event keeps its own limit, so a round can have one of each |
| Rat king, Haunt | Unchanged, as answered |
| Cosmic glyph | Starting and examining a glyph ask one shared function (`GetRequiredCultists`). Only a leader with the game's own mark for being alone sees the lower number. The mark goes away when somebody joins the cult, and a glyph started with the lower number counts as a full success, with its success effect and damage In practice this is the Glyph of Truth: 2 instead of 3 |

The cyborg list is the only entry in the game data that uses these checks on a list, so no other event is new in Dynamic rounds.
Each time Dynamic picks an event after 30 minutes with 20 or more players, every other midround entry now has a smaller share.
Worked out from the weights, with enough budget and before any once-per-round event has run:

| Situation | Derelict cyborgs | Every other entry keeps |
|---|---|---|
| 20 players, 30 to 45 minutes | about 11% | about 89% of its earlier chance |
| 20 players, 45 to 50 minutes | about 10% | about 90% |
| 50 players, after 50 minutes | about 7% | about 93% |

Admin help window:

| Subject | As built |
|---|---|
| The link | Official's: the name in bold and a small "(?)" after it, which opens the info popup with its links to the player panel, a message and following. In messages from players, admins and Discord |
| Who gets links | Only admins with the admin help right at the moment of sending. Players get the same text as before, the server refuses their requests for the popup, and the Discord relay has no links |
| Which words | A link starts at a word of at least 4 letters (`ahelp.quick_info_start_word_size`). Further words of the same name may be shorter, as in official |
| Markup | Typed markup stays plain text. Sender names, Discord role names and admin titles are now plain text too, so colours put into a title on purpose no longer work in this window |
| Order and waiting | Names are looked up beside the game. Messages to admins wait in a queue, so they stay in order, at most 1 second; after that a message goes out without links |
| Number in the link | The one that clients know the player's body by. Official put the server's own number there |

Clown car:

| Subject | As built |
|---|---|
| Button | "Fold cannon", with the text "Fold the car's cannon out or in. It is only for show." The icon is the car with its cannon out. It uses the existing animation and sounds and changes nothing else |
| Wait | 3 seconds; the animation takes 1.8. The car keeps the button, so getting out and in again does not skip the wait |
| Who has it | Only the driver of a car with its key (a bike horn) in. It goes away when the driver gets out, the key is taken or the car breaks; an unfolded cannon then folds in with its sound |
| Getting into the seat | Found while looking at it in the game: a clown who dragged themselves onto the car landed in the back and could not drive, because two systems answered the drag in no fixed order. The seat now goes first (one line in `SharedBuckleSystem.Interaction.cs`); everybody else still lands in the back. The clown car is the only thing with both a seat and such a container |

Older faults that were found on the way and left alone are in `Docs/older-bugs-found.md`; the questions for the owner are in
`Docs/pending-decisions.md`.

### Answers to the questions from the second round (2026-12-25)

| Question | Owner's answer |
|---|---|
| Omnizine from grinding a syndicate cigarette | Goob's limit is back: 5 per cigarette, 50 per pack |
| The blueshield's pack has the same cigarettes | Fine |
| The hostile syndicate cyborg in the derelict list, in Dynamic rounds | Stays |
| One cyborg from that list and Goob's separate one in the same round | Fine |
| Wait between two presses of the clown car's cannon button | 3 seconds |
| A lone leader's Glyph of Truth played its failure sound and did no damage | It counts as a full success |
| A leader who was alone once kept the lower number for the round | It ends when somebody joins the cult |

The grinder uses a second solution in the cigarette (`SolutionCigaretteSyndicateGround`), so a cigarette that is partly smoked
still grinds to the full 10 and 5, as it did in Goob.

## Voice disguiser: answers and choices (2026-12-25)

Built and tested, not yet heard with a real microphone. What it does: "Step 3 as built" in `Docs/Designs/voice-and-exam-notes.md`.

The owner answered all of these on 2026-12-25; each is built that way:

| Question | Owner's answer |
|---|---|
| The identity mask implant also changes the examined name and a worn agent ID. Should disguiser radios do so too? | Implant yes, radios no |
| Does the implant start on or off? | Off, as a radio does (before, it worked at once) |
| Name others see when the player typed none | A made-up human name, not "Unknown" |
| Job icon beside a disguised name on the radio until one is picked | No ID |
| The Future key also carries the Syndicate channel. Does it give a disguiser? | Yes |
| Clicking a name in radio chat let ghosts follow the speaker. Should ghosts keep that? With it, they could find out who is disguised | No, only active admins can |
| Whom does a mute follow? | Only an admin's mute (`voicemute`) follows the player, through every character and disguise, until it is lifted or the server restarts. Everyone else mutes per name |
| Does the guide page keep the list of channels that carry a disguiser? | Yes |

Choices made on the way:

- The switch key has no default, because pressing it by accident would give the player away.
- The implant's own button is now called "Voice disguise settings" and opens the Headset channels panel.
- The button on the action bar needs two small methods in the official `ActionUIController`, to put it back in its place.
- A refused test is answered, and ending a test is never refused by the limit on requests.
- The guide page names the channels that carry a disguiser, so every player can read which headsets have one.
- In chat the colour of a name follows the name shown, for everybody, masked people included.
- Radio chat no longer tells any player's program which body spoke. Leaving it out for disguised people alone would have marked
  them. It also hides wearers of old masks better. Local chat still names the body, which is in view.
- The admin action Erase finds radio messages by a random number that each of them carries.
- A mask on a body that also has a disguiser uses the disguiser's voices, even while the disguiser is off. Otherwise the panel
  would name one voice while others hear another.
- A listener's mute and volume belong to a name, for everybody. They no longer carry over from the lobby to the character, or
  to the player's next character.

Older fault found on the way and repaired: erasing a player's messages could cause an error in other players' chat boxes, when
the only line left was the same as the last one shown.

Second older fault found and repaired: in the chat box, the words after a speaker's clickable name were missing on the first line
of a message. Goob's chat panel (`CustomRichTextEntry`) moved on by the link's set width, which official's name links do not have.
It now moves on by the measured width, as the engine's own panel does.

Older faults found on the way, not repaired:

- A tape recorder that is deleted while it records can cause an error in the client, because it plays its stop sound then.

## Rebrand to The Grave Yard Shift (2026-12-25)

The owner's answers:

| Question | Answer |
|---|---|
| Logo and style | Logo 1, "Last Light": the Y of Yard is a lighthouse. |
| How far the story goes | Name and key moments: menu, lobby, welcome text, round start and round end. Nanotrasen, jobs and stations keep their names. |
| Lobby pictures | Keep all but the Goob ones. Taken out: Goob Nukie, Grand Theft Goob, GoobWars and Bingle money spread. "Goob", the clown, stays. |
| Currency | Goob Coin becomes Grave Coin. Prices and balances don't change. |
| Goob's Christmas edition | Back to normal now: lobby pictures, lobby music, nuke music and daily messages. Christmas decorations on the maps stay, the owner edits maps. |
| Patron levels | Ember, Lantern, Floodlight, Beacon, Lighthouse. Perks, prices and prototype IDs don't change. |
| Maps | Back to the normal maps and names (Meta Station, Box Station), keeping the owner's own map changes. |
| Light or medium roleplay | Not decided: light, medium, or light on weekdays and medium at weekends. The rules name neither for now. |
| Changelog | Goob's tab stays, and a "Grave Yard Shift" tab comes first (`Resources/Changelog/GraveShift.yml`). |
| "Link Discord Account" button | Hidden until there is a bot. It shows again once `rmc.discord_account_linking_message_link` is set. |
| Links | Discord `https://discord.gg/G83hjqjx3x`. No website or Patreon yet. |

Chosen while building it:

- The source code link points to the owner's public repository, because the AGPL asks a server to offer its source to its players.
- The links and the window title are defaults in the code, so they work without a settings file. A server's own `server_config.toml` still wins.
- The Patreon news and its weekly pop-up stay hidden until `infolinks.patreon` is set (`PatreonLinkSet`).
- Goob's four dated news posts are no longer listed; one of them forbade tokens on a Goob server. Their texts are still in the project.
- The round end summary opens with "The light held" when anybody of the crew is alive, and with "The light went out" when nobody is.
  Working cyborgs count as alive, zombies as dead. Cryosleepers, Central Command and response teams are left out.
- `goob.window_title` has a fixed name now, so the lobby and the window don't follow `game.hostname`. Set or blank it on a
  second server with another name.
- Servers made from the old settings template have `github = ""`, `appeal = ""` and `hostname = "MyServer"` in their file, and
  those win. They have to be changed there.
- The daily messages are 32 of our own and Goob's 19 kind ones. Goob's 28 joke messages were taken out. They only show when `hub.use_dynamic_hostname` is on.
- Rules: only names and contact places changed. What the rules ask of players is still Goob's text.
- README, funding, issue and pull request templates and the code of conduct name this project. The pull request tick box that
  allowed Goob to relicense a contribution is gone, and so are Goob's
  policy text on AI contributions, its contributing section and its note about translations.
- The logo's lettering is drawn by hand as lines, so no font licence applies. Sources: `Resources/Textures/Logo/*.svg`.
- `discordRole` in `Patrons/tiers.yml` still holds Goob's role numbers. They need the owner's own when there is a Patreon.
- Some assets in the game are licensed for non-commercial use only. Check that before selling perks.

How the Christmas edition (`0aaa96d0d99`) was taken off the maps:

- Box, Meta, Central Command, the nuclear operatives' two planets and their shuttle, the trading outpost, the wizard's den, the
  mining outpost, the pocket dimension and the arena are the versions from just before it. On them the owner's floor tile clean-up was
  done again with the same rule (checked: on the Christmas versions the rule gives exactly the owner's result), and the fixes
  made since were kept: Box's turret, the arena's plant beds, the trading outpost's Central Command airlock, the wizard's
  communications computer and the nuclear operatives' station maps.
- Snowball has no Goob version without decorations, so only its Christmas trees and spawners for lights, tinsel and presents
  were taken out (377 objects). The owner's Brigmedic spawn point and locker are still there.
- Exo was not affected: the game uses the official map. Goob's decorated copy in `Maps/_Goobstation/exo.yml` isn't used.
- Core, Cog and Kettle only had their one tree swapped for another, and keep it.

## Owner's answers after the rebrand (2026-12-25)

| Question | Answer |
|---|---|
| Roleplay level | Light on weekdays and medium at weekends, as first planned. The rules page switches by day and the lobby tells players which level applies |
| Rules | A short summary of every rule first; the owner then says which to keep, change or drop. Until then the text stays Goob's |
| Rules, after the summary | Keep all rules as they are, except the minimum age: 18 instead of 16 (the owner, a little later). Wrong rule numbers inside the texts, the leftover note in core rule 4 and the two unused pages were pointed out and stay too. Only the line about the current roleplay level is added |
| Security warnings in Pow3r | Update its packages; if newer ones don't work with it, ask again |
| Character voices | Six answers, at the top of `Docs/Designs/character-voices-design.md`. The one that differs from the recommendation: every kind of mask and helmet gets its own sound |
| What comes next | More voice features: windows for handheld radios and intercoms, and voices for characters |
| Radio talk key | First answer: no default key. Later the same day: "can be the same as local talk as it will have the same effect". So the local key (N) also talks into a radio in the hands or an intercom whose window is open. Our choices: a worn or pocketed radio still needs the extra key, so that private talk doesn't go out by accident; during a NanoChat call the local key reaches both the call and the radio |
| Starting volume of handheld radio and intercom speakers | 50 %, heard as far as talking (about 10 tiles) |
| Security handheld radio | Starts on 135.9, the frequency of the Security headsets, instead of 133.0 |
| Speaker volume and typed radio messages | The volume counts for voices only |
| Station AI and an intercom's "Hold to talk" | Yes, as a later step; it needs its own rule because the AI has no body there |
| Intercom "Hold to talk" without air | No, like phones. A handheld radio's talk key does work in space |
| Closed doors and intercoms | A closed door keeps blocking a voice completely, as for typed speech |
| Intercom without power | Silent, for voices and for typed messages |
| Radio jammers after the frequency repair | They spare the Syndicate and Xenoborg channels, as their data always said |
| Goob's end-of-round pop-up about rule 15 | On, but only in medium roleplay rounds |
| Roleplay tag in the public server list | Changes with the level of the round |
## Roleplay level and Pow3r's packages (2026-12-25)

The owner's answers: light roleplay on weekdays and medium at weekends; Pow3r (a developer tool) gets newer packages.

How the roleplay level works:

- Settings: `graveshift.roleplay.level` (`light`, `medium` or `schedule`), `graveshift.roleplay.medium_start`, `medium_end` and
  `graveshift.roleplay.time_zone`, documented in `Resources/ConfigPresets/server_config.toml`. By default it is on schedule, medium
  from Friday 6 PM to Monday 12 AM, US Eastern time (the owner's times, 2026-12-27; it was all of Saturday and Sunday before).
- The server sets the level when the lobby of a new round opens (`RoleplayLevelSystem`). It stays until the round is over, and a
  changed setting counts from the next round. A lobby that opened on an empty server takes the date of when its first player comes
  in. After that the level stays, also when everyone leaves the lobby and comes back.
- Players see it in the lobby (with a tooltip), at the top of the rules, next to roleplay rule 15 (MRP Only), and in one chat line when a
  round starts. Admins also have the `roleplaylevel` command.
- A setting that cannot be read is logged as an error. An unknown time zone becomes UTC, an unknown level becomes the
  schedule, and a start or end that is not a day and a time becomes the usual one.
- The level is sent along with the rules message, so it is there before the pop-up opens. A new level never asks players to
  accept the rules again.
- Goob's round-end pop-up about rule 15 (`game.round_end_eorg_popup_enabled`, on by default since the owner's answer) stays away in light rounds, because the
  rule does not apply there.
- The status page that the public server list reads gets the tag `rp:low` or `rp:med` with the level (`RoleplayLevelSystem.ServerList.cs`).
  Roleplay tags in `hub.tags` are replaced, other tags stay.
- No rule was reworded. The unused `MRPRules` pages are still not shown.
- Discord announcement (the owner, 2026-12-27): with `discord.rp_update_webhook` set (the owner's name and
  section: new settings go into existing sections where possible), a message goes out when new rounds change
  between light and medium, also on an empty server (`RoleplayLevelSystem.Discord.cs`). Chosen while building it: it is sent when
  the time comes and not when the next round starts, it says so when the current round keeps its old level, it pings nobody, it shows the next change
  in the reader's own time zone, and a
  restart neither repeats nor misses it (the last announced level is in the server's data folder). A message that does not arrive
  is tried three times, five minutes apart. Server owners can write their own messages (`discord.rp_light_message`,
  `discord.rp_medium_message`; the owner, 2026-12-27), which may ping roles but not everyone.

Pow3r: Veldrid 4.8.0 brought in SharpDX 4.0.1, and that the .NET Core 1.0 packages with known vulnerabilities. Veldrid 4.9.0
uses Vortice in place of SharpDX. No project of the game uses Veldrid.
## Voice step 4a, handheld radios and intercoms (2026-12-25)

The owner decided on 2026-12-23 to bring the handheld radio and intercom windows over from their own other fork. What was
built is in `Docs/Designs/voice-and-exam-notes.md`, "Step 4a as built". Nobody has heard it with a real microphone yet.

Older faults found and repaired on the way:

- Written channel frequencies were read ten times too high (145.9 became 14590 instead of 1459). Radio jammers list the
  channels they spare by the right number, so they never matched and jammed the Syndicate and Xenoborg channels too.
- Voice over radio did not look at the frequency. Two handheld radios on different frequencies heard each other's voice.
- An intercom that changed its channel kept sending on the old frequency, and a speaker that was already on kept
  playing the old channel.
- The radio show's channel (145, now 145.0) and its two microphones were on different frequencies.
- Voice came out of a loudspeaker without power, where typed messages did not. This is only repaired for speakers that are marked as
  needing power. Intercoms are now marked too, by the owner's answer.
- The intercom window sent a channel choice several times.
- A changed client could retune an intercom with the messages of a handheld radio's window. They now only count from that window.

Chosen while building it:

| Topic | Choice |
|---|---|
| Range of a microphone | Its own range counts in a straight line. Walls, doors and detours take from how far the voice carries. Counted together, a door would have silenced every handheld radio |
| Several microphones on one frequency | The one that hears the voice best sends it. One that cannot send, such as near a jammer, leaves it to the next. If none can, the log still names the channel |
| Muffling through a door or window | Strong from 0.65 on (airlocks), light below (glass, windows) |
| Volume | 0 to 20 %: carries as far as a whisper, 20 % is as loud as before, and new devices start at 50 %. Above: as far as talking, from 70 % to full loudness. 0 is silent for voice |
| Several speakers near one listener | The loudest one is heard, not the nearest |
| Talk key | Works for a radio in a hand, worn or in a pocket, not in a bag. The switch of its microphone doesn't matter. An open intercom window comes before a radio |
| While the key is held | The channel that is always on and a NanoChat call don't get the voice, as with the radio keys. People nearby still hear it |
| Artifact that works as an intercom | Has the same window parts as an intercom |

The owner answered the open questions the same day; the answers are under "Owner's answers after the rebrand (2026-12-25)" and are
built in. The station AI's "Hold to talk" followed the same evening, see the last section.

## Character voices, server part (2026-12-25)

Steps 2, 4 and 5 of `Docs/Designs/character-voices-design.md`: the sound, the saved character, bodies, the server side of the
preview, the admin parts and the guide page. The character editor came after it, see the next section. Nobody has heard
these voices with a real microphone.

| Topic | Choice |
|---|---|
| How the voices sound | The owner listened to the samples (computer voice, 2026-12-25) and approved every ready-made voice, mask, helmet and species except Breathy. That one was made softer: of three new versions the owner chose C, warm with only a little breath |
| New characters | Start with the player's own voice and the touch of the species. The random button of the editor keeps the voice. Characters the server makes up have the touch too |
| Saved characters and old files | Characters saved before this, and character files without the field, keep the player's real voice: all numbers 0 and no touch of the species |
| Limits | 4 semitones of pitch and 3 of size, `voice.character_max_pitch` and `voice.character_max_formant`. A lowered limit counts at once and cuts a saved voice when the character is next loaded or saved. `voice.character_voices` switches everything off and keeps what players chose |
| What the owner can change without code | The ready-made voices and the list of species, in `Resources/Prototypes/_GraveShift/VoiceChat/`. How each touch sounds stays in code (`VoiceColouring`) |
| Kinds of masks and helmets | `VoiceCovering` on the base prototypes. Masks are cloth unless they are gas or plague masks, so breath and surgical masks are cloth. Headgear is a helmet unless it is a hood, a bandana, a gas mask or a soft costume head. Hard shells over the face count as helmets too: welding masks, the slasher, spring, boogeyman and hockey masks, the pumpkin, the cardborg. Open hats still do nothing |
| Items that only close by code | Without a kind, a mask sounds like cloth and headgear like a helmet |
| Coverings and disguises | What is worn also muffles a disguiser and built-in voices, as before. An old voice mask with a voice switched on adds nothing of its own |
| Old voice masks | The character's voice stays with "none", "radio" and "muffled"; the other voices replace it |
| IPCs and others with a built-in voice | The built-in voice wins, in the preview too |
| Bodies without a player's character | Ghost roles, animals, ghosts, the lobby, the AI and cyborgs have the real or the built-in voice |
| Copies | The voice goes wherever the looks are copied: clones, changelings, humanoid polymorphs, holograms. The wizard's mirror and scrambled DNA leave it; after a new species the mirror gives the touch of that species |
| Changes while talking | Another voice, species, body or disguise starts at once, with nothing left of the old one, not even its volume. A mask or megaphone blends in |
| Frames changed with an old voice | Dropped, in the round and in the lobby. A mask or helmet does not count, because it hides nobody. While a slider moves in a preview nothing is dropped either |
| Preview | Only in the lobby and only with voice chat on. 30 seconds in all, however often the voice is changed. A change that arrives after the end starts nothing: only the button does. The lobby and the voice of god don't get what the player says meanwhile |
| Recordings | Hold the real voice, as before, and a note of the character's voice that others heard. While disguised there is no such note. Files of the first two versions still read, and can be continued |
| Admin log | Joining with changed numbers is logged, in a deathmatch at every respawn. The touch of the species alone is not, nor are fighters in the Thunderdome and bodies that an admin spawns |
| `charactervoicereset` | For moderators. Until the round ends, the player has their real voice in every body, also one with someone else's voice, and so does everyone in a body with the voice of that player. A second time takes that back. The private preview is not affected |

To know:

- New characters have the touch of their species, and players can turn it off in the editor. Characters that exist
  already are not affected. The server can switch all of it off with `voice.character_voices`.
- With a changed pitch or size the voice comes about 36 ms later, and with push-to-talk the last 36 ms of a sentence are lost.
- The database needs a backup before the update, as always. The migration only adds columns.
- 40 people talking at the same time, all with everything switched on, took about a quarter of one core on the build machine. 40
  disguisers take about a fifth. This measures the sound alone, not the connections.

## Character voices, editor (2026-12-25)

Step 3 of `Docs/Designs/character-voices-design.md`: "Voice in voice chat" on the Identity tab of the character editor, and
listening to it.

| Topic | Choice |
|---|---|
| Name and place | "Voice in voice chat", under the barks. "Voice" above it stays the one for screams and laughs |
| Own mix | Shown as "Custom, from Gravelly", or just "Custom" if it came from the player's own voice. This button is always there, greyed out while a ready-made voice is chosen, so that the sliders do not move away from the mouse. The sliders only change pitch and size, so the other five numbers tell which ready-made voice it came from. Numbers that fit none, such as from a changed file, are shown as "Custom" |
| Sliders | Steps of 0.1. Voice size runs from small on the left to large on the right. Each has its own reset, back to the chosen voice. A slider whose limit on the server is 0 is hidden |
| Lowered limits | The editor shows the voice as far as it is allowed. The saved numbers only change when the player changes or saves the character |
| IPCs and others with a built-in voice | A note says so and the voices and sliders are greyed out. What was chosen is kept for another species. Listening still works and plays the built-in voice |
| Microphone while listening | Opens by itself, without the talk key: the editor may have the keyboard, and one hand is on the sliders. The voice page says that the microphone is open and that only the player hears it. With voice activation on the page nothing changes, it still waits for a voice |
| Nothing gets out afterwards | The page marks what it sends while the microphone is open for this. The server drops marked sound once the listening is over, also when the page hears of the end a little later. Someone who is still talking at the end keeps the mark until they pause, for at most 1.5 seconds, so that the lobby does not hear the rest of the sentence. The limit is there because noise could otherwise keep a player with voice activation unheard |
| Muted microphone | Stays muted, both by the button in the game and by the one on the page. The editor says so for the first; it cannot see the second, so when it hears only silence for the first 3 seconds, or for 10 seconds later on, it says to look there |
| Listening ends | With the Stop button, after 30 seconds, when the editor closes, another tab of it or another character is opened, the voice page closes, the player gets a body, or the server switches the voices off. Saving, importing and the random button go on with the new voice |
| Slider moves while listening | Sent at most every 0.3 seconds, because the server takes five requests in a second. The last value always goes out. If the server gets too many at once, such as after a hang, it keeps the last one and takes it when the second is over |
| End of a sentence with push-to-talk | Left as it is: with a changed pitch or size the last 36 ms are lost. Sending a little longer after the key is released is not safe, because the server decides by the key where the voice goes. The end of a sentence for the room could then go out on a radio channel that is always on |

To know:

- A voice page that was open before the update must be loaded again. Until then listening needs the talk key.
- Checked on a real PostgreSQL 16 server, the kind of database the owner uses (2026-12-25): every migration ran from an empty
  database, and the new one on a database with 20,000 characters, which came out unchanged and with the real voice. A backup
  made with `pg_dump` came back complete. A real client saved a changed voice, which was still there after a restart of
  server and client.
- Not tried with a real microphone.
- Seen on the way and older than this: the buttons of the lobby and the character editor are darker in some starts of the
  client than in others. Probably equally strong style rules win by chance, because `BaseStylesheet.Sheetlets.cs` goes through
  a set without an order. Repaired, see the next section.

## Dark lobby buttons, and the station AI on intercoms (2026-12-25)

The owner asked for both.

| Topic | Choice |
|---|---|
| Lobby buttons that were dark in some starts | Style rules that are equally strong now always load in the same order: the general styles first, then those of single windows, each by name. The lobby's own button colours therefore always win over the general ones |
| Station AI and "Hold to talk" | Works from its core on any intercom whose window it can open, with the button or the key for local talk. The intercom needs power, a channel, and whole microphone and AI wires. An AI in an intellicard is not connected |
| Air | Does not matter for the AI, because its voice comes over the wires. For people an intercom still needs air |
| Who else hears it | At first also people near the camera the AI looks through. The owner changed that, see the next section |

## The station AI and cyborgs on Binary (2026-12-25)

| Topic | Choice |
|---|---|
| People near the camera the AI looks through | Do not hear its voice any more (owner). The same goes for people beside its core |
| The AI's normal talking | Goes to the Binary voice channel (owner). A radio key, a channel that is always on, or an intercom it talks into takes its place. Typed speech is unchanged |
| What the AI hears | Always Binary, without using one of its two channels, plus everything near its core and its camera, as before |
| Cyborgs | Start with Common first and Binary second, and can change both (owner). Cyborgs without Common, such as the Syndicate's and xenoborgs, start with their own side's channel first |
| Who can listen in | Everyone with Binary, as in typed chat: Syndicate cyborgs, xenoborgs and people with the binary key or implant can hear the AI |
| Opening the voice channel window | A "Voice channels" button in the action bar of cyborgs and the AI (owner). It also closes the window. The button beside the chat box stays |
| AI in an intellicard | As before: it is not connected, so it talks to the people around the card |
| Holopad calls and station broadcasts | Still carry the AI's voice. It goes to Binary at the same time, as people beside a phone also hear the caller |

## Intercoms: all channels, and several users (2026-12-25)

The owner tested the server and reported that an intercom's window opened for the station AI and closed at once.

| Topic | Choice |
|---|---|
| Cause | An intercom was for one user at a time. The AI's client opened the window, and the server closed it because someone else had it open |
| How many people can use an intercom | Everyone at once, the AI too. They share its settings (owner) |
| Other machines for one user | Still one at a time. The second person only gets the message that it is in use, and no window for a moment. Repaired in `ActivatableUISystem` |
| Channels | The list has "All channels": sends to and plays every channel the intercom has. Intercoms still start on one channel (owner) |
| Voice-only channels, such as Security 1 or Brig | They stay separate. An intercom or headset on plain Security is not heard on them (owner) |
| Our choices | "All channels" only shows with two or more channels. Typed words that come in on several channels are spoken once. If keys are taken out until one channel is left, the intercom is on that one |

## Bigger official features (started 2026-12-26)

Order: small ones and battery repairs, weather, vehicles, mechs, antagonist selection, guardians, body system,
Vulpkanin last (owner, 2026-12-26). The predicted batteries of follow-up 3 turned out to be in already, since official's
own battery code came with the final merge. Only repairs to Goob's battery features remain.

Owner's answers:

| Topic | Choice |
|---|---|
| Research "Rediscover" button | Dropped |
| Emote voice when a character's sex changes in the round | Changes to the usual voice of the new sex |
| Buildable ship guns | Recharge only with power and drain without it. The L85, Whirlwind and Vanyk keep the recharge speed they have now |
| Volume of snow and rainstorms | Goob's quiet level |
| Hits on a vehicle | Only the vehicle takes the damage, not the rider |
| Janicart | Goob's speed and toughness with official's trash bag slot and look |
| Wheelchair | Goob's speed, price and horn |
| Vehicles that need a hand | Official's way: getting on drops a held item, and you get off by unbuckling |
| Pacifists | Cannot attack a vehicle, mech or cardboard box while someone drives it |
| Mech speed, health, punches and damage to the pilot | Goob's numbers for all mechs |
| Mech walking | Uses battery power at half of official's rate, so 1 per second. The lamp stays free, as today |
| Mech battery and equipment | Can be changed while someone is inside, as today |
| Guardian at the end of its leash | Dragged along with its host, as today |
| Releasing a guardian | Makes official's sound |
| Wizard's spellbook | Sells both the magical lamp and official's tarot deck, 2 points each |
| When Vulpkanin move to official's species | After the body system |
| Vulpkanin look | Official's body and markings, every Goob-only marking kept. The owner sees pictures of popular markings first |
| Vulpkanin colours | Any colour, as today |
| Vulpkanin leap | Yes, with official's numbers |
| Vulpkanin spilling drinks | Yes, as official |
| Vulpkanin in hot and cold air | Official's rules, and 15% less cold damage |
| Vulpkanin claws | Goob's 2 blunt and 3 slash |
| Vulpkanin blood | Official's sulfur blood, if transfusions, blood packs and blood-based antagonists still work. Otherwise ask again |

### Voice picker (follow-up 13), 2026-12-26

- Voice picker: the voice chosen in the character editor now decides screams, laughs, cries and other emote sounds. Voice chat voices and bark voices are separate and unchanged.
- Owner's decision: when a character's sex changes during a round, the voice changes to the usual one for the new sex. This covers the chemical and the wizard's mirror. If the mirror leaves the sex alone, the picked voice stays, also in a new species that offers it.
- A saved voice that is empty, unknown or not offered by the species becomes the usual one for the character's sex. The same goes for character files from before the voice setting.
- Some characters will sound different: a voice saved against the character's sex did nothing before and now counts.
- Each species has its own voice list, copied from the sounds its body already had. Added for Chitinid, Feroxi, Harpy, Hydrakin, IPC, Plasmaman, Resomi, Rodentia, Shadowkin, Synth, Tajaran, Vulpkanin, Felinid, Kobold, Monkey and Scurret.
- Judgement call: moths are offered Goob's masculine and feminine moth voices. Official's neutral moth voice is no longer offered; saved characters with it get the one for their sex, which is how they sounded before.
- Judgement call: what replaces a voice for a while still wins, and the character's own voice returns afterwards: zombies, cluwnes, the shadow cloak and the cosmic cult helmet. The slaughter demon heart also still wins, but removing it takes away the body's voice component altogether, as before.
- Judgement call: holo-clones use robot sounds for every sex. The data named them only for unsexed people, so holograms of men and women had no emote sounds.
- Clones, changelings in disguise and other full copies have the voice of the original. Copies that keep their own species take the voice only if that species has it.
- Bug fix: kobolds and scurrets made monkey noises, because the monkey sound table they inherit won over their own sounds. Confirmed from the data, not by listening in game.
- Not changed: a lich's body gets its sex set directly, without a voice update. All skeleton voices are the same, so nothing is audible.

### Battery repairs (follow-up 3), 2026-12-26

- Follow-up 3 (predicted batteries): already merged, since official folded them into the normal battery on 2025-12-19 and we have that code. What remained was a clean-up of Goob systems that still read batteries the old way, now written. The month 7 'Not ported yet' note and line 121 of the handoff document are out of date. Mechs stay with the vehicle and mech port.
- Ship guns (owner): recharge with power, drain without it. The L85 (550), Whirlwind (60) and Vanyk (60) keep the recharge speed of their prototype; their written powered speeds were 100, 250 and 350.
- Ship guns, consequence: network load while recharging follows the recharge speed. L85 200 to 650 W, Whirlwind 450 to 260 W, Vanyk 950 to 660 W.
- Ship guns, other speeds: the Bofors and Kargil also have a mismatch (12000 written on the battery, 800 and 700 as powered speed). They pause for 300 seconds after a shot, after which the powered speed already applied, so nothing changes in practice.
- Ship guns, correction: the old switch depended on timing. A gun placed next to a live power source could have picked up its written speed by chance; the speeds the owner was shown are the ones guns normally had.
- Energy shield, deathsquad shield and battery-powered medical beam guns: unlock at 10% charge, checked once a second. The energy shield recharges at 2 per second when drained and 3 otherwise, the deathsquad shield at 100 and 150.
- Microreactor cell: stops recharging for the length of the EMP. It is also marked as disabled by the EMP, with the usual examine text and sparks. Other batteries are unaffected.
- IPC battery drain: same amount as before, but sent as a steady rate. A drain that changes with temperature is updated at most once a second and only if it differs by more than about half a percent. Death, ghosting or removing the cell end it at once.
- Known limit: only the server knows the steady IPC drain, so a client may show that battery without it. Nothing reads it there today.
- The Rubicon, Marauder and Dymere launchers have a powered speed written down but do not recharge at all. Left as they are.

### Weather as map status effects (follow-up 15), 2026-12-26

- Weather (follow-up 15): official's entity-based weather (#41427 with its later fixes #45370 and #45880) replaces the old weather system. Each weather is now a status effect on the map, and several can run at once.
- Owner's decision: medium snow, heavy snow, the Void heretic's snow and the rainstorm keep Goob's quiet level (-20 dB). Official uses -6 dB for the three weathers it shares with us.
- Lavaland ash storms are meant to play as before: 10 to 15 minutes of calm, light ash for 90 to 120 seconds, the storm for 90 to 120 seconds, then 30 seconds of light ash, each fading into the next over 15 seconds. The storm deals 4 heat about once a second to living mobs in the open, nothing while fading in or out, and nothing to the dead, those under a roof or those immune to weather.
- The timetable's old quirk is kept on purpose: when it works out the overlap it looks one stage too far ahead, so light ash is scheduled to last 30 seconds beyond its stage and the storm 15 seconds. Changing that would change how long storms hurt.
- Official weather has no damage. Ours is a separate part added to the ash storm (WeatherDamage), so any other weather can be given damage in data.
- Judgement call: removing weather that is already fading out does not make it last longer. Official restarts the 15 seconds; Goob did not.
- Judgement call: weather sound stops as soon as a player has no body, for example after returning to the lobby. Neither official nor the old code did this reliably.
- The official weather trigger effect treats a duration as an end time, so timed weather would last too long. Ours is corrected. No prototype uses the effect today.
- Admins: the `weather` command is replaced by `weatherset`, `weatheradd` and `weatherremove`, and weather names now start with Weather (WeatherStorm, WeatherAshfall). Clearing weather still clears everything on that map, so the death of the last ascended Void heretic also ends a Slasher's storm, as before.
- Weather is sent to every client, wherever the player is, as in official. Bandwidth has not been measured with many players.
- No map file was changed.

### Vehicles (follow-up 12), 2026-12-26

- Every vehicle, office chair, wheelchair, the broomstick and the cardboard box now run on official's vehicle system. Goob's extras (horn, siren, engine sound, breaking at half health, drawing order, forklift, clown car) sit on top of it in a small part of their own, `VehicleExtras`. Mechs are described under 'Mechs' below.
- Owner's decisions applied: only the vehicle takes damage, never the rider; the janicart has Goob's speed (8.5) and toughness (breaks at 50, destroyed at 100) with official's trash bag slot and look; the wheelchair keeps Goob's speeds (2.5 and 3.5), price (175), horn and recipe; getting on drops a held item if no hand is free, and you get off only by unbuckling; handcuffed people cannot drive; pacifists cannot attack an occupied vehicle, mech or cardboard box.
- Judgement call: the cardboard box is as before for people in handcuffs, who can still shuffle away in it. The handcuff rule covers the vehicles and chairs it covered before.
- Judgement call: the box passes on what is left of a hit after its own armour, as before. It goes to whoever moves the box, or to the first mob inside if nobody there can, such as somebody asleep or critical.
- Judgement call: whoever closes the box from inside moves it, as before, even if someone else landed in it first. Animals without hands can move it too, and items inside never do.
- Judgement call: somebody seated while asleep, stunned or in handcuffs gets control as soon as they can act. Official only looks when they sit down.
- Judgement call: Trevor is not a vehicle, because nobody steers him. His rider still needs a hand to hold on, and he opens doors with the rider's access.
- Judgement call: the janicart's keys are tiny like all other vehicle keys (official: small). Its trash bag slot also takes the trash bag of holding, like the janitorial trolley (official's does not).
- Judgement call: official's explosion of a destroyed janicart was not taken.
- Chairs, the wheelchair and the broomstick have no key slot. The other vehicles have one, and while somebody drives only the driver can take the key.
- No change in play: the softer acceleration and friction that official writes on the box and the base vehicle have no effect, because the movement system overwrites those fields when the entity is made. The lines are kept to match official.
- Seen in a running game: all vehicles draw, and the janicart was driven with its key (one hand taken, drawn right from all sides). Sounds and the clown car's driver were not checked.

#### Mechs

- All mechs now run on official's vehicle and mech system. What Goob adds is in two files of its own, `MechSystem.Goob.cs` (shared) and `ServerMechSystem.Goob.cs` (server).
- Owner's decision: Goob's numbers for all mechs (speed, health to break and to be destroyed, punches). The pilot takes what is left after the mech's armour, times that mech's multiplier, for the same damage types as before. Compared before and after for all 29 mechs and every damage type, and now held by a test.
- Owner's decision: walking uses 1 unit of battery power per second. Standing still and the lamp use nothing. A PowerCellHigh (1080) lasts 18 minutes of walking, less if guns or the clamp use the same cell.
- Owner's decision: anyone beside the mech can change the battery and equipment while somebody pilots it. As before, the battery needs an open maintenance panel. The pilot can take equipment out through the control window, but cannot install any or change the battery.
- Owner's decision: somebody in handcuffs cannot drive any mech. This also holds for a monkey in a Vim.
- Owner's decision: pacifists cannot attack a mech somebody drives. The general vehicle rule covers mechs now, so `PacifistMechAttackSystem` is deleted. Its test stays.
- New for players, from official: a menu to pick equipment instead of cycling, start-up and break-down sounds, the control window closes when the pilot leaves, the battery falls out when a mech breaks. The guidebook is updated.
- Judgement call: without a battery, or with an empty one, a mech cannot walk but its pilot can get out. That is official's rule, and Goob's mechs did the same.
- Judgement call: official keeps out anybody who cannot free two hands. Goob's mechs occupy as many hands as there are and keep nobody out for it. That stays, through the setting `needsAllHands: false`. HAMTR and Vim have it too, for pilots with hands such as monkeys.
- Judgement call: the hit that breaks a mech does not hurt the pilot it throws out, as before.
- Judgement call: a broken mech works again as soon as its damage is below its breaking limit, however it was repaired, as before. Official looks only after a repair with a welder.
- Judgement call: a mech cannot replace a damage limit it inherits, because limits of parents add up. So the breaking limits are five small parents, `MechBreaksAt250` to `MechBreaksAt550`. Each mech needs exactly one.
- Judgement call: IPCs and people with an APC recharger augment cannot drink a mech's battery, as before. The new battery slot would have allowed it, past a closed panel.
- Judgement call: only mechs stop their pilot from using tools on them, as before. Official stops the rider of every vehicle, so somebody in a damaged wheelchair could not have repaired it.
- Judgement call: the hydraulic clamp stays on the server instead of official's predicted version, which would play its sound twice for the pilot.
- Bug fix: equipment taken out through the control window no longer counts as mounted. A gun removed that way kept charging from its old mech. Goob and official have the same fault.
- Owner's decision: mech guns fire only from a mech. `mech.gun_outside_mech` is now off by default (Goob: on).
- Bug fix: entering a mech ends a sprint. Goob meant it to, but the message went to the mech instead of the person.
- Seen in a running game: a clamp was installed in a Ripley, and its pilot got in, walked, picked the clamp from the menu, opened the control window and got out, which closed the window.
- Seen there too: messages at the mech showed "x2". The client matches its own message with the server's by game tick, and the test computer was too slow to keep the ticks in step. Probably not a fault of the mechs, but worth a look on a normal computer.
- Not checked: scrubber gases, voice muffling and paper labels in play, and how the sounds sound.

### Guardians (follow-up 10), 2026-12-26

- The holoparasite, holoclown and ifrit now run on official's shared guardian code. The host's own game releases and recalls at once instead of waiting for the server.
- Owner's decision: at the end of its leash (5 tiles) the guardian is dragged along and stays out, as in Goob. Official puts it back into its host.
- Owner's decision: releasing a guardian makes official's sound, which people nearby hear.
- Owner's decision: the wizard's spellbook sells both Goob's magical lamp and official's tarot deck, 2 points each, with the same guardian.
- Unchanged from Goob: the guardian's numbers, 5 hours of playtime, factions, whispering to the host, recalling itself, dropping the holoclown's items, following its host into a new body, and not fighting its host when nobody plays it.
- Judgement call: the deck is listed under Summons, next to the lamp. Official has it under Offensive. As in official it can be bought once and not refunded.
- Judgement call: a used-up lamp has its own messages instead of "The injector is spent".
- Judgement call: everybody nearby still sees the message when a guardian is recalled. Official shows it to the host only.
- Judgement call: creating a guardian, sharing its damage with the host and moving it to a new body happen on the server only. Official predicts the creation too, but it follows a wait of 5 seconds anyway, and shared damage could otherwise show twice.
- Judgement call: a guardian that is out when its host changes body comes along at once. Before, it stayed with the old body until the host took a step.
- Bug fix: nobody could hit a mech in melee while its pilot hosted a guardian. Now only that guardian is refused.
- Bug fix: a guardian that is deleted while somebody plays it no longer tries to return to its host, which showed the recall message and logged an error.
- Not taken from official: its code leaves the link and the button on the host when the guardian is deleted. It also hides the "cannot attack your host" warning after the first time while the attack button is held. Ours shows it at most once a second.
- As before: somebody whose guardian was deleted still counts as a host and cannot get another one. The lamp's description says it can be bought only once, but the spellbook sets no limit.
- Seen in the running game: using the deck, releasing, being dragged through a doorway at the end of the leash, and recalling.
- Not checked: how the release sound sounds, how smooth the leash looks for the guardian's own player on a slow connection, and what a third player sees.

### Antagonist selection (follow-up 14), 2026-12-26

Official's rewritten selection (#43191 and its follow-ups) replaces Goob's. Each antagonist is now described in its own data
entry (`antagSpecifier`), and all rules of a round share one draw. 78 rules with 87 entries were converted, 64 of them from Goob
or a fork. The number of antagonists of every rule was compared with a record made before the port and is the same from 0 to 199
players. A test holds those numbers.

Owner's decisions:

1. Goob's fallback roles stay: volunteers for a related role are asked before a place becomes a ghost role, for the same rules as before.
2. Medical interns, research assistants, technical assistants and tram drivers can never be antagonists, as in official. Security cadets and visitors stay barred.
3. A round-start mode that an admin starts during a round picks living crew who ticked the role, for the same 15 rules as before.
4. A living player who is made an antagonist by an admin or during a round keeps their body. It is moved and re-equipped, and stripped where it was before.
5. The Corporate Agent is repaired. Heads of staff can be picked, except the Captain, Blueshield and Nanotrasen Representative. It stays in Secret+ with its chaos and weight. Heads stay barred from every other antagonist, with one exception (see the later answers).
6. Everything else stays: numbers, playtime weighting (5 to 20 hours, saved for drawn and late-join picks, not for admin picks or ghost roles), the late-join chance of one divided by the player ratio per rule, Thunderdome exclusion, chaos scores, Secret+ and game director numbers, barred jobs and the currency bonus.

Gained from official: one draw for all rules, a pick that falls through becomes a ghost role where the antagonist has one, ghosts
follow the new antagonist, late join counts living players only, and admin verbs add the exact antagonist named.

Judgement calls:

- The barred jobs are one shared list in `Prototypes/Roles/Antags/base.yml` instead of `canBeAntag` on each job. The jobs newly barred by decision 2 also get the currency bonus that barred jobs get.
- Corporate Agents are drawn from heads who ticked Corporate Agent or Traitor. The editor always showed a Corporate Agent option, but nothing read it. Before, only Traitor counted.
- Official asks a ghost who takes an antagonist ghost role for the playtime of the lobby option, for example 35 hours for the wizard, without telling them. That check is left out, as before.
- An antagonist that does not start as crew (operatives, wizards, xenoborgs, round-start xenomorphs) is never made out of a crew member when its rule finds no place at round start. The player gets an ordinary job and the server logs an error. That is how Goob did it.
- A player whom an admin makes an antagonist while the rule still waits for its delay keeps the place, as in Goob, so nobody is drawn on top.
- Only players who ticked a role that is open are looked up in the database when antagonists are drawn.
- Numbers of nuclear, honk and calm operatives come from a table of player counts (`SteppedAntagCount`), because no formula gave today's numbers everywhere.
- `roundstartJobBlacklist` keeps Goob's lists for single antagonists (Chaplain and Mime) working only when jobs are handed out, as before.
- The token for the rogue xenomorph king never worked. It now appears at a random place on the station, like the other creature tokens.
- The slasher gets a random place on the station when no locker can be used. Before, it could end up without a place.
- Xenoborgs, mothership cores, pirates, cosmic cultists, heretics, changelings and shadowlings held their antagonist role twice. They now have it once.
- The Dark Lord added the rule of the Chosen One twice and started only one. Now it is added once. The chance of 25% is unchanged.
- Official's three antagonist tests were added and none of our rules is left out of them. Two changes: the preset test makes everybody human, because a plasmaman cannot be the first zombie, and the ghost role test also accepts and checks the Chosen One that a Dark Lord can bring along. The preset test also runs on a test map with a vent, where the round-start xenomorphs begin.

Faults of official's version, corrected here: job lists of one round leaked into the next, "all operatives alive" counted kinds of
antagonist instead of people, a place count of zero never closed, one player could take two places of a rule, and slots were
filled from the last to the first.

Owner's later answers, the same day:

- Chief Engineer, Research Director and Quartermaster can only be Corporate Agents, like the other heads, except that the Quartermaster can still be a gang leader, as Goob allows on purpose. Before, these three could be picked for the traitor sub-mode, Oops All Thieves, the wizard's sleeper agents and the zombie outbreak, and for Devil or gang leader started during a round. The earlier report that no head could be an antagonist was wrong.
- Corporate Agents are drawn from heads who ticked Corporate Agent or Traitor.
- The token for the rogue xenomorph king stays and places it at a random spot on the station.

Seen in a running game with one player: a Traitor round from the lobby made the chosen player a traitor after the delay, a second
Traitor rule was started during the round, and the admin option made a traitor. No errors in the server log.

Found by the tests and corrected: a paradox clone was still offered to ghosts when nobody could be cloned, for example when the
only player was an IPC, and taking it failed. Goob's list of people who are never cloned (cyborg brains, people immune to
antagonists) was checked on the mind instead of the body and never worked. Now it does.

Known, as in Goob and official: the admin option also uses a rule of that name which has already ended, for example one that was
called off at round start for want of players.

Not checked: a round with real players, and a ghost who watches a player that is then picked. Known and left alone: the Calm
Changeling carries the traitor role beside its own, as in Goob; Dynamic can choose Changeling or Revolutionary with fewer than the
15 players they need, and the round then falls back to another mode, as before.

### Access logs for the station AI, 2026-12-26

- Owner's request: the station AI can find out who last used a door, console and so on.
- Owner's decisions: one device at a time, by right-clicking it, with no list for the whole station. Devices without power or with the AI wire cut can't be read. Public doors stay anonymous.
- Found while building: doors without an ID check do keep a log, which the log probe can read. The question to the owner said they don't. The AI doesn't get the option on them, which matches the answer. The log probe is unchanged.
- Owner's follow-up: the log can also be read with the AI's door control. It is a mode of the "Set door action" button, so that a click on a door shows its log, and a button in the menu of a door itself. Reading leaves no entry in the log. In that mode a public door answers that it doesn't check IDs.
- Owner's second follow-up: the AI can fax the log it read to a department. The window lists the fax machines that stand on the AI's station, have power and show themselves to other fax machines, so not Central Command's, handheld ones or hidden Syndicate ones. Our choices: the page shows the log as it was when the AI read it and names the AI as sender, it can't be sent without power at the machine, and there are 5 seconds between two faxes, as at a fax machine. Admin logs record each fax.
- It covers devices the AI can control that check IDs. Lockers are not among them, because the AI has no link to them.
- As before, a device keeps its last 20 uses, a cut log wire stops new entries, and the name comes from the ID that was used.
- Owner's decision for the mechs (follow-up 12, second half): somebody in handcuffs can't drive one.

## Voice channels for ghosts (2026-12-26)

The owner asked for this after the voice steps: admin ghosts were meant to have every voice channel, and the server should
decide what other ghosts hear. Nobody has tried it with a real microphone yet.

Decided by the owner:

| Question | Answer |
|---|---|
| Admin ghosts (the body made by `aghost`) | Hear every channel and can talk on any, with a primary and a secondary one, from the window and the admin PDA. The living on the channel, loudspeakers and intercoms play it like other radio |
| A channel for the dead | Yes, for all ghosts, wherever they are. It is the default primary channel. It needs no headset or telecommunications and nothing blocks it. The living are never told of it |
| How ghosts open the panel | With the "Voice channels" button that cyborgs and the AI have |
| What ordinary ghosts hear of the living | A server setting, `voice.ghost_channels`: `all` (default), `alive` (what their radio had when they died) or `none`. Ordinary ghosts never talk to the living. Typed radio messages are not affected |
| Name of an admin ghost on a channel | Their choice: the ghost's name (default), their admin name or Central Command. Kept until they disconnect. Logs always show who it was |

Chosen while building it:

| Topic | Choice |
|---|---|
| Who counts as an admin ghost | The body made by `aghost`, while its player is an active admin. Checked every time they talk or pick a channel or name. Anyone else in that body is an ordinary ghost |
| Reach of an admin ghost | Every map, without telecommunications. A jammer beside the admin ghost does not stop it; what affects the receiver still counts. `voice.enabled` and `voice.radio_enabled` still count |
| Local talk of ghosts | As before, only ghosts nearby hear it, also from an admin ghost. Phones and microphones do not pick it up. It is always under the ghost's own name |
| An admin ghost under another name | Is heard over the channel only, also by ghosts right beside it. A voice from the spot where a named ghost stands would give the name away. A ghost that does not hear the channel, because of the setting or a mute, does not hear this voice at all, even nearby |
| "Alive" | What the radio had at the moment of death or of leaving the body, listen-only channels included; searching the corpse changes nothing. If the body is torn apart or loses its head, the last look at the radio counts, at most about a second old. A later body replaces it, a removed brain does not. Forgotten at round restart |
| Ghosts' voices | Always the real voice: no character voice, disguiser or mask |
| Panel of an ordinary ghost | One side only, with Dead. The channels it hears are listed grey, each with a mute button. Nothing about headsets is shown |
| Muting as a ghost | By radio channel, together with its voice-only ones. It is the same saved setting as in the radio button's menu, so for the living it still decides what loudspeakers play |
| Number of listeners | Never counts ghosts, except on Dead, where only ghosts see it |
| Unknown value of the setting | Counts as `all`, with a warning in the server log |
| Voice over the radio switched off | Ghosts have no channels and no button until it is on again. Their choices are kept, as for the living |
| Program on the admin PDA | Still called "Headset channels", since a program has one fixed name |

Decided by the owner afterwards: ordinary ghosts hear the Dead channel in both ears, whatever ear they picked while alive.
Their panel therefore has no ear buttons; the volume slider stays. Admin ghosts still pick an ear for each of their channels.

### Jobs the coming map lacks (2026-12-26)

The owner asked for Chief Engineer on a fresh server and became an Assistant. The points gate was not the cause: the round
was on Hike Habitat, which has no place for that job (nor for the Chief Medical Officer, Research Director, Quartermaster,
Warden and some others), so the game gave the next choice.

Decided by the owner: Hike keeps its few jobs and stays in the rotation; the lobby says so instead.

Chosen while building it: the note is orange, under the job in the character editor. While no map is chosen it names the
maps that can come next and lack the job (more than three are counted instead). Jobs can still be picked, since the
choice is kept for later rounds.

### Body temperature, 2026-12-26

Official moved bodies to real heat capacities (#42785). The merge took the code but kept the old numbers of our species, so
people froze and overheated 71 times faster than official meant, while clothing, animals and official's medicines were
already on the new scale.

Decided by the owner:

| Question | Answer |
|---|---|
| Speed at which bodies cool and warm | Official's: 3000 J per kg and kelvin for every body |
| Fire | `misc.fire_stack_heat` goes from 1500 to official's 37500. Goob's lower direct burn damage stays |
| Cold and heat weapons of the old scale | About 10 times today's number. The freezing arrow has about 3 times, see below; confirmed by the owner |
| Magical lamp in the wizard's spellbook | One purchase, like the tarot deck. Its refund rule is unchanged |

Not changed: when and how much heat and cold hurt (Goob's), all clothing, the watts of diseases and of the body's own
regulation, and the small differences between fork species (shadowkin, plasmaman and chitinid 3286, resomi 3571, synth 2143).

Measured in the game's tests, on naked humans in still air:

| Situation | Result |
|---|---|
| Space | Slowed by a fifth after 77 seconds, cold damage after 2 minutes 12 seconds. The owner was told about 2 minutes. Lack of air and pressure still act first |
| Five fire stacks | Overheating starts to hurt after 19 seconds. The owner was told about 18. Direct burn damage is far quicker, about 18 a second at five stacks, and this change doesn't touch it |
| Four temperature gun hits | 19 degrees colder, no cold damage. The owner was told about 20 |
| Freezing arrows on a human, on top of 25 direct damage each | One: 291 K. Two: 273 K, no cold damage. Three: 254 K, about 7 cold damage, healed again by itself. Four: 235 K, 47 after five minutes |
| Freezing arrows on a reptilian | One: no cold damage. Two: 34 after five minutes. Three: 64 after five minutes, 105 after fifteen |
| Freezing arrows on a corgi | One: 108 cold damage. Two: 673 |
| Changeling's cryogenic sting | 10 degrees colder. No longer cold enough to slow by itself, though fresium slows directly. The guidebook promised 0 C and now says 10 degrees |

Chosen while building it:

- **Void Curse, Icy Veins and the wizard's ice cube** take degrees, so their victims would have needed about a quarter of an hour to recover. One shared helper (`_GraveShift/Temperature`) gives the lost warmth back at the pace of the old light bodies in room air. It returns people to the temperature they had before, at most normal body temperature, and gives up 60 seconds after the last use. A full Void Curse still blocks all warming.
- For the cube and the curse the helper runs from the start, because the old bodies also warmed up during these effects. Without it the cube would no longer melt by itself. Next to a body on the old scale: the cube melts after about 20 seconds in both, and the highest cold damage is 6 against 5 (cube), 3.5 against 4.5 (curse of three) and 31 against 30 (full curse).
- The helper doesn't look at the surroundings. In space, victims of these powers now warm up too, which they did not before, and then cool down again slowly.
- Icy Veins now ends. On the old bodies in a warm room the victim warmed up as fast as the power cooled them, so it never reached the 200 K at which it stops: 25 cold damage after 110 seconds and rising. Now it is over after 14 seconds, the victim is warm again 13 seconds later and takes about 4 damage. A Void Curse at the same time doesn't start the warming early; without that, Icy Veins would last over a minute and leave the victim cold.
- Medicines on the old scale got the factor 10 that official used for leporazine: ibuprofen, the cold burn medicine and herignis (also on the skin), Mono's peranol, and the hydrakin parts of leporazine and frezon. Official's medicines are unchanged.
- **Stasizium** keeps its old number (-50000), so a pen cools by about 5 degrees. With the factor 10 a pen brought patients to 263 K. Humans take no damage there, but a reptilian (damage below 285 K) would have taken roughly 50 cold damage in five minutes from the medicine that revived them, and small animals far more. Confirmed by the owner.
- **The freezing hardlight arrow** went from -1200000 to -4000000, as much as four temperature gun hits, and not to -12000000. At 10 times, two arrows left a human at 198 K with about 100 cold damage after five minutes, on top of the 50 direct. Confirmed by the owner.
- **Animals** were on official's scale before this change, so the larger numbers of cold weapons hit them harder than before: a corgi takes about 108 cold damage from four temperature gun hits or one freezing arrow. For the owner to decide.
- **Void Adaption** (changeling) only counted as active, with its popup, alert and chemical price, when one step of cooling was at least a degree. Heavy bodies cool in smaller steps, so its protection from cold air would have been free. It now starts when it begins to hold the body at its safe temperature (294 K for a human) and ends a quarter of a degree above that.
- The basilisk's ray and Goob's energy gun temperature bolts count as such weapons too.
- IPCs have their insulation back (`thermalConductivity: 75`): they exchange heat at half a human's rate. The drone, the xenomorphs and Goob's xenos spawn at 310 K again instead of 293 K.
- Field names that the game silently ignored are gone, Vulpkanin's included. That line did nothing since the merge, so nothing changes for them, but their guidebook page still said that their fur insulates them. Corrected with "Vulpkanin with official's body".
- Lava's extra heat (10000 per step) is unchanged and now hardly matters. Lava still sets people on fire.
- A test fails if a prototype uses the old scale or the old field names again; the linter doesn't notice either.

For a play test: 15 units of herignis warm a healthy human to 50 C, two degrees below the threshold.

Not checked: how any of this feels in a real round, bodies in clothing, and whether the live server's own configuration sets
`misc.fire_stack_heat`; if it does, the new default has no effect there. Room figures use air that keeps its temperature.
- Checked: five fire stacks deal about 18 burn damage a second to a naked human although the data says 0.5 per stack. This is Goob's behaviour, with the same code and data. The amount is multiplied by all parts over vital parts (11 / 3) and by 2, then split over the 11 parts. Only head, chest and groin count toward critical and death, about 5 a second.

## Body system (follow-ups 6 and 7), decided 2026-12-26

Official's bodies have no wounds, aiming at limbs, body parts or surgery. The owner was offered three ways: keep Goob's bodies and
take single features (recommended), move only the looks, or move everything.

Owner's decisions:

- **Move everything** to official's body system. The owner was told that Goob's surgery, wounds, limbs and the antagonists that depend on them must be rebuilt on it. The standing rule holds: none of Goob's features may be lost.
- Characters blink where official has eyelid pictures that fit. Other species stay as they are until somebody draws them.
- The slow healing by oneself pauses for 5 seconds after every hit, for all species, also those with their own healing.
- When Vulpkanin come was left unanswered, so the earlier answer stands: after the body system.
- The healing pause also covers playable creatures such as xenomorphs and rat kings (asked separately).
- Saved characters: there is no active database, so the move is tested on a database we make ourselves and the results are written
  down here.

The design with its stages, risks and open questions is in `Docs/Designs/body-system-port.md`.

Found by the study, repaired first because the merge caused them: a gibbed body no longer raises the event that spills blood, leaves
DNA and empties storage implants. The meat spike, immovable rod, artifact crusher, gib triggers, butchering, an anomaly host's death
and gibbing at the end of the round no longer leave limbs, organs and brain. People who are nearly blind can no longer close their eyes.

## Body repairs, 2026-12-26

Repairs on today's bodies, before the move to official's body system. The tests are in
`Content.IntegrationTests/Tests/_GraveShift/Body/` and failed before the repairs, apart from a few that guard what already worked.
They should keep passing after the move. The defibrillator item was only a repair of the test in `Tests/Medical`: the
defibrillator itself worked.

**Gibbing.** `BodySystem.GibBody` now also raises official's `GibbedBeforeDeletionEvent`. Blood is spilled, DNA lands on the
remains, storage implants are emptied, rotten bodies release their gas, and cyborgs drop their brain, battery and modules again.
The seven callers that used official's whole-entity gibbing now go through one helper, `SharedBodySystem.GibAny`. It uses the body
version when the target has a body and official's version for everything else, on the server only. As in Goob, the organs, the brain
and everything worn are left, while the limbs themselves are destroyed. Goob's settings are kept: pieces fly five times as far for
the inner body anomaly and at the end of the round.

- The rod destroyed its victim before gibbing it, which would have left nothing. It now only asks whether the victim can be destroyed.
- Butchering gibs first. Things without a body are no longer told twice that they were destroyed.
- The artifact crusher deletes things without a body and goes on, instead of trying to gib something it has just deleted.
- Nothing drops twice. The tests count the organs and the brain and require the event to come exactly once. An emagged recycler
  or grinder now empties what it takes out of a body before the body is gibbed. Otherwise the liquid of a reagent slime would come
  out twice, as it did in Goob. Ordinary people were not affected.
- Dragon: a dragon that is gibbed for having no rift took the people inside with it. Goob's code listened only to the body event,
  and deleted the dragon anyway. The devour code now listens to `GibbedBeforeDeletionEvent`, as official does, so people come out
  however the dragon is gibbed. The dragon itself still goes through official's gibbing.

**Closing damaged eyes.** From 6 eye damage up to just before full blindness, people get the "toggle eyes" button, as in Goob, on
official's `EyeBlinkingComponent`. It goes away, and the eyes open, when they are treated or go fully blind. Creatures that could
always close their eyes keep their own button. The dead get it back when revived, a clone does not inherit it, and Goob's opening
and closing sounds, heard only by the player, are back.

**Rushed metabolism.** Hypersomnolene's effect now speeds up the organs of a sleeping patient by its own number (0.66666 of the
usual time between steps) and stops with the effect. The handlers are official's.

**Diona.** The player was left without a body when their Diona lost its brain or was gibbed: the brain had already taken the mind
when the nymph code looked for it in the body. It now looks in the brain first, so the player goes on as the brain nymph.

**Slow self-healing** pauses for 5 seconds after damage (`intervalHaltOnDamageTaken`) on:

- every species, through the two shared species bases and the ones with their own healing: slime people, vox, shadowkin,
  shadowlings (not the ascended form) and shadows;
- living lights and spiders, which already had it from official.
- playable creatures (owner, 2026-12-26: "Creatures too"): both kinds of bingles, xenomorphs, wraith, Conquest, ascended
  shadowling, Hastur, rat king and cosmic colossus. This makes them weaker in a fight. Official has no pause on its rat king, which
  has no such healing at all.

Animals and things that heal through the same component, such as fish, rat servants and the bingle pit, heal as before.

A body held by a wraith's revenant decays through the same component. Its decay is damage, so the pause would have made it five
times slower. The revenant therefore switches the pause off and gives it back afterwards. Not changed: on a human the decay only
reaches limbs that are hurt already and stops at 20 damage, because it runs by the rules of their healing. Goob has the same rules.

**Defibrillator test (follow-up 5).** `KillAndReviveTest` runs again. It puts the damage on the chest as well as on the mob, and
reads the damage on the vital parts, which is what Goob's rules use to decide about death. All of official's steps are still
checked: dead at the death threshold, not revived but hurt by the shock, still dead after treatment, revived into critical by the
next shock.

Judgement calls:

- People swallowed by a dragon are released in every case, as official does. Goob lost them when the dragon was deleted for having
  no rift.
- The recycler no longer doubles the liquid of a reagent slime, although Goob's did.

## Safety tests for the body system (stage 0), 2026-12-27

The tests in `Content.IntegrationTests/Tests/_GraveShift/Body/` record how limbs, wounds, organs, gibbing, antagonists, looks,
saved characters and medicine behave today, so that the move to official's body system can be compared with it. Every group was
written by one reader and attacked by a second one, who broke the game code on purpose and closed the gaps that went unnoticed.
Faults are not recorded as correct: the tests leave them out or accept the repaired result too.

- **Recorded files.** They are read from the source tree, so a machine that runs the tests needs the checkout. They are rewritten only
  on purpose, with `GRAVESHIFT_UPDATE_BODY_LAYOUTS=1` (body layouts and organ effects), `GRAVESHIFT_REWRITE_LOOKS=1` (looks, run
  `EveryMarkingTest` first) or `GRAVESHIFT_REWRITE_RECORDED_DATA=1` (medicine). Old characters are never rewritten.
- **Databases.** Saved characters are tested on SQLite. With a connection string in `GRAVESHIFT_TEST_POSTGRES` they are tested on
  PostgreSQL as well. Measured on PostgreSQL 16: both gave identical characters. Every marking on every species was saved and loaded
  in 18 seconds, against 13 on SQLite.
- **"Skipped" can mean "failed".** A check that fails on the server's thread in a test that reuses a server is reported as
  "Skipped". The test command in `CLAUDE.md` now has `NUnit.MapWarningTo=Failed`.

**Repaired at once**

- Left arm gauze was invisible, a fault of our merge. Its marking named two layers, which are added up as numbers. Official's new
  layers moved the numbers, so the sum became an unrelated layer. Both forearm gauzes now name the hand layer, which is what the sum
  gave in Goob.
- Gibbing a skeleton stopped with an error, also in Goob: the scream action in the skull was treated as a thing that falls out.

**Found, not repaired yet** (also in Goob unless noted)

Limbs and wounds:

- Broken bones and hurt arms never slow work, and broken bones never cause fumbling. Only a badly hurt hand does.
- Walking speed follows a bone one change late, and the loss of a foot only at the next change of a bone.
- A limb that a surgeon cut off and put back can't be healed until it is hurt again, and a wounded limb no longer hurts.
- A right arm put in the free left arm place is accepted, but does not work. Repaired in stage 6: it is refused.
- Gloves and shoes stay on after both hands or feet are lost. A tourniquet can't go on a stump.
- The body picture shows a lost limb only after another limb changes.
- Wounds under 6 damage on the chest never disappear.
- Someone whose head was torn off gets better for a few seconds before dying.
- The groin taken off as a whole leaves the body standing without legs.
- The admin command `attachbodypart` does not attach to a normal body. Official has repaired it (#34577). Repaired in stage 10.

Organs:

- A brain that was never in a body does not work. After an admin rejuvenation or changeling regeneration of someone who lost their
  brain, the player stays without a body. The most serious of these. Not known whether Goob has it.
- Damaged eyes see better after being taken out and put back. A head put back without eyes does not make its owner blind.
- When a limb with an augment is severed, its action stays, and so do the effects of cybernetic eyes when the head goes.
- Some special organs (dubious ones, slaughter hearts) take the owner's own abilities along or leave an action. Not compared with Goob.

Looks:

- A severed limb loses linked colours and glow, and a woman's severed head and groin show the male picture.
- The own tail of kobolds, monkeys and scurrets stays hidden after the groin is attached again or the hulk effect ends.
- Gauze disappears from the whole body when the head or groin is lost.
- Many markings are offered to species that can't show them. `Looks/Records/Markings/_NotSeen.txt` lists them.
- The first wound of a limb is often drawn late.
- A marking with a wrong number of colours turns white. The converter of stage 7 handles this.

Bodies in saved maps lose damage, wound severity and blood, and until stage 6 also the links between the wounds of their limbs. Living mobs are normally not saved with a map.

**Odd, may be intended:** the leg from an autosurgeon comes without a foot, the devil's contract takes the leg but leaves the foot,
and a Diona gibbed without organs still leaves two nymphs.

## Body system, stages 1 and 3, 2026-12-27

Limbs, organs and looks are now reached only through `SharedBodySystem` and `SharedHumanoidAppearanceSystem`. Nothing changes for
players. `BodyStorageNamesTest` and `LooksDoorsTest` fail when new code goes around these functions, and name the file and line.

Judgement calls, all in cases that should not occur in play:

- Some places that threw an error for half-made bodies now stop quietly: destroying a limb that lies in the chest cavity, the end of
  a pain for a limb whose body is gone, and an augment tool panel whose augment is in no limb.
- The cosmic lapse on somebody without looks would use the human form instead of throwing an error. Its action only allows humanoids.

Faults met and left as they are, from reading only (their origin was not looked up):

- Lich resurrection and the wizard spell that moves a mind to a new body set the sex without adapting markings and voice.
- The changeling can't copy the looks of a victim whose body was deleted before the transformation.
- The surgery that adds a marking stops as soon as the body has any list for that kind of marking, even an empty one.
- Taking off the second skin does not restore special body layers that were there before, for example a hulk's.

## Body system, stages 2 and 4, 2026-12-27

Nothing changes for players.

**Stage 2, names.** Goob's organ component is now `SurgicalOrgan` in the data, and the extra body fields (gib sound, legs, thermal
visibility and so on) sit in `SurgicalBody`. The tag `Organ` is unchanged. The admin command `destroymechanism` still takes the word
"organ". No map in the repository holds an old name; grids that an admin saved elsewhere with an old name would lose that part.

**Stage 4, markings.** All 4,028 markings use official's format. 458 of the 760 that official has too are now word for word the same,
before it was none, so merges get easier. After a merge from Goob or official:

1. Run `python3 Tools/_GraveShift/convert_markings.py`, then again with `--check`. It converts files in the old format and names
   whatever has to be sorted out by hand.
2. When official adds a marking for `[Human]`, dwarves only get it if `Dwarf` is added to the line. Every species has a group of its
   own here, because 54 markings differ between humans and dwarves.

Without its species list a marking is open to almost every species, so `MarkingFilesTest` fails on every unknown field.

Faults met and left as they are:

- `TailCable`, `TailPede` and `MothBeetleTail` name layers for pictures that don't exist, so those parts are drawn in the normal layer.
- `EarsDeer` and `EarsDeer2` link the colours of cow ears. `GoatHorns` has a colour rule for a misspelt picture.
- Goob meant the harpy's bionic wings to glow and cat ears to be white inside. The old format ignored both. The lines are kept as
  comments and can be switched on.
- Three chest markings for moths name two sexes, but the field holds one: only unsexed moths can wear them.
- The bone rattle of skeletons and plasmamen (`gibSound` of the body) is never played, also in Goob.

## Settings the game silently ignored, 2026-12-27

The data checker (`Content.YAMLLinter`) dropped every unknown setting of a type that exists on both the server and the client,
because the engine changes an error's text after it is stored. It reports them now, and also those of parts that have a class of the
same name on each side. That brought up 22 kinds of dead settings. Most were leftovers without effect and are removed or turned into
comments.

Lost in the merge and repaired:

- Doctor's Delight healed nothing. It heals by Goob's values again.
- Joker cards, modsuit misters, the changeling claw, the lollychop and nukie carp did not refill. Mouse bites ended up in the
  mouse's meat. The cancer mouse has no mouse bites, as in Goob.
- Eggs hatched a homunculus from water or holy water instead of unstable mutagen.
- The mousetrap order arrived as a loose box; it is a crate again. Space lube, space glue and the slime cube box are official orders
  that arrive as the bare item.
- Flippo lighters shone as weakly as cheap ones. They now have official's radius of 1.5 (Goob had 1.2 for plain and 2 for branded).
- The ninja suit gave its throwing star and nanostrap actions only while held in the hand, not while worn.
- Shadowling eggs held no air inside.

Decided by the owner on 2026-12-27 and done:

- The spray flower pin gives its action while worn (`restrictedSlots: [ NECK ]`). In Goob it never did.
- The radioactive xenoborg module stops at 4 tiles, as in official. Goob's radiation knows no `slope`, so the module uses
  `terminalDecayDistance: 2` and `terminalDecaySlope: 0.5`: 4, 2, 0.83 and 0 rad at 1, 2, 3 and 4 tiles (official 3, 2, 1 and 0).
- The light of the ship plasma projectile is purple, the colour of its radar blip.
- The four senior job icons can't be picked in the voice mask and voice modulator, as in Goob. The Admin icon was blocked in Goob
  too and is blocked again. Our voice disguiser follows the same list (`SelectableJobIcons`). The agent ID card never offered them.

Two maps set a radiation slope that has no effect here: `Ruins/displaced_telescience.yml` and `Shuttles/ShuttleEvent/quark.yml`.

## Body system, stage 5, prepared part, 2026-12-27

Nothing changes for players. All 74 bodies now also exist as lists in official's shape, and a test compares them with today's bodies.
Nothing reads the lists yet.

Files in `Resources/Prototypes/_GraveShift/Partial/` add to prototypes written elsewhere, so official's files need fewer edits of ours.
The first use is the talk key and speaker volume of handheld radios and intercoms, which moved there unchanged.

Judgement calls: only that folder is used for such additions, and the linter reports an addition whose original is gone.

## Body system, stage 6, the storage switch, 2026-12-27

Limbs and organs are stored official's way. Our organs, limbs, species and looks stay. How it
works and how to change a body is in `Docs/Designs/body-system-port.md`, "From stage 6".

What changes for players, all old faults:

- A right limb no longer goes into a left place, and the other way around.
- When an arm is deleted while it is on, its hand goes with it and the held item falls. Before, a hand without a limb stayed.
- Mice have one Multiply button instead of two.
- Bleeding and damage of a hand are drawn on the body again after its whole arm was put back on, the same for a foot.

Judgement calls:

- The admin command `addhand` gives the new slot the side of the hand it adds. It always said "right" before.
- Others gibbed by official's code leave no limbs or organs, as today (`GibbableOrgan` is not used). Dragons do, see below.

Found, left as it is (also before):

- A limb that is deleted stays in the wound list of the limb it hung on. `LimbSeveringTest` accepts both.
- Whoever lost the brain and is then rejuvenated stays stunned and marked as brainless, see "Organs" above.

New and harmless: 13 kinds of xenomorph carry an unused second copy of their thermal vision action. They see one button, as before.

### Ears and appendix

By the owner's decisions of 2026-12-26 and 2026-12-27, ears are in the head and an appendix is in the groin of Human, Dwarf,
Gingerbread, Arachnid, Moth, Reptilian, Vox, Vulpkanin, Synth and Shadowkin. Abductor, Felinid and IPC have ears only. The recorded
files `BodyLayouts.txt` and `OrganEffects.txt` changed by exactly these organs. Vulpkanin have official's pictures of the two.

They do nothing, and to keep it so they carry `InertOrgan`:

- Wounds never damage them. Otherwise brain and eyes would be hit less often, and losing an ear would stun like losing a liver.
- The devil's clause that costs an organ takes them only when no other organ is left. Otherwise it could cost nothing.
- Slimes that eat a corpse leave them in the head and the groin, so that a corpse takes as many bites as before.

What players notice: both lie there after gibbing, and ears also after a head is destroyed. The health analyser lists them as healthy
organs. No operation takes them out or puts them in.

**Owner's answers, 2026-12-27:** both stay in the list of the health analyser, and both count for the organ bounty.

As loose items they are organs like any other, as the ears on some maps already are: except for those of the IPC they are food,
five biomass each and an organ in heretic rituals, and all count for the organ bounty. A gibbed body gives two of those more than before.

`MedicinePatients` counts the organs without these two, so the recorded medicine files stay as they were.

### Mice and dragons

**Owner's decisions, 2026-12-27:**

- Mice get their actions to call other mice and to gather them (`ActionMouseCall`, `ActionMouseSwarm`). Goob's mice have both; the
  conversion of the egg sack to official's egg laying had lost them, because its `ActionGrant` replaced the one of the mouse. The egg
  sack gives "Multiply" through `OrganActions` now. No other organ gives an `ActionGrant`.
- A dragon that is gibbed for having no rift leaves its limbs, except for the chest, and its organs. In official it leaves nothing,
  because dragons have no organs there.

## Body system, stage 7, saved looks, 2026-12-27

The database has two new empty columns, and there is code that turns the looks of a character into official's form and back. The game
doesn't use either yet, so players notice nothing. How it works, and what must not come in with a merge, is in
`Docs/Designs/body-system-port.md`, "From stage 7".

New command for hosts: `checksavedlooks`. It converts all saved characters without saving anything and lists what would be different.

Judgement calls:

- The layer for eyes belongs to the head in species without eyes.
- The limit of a layer is the sum of today's limits of all kinds of markings that go there.
- Above that limit only markings go that are above the limit of their own kind, the last ones first.
- A default marking that is there already isn't added a second time, and default markings are only drawn, never saved.
- Within a layer the markings lie as the lobby shows them today, not as official orders them, and default markings lie under all.
- A second copy of the old looks holds the first one, if a server went back to stage 7 and forward again.
- A colour that can't be read becomes white, or black for hair, beard and eyes, and is logged. The rest of the character is kept.
  Today such a character can't be loaded.
- Saving a character empties the new column (one marked line in `ServerDbBase.cs`), see the design.

Of the 57 recorded characters 50 are the same before and after. The other seven, of which the last six were made to be odd:

| Character | Difference |
| --- | --- |
| species Vox | On the snout another marking lies on top than in a round today (see below). |
| unknown marking | The marking that doesn't exist is reported. It isn't shown today either. |
| broken markings | Three texts that are no markings are reported. |
| hair and beard that are gone | Both are reported. Bald, as today. The old names stay in the copy. |
| too many and too few colours | Two markings keep their colours. Today they turn white. |
| above the limits, above the limits of an IPC | Some markings that are cut off today stay, because limits count for a layer now. |

Every marking and every hair and beard on every species and sex that may wear it comes back the same. In play there are two more
differences, **both for the owner before stage 8**:

- A harpy who chose the standard wing in a colour of their own gets that wing a second time today, and the second one takes the colour
  away: the wing is drawn in the colour of the hair, or brown. In the new form the chosen colour shows. (Vox scales are doubled the same
  way, but the game sets their colour itself, so nobody sees a difference.)
- Where markings of different kinds share a layer, a round and the lobby can disagree today about which one lies on top. Mostly it
  happens to Vox: a stripe on the beak lies over the beak in a round, but under it in the lobby. The new form shows what the lobby shows.

### Proof with databases of the version before, 2026-12-27

As section 12 of the design asks for. The version of commit 0597812aef2 made an SQLite database and a PostgreSQL 16 database, with its own
code. Each has 19439 characters: all 33 species, each with every marking (3052 different ones), hair (867) and beard (78) that it may wear
in one of its sexes, 26933 pairs in all, with beards in another colour than the hair, seven sizes from smallest to largest, all the emote
voices and barks of the species, different voice settings, and the odd characters of `SampleCharacters`. 31 markings of the game may be
worn by nobody and are not in it. The results are the same on both engines:

| Step | Result |
| --- | --- |
| Update by the new version | No value changed in any table, both new columns empty. Every character has the same saved looks, size, voices, jobs and so on, and looks the same on a body in a round. |
| Converted there and back, in memory | One difference: the marking that doesn't exist (`unknown marking`). |
| Compared with a round today | 13 characters differ: seven only in what lies on top, one Vox in that and in a doubled default marking, another Vox and a harpy only in a doubled one, and three are odd ones from the table above. In all, the order differs on 10 layers. Against the lobby no order differs. |
| Saved in the new form, then read | All 19439 the same as before. The copies hold the old texts. |
| Old columns after that | Only the list of `unknown marking` is shorter. Every character looks the same in the new and in the previous version. |
| Previous version on the updated and converted database | Its real server started, and its code loaded all 19439 characters as before. |
| New version on an empty database | Its real server started, and shut down cleanly. |
| `checksavedlooks`, typed into the console of a real server | Lists the 13 characters. No value was changed. |

The proof also found a fault: the old list was written back in another order, and 97 characters then looked different in the previous
version. That is repaired (`OrderAs`) and tested. The program for the proof isn't kept in the repository.

Not tried: a copy of the real database.

Found, left as it is: `borg_name` is a column that no code uses any more. Going back by a migration on SQLite removes it.

`DataNodeJsonExtensions.cs` is official's file, unchanged. `LooksConverterTest` and `SavedLooksDatabaseTest` are the tests; the second
also starts with a database of the version before, with characters and empty.

## Body system, stage 8a, looks on the organs, 2026-12-28

The looks of a character are stored on its limbs and eyes and drawn from them, as in official. Saved characters, the database, the
character editor, the mirrors and the admin window still use today's formats. That changes in half 8b, and only both together are pushed.
How it works is in `Docs/Designs/body-system-port.md`, "From stage 8".

What players notice:

- Whoever loses the eyes loses them in the face, too. New ones bring them back.
- Tails and wings of Chitinid, Feroxi, Harpy, IPC, Resomi, Rodentia, Shadowkin and Vulpkanin are drawn completely.
- Hair and beard that a species never showed don't reach the body any more (Abductor, Gingerbread, Shadow, Shadowling, Skeleton and others).
  The saved character keeps them.
- Tail, ears, horns and snout of a zombie are as green as the rest. Kobold, monkey and scurret keep their tail as a hulk or zombie, the
  kobold also its horns.
- Severed limbs look like the ones on the body: the female shape, the lower legs of a Reptilian, limbs of Yowie and Banana Men, the scales
  of Vox. A hand lying by itself shows its own markings, the arm it came from doesn't show them again.
- A marking leaves with the limb it lies on and doesn't come back with a prosthetic.
- The tail of kobold, monkey and scurret comes back with the groin.
- The colour chosen for a harpy's standard wing shows.

**Owner's answers, 2026-12-27:**

- Lost eyes disappear from the face. Slime people, Diona, Yowies and banana people keep eyes as a picture on the head.
- Zombies get official's look.
- The 21 pairs of species and layer that never show ("whole") are no longer offered. Saved characters look as today.
- The 16 pairs of which a part is missing ("part": `TailBehind` and `TailOversuit` of the eight species above) are drawn completely, also
  on saved characters, and stay offered.

Settled so that today's behaviour stays: the eyeball soup takes the eyes of all species that worked before (`CooksAs`, tested), Hydrakin
keep hair and Resomi keep beards that they have. Hydrakin are no longer offered `BonemaskFlat` (half 8b), which never showed.

### Renewed records

All 46 changed files of `Looks/Records` were compared line by line with the old ones, and the pictures of the species with
`Tools/_GraveShift/draw_looks.py`. No difference is left over that isn't in this table.

| Files | What changed | Why |
| --- | --- | --- |
| `Species`: Chitinid, Feroxi, Harpy, IPC, Resomi, Rodentia, Shadowkin, Vulpkanin | Two new places, `TailBehind` and `TailOversuit`, empty on a bare body | Answer: draw the 16 pairs |
| `Markings/Tail.txt` | 75 tails and wings move from "not drawn, or not completely" to the species that shows them. Six more are listed under Chitinid, Feroxi, Harpy or IPC instead of Moth, Synth or Vox, because a page names the first species that shows a marking. `WFMeridianTailExperiment` (slimes only) stays undrawn, with its pictures in another order. | The same |
| `Markings/HeadTop.txt` | Two rabbit ears are drawn completely on Rodentia. `WFMeridianAntennaeDipped` is listed under Chitinid instead of Moth. | The same |
| `Markings/_NotSeen.txt` | The entries with `TailBehind` of the eight species are gone (31 lines with headings) | The same |
| `Allowed`: Abductor, Gingerbread, Shadow, Shadowling, Skeleton | "1 is worn" becomes "NONE IS WORN" for beards, and except for Shadow for hair | Answer: the 21 pairs. They never showed. |
| `Special`: Kobold, Monkey, Scurret | Tail stays and takes the colour as hulk and zombie, the kobold keeps its horns | Answer: zombies; for hulks the same code, see the judgement calls |
| `Special/_Wounds.txt` | A wound on a severed arm is `#FF0000` as on the body, no longer tinted by the skin | Severed limbs look right |
| `Species`, "severed with": nearly all | Female head and groin, the species' own picture, a skeleton's head instead of its icon. The marking of a hand or foot is only on the hand or foot. Markings that were missing are there. | Severed limbs look right |
| `Species`, "without head" and "cybernetic ...": Diona, Dwarf, Felinid, Feroxi, Harpy, Human, Hydrakin, IPC, Moth, Oni, Reptilian, Resomi, SlimePerson, Synth, Vox, Vulpkanin, Yowie | Markings that stayed behind leave with the limb: bindi, blush and the screen of the IPC with the head, stripes, scales, wings and feet with arm or leg. The vines of a Diona leave with the left leg and no longer with the head. | Looks belong to the limb, see the judgement calls |
| `Species/Synth.txt`, `Species/Vox.txt` | A chosen antenna, beak stripe or scale marking lies over the default one. On the right leg of Vox the marking of the foot lies over the one of the leg, as on the left. | The order of the lobby counts |
| `Markings`: LeftArm, LeftLeg, RightLeg, LeftFoot | Vox scales added by hand in another colour have that colour. Characters keep the forced one. | Vox scales are no longer doubled |
| `Species/Kobold.txt` | Prosthetics lie in the place of the limb and not on top, horns come back with the head | Follows from the drawing by organs |
| `Species`: BananaMen, Dwarf | The severed limbs are called after the species | They have limbs of their own now |
| `Species`, all with "Special" | A new empty place `Special`, shows nothing | Official's order of places |
| `Body/BodyLayouts.txt` | 36 limbs and eyes replaced by the species' own, and the dolls of the species have the body of their species instead of a human one | Each species needs its own pictures |
| `Body/OrganEffects.txt` | 18 new eyes, each with the same effects as the ones it comes from | The same |

### Judgement calls

- The colour that a harpy player picked for the standard wing shows, and the second wing on top goes. The same for doubled Vox scales.
- Where a round and the lobby disagree about which marking lies on top, the lobby counts. Between two limbs there is no saved order: the
  marking of a foot lies over the one of its leg.
- Severed limbs look right, and the tail of kobold, monkey and scurret comes back with the groin.
- A marking belongs to the limb whose layer it lies on, leaves with it and comes back with it, but not with another limb. Before, hair and
  others went this way, while wings, bindis or stripes came back with any new limb. **Seen most:** a harpy with a prosthetic right arm has
  no wings.
- As a hulk, kobold, monkey and scurret keep tail and horns, because hulks and zombies use the same code. Before, both vanished for good.
- Height and width still only change the hitbox.
- Characters above today's limits keep all markings they wear.
- Changeling forms and the Obra Dinn clock show people as they looked at the theft or death. Before, later changes showed as well.
  Changeling forms also keep the looks when the body is gone. The clock still leaves out a witness whose body no longer exists.
- A limb that grows on a zombie would keep the zombie colour after a cure. Nothing cures the looks of a zombie today.
  (Since stage 10 a cure and a clone have the person's own looks, see there.)
- A limb of a cyborg, xenomorph or animal that a surgeon gives to a character is drawn as a limb of the character's species in its skin
  colour, as before. Taken off again, it now looks as it did on the body. Before, it was the picture of the item in the skin colour.
- The displacement of Vox hair in `vox.yml` is gone. Nothing ever read it there. It wasn't moved to the head, because it would then move
  the hair of all Vox.

Left as today: a human head on a Reptilian body hides hair and beard, a severed head shows no eyes and one of a kobold no horns, and an own
picture for the eyes (ghoul) takes the eye colour of the character.

### Repaired after the review of 8a

All of these were new with the looks on the organs. Each has a test, most of them
in `CopiedLooksTest`. No record changed.

- Looks that were copied onto a body of another species, for example by the cluwne curse, lost their picture at the next change of colour
  or sex: a Vox cluwne that became a hulk had a head that doesn't exist. The copy now also has the pictures for each sex.
- Scrambled DNA and the wizard's mirror also coloured a limb that came from somebody else. It keeps its colour, as before.
- The alien tourist (`VisitorAlien`) and the lost cargo technician (`ChallengeCargoTechnician`) had random looks. They have the usual looks
  of their species again, as before.
- Markings on a layer that no limb of the new body owns, for example the wings of an IPC with the cluwne curse, vanished when another
  marking was added.
- A skeleton with the cluwne curse had human eyes in its skull.
- Limbs of cyborgs, xenomorphs and animals were invisible on a character. `LayerOwnerTest` checks that every limb has a look.
- A loose head didn't change on clients that see it when eyes with a marking are taken out or put in.

Seen and left alone: a harpy zombie has brown ears and wings, because its ears lie on the layer `Head` and only tail, head side, head top
and snout take the zombie colour. A kobold without its groin shows the whole-body picture of the prototype under its limbs, as before. The
second skin names a shader `SecondSkin` that doesn't exist, but no prototype uses it. The preview of a Shadowkin in the character editor is
so wide that buttons under it are cut off (half 8b).

### Speed

40 characters with one marking of each kind, on this machine, in milliseconds. Median of eight rounds, two runs each, only good for a rough
comparison. Stage 6 left no numbers, so the version before was built and measured in the same way.

| | Human before | Human now | Vulpkanin before | Vulpkanin now | Vox before | Vox now |
| --- | --- | --- | --- | --- | --- | --- |
| Server makes 40 bodies | 108 to 153 | 164 to 177 | 76 to 80 | 86 to 91 | 75 to 80 | 87 to 102 |
| Server gives them their looks | 4 to 5 | 15 to 16 | 3 | 4 to 10 | 2 | 4 |
| Server changes the skin of all | 0.1 | 0.6 to 1.1 | 0.1 | 0.6 | 0.1 | 0.6 to 0.7 |
| Client draws them again after that | 11 to 13 | 10 to 11 | 8 | 8 | 8 | 7 |

A new character costs the server about half a millisecond more, once. Running costs of server and client are the same.

## Body system, stage 8b, saved characters and windows, 2026-12-28

The second half of the looks switch. Saved characters, the character editor, the magic mirror, the wizard mirror, the marking window for
admins and character files use official's form, markings by organ and then layer, and the old types are gone. It goes out together with 8a.
How it works is in `Docs/Designs/body-system-port.md`, "From stage 8".

What players notice, on top of the list for 8a:

- The character editor has official's marking window in a tab "Hair and markings". It is sorted by body part, hair and beard are under the
  head. Worn markings stand first, there is a search field, and markings on one layer can be dragged into another order.
- The tiles, the preview on pointing, the starred favourites and "beard matches hair" are gone. (The favourites came back in stage 10.)
- New hair or a new beard replaces the old one and keeps its colour.
- 21 pairs of species and layer that never showed anything aren't offered any more. Characters keep what they have.
- The random button gives each layer at most one marking, with a chance of 30 percent.
- Magic mirror and barber scissors: everything is chosen first and applied in one go. 7 seconds on somebody else and a third of that on
  oneself. As with every action the hands count, so a human really needs about 5.7 seconds. The wall mirror stays instant, the tool of the
  abductors stays at 2 seconds.
- Hair and beards with several pictures have one colour in the lobby and the editor, too, as they already had in a round. Example: the
  flowers of `FloralBeard` had their own colours in the lobby only.
- The tiles in the species list show the body of the species. The Oni looked like a human there.
- The ears of a harpy zombie are zombie-coloured, too. Face paint, scars and make-up on the same layer keep their colour.
- The ghost roles alien tourist and lost cargo technician have random looks, without markings.

**Owner's answers used:** those of 2026-12-27 for stage 8 (in the design, "Owner's answers so far"), and on 2026-12-28: the ears of harpy
zombies take the colour; the two ghost roles get random looks; a marking leaves with its limb and only comes back with that limb;
changeling forms and the Obra Dinn clock show people as they looked at that moment; hulks of kobold, monkey and scurret keep tail and
horns; cyborg limbs on people look like limbs of the species.

### Judgement calls

- Character editor: the tab is called "Hair and markings", its tabs go from head to foot, and the preview is 320 wide and at most 256
  high, so no tail pushes the buttons away. In a low window the picture gets smaller and not the buttons. Hair without an earlier colour takes that of the beard, else black.
- Magic mirror: buttons "Reset" and "Apply" and a line that says that something isn't applied yet. Official sends every click at once.
  It works by layer, so it can change the combs and wattles of a Vox, too.
- Window for admins: the title "Modify markings". The boxes for limits and for group and sex are on at first, as in official. Before, the
  window ignored both. Our part for picture and colour of single body layers stays.
- Wizard mirror: changing the sex takes off markings that the new sex can't have.
- Characters above the limits keep every marking worn today. The new limits count for each layer. If a layer is too full, only markings
  above the old limit of their kind go, and they never showed.
- Character files are written as version 2. A file without a version counts as version 1, an unknown version is refused. A file without
  height and width, as from official servers, gets the usual size of the species and no longer the smallest.
- Somebody bald whose old character file named a hair colour gets black as hair colour. The new form has no place for a colour without hair.
  In the database the copy of the old looks keeps it.
- A species that comes later has no old limits. A character of it above a limit loses the last markings.

### Removed

- `MarkingSet`, `MarkingPoints` with 25 `markingPoints`, `MarkingsComponent`, `speciesBaseSprites` (30), and `sprites` and `markingLimits` of
  all species. All species have the skin colour on markings from their marking group. A comparison by script showed that it said the same.
- `MarkingGridPicker`, `MarkingTilePicker`, `MarkingTile`, `SingleMarkingPicker`, `LayeredTextureControl`, `TileBaseDoll`, `HumanoidTileArt`,
  their texts, and the names of the old categories. The settings `FacialHairMatchesHair` and `MarkingFavourites`.
- Three files of the old magic mirror. Official's shared `MagicMirrorSystem` takes their place.
- With the classes went what tested only them: `MarkingTilePickerTest`, the check in `LooksDoorsTest` for a new `MarkingSet`, and the
  comparison of `onlyWhitelisted` in both places (`GroupsAgreeWithLimits`). `GroupsAgreeWithOldLimits` is new.

Kept on purpose:

- `old_marking_limits.yml`, generated from the 25 old lists. Without it, saved characters with many markings would lose some, and default
  markings would come in another order. The list `required` in it is used by the recorded lists of the tests only.
- `markingCategory` and `MarkingCategories`: they decide what lies on top on a layer with several kinds.
- The old columns, `OldLooks`, `HumanoidProfileExportV1` and `checksavedlooks`, until the owner agrees to remove them.
- 549 `humanoidBaseSprite` entries. Zombies and hulks need one, admins can type any of them. **Question for the owner:** may the others go later? (Answered and done in stage 10.)

### Repaired on the way

- `checksavedlooks` gave a false alarm for every Hydrakin with a saved beard.
- Opening a character in the editor could change its skin colour (rounding of the slider) or its width (ratio of the sliders).
- In official's window two tabs could be drawn on top of each other after another species was chosen, and a click after dragging could move
  another marking.

Found in the review of this half and repaired, each with a test (comments and names of tabs without):

- The character editor in a round showed an empty list for reordering and a wrong counter, because it gets its character before it is shown.
- The picture in the wizard mirror corrected the skin to what the species allows, though the mirror gives any colour.
- The magic mirror jumped back to the tab for hair after "Apply" and "Reset", and forgot the search text.
- The counter went below zero for somebody above a limit, and named a limit although the box "Respect limits" was off.
- Worn markings didn't stand first after the random button or after opening the window again. Nothing moves after a click or after saving.
- The buttons for import and export were cut off in the character editor in a round. That was older.
- Nine eyes of Plasmamen and one tail of Vox had no name. That was older. Names chosen by us.
- Above the colour sliders some markings showed the name of a file. If a marking has one picture, its own name stands there now.
- The rules for jobs about hair could take the comb of a Vox for its hair. No job uses them at the moment.
- Older: a changed client could save any number of the same marking on a layer without a limit. Now at most 10 of each stay
  (`LooksConverter.MaxCopies`). Judgement call: no window ever put the same one there twice, so no real character comes near it.

Two older faults, repaired afterwards, each with a test:

- The server accepted a height or width that is not a number from a changed client. The usual size of the species takes its place.
- A wound of a body that was loaded from a map file didn't know its limb, so the next damage logged an error. The limb isn't saved, so it is
  set again when the wound starts. That was why `SavedBodyTest.HurtBodiesComeBack` failed now and then.

Checked by hand with the real programs of both versions: 436 characters (all species, 17 players) written by the version before, opened by
this one, saved, opened by the version before again and by this one again, on SQLite and PostgreSQL. No character and nothing visible was lost.

Older faults seen in the running game, not changed:

- Whoever turns into a zombie loses hair, beard and own colours: `ZombifyEntity` makes a new body without `TransferHumanoidAppearance`, in
  Goob as well. **Question for the owner.**
- The message says "The identity turned into a zombie!" instead of a name. Repaired in stage 10.
- The admin command `attachbodypart` reports success although nothing was attached if the body already has its root part.
  Repaired in stage 10.

Known and older, not changed: the server checks the markings before it corrects a sex that the species doesn't have.

### Checks

No recorded look, allowed list or saved character was renewed: this half changes no picture that the records of 8a hold.
`VersionChangeTest` puts more than 1000 random characters into a database as the version before wrote them, on SQLite and PostgreSQL, saves
all three times, goes back to the rules of the version before and forward again. Nobody loses a character, a marking that showed, or
its colour, except for the second scales of Vox and the second wing of harpies.

## Body system, stage 9 (2026-12-28)

Characters blink, as in official. It is only for looks and doesn't change what anybody sees.

### What kept them from blinking

Official's code was here, but three things were missing: no species had `EyeBlinking` (only mice, and people with bad eye damage), no species
had the sprite layer `Eyelids`, and what gave the eyelids their picture and colour hung on official's eyes, which we didn't have when that code came.

### Who blinks

Compared pixel by pixel from all four sides, then looked at in a real client.

| Eyelids | Species |
|---|---|
| official's for humans | Human, Dwarf, Felinid, Oni, Harpy, Reptilian, Rodentia, Tajaran, Vulpkanin, Feroxi, Slime, Yowie, Shadow |
| official's for moths | Moth, Chitinid (their eyes have exactly the same shape) |
| official's own | Arachnid, Diona, Vox |

These keep their eyes open until somebody draws eyelids for them:

| Species | Why |
|---|---|
| Banana Men | The place fits, but the yellow is in the picture of the head and the skin is white, so the eyelids would be white |
| Shadowkin, Plasmaman, Resomi, Synth | Eyes of another size or place |
| Monkey, Kobold | One pixel off from the side, and their heads have colours of their own |
| Abductor, Gingerbread, Scurret, Shadowling, Hydrakin | The eyes are in the picture of the head, or there are none |
| Skeleton, IPC, cyborgs | No eyes, or a screen |

### How it works

- Official has the eyelids on the eyes. Ours follow what the client draws: the eyes decide the picture, the head the colour. So a new skin
  colour, zombies, hulks, ghouls and copied looks come along by themselves, and nobody without eyes or head has eyelids.
- Each client blinks by itself, as in official. The server only sends when eyes are closed or opened for longer, and the emote for blinking.
- Measured in a test with 100 people, without graphics: about 0.02 ms per frame for all, and about 0.03 ms when one character is drawn anew, which
  takes about 0.13 ms in all.
- Glasses, masks, hats and hair lie over the eyelids. Eye patches, blindfolds and fringes do too.
- Where a marking paints the whole face around the eyes, such as the heads of Rodentia, two dinosaur heads, bone masks and the snouts of
  bugs, the eyelids take the colour of the marking. Otherwise two spots of bare skin would flash on a coloured face.

### Judgement calls

- **Dead people have their eyes open.** They stay closed only if they were closed with the button, or if the person is blind. Whoever dies
  asleep opens them, because death ends the sleep. In official, those who watch see open eyes if the person was awake and closed eyes if they
  slept, and those who come later always see closed eyes. Here everybody sees the same. To keep sleepers closed, the server would have to
  remember that they slept.
- The eyelids of Yowies and Shadows are darker than official's rule (0.45 and 0.25 instead of 0.9 of the skin colour), because their heads are much
  darker than their skin colour.
- People with markings that change the eyes themselves don't blink, because official's eyelids don't fit there: bigger moth eyes, the
  all-seeing eyes of Vox, the droopy, glowing and single eyes of slimes, the jumper and round eyes of arachnids, two heads and
  the visor snout of lizards, the screen of synths, one eye tattoo of Vulpkanin, and the large eyes and drake eyes. Eyes that a marking adds elsewhere stay open.
- Three more markings keep the eyes open, because they cover the face with colours of their own: the robotic head of Vox, the shadow over the
  face and the vines over a Diona's head.
- Masks and face paint that leave the eyes out show eyelids in the skin colour, as in official. The same goes for markings that paint only one
  half of the face.
- Characters in windows keep still, as in official.
- Slimes are see-through and their eyelids aren't, so over a dark ground the eyelids are lighter than the face. The same in official.

### Checks

`BlinkingTest` is new. It names new markings that paint the face around the eyes and aren't sorted yet. `LooksTest` leaves out the eyelids of somebody who blinks by chance at that moment. No recorded look was renewed.

## Body system, stage 10 (2026-12-28)

The clean-up. Nothing looks or plays otherwise except for the three repairs and the two wishes of the owner. The merge of newer official
commits is separate work.

### The owner's answers of 2026-12-28

| Question | Answer |
|---|---|
| Zombies: a plain member of the species, or the person they were? | They keep the look of the person: hair, beard, markings, sex, age, size. Skin, tail, ears, horns and snout take the zombie colour as decided before. A cure brings the own look back |
| Is the new marking window enough without starred favourites? | No, the stars come back |
| May the 548 `humanoidBaseSprite` entries go that nothing names? | Yes |
| Should the dead have open eyes, now that characters blink? | Yes, as built. They are closed only with the button or if blind |
| Vulpkanin: official's body? | Yes. The 33 markings that have the same name in official take its picture, but `VulpSnout` keeps ours |
| Our own Vulpkanin markings that stick out beside the new body? | What sticks out is cut off |
| Vulpkanin: sulfur blood, although blood given by syringe between them and humans no longer helps? | Yes. The blood antagonists are made to work with it |

The three answers about Vulpkanin are built with the species, not here.

### Removed, because nothing used it any more

| What | Why it was dead |
|---|---|
| `layerAlpha`, `allowsMarkings`, `markingsMatchSkin` of `humanoidBaseSprite`, with 10 lines of data | `appearances` of the `markingsGroup` says it since stage 8 |
| 548 entries of `humanoidBaseSprite`, and three files that held nothing else | Nothing named them since limbs bring their own pictures. `MobHumanoidMarkingMatchSkin` stays, zombies and hulks use it |
| `followSkinColor` of markings, with 75 lines of data | Only Goob's old marking window read it. `convert_markings.py` now drops it from markings that a merge brings |
| `CreateOrganSlot` and `CreatePartSlot` in `SharedBodySystem` | Private and never called since stage 6 |
| `BodyPartEnabledEvent`, `BodyPartDisabledEvent`, `BodyPartComponentsModifyEvent` | Never raised by anybody, also not before the stages |

Comments that spoke of a coming stage, or of the old way as "today", say now how it is.

### Looked at and kept

- The old database columns, the copy of the old looks, `old_marking_limits.yml` and `checksavedlooks`, as agreed.
- The texts for the old marking window were gone already. Texts of the magic mirror that nothing names are in official's own files.
- 51 names of markings that don't exist, and the bodies `InitialBodyAghost` and `InitialBodyXenomorphMaid`, were unused before the stages too.

### Zombies keep the look of the person

- A zombie is a new body. It gets the looks of the person right after it was made, and its colours after that. Before, it looked like a default
  member of the species, and that default was also what it remembered as its look from before.
- Kept: species, sex, gender, age, height and width with the hitbox, hair, beard and all markings in their order. Bark, voice chat, regrown
  limbs and everything else are as before. The sounds of the zombie still win over the voice of the person.
- Green: every limb, also one that came from somebody else. Colours of a hulk or of single layers don't show through. Markings that always
  take the colour of the skin or the eyes, such as noses, follow the zombie. What a player coloured stays, except for tail, ears, horns and snout.
  On synths and IPCs every marking but the hair turns green, as decided for them before.
- A zombie always had all limbs. Where the person had none or a prosthetic, it has the usual one of the species, without the markings of the lost
  one: a marking leaves with its limb.
- What depends on the size is copied from the person: the hitbox, for harpies also speed and stamina use in flight, and the view distance if
  `heightadjust.modifies_zoom` is switched on (it is off by default). Running speed and the amount of blood don't depend on the size, because no
  species has the components for it. Multiplying again would be wrong: a body without a character profile is scaled once, one of a player twice.
  A hulk is bigger for a while, its zombie isn't.
- **Cure:** brings the old body back as before, with its prosthetics. **Clone:** looks like the person. A clone made of a zombie was
  green before. Illusions and flesh mimics still show the zombie, as they show somebody at that moment (`asSeen` of the `cloningSettings`).
  So do the forms of a changeling. The admin command that copies only components doesn't touch the looks of the target.
- Animals have no looks to keep. Zombies that a blob makes aren't new bodies and always looked like the person.

### Stars for markings

- Every marking has a star beside its picture, in all windows with the list: character editor, magic mirror, scissors, the wizard's mirror and the window
  for admins. Favourites stand right after what the character wears. The order changes only when the list is filled again, that is when the window is
  opened again or shows another character.
- The setting has its old name `humanoid.marking_favourites` on the computer of the player, so stars from before stage 8 are still there. The game keeps
  settings in the file that it doesn't know. A star of a marking that this server doesn't have stays in the setting, too.
- Chosen by us: a click on a star button instead of a right click, golden or grey, and no separate tab for favourites.

### Pictures of body layers

The window for admins still takes the name of a `humanoidBaseSprite` as text, but there is only one left. It treats every other text as "no picture".
The server now ignores a message that names an unknown one, which only a changed client can send.

### Repairs

- **Zombies:** the message for everybody around says who turned into a zombie, or "a young man" and the like if the face is hidden. It asked the
  new body, which has no name for others until the next tick. Now it asks the old one.
- **`attachbodypart`:** puts the part where one of its kind and side is missing, and otherwise adds one, as official does (#34577). If it can't, it
  says why. The first of these is ours: official always adds a new place, so an arm that was put back would leave the old place empty.
  An additional part gets a slot such as "left arm 2" and keeps its own slot name. With the old number as its name, the next body it was attached to
  did not notice it. `addhand` had the same fault and is repaired in the same way. A hand never goes to a wrist whose name another hand of the body has:
  the two would share one hand, and taking one off would take both.
- **"Your microphone is silent" while listening to a voice:** the hint could come although somebody spoke. The window looked once per frame whether there
  was sound right now, so a word during a slow frame was missed. It now asks when something was last heard. The 3 and 10 seconds are unchanged.

New tests: `ZombieLooksTest`, `MarkingFavouritesTest`, `ZombieMessageTest`, `AttachBodyPartCommandTest`, `CharacterVoiceEditorTest.AWordInASlowFrameIsNoticed`.

## Merge of official through eafebf9b7d4 (2026-12-28)

60 commits after `cb2b29f75c2`, and engine 300.0.0 instead of 299.3.1. Only partly tried in a running game, see Checks.

### What came

- **Guns and machines with several modes:** a round menu picks the mode, instead of going through them one by one (#36432): the CHIMP,
  the energy magnum, the temperature gun (with Goob's shots) and the alien pistol. The energy shotgun keeps Goob's own menu.
- **A.P.E.:** built like a gun now. Alt+Click opens the round menu for the particle. It can't be locked any more, asks for Research access
  instead, and no longer reports on the science channel. The emitter code is gone, as in official.
- **Cargo:** consoles show how much money is missing, how much of a bulk order is left and the balance of the account that gives money away.
- **Flatpacker** packs machines that need a power cell. Printed boards ask for printed cells.
- **Botany:** plants can be harvested with slicing tools, and most plants stand 40 °C instead of 30 °C.
- **Signal timers** count down on a seven-segment display. Goob's window size and part seconds stay.
- **Jetpacks** leave coloured sparkles. They fade in Goob's way.
- **Fulton:** beacons have names, broken generators on wrecks can be sent, and two error messages are right.
- **For mappers and admins:** a command for the behaviour of an anomaly, thresholds of hunger and thirst per creature, status effects that
  blur the sight or trigger something.
- **Smaller:** the hijack objective takes 6 minutes, new portal sound, quieter teleporters, own sounds for loading boxes and magazines, cutting food
  no longer gibs, the chef's guidebook has the microwave, the order of the action bar no longer depends on the network, singularity distortion,
  only the AI can send orders of the AI's round menu, the puppet leaves the list of ghost roles, the industrial grinder respects stacks, "Kill the station AI" works.

### What stayed Goob's or ours

| Topic | Ours | Official |
|---|---|---|
| Damage | Goob's damage and wounds | `DamageModelSystem` (#47156), with its data and tests |
| How bodies are drawn | Our `VisualBodySystem`, see below | #47227 |
| Shuttle can be called | from the start | after 30 minutes |
| Shuttle comes by itself | after 90 minutes | after 120 minutes |
| Shuttle comes when 70 % of the crew is dead | off, can be switched on | on, after 10 minutes, arrives in 5, can't be called back |
| Particles of the normal CHIMP | strong | normal |
| Message when a pinpointer gets a new target | Goob's `pinpointer-link-success` | `pinpointer-target-updated` (#47458) |
| Pictures of beakers in grinders | Goob's | #38371. Its code is here, unused |
| Hike | our map | "Hike station patch 6" (#47345) |

Official's Hike got Christmas decoration, more for salvage and its shuttle, boxes with circuit boards for the heads, more pets, a fireplace, a
void jetpack, a water tank, and fixes of walls and pipes. Nothing of it is in our Hike.

### Looks (#47227)

- Official now sends the looks of organs as appearance data and lets the client put the layers together. Ours has drawn the whole body in a fixed order
  since stage 8, and saved characters and the recorded looks depend on that. So the way of drawing stays ours, and no recorded look changed.
- Taken over: organs name the layers they hide, and the displacement of markings, with `HumanoidVisualLayers` directly.
- Official dropped `dependentHidingLayers` and always hides the parts that belong to a hidden layer. Ours keeps the field, so nobody's snout looks different.
- For the next step: official's Vulpkanin got the displacement `VulpkaninHair` (`Mobs/Species/Vulpkanin/displacement.rsi`, state `hair`) for hair. Its
  `SnoutCover` goes with `Snout`, which ours needs `dependentHidingLayers` for. The Vox have the same kind of displacement, `VoxHair`
  (`Mobs/Species/Vox/displacement.rsi`, state `hair`), which ours doesn't have either.

### Engine 300.0.0

- **Colours:** shapes drawn by code were a bit too dark before and are right now. Lobby stripes and the microphone icon are therefore a little brighter, as
  meant. The colours of the cameras' navigation map were converted, so that they look as before.
- **Ambient light looks the same for the same number.** The engine only changed the first clearing of the light map, and that was never seen: our client
  clears it transparent and paints the ambient light itself (`BeforeLightTargetOverlay`), which has always read the number as sRGB. So Lavaland (with
  its nights), the end of the Cosmic Cult and maps with their own light, such as Hike, keep their colours and brightness.
- **Only space without its own light got darker,** to about 40 % of the brightness (calculated). Official's colour changed from `#8487db` to `#223344`, and
  `SpaceLightSystem` no longer converts it a second time. Taken over from official.
- **Names shown over people (name peek):** `LightLevelSystem` now calculates in linear light, so a dim or coloured place counts as darker than before. Names
  are hidden below a level of 0.1. The limit is 0.01 now, which is the same brightness in linear light. So names in space show as before.
- **Starting the client from a local build:** with the sandbox on, the engine now loads our assemblies from memory. A client started from `bin` or with
  `runclient` then had every type twice and stopped at the start. `Content.Client`, `Content.Goobstation.Client` and `Content.Replay` therefore start
  without the sandbox, except in full releases. Players who join with the launcher still have it, and `SandboxTest` still checks our code against it.
  `Content.Replay` doesn't start even so: Goob's module check misses `Content.Goobstation.Client`, which that project never referenced. That is older than
  this merge and not repaired here.
- **Voice chat:** the engine split volume and muffling inside. Voice chat sets both in the same order as before and needs no change.

### Judgement calls

- `GetAltVerb` existed twice, Goob's `altVerb` and official's `onAltVerb`. One handler serves both.
- Prices that official lowered so that nobody earns money by printing came in where Goob hadn't changed them (vials, timers, one computer board).
- Old character files with a species that isn't known here (#47456): ours didn't crash, because the converter made them human. Official's
  guard is in as well, and `CharacterFileTest` checks it.
- Emitters: official asks for access each time one is switched, even when it is unlocked. Taken over, `EmitterAccessTest` checks it.
- Speech bubbles (#47434): official's links in bubbles can't be clicked any more. With "Runechat-style speech" switched off, ours didn't show the name
  above a bubble since names are sent as links, because Goob's list of allowed tags has no links. (Runechat, the default, never shows names.) The header allows them now, and they can't be clicked. The spoken text keeps Goob's list.
  `SpeechBubbleNameTest` checks it.
- Runechat colours words by the name of the speaker. Since names are links, it didn't find the name and took the visible identity instead, so
  somebody with a voice mask was given away by the colour. It reads the link now. Same test.
- No database migration came, and nothing of Changeling or TEG.

### The owner's answers (2026-12-28)

| Question | Answer |
|---|---|
| 39 things from lathes sell for more than they cost to print | Lower the prices, see below |
| Access for switching the A.P.E. and emitters | Official's way |
| Round menu for fire modes | Yes |
| CHIMP | Keeps strong particles. The Epsilon shot of the syndicate CHIMP costs 180 like the others, before 190 |
| Shuttle: callable from the start, comes after 90 minutes | Keep |
| Shuttle that comes when 70 % of the crew is dead | Off for now |
| Darker space | Yes |

### Lathe prices

`LatheRecipeCostTest` (#47413) fails if something from a lathe sells for over 10 more than its materials cost. It failed for 39 recipes, all
because of prices and recipes that Goob and its forks set before this merge. By the owner's decision these things now sell for about what the materials cost, and for official's
price where the table names one. The advanced surgery tools and those of the abductors keep their price of 60, because their materials are worth more than 20. Synthetic organs have no price of
their own. Their value was the 10 units of nutriment that a grinder gets out of them, so printed ones hold 5 now and sell for 10.

| Recipes | Material | Sold for before |
|---|---|---|
| Synthetic arms, legs, hands, feet and head | 0 to 1 | 100 |
| Synthetic eyes, heart, liver, lungs | 1 | 20 |
| Arms of the pizza cube | 0 | 100 |
| Electronics of doors, freezers and station maps | 18 | 100 |
| Firelock electronics | 18 | 61 (official: 14) |
| Scalpel, saw, retractor, hemostat, cautery | 30 | 60 (official: 20) |
| Medical stitches | 47 | 60 |
| Legs of IPCs | 52 | 100 |
| Holofan projector | 62 | 80 |
| Light replacer | 60 | 100 |
| Ripley upgrade kit | 75 | 100 |
| Crew cassette | 60 | 200 |
| Mech grabber | 115 | 250 |
| Handheld crew monitor | 220 | 500 |
| Plasma rifle | 102 | 500 |
| Plasma cutter | 225 | 500 |
| Laser revolver | 295 | 500 |
| Bags of holding (backpack, duffel, messenger) | 1638 | 1850 |

### Checks

- Build without errors and with the usual 32 warnings, YAML linter clean, and the whole suite in small parts. Only
  `LatheRecipeCostTest` was red, before the prices were lowered. No recorded look or body was renewed, and the client passes `SandboxTest`.
- Tried in a running game: the client starts through the project that `runclient` uses, and from `bin`. Chat, the name above
  a speech bubble, the Dev map and Lavaland are shown. The brightness wasn't compared with the old engine side by side.
- 26 voice tests failed at first because the test program ran out of memory. In smaller groups all 80 of that part passed. The tests of the voice editor
  need up to 10 GB, because several games run at once.
- `StationPowerTests`, which Goob switched off as not ready, was run by hand. It fails for five maps whose power lasts less than 10
  minutes at the start (Atlas 563 seconds, Packed 538, Marathon 525, Bagel 484, Shoukou 452), and for maps this fork doesn't have. This merge
  changed no map. Whether it was like this before wasn't checked.
- `Content.Tests`, which isn't among our usual checks: 420 passed, 1 failed. `ListContainerTest` expects a button that is scrolled away to be disposed. Since the
  warnings clean-up (2026-12-25) our list only takes it out of the window. So that is older than this merge.

## Vulpkanin with official's body (2026-12-28)

Follow-up 6. Vulpkanin have official's body, eyes, clothing maps and rules. Everything of Goob's stays: the markings, the scent tracker, the claws.
The blood is a change of its own.

### Decided by the owner

| Question | Answer |
|---|---|
| Official's body? | Yes |
| Markings that have the same name in official | Official's picture, but `VulpSnout` keeps ours |
| Our own markings | All stay. What sticks out beside the new body is cut off |
| Colours | Any, as before |
| Leap and spilled drinks | With official's numbers: 3 tiles, 12 seconds; one sip in three |
| Hot and cold air | Official's rules, and 15 % less cold damage. The 15 % more heat damage was there already |
| Heat damage: official's 2.5 per second, although its humans take 1.5 and ours 1.0? | 1.7, the same difference to humans as in official |
| Helmets and hoods | Hide ears, snout and beard as well as hair, as in official. The muzzle itself stays |
| Claw tips on the feet, which the narrower feet would have cut away | Moved onto the feet |
| Claws | 2 blunt and 3 slash, as before |

### What changed

- **Body:** official's pictures for all limbs. Its torso is one picture, ours are chest and groin, so it is cut into two that together are exactly
  official's. There is only one head now, the old one had one for each sex. The old pictures (`_DV/Mobs/Species/Vulpkanin/parts.rsi`) are gone.
- **Muzzle:** official's head has none. There the muzzle is a marking that everybody must wear, and its other snouts are patterns on it. Ours
  is in the picture of the head (`_GraveShift/Mobs/Species/Vulpkanin/head.rsi`, official's head and snout together) and has the colour of the skin,
  because saved characters have none or one of our snouts, which are patterns too. Our patterns for the head are drawn over it, like on the old
  head: the corgi's muzzle is white, for example.
- **Eyes and eyelids:** official's, two pixels wide instead of one. The tattoo of the left eye used to keep the eyes open, now eyelids fit over it.
- **Clothes** use official's nine maps, in the game and in the character editor. Hair uses official's map as well.
- **Cream pies** use official's picture for the muzzle.
- **Rules:** heat hurts from 320 K (before 325 K), cold from 230 K (before 260 K), 1.7 heat and 0.05 cold per second before the scaling.
- **Loose limbs** show moved hair and cut patterns too. Before, they ignored the maps of markings, but nobody had any. Loose limbs of all species are
  drawn from the back, so the muzzle of a loose head isn't seen, as before.

### Markings

- 49 markings have official's picture: 33 looked different, 16 differed in a few pixels. Name, place, colours and tail wagging stay. Some have other parts now:
  ears got an inner picture (Coyote, Fox, Shock, Fade, Sharp), `VulpSnoutMask` and `VulpSnoutVulpine` have one colour instead of two, and
  `VulpTailVulp` two instead of four. A saved character keeps the first colours. A new part gets the last saved colour.
- Humans may wear the ears `VulpEar`, so they get official's picture of them too.
- 12 are new, from official: gauze for the head, the eyes (blindfold, two patches) and the thighs, sharp points for hands and feet, the tattoo of the right
  eye, and the tail `VulpTailVulpFade`. The gauze for the eyes sits on `Eyes` like our other gauze, not on official's `OverEyes`.
- **Cutting:** one map for the whole body (`fit.rsi`) makes pixels transparent that lay on the old body and lie beside the new one: 25 from the front and the back
  and 46 from the sides. It moves nothing.

Choices made while building, all easy to change:

- The map also cuts patterns on head, snout and face, not only on chest and limbs. In pictures of both versions they looked cleaner.
- Not cut: tails, ears, hair, beards, underwear, and things that stick out on purpose: paw socks, cyber limbs, hand prosthetics, neck fluff
  (`Neckfur`, `NeckChestfluff`), the bird skull, the cheese gal snout, claw tips on hands and nail polish.
- Not moved by the hair map: four hairstyles of 32x48 pixels (`WFMeridianHair` AfroHuge, MohawkTall, PonytailScythe, ChunkyQuadBuns). The map has 32x32,
  and the game would stretch it and make holes in the hair.
- The claw tips on the feet (`WFMeridianMarkingClawTipsLFoot` and `RFoot`) have maps of their own (`claw_tips.rsi`), which move them by one or two pixels. Other species
  wear these markings too and see no change: the new field `otherDisplacements` of a marking names a map that replaces another one, here `VulpkaninFit`.
- `FaceBindi` isn't seen from the sides any more. Official's `VulpClawsFoot` claws fit.
- `WoundableVisuals` of all Vulpkanin limbs is in `PartVulpkaninBase` in the colour of their sulfur blood.
- Official's `DamageVisuals` and its husk have nothing to replace here: our species draw wounds per limb, and there is no husk.
- Official's `VulpBaseMarking...` prototypes and its required snout were left out, see the muzzle.
- The guidebook page no longer says that fur insulates. It names the temperatures, the leap, the spilling, and what they can and can't digest.

### Recorded looks

| File | What changed |
|---|---|
| `Species/Vulpkanin`, `Special/Vulpkanin`, `Special/_Transformed` | Pictures of the new body, one head with its muzzle for both sexes, maps under clothes, hair and our own markings |
| `Allowed/Vulpkanin` | The 12 new markings. None is gone |
| `Markings/*` | The 49 pictures of official, the new markings, and the shader of the maps on Vulpkanin |

Bodies, organ effects and the characters recorded in old forms are unchanged. `VulpkaninTest` is new.

## Vulpkanin: sulfur blood, 2026-12-28

By the owner's decision Vulpkanin have official's sulfur blood (600 units, as before), and everybody who lives on blood was adapted. The body, the markings and the
other rules of the Vulpkanin are described in their own section.

### What changed

| Subject | Change |
|---|---|
| Slaughter demon, its heart in somebody else, and the form it dives in | Take sulfur blood |
| Plague rat of the wraith | Sulfur blood is on its list. It could eat such a puddle before, see below |
| Heretic, path of flesh (blade, Raw Prophet, Stalker) | The puddle may be sulfur blood. The ritual has a new field `otherReagents`; the message when there is no puddle still says "Blood" |
| Mess that the game director counts | Sulfur blood counts like other blood (0.2 for each unit), not with the default (0.1) |
| Drink "Beast Blood" | Has a recipe with sulfur blood, as it has one for each of the other bloods |
| Limbs of Vulpkanin | A juicer gets sulfur blood out of them, and wounds are drawn in its colour (#ccac1f, as official) |

### What works without a change

Blood packs, saline, iron and the blood that comes back by itself make the blood of the patient. Changelings and zombies replace the blood and
a cured zombie gets its own back. Sanguine strike, devices and the blood that spills go by the amount. DNA is in the blood, whatever it is made of.

### Found while checking

- The plague rat eats every puddle, also water: when no reagent is on its list, the system goes on to the list of things it eats, and "puddle" is on that one (read in the code). This is older
  than this change and was left alone.
- Limbs whose species doesn't say otherwise give 10 units of blood in a juicer, also the chest, which `BaseChest` means to give 20. The chest of a Vulpkanin gives 10 as before.

### What stops working, as with Vox and Arachnids

- Blood drawn with a syringe helps only patients with the same blood, so not between Vulpkanin and humans, in both directions. That is how official's blood works. The guidebook says it.
- Recipes that ask for "Blood" don't take blood from a Vulpkanin: Oculine, Necrosol, Meatification, home-made soap, Styptic Crystal, synthetic meat, Unholy
  Water, Demon's Blood, Devil's Kiss, red mead, wine from blood and tomato blood soup.
- Things that react to "Blood" don't react to blood from a Vulpkanin: the 21 slime extracts that have a reaction to blood (a grey one gives no monkey cubes), the abomination cube, and the
  tomato killer, which human blood heals. The owner decided that they stay for human blood only (2026-12-28), as with Vox and Arachnids.
- Blood from a Vulpkanin doesn't water plants. Human blood gives 0.5 water for each unit; official's sulfur blood has its own list of effects on plants, without the water, like that
  of ammonia, copper and insect blood. This is official's data and stays.

### Checks

`VulpkaninBloodTest`: whole body, blood pack, saline and iron next to a human, syringe in all four directions, dive and return of the slaughter demon and the heart of the wizard, plague rat,
the three rituals, sanguine strike both ways, regeneration and stasis of a changeling, zombie and cure, DNA and mess of a puddle, the drink, and
which things react to human blood only (a new one makes the test fail, so that somebody decides about it).

## Discord bot "Night Clerk", stage 1: foundation and linking, 2026-12-29

The owner's decisions are in `Docs/Designs/discord-bot.md`, the steps for setting it up in `Docs/discord-bot-setup.md`. Stage 1 is the core (commands,
buttons, forms, rights, staff log, stop switch, set-up) and the linking of accounts.

### Decided by the owner

| Question | Answer |
|---|---|
| When do the 500 Grave Coins come? | Linking works at any time. The coins come once the main account has 5 hours of playtime here (`discord.link_reward_hours`), once per game account and once per Discord number |
| `/unlink` with extra accounts | All links end together. Staff add the extra ones again |
| Staff who stepped down in the game | Keep their rights on Discord. Suspended staff have none |
| Second accounts in the rules | Forbidden "unless staff have agreed beforehand and recorded it" |

### Choices made while building, all easy to change

- A link alone gives no staff rights. The owner of the account confirms once in the game with `clerkconfirm`, again after each change of the main account.
- `clerkconfirm off` takes that back, for example when the Discord account was stolen. It **ends the link**, also those of the extra accounts, instead of only
  taking the rights away: otherwise the only host could never get rid of the stolen account. Only staff can use it. For players it would be a way around the 30 days
  of `/unlink`. It works while the stop switch is on, and staff are told.
- Everybody reads in the game who their account was linked to, once, at the latest when they come in next. Links from before the bot are not announced.
- The stop switch (`clerkstop`, `/clerk stop`) also stops looking players up and the suggestions of names, not only actions. `/clerk` goes on, because it shows nothing
  about players. A staff log that does not work still stops only actions.
- `/links` needs the Ban right. Links that have to do with a staff account can only be changed by somebody with at least the same rights.
- The 30 days between two unlinks count from the last `/unlink`. Links that ended in the game do not count, nor do old ones from before the bot, whose end nobody
  wrote down. `/links show` says of those that the end is not known.
- Typed reasons are put on one line, so that nobody can write something that looks like another entry of the staff log.
- What Discord did not take at the login (commands, roles, the messages with buttons) is tried again after 1 minute, then after 2, 4 and so on, at most once in an hour.
- A message with buttons that belongs to another bot is replaced by one of our own. One that somebody deletes comes back at the next login, not at once.
- `ServerDbBase.ModifyServerCurrency` (Goob) adds coins inside the database now. Before, two changes at the same moment could lose one of them, also without the bot.

### Decided by the owner afterwards (2026-12-28)

- **Removing somebody's data (`/links erase`) deletes everything,** also that this Discord number had the coins and when it was last unlinked. With another game account
  and 5 hours of playtime the same person can get the 500 coins again. The owner accepts this; no scrambled form of the number is kept. The card of the command says so.

### Checks

- The Release build, the YAML linter and all 164 tests under `_GraveShift.Discord` pass, those of the database on SQLite and on PostgreSQL 16. The existing tests
  on database, administration, account linking, patrons and Grave Coins pass too (391).
- Not tried: the real Discord. All tests use a stand-in for it.

## Discord bot "Night Clerk", stages 2 and 3: admin help, admin chat, rounds, 2026-12-29

Admin help gets a thread for each conversation, admin chat is connected both ways, and each round has a message with a thread. There is a new database migration
(`GraveShiftDiscordAhelp`): **back up the database before the first start.**

### Decided by the owner

| Question | Answer |
|---|---|
| Titles in admin help | Only on answers from Discord. In the game nothing changes for staff who answer there |
| Webhooks for admin help and unanswered admin help | Silent while the bot is connected. They step in when it is away |
| Round messages | One for each round. The thread is locked during the round, and the bot posts nothing in it then |
| Summary after the round | Numbers and game mode, no names of players |

### Choices made while building, all easy to change

Rights and admin chat:

- **Staff with a server ban have no rights on Discord until the ban is gone**, also if only a former or extra account is banned. A role ban does not count. Before, a banned
  admin could still write in admin chat and answer players through Discord. The same check covers the staff commands of later stages.
- With a bot, the older way from Discord into admin chat is closed for good, because it does not check who writes.
- Lines that are too long for the game are cut, and the writer is told.

Admin help:

- In the thread, staff always have a title in front of the name, "Staff" if the account has none.
- Closing puts the thread away but does not lock it. A new line opens it again. The Close button also works while the stop switch is on.
- A `//` alone on a line, or at the start or end of a word inside a line, stops the whole message. Addresses such as `https://` are fine.
- Most hints of the bot come once in 10 minutes per person. Those for a `//` inside a line and for a picture with words come every time.
- **One player can't flood a thread.** If about 190,000 characters wait for it (100 long posts, one or two minutes of work for Discord), more from this player is left out
  on Discord until it has caught up, and one line says how many posts were left out. The game shows all of it. If staff close a conversation or the player is banned while more
  than 10 posts of the player wait, those are left out too.
- A player who is loading or waits in the queue gets an answer once, when they are in the game. Before, it came twice.
- If a conversation can't be opened or a line can't be posted, the bot tries again every minute. The webhook does not step in for that while the bot is connected,
  because it goes to the same Discord.
- What waits stays in the database until Discord or the webhook has confirmed it. A webhook that fails gets it again after a minute, in several posts if it is long.
- If Discord does not say within a minute whether the bot may use a channel, the webhooks step in.

Rounds:

- **Members can't mention the role "New Lobby".** Only the bot can, with the right Mention Everyone in the channel. Otherwise anybody could ring for all others.
- The ping is part of the round message. A message that has to be made again does not ping a second time. There is one ping in 30 minutes at most.
- The message for a new lobby can come up to 5 seconds late. Changes show after 20 seconds at the earliest, or after 60 if only the clock moved.
- The alert level can be read by people outside the round, as decided. It does give something away.
- The summary says who won only for nuclear operatives, xenomorphs, cosmic cult and shadowlings.
- OOC lines from Discord show "[Discord]" and the name in the game, without title, patron colour or icon. Somebody banned only hears that the line was not passed on.
- When staff erase a player, their OOC lines go from the thread on Discord too, but only from the newest thread and not after a restart of the server.
- OOC that Discord did not take before the start of the round is dropped then, and not tried again.

### Open for the owner

- **A role of your own for the lobby ping (`discord.round_end_role`).** Should the button hand out that role too? For now it does not, because such a role could carry
  rights, and the message says that staff hand it out. With the setting empty the button gives and takes the bot's own role "New Lobby".

### Known limits

- What staff write in a closed thread while the bot is away is not passed on later, and they get no hint.
- If the webhook takes over while a post is on its way to Discord, that one line can appear in both places.
- A line of OOC that is just being handed to Discord when the round starts can still arrive.

### Checks

- The Release build, the YAML linter and all 268 tests under `_GraveShift.Discord` pass, those of the database on SQLite and on PostgreSQL. So do 262 existing tests that
  the changes can affect (admin help, administration, chat, database, round flow, game modes).
- The complete integration tests were not run on this state.
- Not tried: the real Discord, above all posting in a thread that was put away, locking, deleting messages of staff, and rate limits. All tests use a stand-in for it.
- No test covers: a missing right to delete messages in admin help, the notice about a ban, the clean-up after 3 days in the running bot, the sentences about who won,
  the goodbye when the server stops, and a change of the round channel during a round.

## Automatic updates, part 1: the scripts (2026-12-29)

`Tools/_GraveShift/pelican/`: `start.sh` (the new start command), `fetch-update.sh` (download) and `egg-install.sh` (Reinstall). **Nothing uses them yet.** The live server changes only when the
owner changes the start command and the install script in the panel, and that waits for the later parts and a trial on a second server. Plan: `Docs/Designs/auto-update-technical.md`.

### Choices made, to be told to the owner

- An empty file `update/try-again` gives a version that failed twice two more tries, so going back is not the only way out.
- Reinstall refuses if it can't check the signature. The empty file `data/updates/allow-unsigned` allows it once.
- Going back with the database works once for each update. The server then writes a list of what is lost (staff, bans, linked accounts) beside the copies. It holds players' data and is deleted after 90 days as well.
- Staff get one message if a new version is cut off five times in a row. It suggests that there is too little memory.
- Own files in `Resources/ConfigPresets` come along, but need names of their own. One with the name of ours is replaced.
- If the server is cut off exactly between copy and switch, there is one copy more until the normal rule clears it.

### Checks

- 104 tests with 6607 checks, none skipped, with a real PostgreSQL 16 (password and encryption too). 34 faults put in on purpose were all noticed. shellcheck is clean. Two independent attacks on
  the scripts came before the last repairs.
- **Not tried:** real Docker, Pelican, the panel's images, the real game, other versions of PostgreSQL, a large database, a real power cut. Whether the image for installing has `openssl` is not known.
- Stop while going back with a real database was tried at about 100 of 680 steps only.

## Automatic updates, part 2: signed releases (2026-12-29)

`.github/workflows/graveshift-release.yml` now has two ways. Without a public key in `Tools/_GraveShift/pelican/release-key.pub` (as today) it makes a normal release. With a key it adds the update
scripts, PostgreSQL's programs and the signed information, and waits for the owner's click. Guide: `Docs/release-signing-setup.md`.

### Choices made, to be told to the owner

- Once a signed release exists, a branch without the key can't release any more, unless `without_signature` is ticked on purpose.
- The signed release holds PostgreSQL's programs for versions 14 to 19 (`images.txt`). The list can be shortened once the owner's version is known.
- `client_download = server` makes no separate client file in a signed release, because nothing signed would cover it.

### Open for the owner

- `master` still has the old workflow. Started there, it publishes old code as the latest release, without a signature even once there is a key. It is only fixed when `master` is brought up to date.
- Lock files for the NuGet packages? They would make sure that a build always gets the same packages. Not urgent.

### Checks

- `tests/release.sh`: 223 checks, with and without a key. 22 faults put in on purpose were all noticed. Complete script tests: 104 tests with 6642 checks, none skipped. The files of graveshift-8 went
  through the new steps as a normal and as a signed release. Two independent reviews found 16 faults: 15 are repaired, the last one is the point about `master`.
- On GitHub (`29b67f10d3e`): all script tests passed, also with a real PostgreSQL. A made-up release was installed in the real images for installing and for the server, and PostgreSQL's programs 14 to 19 ran there.
- **Known, rare:** if Stop reaches a part of `start.sh` that is just starting a program, bash 5.2 can go round in circles, and the script hangs until it is killed. Seen twice in the tests, where Stop goes to
  all processes at once. The files were right after it, and the next start went on as it should. The trial on a second server has to show whether Stop in the panel can cause it at all.
- **Not tried:** the release workflow itself on GitHub (click, secret, hand-over between jobs, the real publishing), the PowerShell commands in the guide.

## Automatic updates, part 3: checks before the database is changed (2026-12-29)

Before the game changes a PostgreSQL database it checks what section 5.2 of `Docs/Designs/auto-update-technical.md` lists. If something is wrong it ends without having changed anything, and `start.sh` says why.

### Choices made, to be told to the owner

- **Applies to every server, also without `start.sh`:** a database with steps that this version doesn't know is refused. `database.graveshift_allow_newer = true` switches that off.
- With `start.sh` a database that doesn't exist is no longer made by the game, because an empty new one would hide a wrong name. It has to be made by hand first. Without `start.sh` nothing changes.
- A wrong password or name: no waiting, but `start.sh` starts the game again and again until the settings are right or Stop is pressed, as the plan says. The message on Discord only says that the database can't be reached; the console says why.
- A host name that isn't known is waited for, because it looks the same as a network that isn't up yet.
- On trial, a database that is set in another way (`localhost` instead of `127.0.0.1`) counts as another database.
- Steps that were once in Goob's code and were taken out again are no reason to refuse. There is one, from summer 2025 (`20250705002611_SpiderFriend`); the list is in `DatabaseGate.cs`.
- A new version that had to change the database has 2 hours for its whole start, also if the change itself was quick. Otherwise the script would end it after long changes, while it is still loading.
- `start.sh` only has a better description of one mark. Its number is 2 now, because every change raises it.
- The integration tests on GitHub now start a PostgreSQL, so that the checks and the saved characters are tested there on every pull request.

### Open for the owner

- **Checked in the history (2026-12-29):** no state of our branch since `9c052f5dc47` had a database step that is gone today. A database that was only ever used with our own releases passes the check. Only one that came from
  another server or build has to be compared first: `SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1;`. A step that this version doesn't know would keep the server off.
- Is it fine that somebody has to make a missing PostgreSQL database by hand when `start.sh` is used?
- With a wrong password or name, should the server stay off with a message that names the cause, instead of trying again and again? **Answered on 2026-12-29: yes**, see "Automatic updates: wrong database settings" below.

### Checks

- Full Release build without new warnings. 154 database tests with a real PostgreSQL 16, all passed: the new ones and the existing ones for saved characters, Discord, standing and merits. All 105 script tests
  and `tests/release.sh` (223 checks) passed.
- The built server was also started by hand on a PostgreSQL: new database, unknown step, database away and back, no copy, lost config. That was before the last two repairs (withdrawn steps, the mark that stays).
- The review found three faults: healthy databases from summer 2025 were refused, a version with long changes could be ended while loading, and no automatic run used PostgreSQL. All are repaired.
- **Not tried:** the PostgreSQL in the integration tests on GitHub, the live database, a change that really takes long, Windows, a real panel. The complete integration tests were not run.

## Automatic updates, part 4: the game's own part (2026-12-29)

The game looks for signed releases on GitHub, staff approve one with the command `serverupdate`, and the game downloads it, leaves the order for `start.sh` and ends after the round. Off by default
(`graveshift.update.watch`), and without `start.sh` nothing changes. The card on Discord is part 5. What was built differently from the plan: `Docs/Designs/auto-update-technical.md`, 3.11.

### Choices made, to be told to the owner

- Only a version that GitHub lists as published can be approved. A prerelease can't, even if somebody types its name and its signature is right.
- An approval ends if the download is wrong or the trial copy fails. A download that breaks off is repeated 5 times, after 1, 2, 4, 8 and 16 minutes.
- A version lower than one that is already approved is refused. The newer one has to be cancelled first.
- Only an approval that waits because of the person who gave it, the stop switch, the staff log or a trial can be given again by somebody else.
- If the right of the person who approved it or the database can't be read, the update waits.
- A short loss of the bot's connection takes nothing back once the order is there. A broken staff log or a longer loss does.
- If the config of the database is changed while the server runs, the update waits until the next restart.
- Beside the size of the copy 1024 MB stay free on the disk while an update is prepared.
- An admin can't approve or cancel with `sudo` in front, because then nobody could ask again whether they still have the right.
- Releases that are not accepted are told to staff once, then in one line at most once a day, however many there are.
- After going back to an older version nothing goes in by itself that was approved before. It has to be approved again.
- `clerkstop` holds an update that was approved on Discord back at once.
- Players are told when an update is ready, put off, and at the end of the round, but not again if a newer version takes the place of the first one.

### Open for the owner

- A version from another branch than the running one needs a second confirmation (`again`). GitHub's mark for a trial release is not signed, the branch is. This also asks once when the live server changes from today's branch to `master`. Is that wanted?
- Should the release workflow write into the signed file that a release is only for a trial, so that the live server refuses it?
- Switching the updates off in the config cancels an approval. Should it wait instead, and go on when they are switched on again?
- Admins in the game with the right "Server" see the messages about updates in the admin chat as well. Is that wanted, or only the staff log?
- An update that was approved by an admin whose right only comes from the server's config waits while that person is offline. Is that right?

### Checks

- Full Release build without new warnings, YAML linter, 404 tests of the updates with a real PostgreSQL 16, and 655 in the groups round end and restart, database and Discord bot (some are in both numbers), all passed.
  `LongStepIsNotCutOff` (part 3) failed once on a busy computer, because it gave a step only 4 seconds to be cut off. It waits longer now and still checks the same.
- **Two reviews** found seven faults, all repaired, most with a test: `sudo` hid who approved; any number of releases without our key gave as many messages; a trial release could look like a normal one; an approval outlived going back;
  Stop could be taken for a failed copy or a lack of space; `clerkstop` needed up to a minute; no test used the timer. After that: full Release build and YAML linter as before, 420 tests of the updates with PostgreSQL 16 and
  72 of stop switch, rounds and similar, all passed. The trial below was made before these repairs and not repeated.
- **One trial of the whole chain on this computer:** the packaged server, started by the real `start.sh`, installed by the real `egg-install.sh`, with a real PostgreSQL 16. Releases were made and checked by
  `make_release_info.py` and signed with a key made only for this. graveshift-40 found 41, tried the copy, downloaded it and ended on its own when it was empty; `start.sh` saved the copy and switched; 41 changed the database, and
  proved itself after 10 minutes and a round. 42 was approved, cancelled, approved again and installed after a round. A release with a foreign signature and one with the files of another version were refused.
  Neither password nor webhook address was in the console. GitHub and Discord were played by a program of our own, with real encryption.
- That trial found one fault, now repaired: after a cancelled and repeated approval staff were told twice that the new version runs.
- **Not tried:** the real GitHub and Discord, Pelican, players online while an update goes in, a round that ends by the shuttle in the packaged server, a large database, an encrypted connection to the database in the
  whole chain. The complete integration tests and the script tests were not run; the scripts are unchanged.

## Discord bot "Night Clerk", stage 4: lookup, roles for standing, private messages, 2026-12-29

Players see their own record with `/record`, staff see anybody's with `/lookup`. The bot hands out roles for standing points and command jobs, and writes private messages
to linked players who ask for them. There is a new database migration (`GraveShiftDiscordStanding`): **back up the database before the first start.** After the update,
`/clerk roles` has to be used once more, because it makes the new roles.

### Decided by the owner

| Question | Answer |
|---|---|
| Roles | For each department the highest of Newcomer (30 points), Night Hand (100) and Old Guard (200), and one for each command job with points and exam |
| Posts | Only for a role of 200 points or a new command qualification |
| `/lookup` of any player | Needs the right Admin. Notes only with the right to read them in the game |
| Private messages | Only for linked players who switch them on. The bot offers it once |
| `clerkstop` | Survives a restart, until somebody types `clerkstart` |

### Choices made while building, all easy to change

Standing:

- **During a round nothing about standing changes on Discord**, no role, no post and no message. "Show my standing here" leaves the round out. Otherwise anybody could see who got points,
  and that antagonists lose theirs. Only the end of a link takes the roles at once.
- **If the points of an antagonist can't be taken back in the database, the round does not count as settled.** Roles and posts then wait for the next lobby: two minutes,
  and then until the clean-up has worked. The private messages about that one round are left out, because nobody knows the right numbers in time.
- What somebody has when the bot sees them for the first time, or after a new link, is not posted. Each role is posted once per game account, also if it is lost and earned again.
- The post names the person on Discord, not the game account. The mention pings nobody.
- Only the main account counts for the roles.
- Without a channel for standing nothing is posted, and it does not come later either. The roles are still handed out.
- While the service record is switched off, or if the database does not answer, all roles stay as they are.
- Everybody is compared once a day and after each new connection. If the bot may not hand out a role, staff hear about it once.
- Somebody who joins the Discord server without a link costs no request to Discord and takes no place in the queue for roles. So a crowd does not hold up the players.
  This also holds for the role "Linked" of stage 1.

Lookup:

- A player's own record never says who gave a ban, and never mentions notes or bans that staff have hidden.
- **"Show my standing here" works once in 10 minutes per person** (`ClerkLookupSystem.SharePause`), in all channels together, because the bot is not held back by the slow mode of a
  channel. It shows only the points, never a ban.
- The staff log says who looked up whom, not what the answer was. `/lookup` stops with the stop switch.

Private messages:

- They have no buttons, because the bot does not hear clicks there. `/messages` changes them. If Discord says that somebody accepts none, both kinds are switched off.
- After the last link has ended, both are off. The offer still comes only once.
- The end of a ban is told within 5 minutes, but not for role bans, for bans that staff have hidden, or while another server ban is still active.
- The search for ended bans no longer locks the database for everybody at once. It reads first and then writes for each person concerned alone.

The stop switch:

- The stop is a file (`clerk-stopped` in the data folder of the server), not a line in the database, so that it also lasts when the database or the config is replaced. If the file
  is there but can't be read, staff actions stay stopped.
- `staff_actions = true` in the config does not end such a stop.

### Known limits

- Messages that wait are only in memory. A restart of the server loses them, and so does a fault of Discord that lasts longer than four tries.
- Roles change once a second. The first comparison of 500 players with a role takes over 8 minutes and goes on between rounds.
- With the setting `whole_round` for antagonists: if the database fails both when a row is marked and at the end of the round, the points stay, as they did before the bot.

### Checks

- The Release build (32 warnings, all known NU1903) and the YAML linter pass. So do all 347 tests under `_GraveShift.Discord`, those of
  the database on SQLite and on PostgreSQL 16, and all 307 under `_GraveShift.Merits`. Of 271 other tests on database, administration, playtime, lobby and game modes, 269
  passed in one run. The two others (`TryStopNukeOpsFromConstantlyFailing`, `TestAllConcurrent`) ran out of memory there and passed when run alone.
- The complete integration tests were not run on this state.
- Not tried: the real Discord, above all the offer after a click, the public post from a private card, private messages, and how fast it lets roles change. All tests use a
  stand-in for it. Hundreds of linked players were not tried either.

## Discord bot "Night Clerk", stage 5: staff commands, 2026-12-29

Staff act on the game from their channel on Discord: `/online`, `/round`, `/server`, `/kick`, `/ban`, `/roleban`, `/unban`, `/note` and `/warn`. There is a new database
migration (`GraveShiftDiscordActions`): **back up the database before the first start.**

### Decided by the owner

| Question | Answer |
|---|---|
| Staff against staff | From Discord nobody can kick, ban or role-ban staff with equal or higher rights. Nothing changes in the game |
| Limits per person and hour | 5 bans, role bans and kicks together, 5 lifted bans, 3 ends or restarts of the round. Settings |
| `/warn` | A message that pops up on joining and must be confirmed, kept in the notes. Staff see whether it was read. Later the same day: at once if the player is in the game |
| `/server roleplay` | Needs the right Server, and there is the same command in the game: `setroleplaylevel` |

### Choices made while building, all easy to change

All actions go one way (`Core/ClerkActions.cs`): checks, card, click, all checks again, limit, staff log, action, staff log.

- **"Equal or higher" looks at the whole person:** all rights of all accounts that are or were linked to the same Discord account count together, suspended entries too. A ban
  on any of these accounts would take the rights on Discord away. Only somebody with all these rights and at least one more may act.
- **Nobody can lift a ban on one of their own accounts from Discord.** In the game it works as before.
- An action counts before it happens, and is taken back if it did not happen. **After an error it stays counted**, because nobody knows then whether it was done.
- What staff do in the game does not count for the limits. 0 means no limit, and `/clerk check` points it out.
- The counted actions (`gs_discord_action`) hold only game accounts and nothing from Discord, so they stay when somebody's Discord data is removed. They are deleted after 30 days.
- `roleplaylevel` still only shows the level and needs the right Admin. Setting it is a command of its own, because it needs the right Server.
- A warning uses the messages that the game already has. Whoever is in the game at that moment sees it at once. "Dismiss for now" shows it again at the join after that.
- The test `MuchForTheWebhook` of stage 2 failed now and then, because it looked before the relay had deleted its last lines. It waits for that now.

Round and server:

- `/round mode` counts for one round, then the usual mode comes back. The card says for which round. A click after the round has started is refused, because it would mean another round.
  All modes can be set, see "four changes by the owner" below.
- **On Discord only the person who asks sees the mode.** The staff log says that one was set, and only the admin log of the game names it. Players see it as secret.
- `/round restart` works at any time, also in the lobby. Its card says that there are no closing scores. `/round start` counts for no limit.
- `/online` shows account names, staff first. Hidden staff stand among the players, except for staff with the right Stealth. If they were missing, the number of players would give them
  away. Staff who have stepped down to play stand among the players too.
- `/server bunker` and `/server roleplay` last until the server restarts, then the config file counts again.

Players:

- **A ban also names the computer that the player used last**, like the ban command in the game. If somebody with the same or higher rights last came in from it, only the account is
  banned. The card says so, but not who it is.
- Names are looked up exactly. The card shows account number, first and last visit. Everything but `/kick` also works for players who are away.
- A ban needs a length with its unit, or "Permanent" without a length. A role ban without a severity is High, in the game it is Medium.
- A kicked player reads the reason, but not who it was.
- The reason for lifting a ban is only in the staff log, because the game has no place for it.
- The staff log gets the number of a note or warning, never its text or whether it is secret.

### Answered by the owner on 2026-12-29, after it was built

| Question | Answer | State |
|---|---|---|
| Lifting a ban on one's own account from Discord | Refused | As built |
| A ban when staff with equal or higher rights last used the same computer | Only the account is banned | As built |
| A mode that staff set from Discord | Hidden from players in the lobby and the queue window, where it shows as secret | Built, see "four changes by the owner" below |
| Modes that the settings have switched off | `/round mode` offers all modes, these too | Built, see "four changes by the owner" below |
| `/warn` for somebody who is in the game | The message appears at once, otherwise at the next join | Built, see "four changes by the owner" below |
| "Show my standing here" (stage 4) | At any time, also during a round, but only points of settled rounds | Built, see "four changes by the owner" below |

### Known limits

- The game only knows the last computer of each account. Staff who last came in from another one are not noticed, and a ban of a shared computer hits them as well.
- If somebody uses the stop switch at the moment when a ban is already being written, that ban still happens.
- A host who only plays on the computer of the server and has no entry in the permissions panel is known to the bot from their first login after a start of the server. Between the start and that
  login they are not protected. `/clerk check` names hosts without an entry.
- Suggestions for `/unban` show number, end and reason of active bans to staff with the right Ban in the staff channel. The staff log says nothing about suggestions.
- People mentioned in a reason or note become "@?", because Discord sends no names with commands. The card shows it before the click.

### Checks

- The Release build (32 warnings, all known NU1903) and the YAML linter pass. So do all 398 tests under `_GraveShift.Discord`, those of the database on SQLite and on PostgreSQL 16,
  and 749 others: administration, `pardon`, notes, database, saved characters, lobby, rounds, roleplay level, game modes and `_GraveShift.Merits`.
- The complete integration tests were not run on this state.
- Not tried: the real Discord. All tests use a stand-in for it. Without a test: a restart while a server update waits, and a round that fails to start.

## Discord bot "Night Clerk", stage 5: repairs after two reviews, 2026-12-29

Two reviews of the finished stage found eight problems. All were real and are repaired.

### Choices made while repairing, all easy to change

- **The ban screen no longer names the admin** (owner's decision, planned for stage 6). It was brought forward: for the name the game asked the account service and waited for it, so the whole
  server stood still, and if the service did not answer, the banned player stayed in the game. Reason, date and length stay. This holds for bans made in the game too.
- **Hosts without an entry in the permissions panel are protected while they are away,** by the name in `console.login_host_user`, by `promotehost`, or by an earlier login from the computer of the
  server. This also counts for changing their links. Their own rights on Discord still need an entry when they are away.
- **A ban on the computer that a staff member's main account was used on last takes their rights on Discord away too,** as the game would not let them in either. A shared address does not count, because many
  people can have the same one. The same check keeps such players from writing into the round's OOC from Discord.
- **Nobody can lift a ban that names a computer of their own from Discord,** also one that names somebody else's account. All accounts count here that are or were linked to them.
- A refused action is in the staff log with what was asked and about whom. Before, only the reason was there.
- What a ban does with the computer is worked out before the last checks. So the stop switch works until the ban is really being written.
- Suggestions for staff commands only come in the staff channels, where the commands work too.
- `/round end` on an empty server says that the next lobby opens when somebody arrives, or with `/round restart`.
- If the database gives a new lobby no number, `/round` works again right afterwards. Before, it stayed blocked until a later restart.

### Open for the owner

- Should a ban on the internet address of a staff member take their rights on Discord away too? The game refuses such a connection, but housemates, schools and some providers share an address.

### Checks

- The Release build (32 warnings, all known NU1903) and the YAML linter pass. So do all 409 tests under `_GraveShift.Discord`, those of the database on SQLite and on PostgreSQL 16.
- 146 other tests pass (bans, administration, connection, commands, roleplay level, database, game ticking, lobby, round end, texts, join queue). They ran before the last repair, which only
  concerns the outbox of the bot.
- Two tests failed once each, `ClerkLinkTest.Erasing` and `ClerkOocTest.NotLater`. Both showed small faults in the outbox from stage 1, not in the tests: a pause could start too late if the clock
  moved on meanwhile, and the pause after a failed post could hold up what came after it, for example locking the round thread. Both are repaired.
- The complete integration tests and pre-commit were not run. Nothing was tried on the real Discord.
- Seen in a test on SQLite, not looked into: saving a player without a hardware number fails with "The data is NULL at ordinal 0" if one was saved before. That is official code.

## Automatic updates: wrong database settings, and PostgreSQL 17 (2026-12-29)

**The owner's decision:** if the password, the user or the name of the database is wrong in the settings, the server stays off and staff are told what is wrong. Before, it was started again and again.
A database that only can't be reached (down, network, still starting, too many connections) is waited for as before.

### Choices made

- PostgreSQL's own error code decides. There are four reasons instead of one, so that the message can say what is wrong: `wrong-login` (user or password), `no-database` (name), `no-rights` (the user may not connect or read) and
  `cannot-change` (the user may read, but not make the steps of the version). With the last one, steps that were already finished stay, and the message says so.
  The table of codes is in `Docs/Designs/auto-update-technical.md`, 5.2.
- PostgreSQL wants a password and none is set: `wrong-login` too.
- `pg_hba.conf` doesn't let the server in: `wrong-login` too, because PostgreSQL gives it the same code. The console names the file, also the lines of the script.
- **A new version on trial is not blamed.** It keeps both tries, isn't blocked, and its trial goes on after Start. The message says that the update is not the reason, except with `cannot-change`, where the update may want to change more than the old version did.
- A wrong name, host or port on trial still gives the older reason `other-database`, because the settings are compared first. Its message now also says what to check and how to go on.
  `no-database` on trial therefore means that the database was renamed or deleted in PostgreSQL, and its message says so.
- With several hosts in `pg_host`, one with a wrong password doesn't keep the server off while another one is only away.
  Npgsql leaves out a host that is away for 10 seconds, and then only the wrong one answers. The check takes that into account.
- Each message names what to check, says "Then press Start" and points to the console, which says a little more. Neither Discord nor the console shows host, user, database or password.
- Not certain, so it still goes on trying: a database that takes no connections at the moment (`55000`), and `require` encryption when PostgreSQL has none.
- Without `start.sh`, on a developer's computer for example, nothing changes. An older version of the game that knows only `unreachable` is tried again as before.
- `SCRIPT_VERSION` is 3. During the trial of the first version with this change the older script still runs: it stays off too, but only says "it refused to use the database". The console of the game says the rest.
- The integration tests on GitHub now use PostgreSQL 17 with a password instead of 16 without one. That is like the live server, and without a password no password can be wrong. The script tests on GitHub still use the 16 of the runner.

### Open for the owner

- If encryption is set to `require` but PostgreSQL has none, the server tries again for ever and the message only says that the database can't be reached. Should it stay off too?

### Checks

PostgreSQL 17 was the official image (17.12, the one in `images.txt`), unpacked and run without Docker: password wanted, SSL off, a login of its own that is superuser.

- Full Release build: 32 warnings, all the known NU1903.
- All tests under `_GraveShift.Updates`: 455 passed with PostgreSQL 17, none left out. With 16: 449 passed, 6 left out, because that one asks for no password (wrong or missing password).
  The real codes `28P01`, `28000`, `3D000`, `42501`, `53300` and `55000` came from a real PostgreSQL; `57P03` only from a stand-in.
- 78 other tests that use a database (saved characters, looks, Discord) passed with 17, before the changes of the review (`cannot-change`, several hosts, texts). They were not repeated.
- Script tests: all 106 with PostgreSQL 16 (6920 checks). The 22 with a real database (copy, going back, killed and stopped in between, password and encryption) also with 17 and the `pg_dump` and `psql` 17 that travel in a release
  (683 checks). None failed or left out. `tests/release.sh`: 223 checks, before the review.
- The real game with the real `start.sh` on PostgreSQL 17: missing database, wrong password, right password (90 steps, up), then on trial wrong password, no right to connect, right password. Each time it was started once and kept both tries. This was also before the review.
- `run.sh` could pass its test with password and encryption although its own PostgreSQL had not started. That is a failure now.
- **`LongStepIsNotCutOff` failed once** with 17 on a very busy computer. The log of PostgreSQL shows that the game's side cut off the `LOCK TABLE` of the database steps although its limit was 60 seconds.
  A small program with nothing but Npgsql 10.0.0 did the same with PostgreSQL 16: if all threads of a program are blocked for longer than the normal limit of the connection, some commands are cut off although they have a longer limit of
  their own (normal limit 1 second, blocked for 4: 1 to 7 of 45; limit 6, blocked for 9: 1 of 45; limit 30, blocked for 4: none). Exactly where in Npgsql this happens was not found.
  The test had a normal limit of 1 second, so that a short block was enough. Now it is 5 seconds, and the test waits 9 instead of 4. On the live server the normal limit is 30 seconds: the whole game would have to be blocked that long while a
  step is made. Then the step is taken back, and on trial one of the two tries is used. This was not changed.
- **Not tried:** the live database, Docker and Pelican, the message on the real Discord, the changed workflow on GitHub, 17 with the packaged server and a whole update. The complete integration tests were not run.

## A mistake in the config file keeps the server off (2026-12-29)

**The owner's decision:** "Refuse to start". The live server had `round_end_role` twice in `server_config.toml`. The engine then only logs an error and goes on without the whole file: another server name, no bot, and the old
local SQLite database instead of PostgreSQL. It crashed there, but it could also have run like that.

- `ConfigFileCheck` in `Content.Server/_GraveShift/Configuration` runs before the database is opened. It ends the game with code 1 and names each mistake on the console, with its line where that is known, and never with a value.
- Mistakes are: a file that can't be read, a setting or section that is there twice, a value of the wrong kind (the engine leaves out that setting) and a list or date (the engine doesn't know them).
- **Not a mistake:** a setting that nobody knows, because an update may have removed it. The engine already warns about it. A missing file is none either, as before.
- With `start.sh` it counts as a wrong setting: no try is used, one message to staff, and the server stays off until somebody presses Start. The new reason is `wrong-config`.
- The engine itself is unchanged, so its own long error still stands above our message.

**Checks:** full Release build with 32 warnings (all the known NU1903). All tests of the config check, the updates and the bans from Discord: 477 passed with PostgreSQL 16, 6 left out because that one asks for no password.
The script tests `refused` and `wrong_settings`: 380 checks. The real server with the owner's mistake ended with code 1, named both lines and made no database; with the mistake corrected it started.
Not run: the complete integration tests, and the live server.

## Discord bot "Night Clerk", stage 5: four changes by the owner, 2026-12-29

The owner's answers after stage 5 was built. No new settings and no change of the database.

### `/warn` appears at once

- Whoever is in the game gets the window of the game at once, the same that comes up at joining. Everybody else sees it at the next join. The answer to staff says which of the two it was.
- "Dismiss permanently" ends it. "Dismiss for now" shows it again at the next join, as with every message of the game. A message that is written while somebody is joining shows once.
- At once, the heading leaves out "since the last time you played on this server".
- A message that staff write inside the game still waits for the next join.

### A mode from Discord is hidden

- Players see the title and description of the mode Secret, "Secret Classic". The game already had such a stand-in (the third argument of `setgamepreset`), but Goob's lobby header and
  the queue window did not know it. All of them now ask `ServerGameTicker.ShownPreset`: lobby text, lobby header, queue window and the status page for the server list.
- **So a stand-in that is set inside the game now also counts in the lobby header and the queue window.** Before, these two gave the real mode away.
- The stand-in belongs to its round. Setting a mode for the next round no longer changes or reveals what the running round shows.
- Two messages to everybody named the mode when a start failed: the one that no map fits, and the one that the round restarts. They name the stand-in now. The messages to staff name the real mode.
- The vote for a mode is missing from the vote window if only one mode can be voted for and it is set already. A hidden mode does not count for that.
- A mode with a cooldown, such as The Tempest, is missing from that vote for some rounds after it was played, and that counts from the start of its round. While a hidden one is running, the
  vote looks as if the stand-in were played. So players could vote it in again for the next round; refusing that would give it away.
- **If a hidden mode can't start and the game plays another one, that one is hidden too,** and the usual mode comes back after this round. Before, players read its name, and it stayed for a
  second round. A mode set in the game without a stand-in falls back as in the official game: shown, and for two rounds.
- After the round, the closing scores and the summary on Discord name the real mode, and the usual mode comes back.
- Staff in the game see the real mode in the admin log, as for every secret mode. The lobby shows them the same as the players.
- What can still give a mode away: "Deathmatch" is only played on its own maps, so the map in the lobby can change with it.

### `/round mode` takes all modes

- The game hides no mode from the list for `setgamepreset`, so the bot offers them all, also those for tests. Modes that are switched off stand at the end of the list and say so.
- The card warns if the mode is switched off, and if there are too few or too many players at that moment. The number needed comes from the rules of the mode, because these decide at the
  start whether it can be played. It counts everybody in the game, while the start counts only who is ready.

### "Show my standing here" at any time

- **It adds up the history of points and leaves out all rounds that are not settled.** The totals in the database move during the round, so they can't be used. Nobody is refused because of
  the round.
- The points of a round count as soon as antagonists have lost theirs, which is a moment after the end of the round.
- If something in a round is still to be taken back (after a crash or a fault of the database), that whole round is missing for everybody until it is done. Then the missing points tell
  nobody who the antagonist was.
- A correction by staff during a round or in the lobby before it shows after that round.
- The card says that the points are as of the last round that is counted. `/record` itself is private and still shows the present points, as the game does.
- If two servers share one database, the bot does not know about a round that is running on the other server.

### Checks

- Tests for all four: the window on a real client with a reconnect, the lobby text, lobby header and status page before, during and after a hidden round, the message after a failed start,
  the warnings on the card, sharing during a round, after a broken-off round and with points of an antagonist that are not taken back yet, and the database query on SQLite and PostgreSQL.
- Not tested: the text in the queue window itself (it reads `ShownPreset`, which is tested), the message that no map fits, the preset vote, and anything on the real Discord.

## Automatic updates, part 5: the card on Discord (2026-12-29)

New releases of the server get a card in `discord.update_channel_id`, with buttons to install and to cancel. Everything is off by default. How it was built: `Docs/Designs/auto-update-technical.md`, 3.12.

### Judgement calls

- **Cancel works with one click, also after `clerkstop` and without a staff log.** It only takes something back. It still needs the right Server, a confirmed link and the right channel.
- **An older release keeps its Install button while a newer one is out,** as long as it is newer than the running version. It goes when a newer one is approved.
- **A deleted card does not come back.** Somebody has deleted it on purpose, and the command `serverupdate` still works.
- **Releases that came out before the channel was set** get their cards as soon as it is set, one for each that is newer than the running version.
- The card shows the name of whoever approved it last to everybody who can see the channel.
- Where the cards are stands in the file `data/updates/cards.json` and not in the database, because going back by hand can load a copy of the database from before a card.
- Eight changes are shown at most, then "and N more". The button "All changes on GitHub" compares the two commits.
- If a warning is new since the first click, nothing is approved, and the person has to look again.

## Discord bot "Night Clerk", stage 7: patron perks, 2026-12-29

Built before stage 6. A role on Discord brings its patron level to the linked main account, and boosters get Ember. The code is in `Discord/Patrons/`, the rule for the 7 days in
`PatronGrace.cs`.

### As decided by the owner

- Boosters get the lowest level, Ember. Perks end 7 days after the role is gone, and what the player chose is kept. Nothing happens until role numbers are filled in, and nothing needs them.

### Choices made, all easy to change

- **Boosters get nothing as long as all five role numbers are empty.** "Silent until the numbers are filled in" and "boosters get Ember from the start" can both be read otherwise, so the
  careful way was built. To reward boosters without any patron roles, the number of the booster role goes into `patron_role_ember`. **Question to the owner:** should it work without that?
- Leaving the Discord server, ending the link, and another main account count like losing the role.
- With a role for a lower level the high one stays for the same 7 days and then drops. A better role counts at once. A second loss does not start the days anew.
- Levels from before the update count as given by hand. The bot never touches those, whatever roles there are. `patron:set` makes any level one of these.
- If all numbers are taken out again, levels from the bot run out after 7 days.
- **`/links erase` deletes levels from the bot at once, with everything that was chosen for them, without the 7 days.** The owner has decided that erase deletes everything (2026-12-28), and the
  levels say that somebody had a role on Discord and until when. The card of the command says so. Levels by hand stay, and so do those of an account that belongs to somebody else on Discord by
  now. **Question to the owner:** is that right, or should the perks run out over the 7 days?
- Discord makes the role for boosters with the first boost. The bot looks for it as soon as a linked member has a role that is new to it, so the first booster does not wait for the next hour.
- The bot looks at everybody after each login, every hour and after a change of a setting, and at single people when their roles or links change. If the list of members can't be read, nothing ends.
- Players get no message when perks begin or end. Staff see the numbers with `/clerk check`, the log of the server names each change by the number of the account.
- `patron:set` now also says that its level stays, and that a deleted one comes back while the role is there. A level by hand wins even if the bot changes the same row at that moment.

### Changes outside the bot

- Migration `GraveShiftPatronGrace` adds three columns to `rmc_patrons`: `from_discord`, `role_lost_at` and `ended_at`. The third one is not in the plan: without it, a level that waits for a
  drop looks like one that has ended. The owner should back up the database before the first start.
- `GetPatron`, `GetAllPatrons`, `GetLobbyMessages` and `GetShoutouts` leave out levels that have ended.
- `LinkAccountSystem`: a ghost loses its colour at once when the level drops to one without that perk. Before, it kept it until the player left the ghost.
- `LinkAccountManager`: if the levels could not be written into the database at the start, it tries again at the next lobby. Before, no level could be given until a restart.

### Checks

- 29 tests for this stage pass: the rule for the days, the bot with a stand-in for Discord, and the database on SQLite and PostgreSQL. The tests for linking, the core, standing and
  private messages pass too, and the YAML linter.
- Not tried: the real Discord, and so the real role for boosters and a list of more than 1000 members. No test covers a level that begins while its player is still loading.
- With the three pieces of work of this day together (four changes, update card, patron perks): the Release build has no errors, the YAML linter finds none, and all 474 Discord tests and 420 tests
  of the automatic updates pass, on SQLite and PostgreSQL 16. The tests for game modes, lobby, notes, merits, migrations and the sandbox pass too. The complete integration tests were not run.
- After a review, five faults were repaired, each with a test: the mode vote and the fallback mode gave a hidden mode away, update cards were kept in the database, `/links erase` left the
  patron level, and the first booster had to wait. The Release build and the YAML linter are clean again. 488 Discord tests and 421 tests of the updates pass, and so do those for game modes, lobby,
  notes, database, migrations and the sandbox. Two of them failed first on the busy computer and passed when run again: `ClerkCoreTest.Shutdown(True)`, which measures time, and
  `NukeOpsTest`, which ran out of memory. The complete integration tests were not run.

## Discord bot "Night Clerk", stage 6: ban appeals, 2026-12-29

Players can appeal server bans and role bans on Discord. Set-up: `Docs/discord-bot-setup.md`, "Ban appeals". Until all three channels are in the config file, nothing of it shows.
**Make a backup of the database before the first start:** there is a new table, `gs_ban_appeal` (migration `GraveShiftBanAppeals`).

### Decided by the owner

- Proof is the link, or a code from the ban screen: in memory only, one per account, 24 hours, for one appeal, and only for accounts that the account service has confirmed.
- The public post shows date and length. The reason follows only when staff release it or write a public version. Other accounts, the banning admin and the talk of staff are never public.
- Accept, Shorten and Deny act at once, each with a reason. Whoever gave the ban may lift and shorten it, but not deny. Nobody decides about a ban of one of their own accounts.
- After a denial a server ban without an end can't be appealed again; other bans after 30 days. Staff can allow another appeal.
- If whoever gave the ban shortens it, the player can appeal again at once (2026-12-29).
- One open appeal and one waiting time for each ban. Three appeals per person on Discord and day. The public post of a ban from the running round waits for the end of the round.
- Somebody who is only matched by their connection or computer has no public post, learns nothing about the other person's ban, and never blocks the person whom the ban names.

### Choices made while building, all easy to change

- **The address on the ban screen** (`infolinks.appeal`) is unchanged. It already is our own Discord, not that of the parent project. It now also shows for bans with an end, together with the code.
- **Whoever is banned while they play gets no code at that moment,** but reads that they should join once more. The engine writes the reason for every kick into the server's log, and codes must not stand there.
- The buttons for staff are on the message in the staff channel, and the thread hangs on that message.
- Shortening counts for the limit of 5 lifted bans per hour, and starts the same 30 days as a denial, but not if whoever gave the ban shortens it: an end one minute earlier would otherwise be a denial, which they may not give. The player can then appeal again at once. "Allow another appeal" counts for no limit and works once for each appeal. Its reason is only for staff.
- For somebody who is only matched, the denial for a server ban without an end is final too, but only among those who are only matched. Whoever was denied on the named account can't begin again with a new account on the same computer.
- If a ban ends or is lifted in the game, its appeal closes within a minute.
- The decision is stored first and carried out after that. If the server stops in between, it is carried out after the restart, but not while the stop switch is on. If the new end of a shortened ban has passed by then, the ban is lifted.
- The new end is typed into one field, dates in UTC. Reasons of staff have up to 700 characters, answers of players 1000 (other accounts 500). A form is good for 30 minutes.
- Role bans that staff have hidden are in the player's list, without their reason. The public post only says "ban from roles", not which.
- Whoever gave the ban may release its reason. A released reason can be replaced, but not hidden again.
- After shortening, the public post keeps the old length, and the answer names the new end. Deleted posts are looked for once an hour and at each login, and are only made again while the appeal is open.
- The thread for staff names the number of notes, not their text, because not everybody there may read notes.
- Wrong codes count together with wrong linking codes, 5 an hour.
- The role "Appellant" is only for people without a link while they have an open public appeal. What they write in somebody else's post is deleted, with a hint at most once a day.
- `/links erase` always deletes the public posts at once, also during a ban. The answers are blanked when the appeal is closed. The row stays, because the waiting time belongs to the ban. The Discord number of somebody
  who is or was linked waits for the end of a server ban, like the link. Somebody who only appealed with a code loses it at once. An appeal that is written after the request has a public post again.
- If the bot moves to another Discord server, appeals without a finished decision come along and get new posts there. Otherwise nobody could decide them, and they would block the ban for good.
- **Also changed for `/unban`:** lifting a role ban now takes effect at once also for players in the game who were only matched by it. Before, they had to connect again.

### The owner has no limits (2026-12-29)

- Asked for by the owner. Setting `discord.owner_ids`, empty by default. The real number is not in the project, because everybody can read it.
- For an owner these don't hold: the three limits per hour, the rule against kicking and banning staff of the same or a higher rank, the rules about their own bans (lifting, deciding, denying), and that a server ban takes the
  rights on Discord away. So an owner whom somebody bans can lift that themselves.
- Still in force: the rights in the game and `clerkconfirm`, the second click, both logs, the staff channels and `clerkstop`. An owner can't kick or ban themselves.
- An owner who shortens a ban that they gave themselves starts the usual 30 days, because they could deny as well.

### Known limits

- With the log level "debug" the engine also logs what refused players read, with the code. The normal level is "info", and then it doesn't.
- A role ban that only matches a connection or computer has no ban screen, so nobody gets a code for it.
- Several people who are matched by the same ban share one open appeal and one waiting time.
- Codes are gone after a restart of the server. What somebody typed is lost if the form was open for too long.
- The reasons that staff give are public as they are typed. The form asks for no names, but nothing checks that.
- What somebody with the role "Appellant" writes in the wrong post while the bot is away stays there.
- After a change of the Discord server the bot can neither delete public posts on the old one nor allow another appeal for one that was closed there.

### Open for the owner

- Shortening counts for the limit of lifted bans, and the player waits 30 days after it. Right?
- Is the denial of somebody who is only matched by a ban without an end final too?
- May whoever gave the ban release its reason, and press "Allow another appeal"? Now they may.
- Should the public post name the roles of a role ban? Should staff be able to hide a released reason again? Now neither.
- Should players see role bans in the list that staff have hidden? Now they do, without the reason.
- The notice on the panel: "I keep your appeal together with your Discord number. If you ask them, staff can have the public post removed, and that number too. The number of a linked account stays until its server ban is over." Is that all right?

### Checks

- The Release build (32 warnings, all known NU1903) and the YAML linter pass. So do all 499 tests under `_GraveShift.Discord`, run in four parts, with the table on SQLite and on PostgreSQL 16. The machine was
  overloaded: `ClerkCoreTest` ran out of memory once, and once `Shutdown` took 11 seconds instead of at most 10. The next run passed without a change.
- 170 tests of administration, notes, bans, commands and connection pass. `PardonTest` expects that its ban and its unban have the number 1, so the tests of the bot now set both counters back when they are done.
- Of 424 tests of the database, merits and standing, 417 passed and 6 were left out, because this PostgreSQL asks for no password. One merit test (`ChangeInFlightAtCleanupDoesNotReachTheNextRound`) failed because the client
  got a sound without a file name. That has nothing to do with appeals, and it passed in two more runs.
- Joined with stage 7, and with the setting for the owner: the Release build (32 warnings) and the YAML linter pass, and so do 178 tests of administration, notes, bans, commands and migrations and all Discord tests.
  The answer to `/clerk check` is longer than one message now, so its tests read all parts.
- Not run: the complete integration tests, and PostgreSQL 17, which the live server has. **Nothing was tried on a real Discord,** and a code from the real ban screen needs a real account, because test players count as guests.

## Automatic updates, part 6: the change-over of the live server (2026-12-29)

The owner's public key is in the project. The guide for the owner is `Docs/server-updates-setup.md`. Why the steps are in that order, and what the egg file contains: `Docs/Designs/auto-update-technical.md`, 9.1 and 10.

### Judgement calls

- **A refused Reinstall counts as done for the panel,** as long as there is something to start. After an error code the panel would lock the live server because of a typing mistake. The reason stands in the install log as `NOT INSTALLED`, and the guide says to look there.
- **The old start command stays possible for good.** The install script leaves a small script with the name `Robust.Server` that calls `start.sh`, and the egg offers both commands. **Question to the owner:** is that right, or should the old one go after the change-over?
- **`start.sh` starts an old installation directly,** with a notice, instead of refusing.
- The field `Release` has `graveshift-NUMBER` as its default: the panel accepts it, the install script refuses it with an explanation.
- The description of the egg and of `Release` say what is true now. Name, uuid, images, variables and all other lines of the egg are as they were.
- **The trial on a second server is recommended in the guide, not required.** The plan says that the feature stays off on the live server until an update and the way back have worked on a second one. **Question to the owner:** does he want to do that trial?
- Uptime Kuma: the guide proposes an alarm only after about 10 minutes, so that updates don't set it off. A real crash is then also reported 10 minutes later. **Question to the owner:** is that right?
- **The workflow runs every signed release once before it asks for the click,** in the image of the live server and with PostgreSQL 17: installed, updated with a copy of the database, killed on trial, taken back, broken. If that fails, there is no release, and there is no switch
  to leave it out. It costs about 5 to 6 minutes more for each release (estimated).
- The first step of the guide is to set `Release` to `graveshift-9` before the first signed release is approved. With the old egg, `latest` would change the database without a copy.
- `serverupdate` typed before the server is up says "The server is still starting. Ask again in a moment." Before, it said that updates are switched off and the version is not known.
- **After the review, releases with `client_download = server` pass the trial too.** The trial stopped every one of them, because the game first works through the whole client and then names a checksum instead of the version. It now waits once, up to 7 minutes, and looks whether the server really hands out the client.
- `start.sh` no longer takes the small script `Robust.Server` for an old installation. After a cut-off Reinstall and the loss of `current.txt` it started itself without end. `SCRIPT_VERSION` is 5 (4 was never published).
- The guides were corrected after the review: a new copy of the database if the server has run in between; the name of the database after going back; no overwriting of an older copy; with a stolen key first cancel, then restart; where to press Reinstall on a locked trial server; the messages of the new steps of the workflow.

### Checks

- The whole chain with the real packaged game, PostgreSQL 17 with a password, and stand-ins for GitHub, Discord and Wings: `Docs/Designs/auto-update-technical.md`, 11.3. No fault in the scripts was found; the answer that came too early was the only fault in the game.
- Release build: 0 errors, 32 warnings. YAML linter: no errors. Tests of the updates with PostgreSQL 17: 457 passed, none left out. `ClerkUpdateTest`: passed. The 107 script tests with `TEST_ALL=1` on PostgreSQL 16 and the 223 checks of `tests/release.sh`: all passed. `shellcheck` and
  `actionlint`: clean. The complete integration tests were not run.
- After the review, on this computer while it was busy: the trial of a release with `client_download = server` took 5 min 38 s (5 min 25 s in the image of the panel, with a stand-in for Docker), that of one with `github` 3 min 50 s. The 107 script tests ran again with the changed `start.sh`, and `tests/release.sh` has 230 checks now (7 new ones for the answers to the launcher). All passed.
- The trial of the workflow passes here on a release packaged from the final code, run directly and in the image of the live server with a stand-in for Docker. It stopped four releases that were broken on purpose: a damaged file of the game, the wrong .NET, the wrong `pg_dump`, and a `start.sh` that forgets to change the database when going back.

### Not tried

- The new step of the workflow on GitHub and with real Docker. The real Discord: the card, the button and `/clerk check`. Rounds with players.
- A real panel: import, the disk limit, the choice of the start command, the names of pages (all read in the source), and the `docker` commands of the guide. The programs in them were tried with PostgreSQL 17 out of the official image, without Docker.

## Discord bot "Night Clerk": the staff menu, 2026-12-30

Staff can do with buttons, lists and forms what the slash commands do. There is no new setting and no change of the database. The commands stay as they are.

### Decided by the owner

- One message with buttons always stands in each staff command channel, and `/staff` opens the same menu. What a click opens is private to that person.
- A player is chosen from the list of who is online, or by typing a name. Then a card shows the player, with the buttons.
- Length of a ban: 1 hour, 1 day, 3 days, 1 week, 2 weeks, 1 month, permanent, or another length that is typed. The reason is always typed.
- Buttons without the right are hidden in the private menu, and the right is checked again at every click.
- Answered on 2026-12-29 after it was built: the page of its own for the round and the server stays; all staff who can use the menu see in the list who is connected; Discord's own settings for commands don't have to
  reach the menu, the rights in the game are enough.
- Checks, limits, rules about rank, the exception for owners, the second click, `clerkstop`, the staff channels and the staff log are those of the commands.

### Choices made while building, all easy to change

- **Actions for the round and the server have a page of their own,** "Round and server", in the same menu.
- One month in the list of lengths is 30 days, and typed months count as 30 days each. The card before the second click shows the days.
- A typed length is one whole number with one unit, or "permanent". "m" alone is refused, because it could mean minutes or months, and so are "3 days 2 hours" and "1.5 days".
  The typed reason is shown again then.
- A ban or role ban from the menu has the severity "high", like the command without that option. The card shows it.
- Nothing is chosen in advance in any list, so nobody gives a ban or a note with something that they have not looked at.
- Roles can also be found by a part of their name, because all of them together fill several pages.
- "Look up" and "Links" open as a message of their own below the card, so the card with the buttons stays.
- Choosing from a list never opens a form by itself, a button stands in between. Discord does not report the same choice twice, so whoever closes the form would be stuck.
- The three roleplay levels are buttons, not a list.
- Clicks that only turn pages have a limit of their own, 100 in 5 minutes. What does the same as a command ("Look up", "Links", "Who is online", every form and button that leads to a card)
  counts for the 20 of the commands, so a ban takes two of them, as with `/ban`. The limits per hour for bans and restarts are the same as before.
- The staff log has "used" with the name of the button for everything that does the same as a command, also if the card is cancelled or runs out.
- After Cancel, a click that comes too late or a refusal, the typed text is shown again, only to this person. "Write it again" opens the same form after Cancel and after the 60 seconds. The form is
  empty, because filling it in would mean that the bot has to remember drafts.
- The way back stands below "Confirm" and "Cancel" too. It does not lift the card: that runs out by itself.
- "Refresh the list" and "Another player" stay on the page of the list. After an action, the way over the card starts at the first page again.
- A search for a name or a role shows up to 25, and says that there may be more.
- If somebody deletes the message in the channel, it comes back within an hour, at the next login of the bot, or with `/clerk panels`. If a channel leaves the setting, its message is deleted.
- Kick is grey while the player is away. A refusal because of rank only comes after the reason was typed, as with the command. Otherwise the menu would show who is hidden staff.
- The message in the channel shows both pages to everybody who can see the channel. Whoever lacks the right is told so at the click.
- **Whoever has the right Moderator, Ban or EditNotes sees in the list who is connected,** although `/online` needs the right Admin. The list has only names and marks no staff.
- A form opens before the right is checked, because Discord wants it at once. The check comes when it is sent.
- "Start the round" is grey outside the lobby, "End the round" while no round runs, and of the two buttons for new players and the three roleplay levels the one that is in force. The page has
  "Refresh". An old page that is out of date does no harm, because the action is checked again.
- The page shows the number and state of the round to everybody who can open it, and the setting for new players and for the roleplay level only to staff with the right Server.
- **It never says which game mode is played or set,** also not in the lists of modes or on the page about a mode. A mode that is switched off says so, as in the suggestions of the command.
- "Who is online" from the menu is written into the staff log, because `/online` is too.
- An announcement is typed into a box with several lines and becomes one line, as with the command. The card shows it as the players will read it.

### Game modes in one message, with a page about each, 2026-12-30

Asked for by the owner: two pages are of no use for a drop-down, and there should be a place that shows in full what each mode does.

- "Next game mode" is one message with up to three lists, because Discord allows 25 entries in a list: several threats mixed, one main threat or a fixed pair, and calm or special. **Which mode belongs where is
  our choice** and stands in `ClerkGameModes`. A new mode that nobody has sorted appears in the first list. With more than 25 of a kind there is another list. If that takes too many rows, all kinds share the lists,
  up to 100 modes. After that the message says how many are missing and names `/round mode`.
- The small second line of an entry is the description that the game shows to players in the vote, cut at 100 characters. "SecretCosmicCult" has that of "Secret" there, as in the game.
- Choosing a mode opens a page about it and sets nothing. The page is not in the staff log and counts as a look around. Only its button "Set for this round" or "Set for the next round" is an action, with the card,
  limits and log of `/round mode`. In the staff log it is `staff-mode-set` now instead of `staff-mode`, never with the name of the mode.
- The numbers of players on the page are read from the game and are those of the card. It says "should be ready", because the number in the mode itself only counts for votes, while those of its rules can stop the start.
- The detailed texts are in `game-modes.ftl`, one for each mode. A mode without a text says so on its page, and a test fails.
- A post of the bot can have several lists now (`ClerkPost.Menus`). Buttons and lists of messages from before still work: a page button shows all modes, and the old list opens the page about the mode.

### Known limits

- The bot needs "View Channel" and "Send Messages" in the staff command channels now. Without them only the message is missing, and the staff log and `/clerk check` say so.
- A thread in the setting for staff command channels gets no message, and the check reports it. `/staff` and the other commands are not concerned.
- In the staff log an action from the menu stands under the name of its button, such as "staff-round-restart" instead of "round restart". The rest of the line is the same.
- **Who may use which command in Discord's settings (Integrations) does not count for the menu,** and neither does "Time out members". Discord checks both only for slash commands. The right in the game,
  the channel, the rank, the limits and the second click count. The owner should know this before the update.
- If a choice in any list is refused in a message of its own (too many clicks, an error, `clerkstop`, a lost right), Discord is not expected to send the same choice again until something else was chosen or
  the page was opened anew. After too many clicks and errors the bot says so. The false Discord of the tests can't show this.
- Looking around in the menu is not in the staff log: opening it, the card of a player, and the list of active bans with their reasons under "Unban". `/unban` suggests the same bans without a line too.
- An older version of the bot does not know the buttons. After going back to one, the message in the channel has to be deleted by hand.

### Checks

- The Release build (32 warnings, all known NU1903), the YAML linter and `SandboxTest` pass. So do all 651 tests under `_GraveShift.Discord`, run in six parts, with the table on SQLite and on PostgreSQL 16. 69 of them are
  about the menu: buttons by right, a right or the stop switch lost between two clicks, forged ids, names with special signs, more than 25 entries, old menus after a new login, and that the game mode is never named.
- While the menu was built, `ClerkCoreTest.Shutdown(True)` took longer than its 10 seconds in two of three runs on the busy machine. It passed in the last run without a change. It did the same before the menu.
- After two reviews the menu was changed: it counts and logs like the commands, shows typed text again, has a way back on every card and keeps the page of the list. `SandboxTest` was not run again, since
  nothing in the shared projects changed after it. In the last run `ClerkUpdateTest.ChannelMoves(True)` failed once before it began, because the test pool could not bring server and client to the
  same tick. The whole part passed when it was run again without a change. The same fault of the pool is in a log of 2026-12-24.
- No code of the notes, bans or administration of the game has changed, so their tests were not run again. The complete integration tests were not run either.
- **Nothing was tried on a real Discord.** Worth a try there: the message in the channel, a form that is closed and opened again, and a menu that was open during a restart.

### Also in this version: a quiet log for a monitor

- Asked for by the owner: the questions of Uptime Kuma should not fill the console, but only those from its own address. Setting `status.quiet_addresses`, empty by default.
- The engine writes these lines and can't choose by address. So while an address is set, its lines (`statushost.http`) are raised to warnings, and `StatusLogFilter` writes the same lines as
  `statushost.requests`, without `/status` from those addresses. The engine itself is not changed.
- Tried on a running server: the address in the setting is hidden for `/status` and shown for `/info`, another address is shown, and a wrong entry is reported.

## Secret+ Lowpop only starts with traitors and thieves, 2026-12-30

- Goob's list for this mode (traitors, some thieves) had never been connected to its rule, so it drew from the same tables as Secret+ High, big threats included. Found while the game modes were described for
  the staff menu. Decided by the owner: connect it. Both draws at the start use the list `SecretPlusLowpop` now, and the page about the mode says so. Later events are as before.
- What is not spent at the start stays in the budget of the mode, which makes heavier later events a little likelier. Its own list of later events has no dragon, blob, zombie outbreak or xenomorphs.
- Asked by the owner, unchanged: the approval of a release stays at the end, before it is signed. One at the start could not cover the signing, because GitHub asks for each step that needs the key.

## Merge into master, and a website, 2026-12-30

The owner's answers:

| Question | Answer |
|---|---|
| Merge the work branch into `master`? | Yes, now. Pull request 1 was merged with a merge commit (`7a6a2ce5487`), so the history stays whole. Releases are made from `master` from now on. |
| Where the wiki's pages come from | The game's guidebook, turned into web pages automatically, plus our own pages. |
| Who edits | The owner. Others suggest changes through a link on each page, and the owner accepts or refuses them. |
| Where it lives | GitHub Pages, at `skellyvamps.github.io/GraveShift`. An own domain can follow later. |
| How players get the role for the lobby ping | During onboarding on Discord, so the website says that and not "Ring me". The bot only leaves its button out if `discord.round_end_role` is set. |

Chosen on the way: the official job "Hunt for Heisentests" lost its timer. It ran every 15 minutes, and on `master` it would have run
the tests around the clock and opened issues in our repository. It can still be started by hand.

The labels of the releases up to graveshift-12 point at the old `master`, because GitHub refuses a label on a commit whose workflows differ
from it. The builds themselves come from the right code. Releases from `master` don't have this problem.

Chosen while building the website (`Website/`, guide for the owner in `Docs/website.md`):

- The tables of what each job needs, and of starting skills, are made from the game's files, so they follow every change. Other numbers on
  our own pages are written by hand; `Docs/website.md` lists them.
- Doors and machines are drawn closed, not welded, and without lights, as the game draws them without power.
- Every picture is listed with its licence and maker on the credits page.
- If anything in the build fails, the website stays as it was.
- Two headings in the game's guide on xenobiology began with four `#`, which the game doesn't know. They have three now.
