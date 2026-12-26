# Imperial Space feature inventory (reference only)

Sources: the public Imperial Space repository (commit 579411bb7, 2026-12-15), read on 2026-12-21; its website; its English announcement video.

**Licence warning.** Imperial Space's own code, prototypes, text and art are all rights reserved (ICLA/IELA). Nothing from it may be copied, ported, translated or adapted into GraveShift. This file describes behaviour only, in our own words, so that we can design our own versions. The public build is deliberately incomplete; "Complete in public repo" says how much of each feature is actually there.

**Size:** small = one item or tweak, medium = one self-contained system, large = a game mode, antagonist or whole subsystem. **GraveShift** says whether this fork already has an equivalent.

## Headline features from the website and video (mostly not in the public repo)

- **Voice chat:** whisper/normal/shout modes with different ranges; push-to-talk or voice activation; per-player mute; voice radio separate from text radio with two simultaneous channels and per-ear routing; channel access by headset encryption keys and dependent on telecom servers; a PDA calling app; voice through holopads and station announcements; situational voice effects and per-channel sounds; client-side replay recording including voice.
- **Index:** per-department points given or taken only by other players (heads for their department; captain, head of personnel and AI everywhere); roles unlock by Index instead of playtime; a PDA history app; an Inspector role whose audit of a random department moves that department's points; the AI treated as station command with a new law set; a mandatory in-game test for head roles; antagonist rounds not counted.
- **Also mentioned:** more atmos gadgets, a choice of station generator, many mechs and modules, self-refilling chemical dispensers, a job-based skill system taught in the library, remade and new maps, genetics, modsuit crafting, station goals, tool and suit upgrades, a medical rebalance, more traitor tools and implants, rebuilt response squads.

## Medieval setting and magic

### Mana-based spellcasting framework

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - upstream magic at Content.Shared/Magic (SharedMagicSystem, SpellbookSystem, SpeakOnAction) plus Goob wizard spells at Content.Shared/_Shitcode/Wizard; no mana resource, no cast-time-with-slowdown framework found
- **What players get:** Characters with a mana pool can cast spells from their action bar. Each spell costs mana, usually has a cast time shown as a progress bar that can slow the caster or be interrupted, and makes the caster speak, whisper or emote an incantation. Mana refills over time, is shown as a six-step HUD alert, and can be scaled by species, job and trait or boosted by worn items that state their regen bonus on examine. Some spells can be forced without enough mana at the cost of self-damage. Spell shapes supported: fire at a point, spawn something at the cursor or on the caster, conjure an item into a free hand, teleport, and multi-target spells where several targets are marked before release.
- **Notes:** No entity prototype in the public repo carries the mana component, and no job or loadout hands out a spell book, so nothing can actually cast as shipped. Depends on other Imperial folders outside this area (ImperialStore, TargetOverlay, Minigames, PhaseSpace, ShockWave, ImperialLightning). Folder carries its own licence note (ICLA, named individual copyright holder), separate from the general all-rights-reserved notice.

### Fire school spells

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - fireball/projectile spells at Resources/Prototypes/Magic/projectile_spells.yml and homing projectiles at Content.Shared/_Shitcode/Wizard/Projectiles/HomingProjectileSystem.cs; no cursor-steered projectiles or multi-target marking
- **What players get:** Fireball in three sizes with a heat-shimmer visual. Magic arrow with three branches: a volley fired at several marked points, arrows that steer toward the mouse cursor (one, three, or a ring of nine), and homing arrows that chase marked targets. A delayed point explosion with upgrades that turn it into a small star, a blast channelled along a line, or a blast split in two opposite directions. A touch-style boost that injects a target to make it move faster.
- **Notes:** Prototypes and sprites are present; unusable without the missing mana-bearing characters and tome distribution. Locale lists the boost under the light school while the files sit under Fire.

### Out-of-character speech moderation panel

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - only upstream chat censor classes at Content.Shared/Chat/V2/Moderation; no flagged-speech review panel or strike/auto-ban flow
- **What players get:** In-character speech is scanned against a list of immersion-breaking words (modern slang, gaming jargon and similar). Matches appear in an admin panel with the offending words highlighted, the speaker's character, job and recent strike count; an admin marks each as acceptable or a violation. The first two violations send an automatic warning message; later ones mark the player with a visible curse icon and schedule a short escalating temporary ban (5 minutes up to an hour) unless pardoned. Admins also get commands to warn or pardon manually and per-admin handling statistics for the round and all-time.
- **Notes:** Requires database tables/methods for violations and resolves (present in the public repo's Content.Server/Database) and an icon prototype class in Content.Shared/Imperial/Nrp, both outside this area. Word list is Russian-language. Feature toggle and ban delay are server config values.

### Wider medieval setting content (locale only)

- **Size:** large · **Complete in public repo:** no
- **GraveShift:** none - no medieval setting; unrelated crafting/enchanting exists at Content.Goobstation.Shared/Enchanting
- **What players get:** Text exists for a full medieval setting: armour, helmets, cloaks and peasant clothing, bows and crossbows, crafting stations (forge, leather, wood, stone, alchemy, wizard bench), ores and materials, keys and locked doors, barrels of drink, animals and monsters playable as ghost roles, rune items, amulets, and a red-versus-blue team deathmatch with shops and banners. None of it is playable from the public repo.
- **Notes:** About 775 entity names are localised here but no matching entity prototypes, maps or game-rule code were found in the public repo (spot-checked nine IDs, none present). Treat as names only.

### Bound spell tome with elemental essence shop

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - wizard spellbook and action upgrades at Content.Shared/Magic/SpellbookSystem.cs and Resources/Prototypes/_Goobstation/Actions/wizard_upgrades.yml; no per-school essence currencies or owner-bound tome
- **What players get:** A mage carries a personal tome that binds to the first player who holds it; one tome per mage, and nobody else can open it. Opening it shows a shop with four schools (fire, light, water, darkness) where spells are bought with four matching essence currencies. A separate archmage-point currency gates higher tiers; most spells come in beginner, intermediate and master versions. Several tome variants exist with different starting budgets (base, college archmage, wandering mage, tribal shaman, rebel mage, legion mage).
- **Notes:** Relies on the Imperial custom store system outside this area. Tome sprites are present. Nothing in the public prototypes spawns or issues the tomes.

### Learning by doing: essence gained from casting and hitting

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** Using spells feeds the mage's tome. A successful cast, or a spell projectile hitting a valid training target, has a chance to add essence of the relevant school to the caster's bound tome, so practising a school lets you buy more of it. Conditions restrict this to targets of a certain kind or life state.
- **Notes:** A kill-based training variant exists only as an empty stub. Also includes two generic helper effects (add a reagent to a solution; conditions on target components / mob state).

### Light school spells

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - blink/teleport at Resources/Prototypes/Magic/teleport_spells.yml and Content.Client/_White/Blink; no healing-hand or light-orb spell found
- **What players get:** A short-range blink teleport with a longer-range upgrade and a phase-out visual. A blinding projectile, upgraded to a blinding burst on impact. A healing hand conjured into a free hand that heals whoever it touches, with stronger tiers that also heal the caster. A small floating light orb companion that follows and lights the way.
- **Notes:** Same caveat: content present, no public way to obtain it.

### Water and ice school spells

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - force wall and smoke at Resources/Prototypes/Magic/forcewall_spells.yml and smoke_spell.yml; no directional growing wall with rotate preview, no beam orbs
- **What players get:** A stamina-draining projectile in two strengths. An ice barrier that grows outward from the chosen spot in a line, with a preview that can be rotated with the middle mouse button before placing; higher tiers are tougher and longer. A smoke screen with larger and irritant-laced upgrades. One to three conjured orbs that each fire an armour-piercing ice beam at marked targets.

### Darkness school spells

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - homing projectiles at Content.Shared/_Shitcode/Wizard/Projectiles; singularity/gravity-well code is upstream only; no steerable black hole spell
- **What players get:** A black hole that follows the cursor, pulls things in and finally bursts, in three sizes. A petrifying hand that turns a touched creature to stone, with an upgrade that petrifies anything touched. A cursed-arrow family mirroring the fire arrows: volley, cursor-steered and homing variants across three tiers.

### Mixed-school spells: lightning, sleep duel, shockwave

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - Content.Shared/_Shitcode/Wizard/TeslaBlast and upstream Content.Server/Lightning; no sleep-contest spell
- **What players get:** Lightning bolts at marked spots, with a chained version hitting up to three targets and fire-infused variants. A sleep projectile that starts a head-to-head arrow-key contest between caster and victim, where the loser falls asleep; the upgraded version cannot backfire on the caster. A master-tier shockwave around the caster that weakens and blinds everyone nearby. These cost essence from more than one school.
- **Notes:** The shockwave's action description still contains a placeholder for its mana cost, suggesting it is unfinished.

### Arrow-key sequence minigame

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** An on-screen overlay shows a random sequence of up/down/left/right arrows that the player must press in order within a time limit. Longer sequences are generated at higher difficulty. It is used to resolve the sleep spell as a contest between two players.
- **Notes:** Built on a generic Imperial minigame framework that lives outside this area (Content.Shared/Imperial/Minigames). Arrow icons are present.

### Spell aiming aids and visual effects

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - projectile trails at Content.Shared/_Shitcode/Wizard/Projectiles (Trail/EntityTrail); no placement ghost preview or cursor-steered projectile
- **What players get:** While a placement spell is selected, a ghost image of what will appear is drawn under the cursor and can be rotated with the middle mouse button. Multi-target spells show a targeting overlay for marking several points or creatures. Spell projectiles get heat-distortion and particle shader effects, some projectiles visibly steer toward the mouse, and teleport spells play a phase-out effect.
- **Notes:** Targeting overlay and phase-space pieces come from other Imperial folders; one shader prototype sits at Resources/Prototypes/Imperial/Shaders.

### Melee weapon wear and repair

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** Every melee weapon has a condition value that drops a little with each hit. As it wears through several stages the weapon's damage (including two-handed bonus) falls, and at zero it breaks with a sound and is destroyed. Hitting certain unsuitable targets wears it much faster. A consumable repair item restores condition; trained repairers restore double, while untrained repairs make the weapon wear faster afterwards, and a freshly over-repaired weapon briefly deals bonus damage.
- **Notes:** The system attaches to nearly all melee weapons automatically, so porting would affect the whole game. No repair item, repairer role or fast-wear target prototypes exist in the public repo; only spell-conjured hands reference the component. A rust mechanic is referenced in a comment but disabled.

### Petrification status

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A petrified creature is frozen in place as a grey statue, cannot act, and shows as turned to stone when examined. The effect wears off after a time and the victim returns to normal.
- **Notes:** No petrification/statue status found in GraveShift's Goob, Shitcode, Lavaland, DV or White trees.

Not fully read: Resources/Textures/Imperial/Medieval/Gun/Charmer and Melee/hand.rsi (sprites only glanced at by folder name; not opened); Content.Server/Imperial/Medieval/Magic/Triggers and several small helper components under Magic/Other/Spells (read class summaries only, not full logic); Resources/Locale/en-US: no Medieval locale found

## Antagonists and game modes

### Vampire antagonist with three specialisations

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (no vampire/bloodsucker antagonist found; only an unrelated lifesteal gun upgrade in Content.Shared/_Lavaland/Weapons/Ranged). Closest in spirit: Changeling/Shadowling/Heretic under Content.Goobstation.* and _Shitcode
- **What players get:** Up to three crew members become hidden vampires who drink blood from other people to fill a blood meter; blood is both a resource that slowly drains and the currency that unlocks powers at set thresholds. Every vampire starts with a base kit (a summoned blade, a sleep gaze blocked by eye protection, self-healing, stealing blood from or healing their servants). Once they have fed, they pick one of three permanent paths through a selection window: a blood-magic path (tentacle strike, bat swarm and bat form, turning into a blood puddle to pass obstacles, a rage buff), a shadow path (break cuffs, invisibility that costs blood, a teleport anchor, a blinding trap, a decoy clone) or a brute path (speed burst, short blink with smoke, area flash stun, rage buff, a knockdown lunge). Each path ends with a final 'ascension' that upgrades one signature ability; a chaplain standing nearby hurts the vampire. It ships as its own game preset plus a dynamic-mode entry, with objectives to drink a blood quota, kill a target, steal high-value items and escape.
- **Notes:** Code, prototypes, HUD alerts, status icons, start sound and textures (Resources/Textures/Imperial/Stellark/Vampire) are all present. Depends on Imperial's crew-skills system in the game rule and on a role component living outside the Imperial folder (Content.Shared/Roles/Components). Locale is Russian only. The convert-ghouls objective is commented out.

### Free-for-all traitor deathmatch mode

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - upstream DeathMatch rule only (Content.Server/GameTicking/Rules/DeathMatchRuleSystem.cs); nothing with shop economy, bounties or arena respawn
- **What players get:** An admin-selectable non-roleplay mode where everyone spawns scattered around the station as a lone agent with a combat PDA that opens an equipment shop without a code and a starting currency balance. After a short spawn-protection window (no damage taken or dealt), players hunt each other: each kill steals part of the victim's balance, kill streaks are announced, the current leader is marked with an icon and carries a bounty, and repeat kills on the same person within a few minutes do not count. First to the kill limit wins, or the top scorer when the timer runs out, followed by a detailed ranking and award screen (first death, biggest spender, best streak and so on). The station is kept powered for the duration, and background battle music plays.
- **Notes:** The arena map (Resources/Maps/Imperial/SyndieBattle/RespawnMap.yml), music with attribution file and English plus Russian locale are present. Uses Imperial's crew-skills system and a very large custom shop catalogue (about 2,100 lines) that references many Imperial item prototypes from other folders; I did not verify every listing resolves.

### Privateer crew game mode scored by loot value

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - Goob has a different pirate antagonist built around ransom and resource siphoning (Content.Goobstation.Server/Pirates: GameTicking/Rules, Ransom, Siphon, Objectives)
- **What players get:** A round type where a captain and up to fourteen crew spawn on their own ship with pirate accents, random pirate names, several loadout variants and icons that let them recognise each other. Their goal is to haul as much valuable property as possible back to the ship; at round end the game appraises the ship against its starting value, lists the five most valuable stolen items and declares victory if the gain passes a target.
- **Notes:** The main rule loads a ship map at Maps/Imperial/Shuttles/newhorizont.yml which is NOT in the public repo; only a debug map (Resources/Maps/Imperial/Maps/PiratesNewHorizon/pirate_map_debug.yml) is present. Preset title/description reuse upstream pirate locale keys. Uses Imperial crew skills.

### Terror spider caste roster

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** none (no terror spiders; only upstream giant spiders)
- **What players get:** A family of about a dozen playable giant spider types forming a hive, each with a job: a tanky frontline knight, a web-spinning spitter, a stealthy lurker, a berserker that must keep biting to survive, a wall-and-door breaker with EMP attacks, a fragile venomous killer, a bodyguard, a healer with healing bolts, a brood mother, and prince, princess and queen leaders. Several can place special webs; the royals lay eggs of three tiers that hatch into further spiders as ghost roles, so the nest grows over time. Each type exists as a player-controlled version and a hostile AI version.
- **Notes:** Prototype-only, built from upstream components plus a base action implant defined in another Imperial folder (Resources/Prototypes/Imperial/Other/Spider_Queen), which is outside my area. Locale mentions a terror-spider game rule, but I found no game rule or event prototype that spawns them, so in the public repo they appear to be admin/map spawned. One file, about 2,900 lines; sprites under Resources/Textures/Imperial/TerrorSpider.

### Vampire servants (ghouls) and their cure

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Shadowling thralls (Content.Goobstation.Server/Shadowling/Systems/ShadowlingThrallSystem.cs) cover the 'antagonist converts crew into servants' idea, but not tied to vampires
- **What players get:** A vampire can turn a living person into a bound servant through a right-click action, up to a cap of five. Servants get a faction icon, a private radio link with their master, their own blood meter that decays, and a small share of the master's abilities; the master can drain or heal them remotely. A chaplain can perform a short rite to free a servant, unless the master has already ascended, and when the vampire dies all servants are released and shown a notice window.
- **Notes:** Part of the vampire system; cannot be ported separately.

### Ninja 'stay unseen' objective with reveal effect

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (upstream ninja only: Resources/Prototypes/Objectives/ninja.yml)
- **What players get:** The space ninja gets an extra objective to never be spotted. If another player has clear line of sight to the uncloaked ninja within about a dozen tiles for several seconds, the objective is permanently failed; hiding in a container or cloaking keeps them safe. When spotted, the ninja sees a glitchy on-screen warning overlay with a fading text effect.
- **Notes:** These folders carry a license.txt naming an individual copyright holder under Imperial's contributor licence (ICLA), so this is explicitly restricted content. The objective is wired into the upstream ninja event in Resources/Prototypes/GameRules/events.yml.

### Extra ninja objectives: protect a traitor's target and inflict a specific damage type

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (no deal-damage or protect-traitor-target objective found in Content.Goobstation.Server/Objectives)
- **What players get:** The ninja can roll two new side objectives. One asks them to keep a specific person alive, and that person is deliberately chosen from the kill targets of the round's traitors, so the ninja ends up working against the traitors. The other asks them to personally deal an amount of one randomly chosen exotic damage type (radiation, cellular, shock, caustic or poison) to a target within a set range, without overshooting or putting the target into critical or dead state with too much of it.
- **Notes:** Replaces the ninja's miscellaneous objective group so these compete with the upstream research-theft objective.

### Consent-based revolutionary recruiting

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (no consent prompt for revolutionary conversion found; only upstream flash conversion)
- **What players get:** Head revolutionaries recruit through a right-click option instead of only flashing. The target gets a pop-up asking whether they agree to join and can accept or refuse; the attempt cancels if either party moves away, goes down or the target ignores it. A refusal puts a visible 'declined' status on the target that blocks further offers for a while (they can dismiss it themselves), and the recruiter gets a cooldown status before they can ask anyone again. Security and command still cannot be recruited.
- **Notes:** Includes alternative head-rev briefing text for a consent-only mode. Alert icons are in Resources/Textures/Imperial/Interface/Revolution. Russian locale only.

### Deathmatch respawn arena and PDA redemption machines

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A dead player in the deathmatch mode gets a 'return to battle' panel; pressing it puts them in a separate lava obstacle course as a small cat, and reaching the exit respawns them on the station with a comeback currency grant. Failing the course just means a short wait before retrying. Around the station are machines that accept other agents' PDAs and pay out currency for them, and a purchasable pinpointer leads to the nearest machine.
- **Notes:** Tightly coupled to the deathmatch rule; listed separately because it is a distinct mechanic.

### Syndicate-subverted cyborg mid-round antagonist

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - emagged-borg law handling exists upstream (Content.Shared/Silicons/Laws/Components/EmagSiliconLawComponent.cs) but no game rule that picks a borg as a traitor helper was found
- **What players get:** On higher-population rounds, a few minutes in, one station cyborg player who opted in is secretly subverted: it is treated as emagged, gets a garbled top-priority law telling it to help Syndicate agents, and receives objectives to keep one traitor alive and help another finish their tasks. The role requires prior playtime as a cyborg.
- **Notes:** Rule is added to presets in Resources/Prototypes/game_presets.yml. Russian locale only.

### Uplink cyborg modules for traitors

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - several Syndicate borg modules exist (Resources/Prototypes/_Goobstation/Entities/Objects/Specific/Robotics/borg_modules.yml, Resources/Prototypes/_Trauma/Entities/Objects/Specific/Robotics/borg_modules.yml: advanced weapon, dartgun, surgery, rescue, jammer etc.) but not the kidnapping kit
- **What players get:** Traitors (not nuclear operatives) can buy four cyborg modules to install in a friendly borg: a kidnapping module with a self-refilling sleep injector and a tool that instantly cuffs sleeping people with energy ties; a medic module with basic medicine, a recharging stabilising injector and a special defibrillator; an upgraded combat module with a self-reloading energy SMG, energy sword and sturdier shield; and a top-tier tools module.
- **Notes:** Prototype-only; sprites in Resources/Textures/Imperial/SyndieBorg.

### Pirate doubloon economy, ship shop and selling console

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (Goob pirates use ransom/siphon rather than a shop currency)
- **What players get:** Pirates have their own coin currency and a fixed shop terminal on the ship selling ammunition (including cannonballs and grapeshot), boarding tools, medical and surgery kits, drug kits, a lot of alcohol, cosmetic clothing loot boxes and novelty items. A pirate-flavoured cargo selling console and pallets let them turn stolen goods into coins, and a special token item is used as an ingredient for pirate recipes.
- **Notes:** Sprites and Russian plus partial English locale are present.

### Pirate gadgets: heat-triggered bombs, power drain, eyepatch HUDs and gear

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none for heat-triggered explosives or eyepatch HUD crafting
- **What players get:** Pirates get bombs that go off when exposed to hot air or touched with a lit welder or lighter, a power-draining device that triggers its own station announcement, prototype magnetic boots, and craftable eyepatches that double as chemical, flash-proof, welding or all-in-one HUDs. There are also pirate uniforms, belts, coats, ID cards, PDA, airlocks, posters, a stamp and a pirate code book.

### Pirate brews: resistance-changing essences and a monster-summoning potion

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** Pirates can mix several alcohol-based 'essences' that temporarily change how much damage of certain types the drinker takes, shown in the reagent guidebook as percentage changes, along with a detox chemical. A special murky potion transforms the drinker into a huge, very hard-hitting abomination allied with the pirates. A rum-drinking pirate parrot is available as a ghost role, and prefilled recreational syringes come in a drug kit.

### Spider Clan ninja faction kit and ghost roles

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none beyond the upstream space ninja (Resources/Prototypes/Roles/Antags/ninja.yml)
- **What players get:** Event ninja characters in three colour themes (green, red, blue, each with an alternate look) that ghosts can take from spawn points, with matching suits, helmets, masks, gloves, boots, backpacks, air tanks, a scarf and recoloured energy katanas. The faction has its own radio channel and headsets, access level and ID cards (including an agent-style one), a locker, a banner, a handheld terminal that shows crew suit-sensor locations for tracking targets, and a scanner-style 'mind analyser' machine for their base.
- **Notes:** Prototype-only, no custom code. The spawners are marked as having no objectives, so this is event/admin content. Russian locale only.

### Team deathmatch soldier roles and loadouts

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - upstream free-for-all DeathMatch only (Content.Server/GameTicking/Rules/DeathMatchRuleSystem.cs, Resources/Prototypes/Maps/arenas.yml); no class-based team spawners found
- **What players get:** Ready-made ghost-role spawn points for two-sided team fights in three camouflage themes (urban, forest, snow). Each theme and side offers six classes: rifleman, machine gunner in very heavy unremovable armour that slows movement, grenadier with a rocket launcher, medic, commander and sniper, each with a fixed kit and team-flavoured names. Admins or mappers place the spawners to stage events.
- **Notes:** Prototype-only: no game rule, scoring or map for these roles in this folder. Loadouts lean on items from other Imperial folders (station content, DeadSector weapons) and on Imperial's crew-skills and stamina-resistance components. Locale is under Resources/Locale/ru-RU/Imperial/TDM.

### Ninja frequency-copying headset

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** The ninja wears a special headset with no key slots that is immune to EMP. By using it on another person (or on a headset) and completing a short hidden action, the ninja copies every radio channel that target can use, and can then listen and talk on them. Examining the headset lists the channels copied so far.
- **Notes:** Also under the ICLA licence file with a named copyright holder. Uses a sprite from the SpiderClan texture folder.

### Zombie handicaps and restored hands

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none for these restrictions (GraveShift has other zombie changes in Content.Goobstation.Server/Zombies, e.g. silicon zombies and symptoms)
- **What players get:** Zombies can no longer pick up items, take off what they are wearing, or drag anyone who is not also a zombie, which stops them using weapons and tools. On turning, a zombie is guaranteed a pair of hands and the ability to pull, loses complex interactions, and starts taking pressure damage in vacuum according to a configured value.
- **Notes:** The server half lives under _SystemsSupplementation rather than the Zombies folder and hooks into the upstream zombie system, which has small Imperial edits.

### Tracker removal tool that raises loot value

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** High-value station items are treated as carrying a hidden tracker, visible as a hint when examined. A pirate tool removes it after a ten-second action with a small bang, which raises the item's sale price and leaves a note that something was ripped out, so only pirates profit fully from stealing these items.

### Admin command to change a creature's faction

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - faction changes exist as reagent/status effects (Content.Goobstation.Shared/EntityEffects/ChangeFactionEntityEffect.cs, Content.Goobstation.Shared/NPC/ChangeFactionStatusEffectSystem.cs), no dedicated admin command found
- **What players get:** Admins get a console command that takes an entity and a faction name, with autocomplete, wipes its current AI factions and assigns the chosen one. Players only see the effect: a mob or character becomes friendly or hostile to different groups during events.
- **Notes:** Locale in Resources/Locale/ru-RU/Imperial/FactionChangeCommand.

### Honkmother clown outfit

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none for this outfit (Honkmother-themed items exist elsewhere, e.g. Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Melee/nullrod.yml)
- **What players get:** A themed clown costume consisting of a mask, a business-style suit and shoes, bundled into a starting gear set for a 'jestmaster' character with the usual clown accessories. It is cosmetic apart from the mask counting as a clown mask.
- **Notes:** The gear set is not referenced by any job or role in the public prototypes, so how players obtain it is not visible here.

### Traitor objective to steal the warden's award pistol

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none for this item (generic steal objectives exist upstream)
- **What players get:** Traitors who are not the warden can be assigned to steal the warden's commemorative sidearm, as a high-difficulty theft objective.
- **Notes:** Matched only because of the folder name 'Objectives'; the pistol itself is defined in Resources/Prototypes/Imperial/Other/TFG/Weapon, outside my area. The other 'Objectives' folders are covered under the ninja and deathmatch entries above.

Not fully read: SyndieBattle shop catalogue (Resources/Prototypes/Imperial/SyndieBattle/syndiebattle_uplink.yml, about 2,100 lines) was only skimmed; individual listings were not checked against existing prototypes; SpiderClan clothing and loadout files were inventoried by ID and component type only, not read line by line; ForTDMRoles forest and snow variants were assumed to mirror the urban files (same line counts) and not read separately; Terrorspider per-caste stats were summarised from the Russian descriptions and component list, not read in full

## Settings and event content

### Pocket-dimension stalker creature (SCP-106 style "Old Man")

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - Slaughter Demon blood crawl (Content.Goobstation.Shared/SlaughterDemon) and a pocket-dimension item (Content.Goobstation.Shared/Teleportation/Components/PocketDimensionComponent.cs) cover parts of the idea; no puddle-trap/pocket-map hunter
- **What players get:** A player-controlled monster that lays up to about ten corrosive floor puddles around the station, with placement rules (not in space, not on walls, not too close to another puddle or right under a person). Anyone who steps in a puddle is frozen, screams and is dragged asleep into a separate dark pocket-dimension map where they take damage over time and are hunted; the monster gets a notice that a victim has arrived. The monster can switch into a ghost-like travel form, enter and leave its dimension, hop between its puddles and remove them. Victims escape by finding a special skull in the dimension, which drops them at a random puddle (or a fallback spot) with a few seconds of puddle immunity.
- **Notes:** Server-only code (about 1100 lines) plus the pocket map file, polymorph forms, actions and sounds are all present. The creature's base mob prototype lives in Resources/Prototypes/Imperial/Seriozha/SCP/SCP.yml. Uses godmode toggling and forced sleep during the drag-in.

### Body-hijacking three-stage monster ("Nothing There" style)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (closest are changeling body mechanics in Content.Goobstation.*/Changeling, which work differently)
- **What players get:** A monster that burrows into fresh, non-rotting human corpses and walks around wearing them, then bursts out in a shower of gibs when it chooses or when the shell is killed. After inhabiting five bodies it can turn into an egg and, about thirty seconds later, hatch into a far stronger true form. The true form has permanent hand-weapons that regrow, a wind-up heavy strike and a bone-shard projectile, and it has its own looping theme sound.
- **Notes:** Server-only systems split into body control, egg, arsenal, music and paused-map parts; prototypes, polymorphs, sprites and audio present.

### Roster of playable containment-breach creatures

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A set of tough ghost-role monsters for a containment-facility event: a plague-doctor who throws silencing syringes and a 'cure' that turns targets into obedient zombies, a burning man who ignites people on hit and is hurt by water, a regenerating swordsman with an unremovable deflecting blade, a friendly slime, a huge regenerating devouring reptile, an invisible stalker that lays fake traps, small eye-pod pets, a spider swarm, a shapeshifting fox woman, plus hostile shadow copies and crystals. Most share a private radio channel, slip immunity, flash immunity and a theme-music toggle.
- **Notes:** Built almost entirely from stock components (melee, passive regen, polymorph, stealth, devour, timed spawners); no custom code beyond the two creatures listed separately. Balance numbers are event-scale.

### Underground containment facility setting kit

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** Everything needed to map and run a secret research complex: a seven-step clearance ladder (levels one to five, administration, overseer council) with matching ID cards, job icons, armoured doors and airlocks per level, door remotes and an access configurator. Also dedicated radio channels with keys and headsets, stamps, directional and warning signs, dozens of posters, themed walls and line markings, lockers per department, vending machines, a paperwork vendor with pre-written forms, fax machines, station beacons, ambient-music emitters, decorative trash and a facility fabricator.
- **Notes:** A game preset entry for the facility event exists but has no rules attached and is hidden from votes; the facility map itself is not in the public repo (only the pocket-dimension map is). About 12 of 451 localized entity names in this folder have no matching prototype.

### Facility factions, ghost-role presets and faction shops

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - ghost-role presets, ERT gear and store/uplink framework exist (Resources/Prototypes/_Goobstation/Roles/GhostRoles); none of these factions
- **What players get:** Dozens of ready-made humanoid roles with random names, loadouts, implants and faction alignment: disposable test subjects, guards, scientists, engineers, medics, administrators, a judge and detective, many named task-force squads with commanders, an elite crimson guard, and outside groups such as insurgents, a rival occult coalition, a clockwork church, a blood cult, a federal anomalies unit and a private dealer firm. Each side has its own armour, uniforms, radio and a handheld or stationary shop (over 200 listings) paid for with a facility credit currency. Each role has its own long briefing text.
- **Notes:** Data-only, very large (one file is about 18,000 lines). Several hardsuits for a developer-themed squad are included.

### Military-surplus firearm arsenal (Dead Sector)

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - large gun selection under Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns and base game; not these models or calibres
- **What players get:** A catalogue of about twenty modern-style firearms (pistols, a revolver, SMGs, assault rifles, marksman and sniper rifles, a light machine gun, a rocket launcher, pulse rifles) with their own calibres. Ammunition comes in standard, armour-piercing, tracer, subsonic and special variants, with magazines, loose boxes and crates, plus molotov cocktails.
- **Notes:** Data-only. A few localized items (one rifle and some magazines/boxes) have no prototype in the public repo; some sprites are shared with other Imperial folders (Felix).

### Real-world style gun pack

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns and base guns cover the same weapon classes with different models
- **What players get:** Forty-three firearms modelled on recognisable real guns: ten carbines and assault rifles, thirteen SMGs, six pistols and revolvers, five shotguns, four sniper rifles, three machine guns, a grenade launcher and a rocket launcher. They come with matching cartridges, about seventy magazines and ammo boxes; heavier guns must be wielded and some shift the camera when aimed.
- **Notes:** Data-only on stock gun components. No locale folder exists for it, so names are hard-coded in prototypes (mixed English/Russian) and there are no descriptions; about 750 texture files.

### Colonial marine setting (mostly unpublished)

- **Size:** large · **Complete in public repo:** no
- **GraveShift:** partial - only RMC14-derived props and xeno structures (Resources/Prototypes/_RMC14); no marine jobs or squads
- **What players get:** In the public repo players only get one item: an operation commander's blue-and-gold cloak. The locale files describe a much larger marine game setup with four squads (leaders, riflemen, medics, engineers, mech pilots), commanders, squad radio channels and access, marine guns and armour, hardsuits, a special-forces modsuit, a sentry turret and squad vending machines.
- **Notes:** Of 151 localized entity names only 7 have prototypes anywhere in the public repo; only one prototype file and three sprite sets are in the folder. Treat as not available.

### Recontainment rack and containment field for the pocket-dimension creature

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A strap-down structure wired to a signal trigger. When activated with a victim buckled in, a station-wide sound plays, the victim is injured and screams, and after roughly half a minute every puddle is wiped and the creature is yanked back next to the device in its ghost form. It then goes on a five-minute cooldown. A special containment field and generator variant is included for building its cell.
- **Notes:** Depends on the creature feature above; uses device-link signals.

### Task-force call-in admin command

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none found (no ERT call command located by grep in Content.Server or Content.Goobstation.Server)
- **What players get:** An admin picks one of about 23 named squads from a list; the server plays that squad's own arrival jingle and a gold announcement, then loads the squad's shuttle on a fresh map so ghost-role players can deploy from it.
- **Notes:** The shuttle grid files the squad entries point to (a /GM/seriozha/... directory) are absent from the public repo, so the command would announce and then fail to load. The C# sits just outside the named area folders but is driven by SCP-folder prototypes.

### Facility weapons and hazards

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - turrets, pulse weapons and gravity grenades exist in base/Goob content; no flamethrower-with-tank or memetic damage found
- **What players get:** Special equipment for the facility: a two-handed flamethrower fed from a refillable backpack tank, self-recharging pulse sidearms, a heavy charge-up laser, a compact SMG with its own ammunition, deployable faction turrets, an electrified gate hazard, an anti-air prop and a gravity-well grenade. Also a new 'memetic' damage type with a short-lived hostile apparition and goggles themed around seeing it.
- **Notes:** Data-only; flamethrower uses stock clothing-slot ammo provider and solution ammo.

### Afterimage and distortion trail visuals

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** yes - Content.Goobstation.Shared/Sandevistan (SandevistanAfterimageComponent) with Content.Goobstation.Client/Sandevistan, and Content.Client/_Shitcode/Wizard/Trail
- **What players get:** A visual effect that makes a character look like they are slipping out of phase: fading shadow copies trail behind them as they move, or ghostly duplicates shimmer around them, with a smooth fade-out when the effect ends. It is used by a speed-boost implant and a medieval blink spell elsewhere in the fork.
- **Notes:** Public repo has the components, data classes and copy helpers, but the client system is an empty shell: the code that actually draws the shadows is not published. Carries its own contributor licence notice file.

### Orbital bombardment beacon

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - stock cluster/scattering grenades (Content.Server/Explosion/EntitySystems/ScatteringGrenadeSystem.cs); no long-duration area strike
- **What players get:** A throwable beacon that, once triggered, saturates a roughly thirty-tile radius with staggered explosions for about two minutes. Blasts land at varying distances and delays so the whole zone stays lethal for the duration.
- **Notes:** Built as nested cluster payloads; relies on an Imperial-specific scattering grenade component that lives outside this area (ImperialScatteringGrenade), which is present in the public repo.

### Federation money, trading terminals and exchange machine

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - the store/currency framework and space cash exist (Content.Server/Store, Content.Goobstation.* store UI); no second currency, public shop terminals or exchange machine found
- **What players get:** A second currency in many denominations, a computer shop that sells weapons, ammo, explosives, masks, helmets, bags, gear, uniforms, medicine and food for that currency, a separate weapons-only terminal with its own categories, and a cash machine that converts between the new currency and regular station credits at a fixed rate.
- **Notes:** Data-only on the stock store system; several hundred listings.

### Military and stalker-style wardrobe (Dead Sector)

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - generic armour, gas masks and shields exist; not this themed set
- **What players get:** A big wardrobe of armoured vests and plate carriers, protective suits, about thirty helmets and berets, a dozen-plus gas masks and respirators, field backpacks, faction jumpsuits, a headset with department keys, starting loadouts and a large squad riot shield.
- **Notes:** Data-only, over 1000 texture files in the matching Textures folder.

### Cyberpunk bar cocktail menu and bar sign

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none for these drinks (other fork drink sets exist, e.g. Resources/Prototypes/_NF/Reagents/Comsumables/Drink/drinks.yml)
- **What players get:** Twenty-four new mixable drinks, each with its own recipe, flavour text and unique glass artwork that changes as the glass fills, built around a new neutral synthetic alcohol that is brewed by heating and also sold in cans. A matching neon bar sign option is included.
- **Notes:** Data-only reagents, reactions, flavours and glass entities; about 195 texture files. Drink names and the sign come from a third-party video game.

### Outside-corporation crew kit (engineers, mercenaries and visitors)

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - ghost-role and loadout framework and coloured lights exist; not this faction
- **What players get:** Spawnable visitors for events: a rival corporation's chief engineer, engineers and atmos tech with their own access level, ID cards, PDAs, headset, lockers, pre-packed duffels and a long-range fax. Also a hired mercenary with gun safe and webbing, a syndicate scout, a lost syndicate agent, a freelance courier and a delivery-outpost worker, each with a spawner and loadout. A set of dirty, dark red and dark violet light bulbs, tubes and fixtures for moody mapping is included.
- **Notes:** Data-only; names are hard-coded in Russian in the prototypes. One loadout is also referenced from another Imperial folder (Felix).

### Toggleable chase music for monsters

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Goobstation.Client/Nullspace/NullspaceSystem.Audio.cs has automatic chase music, but not a player-toggled one
- **What players get:** A monster player gets an action button that turns a looping chase track on or off, heard by everyone nearby. It stops automatically when the monster is downed and returns when it recovers.
- **Notes:** About 100 lines; easy to recreate.

### Anomalous collectible items

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - the underlying mechanics (solution regeneration, stealth clothing, self-recharging guns, hand teleporter) exist in base content; no such themed set
- **What players get:** A handful of special objects for the facility setting: a self-refilling cure-all pill bottle, a self-refilling stimulant drink, a protective ring that slows the wearer, a hat that turns the wearer invisible on toggle, a living gun that regrows its own ammunition, a mind-altering smoke, short-range hand teleporters and an ID that opens everything.
- **Notes:** Data-only.

### Linked diaries that share one text

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** Special paper items that mirror each other: whatever is written on one copy instantly appears on every other copy in the world, letting holders pass messages at any distance.
- **Notes:** Only the component and a 49-line server system exist; no prototype, sprite or locale in the public repo uses it. Trivial to recreate.

### Bug-planet drop event props

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - a helldiver ghost role and gear exist (Resources/Prototypes/_Goobstation/Roles/GhostRoles/Fun/helldiver.yml) and hive props under Resources/Prototypes/_RMC14/Entities/Structures/Xeno/Hive; no spawning nest, tracker or event bomb
- **What players get:** Props for an alien-extermination event: a destructible nest that spawns a hostile alien every ten seconds, a handheld tracker that points at nests, a huge fast-fuse bomb that comes with its arming disk and shows up as a warp point, a drop-pod style locker, and a bulky two-handed specimen to carry back as a side objective.
- **Notes:** Five small data-only prototypes using stock components.

### Field medicine kit (Dead Sector)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - tourniquets exist with a deeper wound model (Content.Server/_Shitmed/Medical/Tourniquet), handheld crew monitor and blood packs are in base content
- **What players get:** Combat-medic supplies: blood-restoring saline and stronger plasma packs, a reusable tourniquet that stops bleeding quickly, a reusable airway tube that treats suffocation, an anti-radiation injector, a pre-filled kit, and a handheld terminal showing squad members' health.
- **Notes:** Data-only; reusable items are done with an unlimited one-item stack.

### Dead Sector set dressing and small items

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - flares and tinned food exist (Resources/Prototypes/Entities/Objects/Tools/flare.yml, Resources/Prototypes/_Goobstation/Entities/Objects/Consumable/Food/Containers/tin.yml); props are unique
- **What players get:** Scenery and small items for a ruined-colony setting: tyres, a makeshift wind turbine, a petrol generator, broken and old televisions, a folding light mast, a display table, a monument, themed lockers and airlocks and recruitment posters. Also a set of government and police stamps, several kinds of tinned food with empty-tin trash, and green and blue signal flares with boxes.
- **Notes:** Data-only decorative content.

### Space-opera empire costume kit

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (only an unrelated modsuit firing mode with a similar name in Content.Goobstation.Shared/ModSuits)
- **What players get:** A themed dress-up set: white trooper armour and a dark-lord armour, each a sealed suit with a helmet that has a light, a black uniform and cloak, a self-recharging light blaster, two faction ID cards, a banner, three posters and a plush trooper.
- **Notes:** Data-only; based on a third-party film franchise, so there is a separate IP consideration beyond Imperial's own licence.

### Watching shadow creature

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A floating, space-proof shadow figure, in an AI-controlled version and a player-controllable version, with its own voice sound. It reflects shots, and when touched or used by an allowed target it plays a sound and vanishes.
- **Notes:** Data-only; character taken from a third-party video game.

### Purple club staff outfit set and decor

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** A themed outfit line for a purple-branded bar/club crew: bags, several uniforms including a geisha dress, beret and cap, shoes, gloves, belt and webbing, two kinds of glasses, a mask, hair flowers, an armour vest, plus the brand's ID card, PDA, headset and radio key. Decor includes eight advertising posters and two coloured light tubes with fixtures.
- **Notes:** Data-only. Two music-player structures named in the locale have no prototype in the public repo. Textures sit under Resources/Textures/Imperial/VlClothes/PurpleChase.

### Decorative waterfall rock

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A rock-wall tile with an animated waterfall running down it and a looping water sound nearby, for hot-spring style maps.
- **Notes:** Single data-only prototype with one sprite set and one sound.

Not fully read: Resources/Locale/en-US: no matching folders exist for any of the area names (all locale is ru-RU only); Resources/Locale/ru-RU/Imperial/Seriozha/SCP/Fredik21: the two long text files (role briefings and pre-written paperwork, about 2,200 lines) and the 35 per-role briefing files were only skimmed; Resources/Prototypes/Imperial/Seriozha/SCP/Fredik21/scp.yml: 18,000-line file read by id/component listing and spot checks, not line by line (the 235 shop listings and 61 loadouts were not individually reviewed); Resources/Maps/Imperial/Maps/SCP/STARIC.yml: pocket-dimension map confirmed present but its layout was not inspected; Texture and audio folders for all areas: checked for existence against prototype references only, not reviewed individually

## Science, medical and character systems

### Xenogenetics: creature gene samples, splicer and combiner

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (Goob xenobiology slime breeding in Content.Goobstation.Shared/Xenobiology is a different mechanic; no gene splicing found)
- **What players get:** Science gets a handheld tool that pulls a gene sample out of a living creature (mice, rabbits, cats, carp, xenos, goliaths and so on) and injects it into another creature or crew member, one gene per body. Each sample has a random quality percentage shown on examine, and the effect depends on it: faster or slower legs, a jump ability, no need to breathe, free movement in zero gravity, stronger claw-like melee, an acid spit, a short-range teleport, a tentacle attack with armour but slower movement, or making a hostile animal docile. Many genes also add a visible body part overlay (cat ears, fins, jaw, blade arm) and the carrier gets a status icon. A tabletop machine merges two samples of the same kind into one of higher quality.
- **Notes:** Code, prototypes, sprites (Resources/Textures/Imperial/Xenogenetics) and ru-RU locale are all present. Genes are seeded onto mobs via edits to upstream mob prototypes (xeno.yml, carp.yml, space.yml, asteroid.yml, animals.yml), so a port must also touch base mob files. Gene samples have placeholder English names in the prototypes; only ru-RU locale exists. The combiner's processing timer is declared but not used (instant combine). Depends on upstream JumpAbility, goliath tentacle action, magic projectile/teleport spell events.

### Crew skills (job-based skill restrictions)

- **Size:** large · **Complete in public repo:** no
- **GraveShift:** none found
- **What players get:** Every character has a list of skills determined by their job (botany, basic medicine, construction tiers, hacking, atmospherics, piloting, pharmacy, surgery, robotics, shooting and more), visible on examine. Lacking a skill blocks or penalises the related activity, e.g. building, using certain machines or interfaces. Skills can be learned from manuals (alone or with a teacher), bought from a book vending machine or cargo literature crates, or loaded from neuro-cards through a brain implant; borgs get them via an upgrade chip. There is a limited number of memory points, a library access level, and admin commands.
- **Notes:** The public repo only contains the data components, prototype classes, the skill and job skill-group definitions, and a public API whose methods are empty stubs that always return false. All actual logic (skill checks, examine, manuals, teaching, brain interface, neuro-cards, borg chips, vending machine, crates, bookshelves, commands) is absent - only ru-RU locale strings describe them. Many Imperial role/game-rule prototypes reference the skills component.

### Xenogenetics research branch: safe creature cubes, meat slime, biomass recipes

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has rehydratable cubes and xenobiology cubes (Resources/Prototypes/_Goobstation/Entities/Objects/Specific/rehydrateable.yml, _Goobstation/Xenobiology/.../xenobiocubes.yml) but no delayed-hatch 'safe' cubes or meat slime
- **What players get:** Three new research nodes in the experimental branch unlock the gene tools and a set of biomass-printed creature cubes. Adding water to these cubes produces a harmless cocoon that hatches after about 20 seconds (and can be destroyed with one hit before that) into a carp, space bear, carp-shark or xeno, giving science a controlled source of creatures to harvest genes from. There is also a passive, fast-breeding meat slime that can be butchered for meat.
- **Notes:** Recipe packs are wired into the upstream lathe.yml. One recipe named after a meat-wheat bushel actually produces a plain potato (looks like a placeholder).

### Chemistry rework: new temperature-dependent medicines

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has its own extended medicine/chemical lists with some same-named reagents (Formaldehyde, Antihol, SilverSulfadiazine, Calomel, Cryostylane) in Resources/Prototypes/_Goobstation/Reagents/medicine.yml and chemicals.yml, but not this specific chain
- **What players get:** Chemists get a chain of new medicines and intermediates: a toxic catalyst, formaldehyde, a burn-relief acid, two anti-toxin/anti-radiation drugs, two brute-healing drugs plus an upgraded DNA-based version, and a hard-to-make radiation cure. Several only reach full strength when the patient is chilled to very low temperatures, overdoses cause vomiting and jitters, and some recipes need heating and release gas or explode if mishandled. A second set adds a saline-glucose blood restorer, a burn cream, an anti-alcohol drug and an airloss drug, with pre-filled bottles.
- **Notes:** Reagent names/descriptions for the second set live in a neighbouring locale folder (ru-RU/Imperial/MedcineUpdate) which also describes further reagents not in this area. ru-RU only. A custom damage condition (total damage by selected groups) is included. Same-ID collisions with Goob reagents would need resolving in a port.

### Chemistry rework: 'pyrotechnics' and novelty reagents

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has Cryostylane and Calomel reagents (Resources/Prototypes/_Goobstation/Reagents/chemicals.yml, medicine.yml); no gravity/teleport/flash reaction effects, hair-dye, glow or revival reagent found
- **What players get:** A set of special-effect chemicals: a coolant that chills its beaker, liquids that pull everything nearby towards a point or fling it away (with a black/white hole visual), a flash powder that blinds onlookers when triggered, and bluespace liquids that teleport nearby things randomly or straight ahead along the direction they face. A stabilising agent stops these from going off; otherwise they trigger on mixing or when warmed. Cosmetic chemicals recolour hair or tails, cause baldness, shift skin tone, or make the drinker glow (fixed or random colour). A 'strange reagent' can revive a dead body and force the ghost back in, but gibs bodies that are too damaged, and can also turn into a corgi when mixed wrongly; another reagent purges all chemicals from the blood.
- **Notes:** Custom effects written against the newer upstream entity-effect system (gib, resurrect, glow, change/remove marking colour, gravity pulse, flash, teleport) plus tile reactions for spilled puddles. A tile-replacing reaction type exists in code but no prototype uses it. ru-RU only.

### Hardsuit emergency injection compartment with ampoules

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has a clothing auto-injector (Content.Goobstation.Server/Clothing/ClothingAutoInjector/ClothingAutoinjectorSystem.cs, Content.Goobstation.Shared/Clothing/AutoInjectEvents.cs); no swappable-ampoule compartment with auto-inject on crit
- **What players get:** Certain hardsuits get a lockable emergency-aid compartment that holds a medicine ampoule. The wearer gets two action buttons: open/close the compartment and inject the ampoule's contents into themselves; others can open it on the wearer after a strip-style delay. If the wearer falls into critical condition the suit injects automatically, and inserting a fresh ampoule into an incapacitated wearer's suit also triggers an injection. Pre-filled ampoules exist for six common medicines.
- **Notes:** In the public repo only a couple of hardsuits (in Other/ElysiumPrime and an SCP content file) carry the component, and the crit-trigger marker is added to the upstream species base. ru-RU locale only; the verb label key used by the component has no locale entry that I could see.

### Plant analyzer

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none - only a commented-out placeholder line in Resources/Prototypes/Catalog/VendingMachines/Inventories/nutri.yml
- **What players get:** A handheld, battery-powered scanner for botanists. After a short scan of a hydroponics tray it opens a window showing the plant's health, age, potency, yield, pest/weed/toxin and mutation levels, its ideal temperature, pressure and light, current mutations and the chemicals it produces, with warnings for bad conditions or runaway weeds. The readout keeps updating while the user stays in range. It is stocked in the botany vending machine.
- **Notes:** Modelled closely on the health analyzer. Touches upstream randomMutations.yml (adds display names for mutations) and the nutri vending inventory. Built against Imperial's upstream botany version; GraveShift's botany has been refactored into component-based plants (Content.Shared/Botany/Components), so the server data-gathering would need rewriting.

### Medical job additions: coroner, senior physician, paramedic gear

- **Size:** medium · **Complete in public repo:** unclear
- **GraveShift:** partial - senior physician ID/PDA/loadout pieces exist (Resources/Prototypes/Entities/Objects/Devices/pda.yml, _Goobstation/Loadouts/loadout_groups.yml); no coroner job found
- **What players get:** A coroner job in the medical department with its own uniform, ID, PDA, stamp and locker; a senior physician role gated behind substantial medical playtime, with a mindshield and chemistry access and its own loadout options; plus paramedic boots, a pre-filled paramedic belt and psychologist loadout entries.
- **Notes:** These folders matched the 'Medical' name but are role/loadout content; skimmed only. I did not find the coroner listed in the department definitions (the senior physician is), and did not verify all referenced sprites, PDAs and job icons.

### Science containment turret with syringe darts and control console

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (no syringe/chemical station turret variant)
- **What players get:** A buildable station turret for the research department that fires small syringe darts instead of lasers. In its non-lethal mode the darts inject a sedative; in lethal mode they inject acid. It comes with its own control console and circuit boards, unlocked through the advanced xenogenetics research node.
- **Notes:** Pure prototype content built on the upstream station energy turret and its control console.

### Advanced burn and trauma kits, large pill canister

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - upstream/Goob already have tiered healing stacks (medicated suture, regenerative mesh in Resources/Prototypes/Entities/Objects/Specific/Medical/healing.yml); no large pill canister found
- **What players get:** Two stronger stackable healing items: an advanced burn kit and an advanced trauma pack that heal considerably more per use than the standard ones. Also a bigger pill canister that holds roughly twice as many pills.
- **Notes:** Sprites present in Resources/Textures/Imperial/Other/ChemistryRework. Referenced by several other Imperial loadouts/catalogs.

### Specialised bandage variants

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - standard healing stacks exist (Resources/Prototypes/Entities/Objects/Specific/Medical/healing.yml); these particular variants do not
- **What players get:** Four extra bandage-type healing stacks, each tuned to a different mix of brute damage: a pressure bandage, a packing bandage, an elastic bandage that also restores blood loss, and a compression pack. Single-unit versions of a few existing premium healing items are also added for use in kits.
- **Notes:** Prototype-only. Marked in locale as belonging to a contributor-specific content set and used in that contributor's catalog.

### Compact self-recharging defibrillator

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - a compact defibrillator exists (upstream DefibrillatorCompact; Resources/Prototypes/_Goobstation/Entities/Specific/Medical/defib.yml), though without the locked self-charging cell or research node
- **What players get:** A smaller defibrillator with a built-in, non-removable power cell that slowly recharges on its own. It is unlocked through a tier-2 research node and printed at a lathe with fairly expensive materials.
- **Notes:** Research node name string is referenced; lathe pack wired into upstream lathe.yml.

### Redesigned medkits with typed slots

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has its own medkit fills (Resources/Prototypes/_Goobstation/Catalog/Fills/Items/firstaidkit.yml) but not restricted-slot kits
- **What players get:** A family of replacement medkits (first aid, burn, brute, toxin, oxygen, radiation, advanced, combat, stimulant) that open and close like a bag and only accept specific kinds of medical items. Filled versions include a suit-injector ampoule matching the kit's purpose.
- **Notes:** Only the locale sits in my assigned folders; the prototype folder (Other/ImperialMedkits) is outside the listed area and was only skimmed. Depends on the hardsuit ampoule feature.

### Spent medipen cleanup and unused hypospray delay

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none found for the medipen fix; not checked in depth for hypospray delays
- **What players get:** A small quality-of-life fix: once a single-use injector pen is empty it stops behaving as an injector, so it can be thrown into disposal units normally. The folder also contains the beginnings of a timed (delayed) hypospray injection, but nothing in the public repo uses it.
- **Notes:** The medipen fix is applied via an edit to the upstream hypospray.yml. The custom hypospray component/do-after has no handler and no prototype references - dead or incomplete code.

### Paraplegic trait that can crawl

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Goob wheelchair trait with paralysed legs (Content.Goobstation.Common/Traits/LegsParalyzedComponent.cs, Content.Goobstation.Shared/Traits/Systems/LegsParalyzedSystem.cs, Resources/Prototypes/_Goobstation/Traits/disabilities.yml); whether it allows crawling was not verified
- **What players get:** A variant of the wheelchair-bound disability: the character cannot stand, but when out of the wheelchair they can still drag themselves along the floor slowly instead of being completely immobile. Becoming a zombie removes the condition.
- **Notes:** The trait prototype lives in Imperial's custom wheelchair vehicle folder (Resources/Prototypes/Imperial/Objects/Specific/Vehicles/ImperialWheelchair), outside my area, and depends on that vehicle. Small hooks in upstream stun/knockdown and zombie code.

### Storage-scaled melee damage (telecrystal toolbox)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** A special toolbox sold through an Imperial uplink that hits harder the more telecrystals are stored inside it: each crystal adds extra blunt damage to its swings.
- **Notes:** Generic component (bonus damage per count of a named item in the weapon's storage); the only user is one toolbox prototype in Resources/Prototypes/Imperial/Objects/Specific/SyndiUplinkObjects, listed in a passenger uplink catalog.

### Stamina damage resistance event

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** yes - stamina resistance from clothing exists upstream (Content.Shared/Damage/Components/StaminaResistanceComponent.cs, Content.Shared/Damage/Systems/SharedStaminaSystem.Resistance.cs) plus Goob status-effect modifiers (Content.Goobstation.Shared/MartialArts/Components/StaminaResistanceModifierStatusEffectComponent.cs)
- **What players get:** Intended to let worn equipment reduce incoming stamina (stun) damage. In the public repo nothing uses this particular piece, so it has no player-visible effect on its own.
- **Notes:** Only a single inventory-relayed event class, with no raisers or subscribers in the public repo. Imperial armour prototypes use the upstream stamina resistance component instead.

### Random radiation debug tool

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (not worth porting)
- **What players get:** An admin/debug item: using it in hand turns a random nearby object into a radiation source of random strength. Not something regular players obtain.
- **Notes:** Prototype at Resources/Prototypes/Imperial/Entities/Tools/NewRad.yml uses a 'deprecated' placeholder sprite. Appears to have a bug: sets intensity on the tool rather than on the chosen target.

### Extra research nodes: plasma cutters and security emergency button

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes for the underlying items - Goob plasma cutter (Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Basic/plasma_cutter.yml) and panic button (Content.Goobstation.Server/PanicButton, Resources/Prototypes/_Goobstation/Entities/Objects/Specific/Security/panic_button.yml)
- **What players get:** Three additional research nodes: two industrial tiers that unlock a salvage plasma cutter and its advanced version, and an arsenal node that unlocks a security emergency call button.
- **Notes:** Only the technology entries are in this folder; the items and recipes are defined elsewhere in Imperial (Objects/Weapons/Guns/CharginMaterials, Entities/Objects/Items/emergency_button.yml) and belong to other areas.

Not fully read: Resources/Prototypes/Imperial/Roles/Jobs/Medical, Loadouts/Common/Jobs/Medical, Clothing/Departments/Medical - skimmed only (prototype IDs and job definitions), sprites/locale not verified; Resources/Prototypes/Imperial/Other/ImperialMedkits and Resources/Locale/ru-RU/Imperial/MedcineUpdate - adjacent to my area, only skimmed; Resources/Locale/en-US and ru-RU top-level medical, damage, research, traits folders - upstream locale, not reviewed for Imperial edits; Content.Client/Imperial/PlantsAnalyzer UI and ChemistryRework server systems (marking colour, luminescence) - read at summary level, not line by line

## Engineering, power and atmospherics

### Energy Core station reactor (temperature-managed power source with meltdown)

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** none (no EnergyCore; closest different engine is the Goob supermatter at Content.Goobstation.Server/Supermatter)
- **What players get:** A large glowing reactor object that serves as a station engine. Engineers use a control terminal to put it in heating, cooling or automatic mode and to tune two rate settings that decide how fast its temperature moves; nearby generators turn core temperature into electricity (more heat, more power). The core passes through named states from offline to compromised, changing its sprite, light colour and ambient sound, and wall-mounted status screens around the station show the current state. Anything that touches the core is erased (a running count is shown on examine), except special shielding windows and containment fields.
- **Notes:** Code, prototypes, sprites (Resources/Textures/Imperial/EnergyCore), audio (Resources/Audio/Imperial/EnergyCore) and guidebook page are present. Depends on a helper outside the folder: Content.Server/Imperial/Helpers/EnergyCoreHelpers/CoreSearchSystem.cs, plus CVars in Content.Shared/Imperial/ICCVars/ICCVars.cs. The dev test map referenced by core_test.yml (Maps/Imperial/Maps/Core/Dev_Core_Map.yml) is missing - the folder is empty. A prototype comment says a skill requirement for the terminal lives in their private repo. Admin commands exist to reset the core and to force a meltdown.

### Energy Core meltdown sequence, safety protocol and deauthorization codes

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (nuke/supermatter delamination exist but no sabotage-by-codes reactor objective)
- **What players get:** By default a safety protocol automatically cools the core if it gets too hot. Inserting a secret deauthorization code item into the security terminal (the codes are assembled from a station half and a Central Command half, with a pinpointer for the station half) switches that protection off after a short delay, triggering a station-wide announcement and red alert. If the core then overheats past the final threshold it becomes uncontrollable: a special evacuation alert level is set, a siren and later countdown music play, a last-minutes announcement is broadcast, and at the end the core produces a station-destroying explosion. The round-end summary notes that the core was compromised.
- **Notes:** Detonation delay and the alert level used are CVars. The custom alert level ("Lambda") is defined in locale/alert level data outside this folder. Code fragment items are high-value theft contraband.

### Supermatter crystal engine (integrity-based, Imperial's own implementation)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** yes - a different (Goob/tg-style) supermatter at Content.Goobstation.Server/Supermatter and Content.Goobstation.Shared/Supermatter
- **What players get:** A radioactive crystal that is dormant until hit by an emitter beam or touched; emitter hits also repair it. While active it must be kept inside a safe temperature and pressure window, otherwise its integrity steadily drops, with escalating warnings over radio, a yellow alert and announcement at low integrity, and finally a timed catastrophe phase of lightning strikes ending in a large explosion. Living creatures that touch it are turned to ash. It can be shut down again by applying a special single-use shutdown crystal, and both crystals are orderable from cargo.
- **Notes:** Imperial's version is simpler than Goob's: it emits radiation (for collectors) rather than modelling internal energy. Sprites present (Resources/Textures/Imperial/Structures/Power/Generation/SuperMatter). Guidebook entry is registered in the upstream engineering guidebook file. Cargo listing lives in Resources/Prototypes/Catalog/Imperial/cargo_supermatter.yml.

### Eight additional atmospheric gases with breathing effects and production reactions

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has 13 gases incl. tg-style BZ, Healium, Nitrium, Pluoxium (Content.Shared/Atmos/Atmospherics.cs, Content.Server/Atmos/Reactions); no hydrogen, deuterium or the other Imperial gases
- **What players get:** Atmos gains eight new gases (bringing the total to 17): hydrogen, deuterium, a heat-related healing gas, a teleport-inducing exotic gas, an ozone-like suffocating gas, two 'noblium' gases and BZ. Each has canisters, portable tanks, admin gas miners and distinct effects when inhaled (healing, radiation or poison damage, stuns, random teleporting, ignition, and so on). Several are made by mixing existing gases under particular temperature conditions, and hydrogen burns with oxygen into water vapour.
- **Notes:** Not self-contained: the gas enum, gas count and reaction constants are edits to upstream Content.Shared/Atmos/Atmospherics.cs, and gas IDs/indices would clash with GraveShift's own extra gases (index 9-12 are already taken there). Sprites present under Resources/Textures/Imperial/Gases. Also ships an air-alarm locale override so the new gases are named in the UI.

### Supermatter random events

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob supermatter has anomalies/zaps driven by its own simulation, not a scheduled random event list (Content.Goobstation.Server/Supermatter/Systems/SupermatterSystem.cs)
- **What players get:** An active supermatter periodically starts a random timed event announced over radio: a lightning storm around the crystal, bursts of hot plasma released into its chamber, a period of much stronger radiation, or a harmless calm period. Events stop being generated once nuclear operatives declare war.
- **Notes:** First event comes roughly 10-15 minutes after activation; touching the crystal triggers one immediately.

### Supermatter gas interactions

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob supermatter has its own per-gas effect table using tg gases (Content.Goobstation.Shared/Supermatter/Components/SupermatterComponent.cs)
- **What players get:** The gas surrounding the crystal changes its behaviour and is slowly consumed. Depending on the gas, the crystal regenerates integrity, emits more radiation, throws more lightning, cycles events faster, stops disintegrating people who touch it, or is forced to shut down. This lets atmos technicians tune or sabotage the engine with gas mixes.
- **Notes:** Several of the trigger gases are Imperial's custom gases (see the gas feature below), so this depends on the Atmos additions.

### Two-loop 'phase' generator that makes power and exotic gases

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (only the upstream TEG at Content.Server/Power/Generation/Teg, which this is modelled on)
- **What players get:** A three-part machine (a central generator with a circulator on each side, like the thermoelectric generator) that atmos builds from circuit boards ordered via cargo or printed after research. When deuterium plus the right pair of input gases is pumped through, it consumes them, outputs a different exotic gas and generates electricity that scales with the pressure in the loops. Different input recipes give different product gases and power levels.
- **Notes:** Requires the custom gases above (deuterium is mandatory fuel). Recipes are data-driven via a custom prototype type; they reference gases by numeric index. Research/lathe/locker hooks are edits to upstream files (Resources/Prototypes/Research/industrial.yml, Recipes/Lathes/Packs/engineering.yml).

### High-capacity 'hydrogen' pipe devices

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found (no higher-tier pump/filter/mixer variants in Goob folders)
- **What players get:** Upgraded versions of the pressure pump, volume pump, gas filter and gas mixer, each with its own settings window. They work like the standard devices but allow roughly double the output pressure and about three times the flow rate. They can be placed with the atmos construction tool and welded apart for steel.
- **Notes:** Implemented as near-copies of the upstream pump/filter/mixer systems rather than as parameter changes; limits are constants added to upstream Atmospherics.cs.

### Atmospheric rapid construction device (pipe RCD)

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** yes - Goob RPD (rapid pipe dispenser) at Resources/Prototypes/_Goobstation/RPD/rpd.yml, built on Content.Shared/RCD
- **What players get:** A handheld charge-based tool for atmos technicians with a radial menu of pipes, vents, scrubbers, pumps, valves, filters, mixers and the upgraded hydrogen devices. The player picks a part, sees a rotatable placement ghost, and the tool builds it after a short delay; it can also deconstruct such parts. It uses its own refill cartridges and is printable/found in engineering lockers.
- **Notes:** A fork of the upstream RCD code into a separate system. GraveShift's RPD already covers this need; only the hydrogen-device entries would be new.

### Procedural lightning bolt visual between two points

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - upstream beam/tesla lightning (Content.Server/Beam/BeamSystem.cs, Content.Server/Tesla) gives sprite-based lightning, not this shader effect
- **What players get:** A shader-drawn, animated lightning arc that can be shown between two entities or positions, with configurable colour, width, speed and jaggedness. Players see it as the visual for certain spells and effects (it is used by Imperial's medieval magic). Entities can also be paired by a frequency so that bolts are drawn between senders and receivers automatically.
- **Notes:** Purely a visual/utility system; shader file and shader prototype are present (Resources/Textures/Imperial/Shaders/lightning.swsl, Resources/Prototypes/Imperial/Shaders/lightning.yml). Includes one admin command. Consumers are in other Imperial folders (Medieval magic).

### Expanding shock-wave effect (screen distortion plus on-hit effects)

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - visual-only shockwave overlays exist (Content.Client/_Funkystation/Explosion/ExplosionShockWaveOverlay.cs, Content.Client/Overlays/ScreechShockWaveOverlay.cs); no generic effect-applying wave
- **What players get:** A ring that expands outward from a point, visibly warping the screen as it passes, optionally tinted. As the ring reaches each creature or object it applies configured effects once (for example knockback, damage or a status), so spells and explosions can have a travelling blast front rather than an instant area hit.
- **Notes:** Shader and prototype present (Resources/Textures/Imperial/Shaders/shock_wave.swsl). Effect entity prototypes that use it live outside this folder (Resources/Prototypes/Imperial/Entities/Effects/shock_wave.yml, medieval spells, PHOENIX content).

### Nuclear operatives alternative win: blow up the Energy Core

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** If the Energy Core detonates during a nuclear operatives round, the operatives are credited with a major victory and the round ends, with a dedicated line in the round-end text. This gives nukies a second route to winning besides the nuke.
- **Notes:** Implemented as a partial of the upstream NukeopsRuleSystem and adds a new win condition enum value in Content.Server/GameTicking/Rules/Components/NukeopsRuleComponent.cs, so it is an edit to core files, not self-contained.

### Legacy Energy Core control emitters and debug gun

- **Size:** small · **Complete in public repo:** unclear
- **GraveShift:** none
- **What players get:** An older control scheme where four emitter-style machines (buildable from circuit boards) fire beams at the core to heat it, cool it, or raise/lower its rate of temperature change, plus an admin/debug gun that fires the same four beam types. Superseded by the control terminal but still defined.
- **Notes:** File is explicitly named legacy; I did not find server code in the current EnergyCore folder that reacts to the heating/cooling tags on these projectiles, so they may be non-functional leftovers.

### Supermatter monitoring console

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Server/Supermatter/Consoles and Content.Goobstation.Client/Supermatter/Consoles
- **What players get:** A computer that links (automatically by proximity or by device-link) to a supermatter and shows whether it is active, chamber temperature and pressure against the safe ranges, integrity percentage and the current event. It beeps while integrity is below full and relays the crystal's warnings aloud and over radio.
- **Notes:** Uses a sprite sheet from another Imperial folder (Textures/Imperial/ussp/computers.rsi), which is present.

### Solid hydrogen sheets (material)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** Hydrogen can be turned into a stackable solid sheet material through a cold chemistry reaction. The sheets are a crafting ingredient (for example for the advanced atmos hardsuit) and can be ground back into reagents.
- **Notes:** Sprites present (Resources/Textures/Imperial/Gases/Hydrogen).

### Advanced atmos technician hardsuit

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none found (no upgraded atmos hardsuit in Goob prototype folders)
- **What players get:** An upgraded atmospherics hardsuit crafted by combining a normal atmos hardsuit with durathread and solid hydrogen sheets. It gives near-total protection from pressure, temperature and fire with a moderate slowdown, has a helmet light, a built-in radiation counter and a slot for an auto-injection beaker.
- **Notes:** Sprites present. Uses an 'Inject' hardsuit auto-injector component and a tag from another Imperial feature outside my area, so that system must exist for the beaker slot to work.

### Atmos-themed talking plushie

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - many other plushies exist (e.g. Resources/Prototypes/_Goobstation/Datasets/toys.yml), not this one
- **What players get:** A collectible plush toy of an atmos technician character that says one of a few lines when used.
- **Notes:** Sprite lives in another Imperial folder (Textures/Imperial/Other/TFG/Toughguys) and is present. Likely a community in-joke item.

### Gibtonite fix for one-hit rock mining

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** not needed unless the same instant-gather rock change is ported; gibtonite itself exists (Resources/Prototypes/Entities/Structures/Walls/asteroid.yml, _Lavaland)
- **What players get:** Imperial lets certain tools (plasma cutters) remove asteroid rock in a single hit. This tweak stops explosive gibtonite rock from being silently deleted that way, so hitting it still starts its fuse and it can explode as intended.
- **Notes:** Bug-fix for an Imperial-specific change, not a standalone feature.

### Diagonal catwalk pieces

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** Decorative catwalk floor structures drawn on a diagonal, with catwalk footstep sounds, that can be damaged and destroyed (sometimes dropping a metal rod). They let mappers build angled walkways.
- **Notes:** Prototype-only; sprite present. No construction recipe found, so it appears to be mapper/admin-placed only.

### Railway track decoration set

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (only unrelated railings at Resources/Prototypes/Entities/Structures/Walls/railing.yml)
- **What players get:** A set of destructible track pieces - straight rails, rails missing one side, bare sleepers, a curve and a fork - for building railway scenery on maps. They are scenery only; nothing rides on them.
- **Notes:** Prototype-only; sprite present. No construction recipe or code, mapper/admin-placed.

Not fully read: Content.Client/Imperial/Atmos/AtmosphericRCD and Content.Shared/Imperial/Atmos/AtmosphericRCD were only skimmed (described from prototypes and file layout, code not read line by line); Resources/Prototypes/Imperial/Atmospherics/*/gas.yml, gas_tanks.yml, gas_canister.yml, miner.yml, reaction.yml were sampled, not all read; EnergyCore legacy.yml: could not confirm whether the legacy emitter beams still affect the core; Content.Client/Imperial/ImperialLightning and Content.Client/Imperial/ShockWave overlay code only skimmed; Resources/ServerInfo guidebook pages for EnergyCore and Supermatter not read; No user memory notes were available or used

## Weapons, mining and salvage

### 'Space Guns' ship-battle event kit (stationary ship weapons)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has a ship fire-control system (Content.Server/_Mono/FireControl, Content.Client/_Mono/FireControl) and upstream shuttle cannons (Resources/Prototypes/Entities/Structures/Shuttles/cannons.yml); not this weapon catalogue
- **What players get:** A large family of buildable, anchorable ship-mounted weapons for an admin-run fleet battle event: self-reloading grenade cannons with fragmentation, high-explosive, EMP, radioactive, cryo and shrapnel rounds; cassette-fed and single/double-shot launchers; long-range bluespace artillery; and battery-powered laser emplacements and laser machine guns in many strengths. They are fired remotely through signal links and come with their own machine boards, magazines, boosted power cages and a faster cage charger.
- **Notes:** Prototype-only, about 200 entities across Self_loading.yml, Grenade_launcher.yml, Laser_guns.yml, BSA_guns.yml, built on the upstream shuttle-gun and signal-control components. Many English placeholder names/descriptions are copy-pasted; real names are in ru-RU locale. Sprites present. Appears to be one author's event content (prototype suffix names the author).

### 'Space Guns' event store, rig suits and props

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has its own modsuit system (Content.Goobstation.Shared/ModSuits) and standard uplink stores; no equivalent event shop
- **What players get:** Event participants carry a handheld 'teleport module' shop with around 390 listings in fourteen categories (food, guns, melee, ammo, explosives, armour, medical, clothing, construction, ship lasers, ship launchers, power cells, shells, misc) paid for with a special event currency. The kit also adds seven themed sealed rig/modsuit sets (standard, engineer, elite, pilot, medical, assault, elite assault) with storage units, a beacon that teleports in a bomb, and a talking cyborg-shaped sign telling late joiners an event is under way.
- **Notes:** Files: UplinkCatalogSpaceguns.yml, UplinkSpaceGuns.yml, CategorySpaceGunsUplink.yml, ModsuitSpaceguns.yml, BombSpaceGuns.yml, BorgChassisSpaceguns.yml. All 386 listed product ids resolve in the public repo. Depends on Imperial content outside this folder: the event currency and duffels in Resources/Prototypes/Imperial/sacerdos and the modsuit base in Resources/Prototypes/Imperial/Other/Modsuits.

### Modular weapon attachments (flashlight, suppressor, scope)

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - no general attachment system; Content.Shared/_Lavaland/Weapons/Ranged/Components (GunUpgradeFlashlight, GunUpgradeBayonet, etc.) covers PKA-style upgrades only, and scoped view exists per-gun via EyeCursorOffset prototypes (e.g. Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/SMGs/smartgun.yml)
- **What players get:** Guns set up for it get extra slots (side rail, top rail, muzzle) that accept clip-on accessories. A tactical flashlight with its own power cell lights a cone in front of the gun and is toggled from a right-click verb; a suppressor swaps the gunshot sound for a quiet one while fitted; a scope lets the wielder push their view further toward the cursor while holding the gun two-handed. Removing the accessory restores the gun's original behaviour.
- **Notes:** Code, three accessory items and sprites are present. Only one debug/test rifle (an AK variant with joke placeholder text) actually has the slots, so no production weapon uses it in the public repo. The flashlight's action-button path is commented out (verb only). Slot-name locale is ru-RU only. Paths: Content.Shared/Imperial/Attachments, Content.Server/Imperial/Attachments, Resources/Prototypes/Imperial/Attachments/HamMaggotson.

### Smasher: two-handed mining greatsword with chargeable energy shield

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none - GraveShift has kinetic crushers (Resources/Prototypes/_Lavaland/Entities/Objects/Weapons/crushers.yml) and a block system (Content.Shared/_Lavaland/Weapons/Block) but no charge-up shield weapon
- **What players get:** A huge two-handed mining blade sold from the salvage vendor. Holding the use key charges it for a few seconds (slowing the user), after which a visible energy bubble surrounds the wielder for about 15 seconds and absorbs a share of brute and heat damage. The shield then decays and goes on a roughly one-minute cooldown, shown as a countdown alert icon. It also works as a pickaxe, pry tool and built-in lamp.
- **Notes:** Code in Content.{Shared,Server,Client}/Imperial/MiningWeapons/Smasher, prototypes in Resources/Prototypes/Imperial/MiningWeapons/Smasher, sprites and audio present. Added to the upstream salvage vending inventory. Folder carries its own per-author licence file (Imperial ICLA).

### Empowered mining attacks (charged shot, piercing lunge, earthshaker strike)

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - crusher dash-style abilities exist as Content.Goobstation.Shared/Weapons/MeleeDash and Content.Goobstation.Shared/Dash; nothing equivalent for the charged PKA shot or ground-slam rift
- **What players get:** Holding certain mining weapons grants a special action on a one-minute cooldown, each with a short wind-up that requires the weapon to be wielded and can be interrupted. The proto-kinetic accelerator gets a powerful charged shot that also mines rock; the kinetic crusher gets a dash that carries the user forward and damages everything along the path; the Smasher gets a ground slam that opens a temporary rift under the user which stuns and slows others who step in it.
- **Notes:** Code in Content.Shared/Imperial/MiningWeapons/EmpoweredAttacks (+ small server part). Hooked into upstream prototypes Resources/Prototypes/Entities/Objects/Weapons/Guns/Basic/pka.yml and .../Melee/mining.yml. Sprites and sounds present.

### Salvage progression overhaul (difficulties, megafauna faction, reward tiers)

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - upstream expedition difficulties/factions exist at Resources/Prototypes/Procedural/salvage_difficulties.yml and salvage_factions.yml (already with megafauna configs); GraveShift's main mining content is the separate _Lavaland planet system; no equivalent tiered reward shop additions found
- **What players get:** Salvage expeditions get a reworked difficulty ladder with five tiers scaling up to very large mob and loot budgets intended for big crews, a new 'megafauna' enemy faction (watchers, goliaths, hivelords and similar) and a new rocky cave biome. The salvage job-reward market gains extra tiers selling a wide-swing heavy pickaxe, PKA modkits, a spare PKA, a shuttle-mounted kinetic cannon, borg modules and a top-tier hardsuit.
- **Notes:** Prototype-only (Resources/Prototypes/Imperial/ImprovedSalvage). The megafauna faction names a boss prototype (a tier-4 dungeon dragon) that is not defined anywhere in the public repo, so that faction would fail validation as shipped. Reward groups are wired into upstream computers.yml and Stations/base.yml.

### Faction-locked self-destructing gear

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Goobstation.Shared/ModSuits/Modules/ModDnaLockModuleSystem.cs locks modsuits to a user's DNA but does not detonate; no faction-triggered explosive clothing
- **What players get:** Certain suits, boots and special-unit weapons recognise their owners' faction. If an outsider puts the item on or holds it, the item announces out loud that an unknown wearer was detected, usually starts a spoken countdown after a random delay, and then explodes violently; taking it off in time cancels it, but repeated attempts make it blow immediately. Nuclear operative hardsuit variants use this, and traitors can buy booby-trapped galoshes or an EVA suit to leave for others.
- **Notes:** Code in Content.Server/Imperial/ExplosiveClothing; prototypes in Resources/Prototypes/Imperial/Clothing/ExplosiveClothing plus uses in Imperial/SpecialUnits and Imperial/Crook; uplink listing in Resources/Prototypes/Catalog/Imperial/uplink_catalog.yml. Admins get an alert on detonation. Locale is ru-RU only (Resources/Locale/ru-RU/clothing/components).

### Gunship weapons console (three-button radar console)

- **Size:** medium · **Complete in public repo:** no
- **GraveShift:** yes - Content.Server/_Mono/FireControl and Content.Client/_Mono/FireControl (ship fire-control console with its own UI)
- **What players get:** Judging by the locale only: a radar-style ship console to which turrets, shields or blast doors can be linked, with three on-screen buttons that each send a signal, offered in several pre-labelled variants (rockets and lasers, shields, blast door and so on) for space battles.
- **Notes:** Only the ru-RU strings exist (Resources/Locale/ru-RU/Imperial/GunShipsUI/locale.ftl). The console entities, UI and any code they name are absent from the public repo, so the description is inferred from text labels.

### Multi-target lock-on reticle overlay

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found under Content.Goobstation.* or _* folders (the _Mono fire-control console at Content.Client/_Mono/FireControl targets from a console UI, not an in-world multi-lock reticle)
- **What players get:** When an ability or weapon enters aiming mode, the player sees a reticle following the cursor and can mark several targets (creatures or points on the ground) with a dedicated capture key, each showing a locked-on marker, up to a limit. Firing then sends the whole marked list to the ability. Reticle colours for aiming and for captured targets are adjustable in the Imperial options tab.
- **Notes:** A helper system rather than a standalone feature: Content.{Shared,Client,Server}/Imperial/TargetOverlay plus texture in Resources/Textures/Imperial/Interface/Misc/TargetOverlay. Requires a custom keybind (target capture) and two client settings defined in Content.Shared/Imperial/ICCVars. Users in the public repo: Imperial Medieval magic spells and a shoulder rocket launcher (Content.*/Imperial/XxRaay). Has its own per-author licence file.

### Walk-through contraband detector gate

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Server/Contraband/ContrabandDetectorSystem.cs and Resources/Prototypes/_Goobstation/Entities/Structures/Specific/contraband_detector.yml (walk-through contraband detector with wire hacks)
- **What players get:** A powered archway that scans everyone and everything passing through, including bags and nested containers. It beeps green for clean people and those with security or command access, and sounds an alarm when it finds contraband the carrier's ID does not permit. If emagged it instead shocks passers-by and drains their powered gear. It is researchable, buildable from a frame and circuit board, and comes in secure, syndicate and no-access-exemption variants.
- **Notes:** Code is not in a MetalDetector folder but under the author's folder: Content.Server/Imperial/Crook/{Components,Systems}/MetalDetector*.cs and Content.Shared/Imperial/Crook/Visuals. Prototypes (machine, variants, frame, board, research, lathe recipe, construction) in Resources/Prototypes/Imperial/MetalDetector/machine.yml; sprite present. Has an ignore list that includes the booby-trapped galoshes from ExplosiveClothing.

### PKA upgrade type that swaps the projectile

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Shared/_Lavaland/Weapons/Ranged (GunUpgrade* components incl. GunUpgradeComponentsComponent, damage, speed, pressure) is a richer upgrade framework but has no projectile-swap upgrade
- **What players get:** Adds a new kind of gun modkit: instead of tweaking numbers, it replaces what the proto-kinetic accelerator fires. This is the mechanism behind the 'shotgun' and 'mining' special modkits listed under the salvage overhaul.
- **Notes:** One small component in Content.Shared/Imperial/ImprovedGunUpgrades plus a marked hook inside the upstream file Content.Shared/Weapons/Ranged/Upgrades/GunUpgradeSystem.cs. Consumers live in Resources/Prototypes/Imperial/ImprovedSalvage/pka_upgrades.yml.

### Plasma-fed gun recharging (plasma cutter support)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Server/MaterialEnergy/MaterialEnergySystem.cs and Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Basic/plasma_cutter.yml (same concept and name)
- **What players get:** Certain energy tools, namely the plasma cutter mining guns, are recharged by clicking them with sheets of an allowed material (plasma) instead of using a charger. The material is consumed in proportion to the missing charge and a refill sound plays.
- **Notes:** System in Content.Server/Imperial/Lavaland/MaterialEnergy. The plasma cutter items themselves (normal and experimental, with two fire modes, research and lathe recipes) live outside this folder in Resources/Prototypes/Imperial/Objects/Weapons/Guns/CharginMaterials and Imperial/Research; only their locale is under Lavaland.

### Urs: charging bear-like mining creature

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has a full Lavaland fauna/megafauna set (Content.Shared/_Lavaland/Mobs, Megafauna) and generic dash code (Content.Goobstation.Shared/Dash) but not this specific mob
- **What players get:** A large hostile beast found on salvage/asteroid sites. Besides hitting hard in melee it periodically backs up with a warning message and then charges at its target, knocking down, stunning and injuring whoever it hits; if it slams into a wall instead it stuns itself. It can be butchered for bones, ash and silver.
- **Notes:** Dash ability in Content.Shared/Imperial/Lavaland/DashAbility, mob/AI/action in Resources/Prototypes/Imperial/Lavaland/Mobs/Urs, sprite present; added to an upstream salvage mob spawner table. Relies on the upstream NPC use-action-on-target component.

### Special PKA modkits: shotgun spread and rock-piercing

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Resources/Prototypes/_Lavaland/Entities/Objects/Weapons/Upgrades/pka_upgrade.yml has damage/range/fire-rate/pressure/space modkits, but no spread or piercing ones
- **What players get:** Two premium modkits for the proto-kinetic accelerator. One splits each shot into a three-bolt short-range spread; the other makes the bolt longer-ranged and able to punch through several rock tiles in one shot. Examining the gun shows a 'special upgrade installed' line.
- **Notes:** Depends on the ImprovedGunUpgrades projectile-swap component. Reuses the upstream modkit sprite with recolours.

### Salvage cyborg extras (fauna-hunting and scrap modules, derelict borg ghost role)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has its own borg module set in Resources/Prototypes/_Goobstation/Entities/Objects/Specific/Robotics/borg_modules.yml; no matching fauna/scrap modules or derelict salvage borg found
- **What players get:** Mining cyborgs can be fitted with a combat module (knife, PKA, radio) for fighting wildlife and a scrapper module (grappling gun, mass scanner, duffel, knife) for wreck salvaging. There is also a 'derelict' mining cyborg that appears as a ghost role, described as a lost unit drifting back to the station.
- **Notes:** Resources/Prototypes/Imperial/ImprovedSalvage/Borg; module sprites present. Ghost-role strings are in the en-US upstream-style locale file.

### Mixed-payload scattering grenade

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - the upstream single-payload version exists at Content.Server/Explosion/EntitySystems/ScatteringGrenadeSystem.cs; no multi-prototype fill variant
- **What players get:** A cluster-munition variant whose payload can be an explicit list of different sub-munitions rather than many copies of one. When it goes off, the contents are flung outward at set or random angles and distances and then triggered after short staggered delays. In the public repo it powers the airstrike ordnance of another Imperial mode.
- **Notes:** Near-copy of the upstream scattering grenade with a list-based fill. Only consumer: Resources/Prototypes/Imperial/DeadSector/weapons/airstrikes/airstrikes.yml (outside this area).

### Suit-check detonating sniper round

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (no gib-on-hit / conditional detonation projectile under Content.Goobstation.* or _* prototype folders)
- **What players get:** A special heavy-sniper bullet that does no direct damage but knocks the target down, stuns and slows them for a long time with a warning sound. If the victim is not wearing a pressure-sealed outer suit, they blow apart a second later in a small explosion; if they are wearing one, the detonation is cancelled with a different sound and they are only left stunned.
- **Notes:** Server-only code in Content.Server/Imperial/ExplosiveProjectile; used by Resources/Prototypes/Imperial/HeavyHristov/heavysniper.yml; sounds come from the Imperial special-unit audio folder, which is present.

### Hazmat-response flamethrower with fuel tanks

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none - only a thermobaric rocket launcher that mentions the word (Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Launchers/launchers.yml); no stream flamethrower
- **What players get:** A heavy two-handed flamethrower for the biohazard response team and ERT cyborgs. It must be ignited first (which also makes it bulkier and hot), then sprays a rapid wide cone of short-lived fire that sets targets alight with a heat-shimmer effect. It is fed by swappable small, standard and large fuel tanks.
- **Notes:** Prototype-only (Resources/Prototypes/Imperial/Flamethrower) built from stock gun components; sprites and sounds present. The flame projectile uses a heat-distortion shader component from Imperial's Medieval magic code (Content.Shared/Imperial/Medieval/Magic/Other/Shaders/FireballDistortion), so it is not self-contained.

### Marine-style drum shotgun and combat medipen

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - many comparable magazine shotguns and medipens exist under Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns and upstream; not these specific items
- **What players get:** A magazine-fed semi-automatic shotgun with a 12-shell drum, and a single-use combat auto-injector containing a brute-healing, anti-bleed and saline mix. Both are themed as marine equipment.
- **Notes:** Resources/Prototypes/Imperial/Gunships/items.yml and tag.yml; despite the folder name these are unrelated to ships. Sprites are in Resources/Textures/Imperial/TGMC and are present. No locale entries found under the Gunships name.

### Instant-restraint tool for cyborgs

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - security borgs carry a handcuff item slot in Resources/Prototypes/_Goobstation/Entities/Objects/Specific/Robotics/borg_modules.yml; no restraint-spawning tool
- **What players get:** A held tool (used by a syndicate cyborg module) that, when clicked on someone who is asleep or stunned, conjures a fresh set of energy restraints and begins cuffing them, so the borg never needs to carry or reload handcuffs. It does nothing against alert targets.
- **Notes:** Two small server files in Content.Server/Imperial/HandledCuffer; used by Resources/Prototypes/Imperial/SyndieBorg/SyndieModules/handcuff.yml.

## Station systems, borgs, vehicles and utilities

### PDA messenger app with group chats

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** yes - NanoChat in Content.Server/_DV/CartridgeLoader/Cartridges and Content.Client/_DV/CartridgeLoader/Cartridges (different implementation, number-based contacts)
- **What players get:** A PDA program for text messaging between crew: private and named group chats, adding or removing members, renaming chats, a typing indicator, notification mute, sending your current location, and printing a chat log to paper. It only works while a buildable messenger server machine on the station is powered.
- **Notes:** About 2200 lines in Content.*/Imperial/CartridgeLoader/Cartridges; cartridge, server machine and circuit board in Resources/Prototypes/Imperial/Entities/Objects/Devices/cartridges.yml; locale ru-RU only.

### Fax-requested janitorial response team

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - admin-spawned janitorial ERT shuttle rule (SpawnERTJanitorial in Resources/Prototypes/_Goobstation/GameRules/Admeme/eventshuttles.yml); no fax-triggered automatic call
- **What players get:** The crew can fax a correctly formatted cleaning request to Central Command; the server checks the form layout, station code, date, sender name and job, the stamp, and that the station really has a large amount of litter. If everything passes, a shuttle of six ghost-role emergency janitors arrives, each with a small purchase tablet for cleaning supplies; bad or repeated requests get a public rebuke. Mops also work as a stamp whose ink takes the colour of the liquid in the mop, signing properly only for an actual janitor.
- **Notes:** Code in Content.Server/Imperial/JanitorsResponseTeam and Content.Shared/Imperial/JanitorsResponseTeam; shuttle map Resources/Maps/Imperial/JanitorsResponseTeam/JRT.yml present. Caveats: no prototype in the public repo carries the litter-size (Trash) component the pollution counter relies on, so the threshold may never be met; the stamp check as written appears to reject captain/janitor stamps (possible inverted condition); validation matches Russian strings.

### ERT equipment-purchase tablets and role kits

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - fixed-loadout ERT roles in Resources/Prototypes/_Goobstation/Roles/Jobs/CentComm/emergencyresponseteam.yml and _Goobstation/Entities/Mobs/Player/humanoid.yml; no ERT purchase catalogue found
- **What players get:** Each ERT, CBURN or death squad ghost role spawns with a role-specific tablet holding a budget of a special currency, used to buy from a catalogue of about 110 weapons, ammo, explosives, medical, engineering and utility items, so teams choose their own loadout on the way in. The folder also adds the role presets, filled backpacks and belts, leader stamps, CBURN leader/medic suits, an alternative-look hardsuit set, and an ERT chaplain.
- **Notes:** Prototype-only, built on the stock store system (Resources/Prototypes/Imperial/Other/ErtCall incl. uplink/ and AlterERT/). CBURN, death squad and alternative-ERT spawners are not placed on any shuttle preset in the public repo (only in a commented-out test map), so those need admin spawning or absent maps.

### Riot Control Unit special squad

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - comparable admin squads (e.g. HECU / ERT security shuttle rules in _Goobstation/GameRules/Admeme/eventshuttles.yml); no RCU-specific content
- **What players get:** An admin-deployed heavy riot squad with operator and officer ghost roles, random callsigns, their own job/faction entry, hardsuits, gas mask, magboots, PDA and other gear. They carry unique weapons (a light machine gun, tactical shotgun, heavy revolver, multi-shot grenade launcher, ballistic shield), have a dedicated turret, and get a purchase tablet with a roughly 70-item catalogue.
- **Notes:** Prototype-only; sprites and audio present. No shuttle map or call preset for this squad exists in the public repo, so it can only be admin-spawned piece by piece.

### Reworked death squad kit, weapons and turrets

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - Content.Goobstation.Server/DeathSquad plus SpawnDeathsquad rule in _Goobstation/GameRules/Admeme/eventshuttles.yml (no purchase catalogue or these weapons)
- **What players get:** An expanded death squad: a ghost role and job entry with random callsigns, its own radio channel and headset, alternate hardsuit, mask, balaclava, glasses and magboots. It adds unique weapons (heavy machine gun with armour-piercing ammo, minigun, pulse shotgun, grenade launcher), remote-controllable energy turrets with a control panel, and a purchase tablet with a roughly 85-item catalogue.
- **Notes:** Prototype-only. No death squad shuttle map/preset in the public repo.

### Multi-reagent cyborg hypospray

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (only the stock single-reagent borg hypo in Resources/Prototypes/Entities/Objects/Specific/Robotics/borg_modules.yml)
- **What players get:** Medical cyborgs get a self-refilling injector that can be switched between several medicines (brute, burn, oxygen, stabiliser, radiation, toxin treatments). The borg opens a small picker with icons by using the tool, an alt-click verb or an action button, and the injector then regenerates the chosen chemical. Stronger variants exist for syndicate and ERT borgs.
- **Notes:** Code in Content.{Server,Client,Shared}/Imperial/ImperialBorgs (BorgHypo*). Item prototypes live outside the folder in Resources/Prototypes/Imperial/Roles/Jobs/Synthetics/ImperialBorgModules.yml; icons and action prototype are present.

### Rideable vehicle framework and wheelchair

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Shared/Vehicles (+ Client/Server), wheelchair in Resources/Prototypes/_Goobstation/Entities/Objects/Vehicles/vehicles.yml and WheelchairBound trait in _Goobstation/Traits/disabilities.yml
- **What players get:** A buckle-to-drive vehicle system: the rider steers the vehicle with movement keys, it has its own speed and acceleration, can optionally occupy the rider's hands, can open doors by bumping, and has a horn action. The shipped content is a foldable wheelchair printable at medical lathes, an admin-only faster syndicate wheelchair, and a character trait that starts you paralysed from the waist down in a wheelchair.
- **Notes:** Folder carries its own ICLA licence file naming an individual copyright holder. Prototypes in Resources/Prototypes/Imperial/Objects/Specific/Vehicles.

### Generic minigame framework

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none (no minigame framework found)
- **What players get:** A back-end that can put one or more players into a timed mini-challenge with difficulty, win threshold, optional single-winner rule and time limit, then reports win or loss to whatever started it. On its own it shows nothing; the only user in the public repo is an arrow-sequence challenge used by the Medieval magic content (e.g. a sleep spell).
- **Notes:** Content.{Server,Shared}/Imperial/Minigames, ICLA licence files. The concrete minigame lives under Imperial/Medieval/Magic/Other/Minigames (outside this area) with one prototype in Resources/Prototypes/Imperial/Medieval/Magic/Minigames.

### Document printer with pre-filled forms

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** A lathe-style office machine that consumes paper and prints around 59 ready-made bureaucratic forms grouped by department (command, legal, security, science, supply, etc.). Printed forms are auto-filled with the station code and an in-universe date, and an optional toggle also fills in the printing person's name and job from their ID card.
- **Notes:** Server logic in Content.Server/Imperial/PrinterDoc plus edits inside the stock Lathe and MaterialStorage systems and Lathe UI (UseCardId toggle). Prototypes in Resources/Prototypes/Imperial/DocumentPrinter; form texts are a 1700-line ru-RU locale file (Russian only; auto-fill relies on Russian placeholder strings).

### Admin ERT shuttle call command with presets

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - ERT/CBURN/Deathsquad shuttle spawn game rules in Resources/Prototypes/_Goobstation/GameRules/Admeme/eventshuttles.yml (no dedicated command or random ship naming)
- **What players get:** Admins get a single console command that loads a chosen response-team shuttle (special-ops, small or medium, plus the janitor team) on a fresh map with a global sound cue. The shuttle gets a randomly generated designation and ship name which is announced to the station, and its crew slots appear as ghost roles.
- **Notes:** Content.Server/Imperial/ErtCall (command, preset prototype, ShuttleName component/system); maps in Resources/Maps/Imperial/ErtCall; audio in Resources/Audio/Imperial/ErtCall.

### Death squad animal companions

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** Death squad members can call in playable animal reinforcements via special radios: an armoured cat with an energy-claws ability and its own tiny hardsuit, a medic hamster carrying a custom multi-chemical injector, compact defibrillator and scanner, and a monkey sniper with its own rifle and uniform. Custom inventory layouts let the cat and monkey wear their special gear.
- **Notes:** Prototype-only (Resources/Prototypes/Imperial/SpecialUnits/DeathSquad/Pets and Imperial/PetsExtended/special_inv.yml); the hamster's injector reuses the ImperialBorgs multi-reagent hypospray code.

### Saboteur borg disguise toggle

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (upstream saboteur borg only has the transponder/name disguise in Content.Server/Silicons/Borgs)
- **What players get:** The syndicate saboteur cyborg has an action button that swaps its look between its real syndicate body and an ordinary station engineering borg, including changing its light colour. The disguise drops when the borg is disabled or destroyed.
- **Notes:** MimicrySystem/MimicryComponent; attached to the saboteur borg in Resources/Prototypes/Entities/Mobs/Player/silicon.yml. Sprite state names are hard-coded defaults.

### Borg hand pickup whitelist (unused helper)

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** A restriction that lets a borg hand pick up only items carrying a given tag, plus an empty marker component for engineering electronics boards. Nothing in the public prototypes uses either, so players see no effect.
- **Notes:** Code only (ImperialBorgHandsComponent.cs, BorgEngElectronicsBoard.cs); no prototype references found.

### Flippable playing cards and deck box

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - richer card system (decks, hands, stacks) in Content.Shared/_EstacaoPirata/Cards and Content.Client/_EstacaoPirata/Cards
- **What players get:** A 38-card deck (six to ace in four suits plus two jokers) as individual tiny items that come in a card box. Using a card in hand flips it face up or face down; face-down cards show only a card back and hide their identity on examine.
- **Notes:** FoldableCardSystem in Content.Shared/Imperial/Playablecards; prototypes in Resources/Prototypes/Imperial/Objects/Fun/Playablecards; sprites present.

### Stamp-copying traitor stamp

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (chameleon stamp is only a TODO comment in Resources/Prototypes/Catalog/thief_toolbox_sets.yml)
- **What players get:** A cheap traitor uplink item that starts as a syndicate stamp. Pressing any other rubber stamp against it copies that stamp, and using it in hand cycles through all copied stamps so the traitor can forge official approvals.
- **Notes:** Content.Server/Imperial/EverythingStamp, prototype and uplink listing in Resources/Prototypes/Imperial/Objects/Gadgets/EverythingStamp.

### Security panic button

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Server/PanicButton and Resources/Prototypes/_Goobstation/Entities/Objects/Specific/Security/panic_button.yml
- **What players get:** A pocket device for security and command staff with limited charges. Pressing it twice within a few seconds (a confirm step) plays an alert sound and broadcasts the user's name and nearest station beacon location on the security radio channel. It is in several job loadouts and can be researched and printed.
- **Notes:** Content.{Shared,Server}/Imperial/EmergencyButton; prototypes in Resources/Prototypes/Imperial/Entities/Objects/Items/emergency_button.yml and Imperial/Recipes/Lathes.

### Last words tab on the round-end screen

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Server/LastWords, shown per player in Content.Client/RoundEnd/RoundEndSummaryWindow.cs (inline, not a separate tab)
- **What players get:** The game remembers what each player character said shortly before falling into critical condition. At round end a dedicated tab lists these last phrases with the character's name, job and sprite, showing those who died first and those who survived after.
- **Notes:** Content.{Server,Client,Shared}/Imperial/LastWords; en-US and ru-RU locale both present.

### Extra disguised secret-door variants

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - only the stock solid and reinforced secret doors in Resources/Prototypes/Entities/Structures/Doors/SecretDoor
- **What players get:** About twenty additional hidden doors for mappers, each looking like a different wall or rock type (reinforced, rusted, shuttle, wood, sandstone, brick variants, asteroid rock and so on) so secret passages can blend into any surroundings.
- **Notes:** Prototype-only (Resources/Prototypes/Imperial/SecretDoors) built on the upstream base secret door; 100 texture files present.

### Blood splatter decals when wounded

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Goob footprints (Content.Goobstation.Common/Footprints) and bloodstream puddles, but no damage-triggered floor decals found
- **What players get:** When a living creature takes brute damage, blood splatter marks appear on the floor around it, with more marks for slashing and piercing hits than for blunt ones and a cap and cooldown to limit clutter. It is enabled on the base species so it applies to all player characters.
- **Notes:** Content.Server/Imperial/Effects/BloodTrail (ICLA licence file), decals in Resources/Prototypes/Imperial/BloodTrail, hooked into Resources/Prototypes/Body/species_base.yml.

### Station goal prototype stub

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (no StationGoal code or prototypes found)
- **What players get:** Defines the data type for a round-start station goal text. The actual feature (a goal document sent to command fax machines at round start, plus an admin command) is the Corvax system living outside this folder, with nine goals defined.
- **Notes:** Only Content.Server/Imperial/StationGoal/StationGoalPrototype.cs is in this folder; logic is in Content.Server/Corvax/StationGoal and goals in Resources/Prototypes/Objectives/goals.yml.

### Special Operations Officer gear and staff plushies

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** partial - Goob has its own modsuits (Resources/Prototypes/_Goobstation/Entities/Modsuits) and CentCom roles; none of these specific items
- **What players get:** Admin/event items for Central Command characters: a heavily armoured hardsuit and a modular suit with built-in jetpack for the special operations officer, two collectible plush toys of named CentCom staff (one hides a weapon and meows), and a hidden debug energy gun that fires station-destroying explosive shots, packaged in a duffel with an instruction sheet.
- **Notes:** Prototype-only. One referenced sprite folder for the modsuit gloves (Imperial/SpecialUnits/SOO/Modsuit/Hands.rsi) is missing from the public repo.

### Back-worn weapon recharger for response teams

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - stock portable recharger in Resources/Prototypes/Entities/Objects/Power/portable_recharger.yml (used by ERT gear)
- **What players get:** A backpack-slot portable charger for ERT and CBURN that recharges an energy weapon placed in it without needing station power, in two team colour schemes.
- **Notes:** Prototype-only reskin/variant of the upstream portable recharger with a faster charge rate.

### Adjutant command-trainee job

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - different dignitary/trainer roles in Resources/Prototypes/_Goobstation/Roles/Jobs/Dignitary (career trainer, NT representative, blueshield); no command-intern job
- **What players get:** A new station job for players learning command: an assistant to the heads with command, service and maintenance access, a mindshield, its own uniform (suit or skirt), PDA, ID card, headset, job icon and spawn point. It requires prior playtime and cannot be an antagonist.
- **Notes:** Prototype-only (Resources/Prototypes/Imperial/Adjutant); the ID card's English fallback name is a leftover from another job.

### Community cosmetic vending machine and outfits

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (community-specific cosmetics)
- **What players get:** A themed talking vending machine tied to a community group, stocked with exclusive cosmetic clothing: a novelty T-shirt, several oriental robes, a costume set based on a fictional character (wig, jacket, boots, tail), and a sharp throwable hairpin. Also includes a glowing wall sign for the group.
- **Notes:** Prototype-only; branding is specific to Imperial Space's community, so of limited reuse value.

### Ambient old radio prop and restricted-area sign

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - player-controlled jukebox (Content.Client/Audio/Jukebox) rather than a passive ambient radio
- **What players get:** A decorative powered tabletop radio that continuously plays one of about ten moody ambient music tracks to people nearby while it has power, plus a wall sign marking a restricted zone. Intended as map dressing.
- **Notes:** Prototype-only; 25 audio files in Resources/Audio/Imperial/Asimov (music licensing unknown), some subfolders not referenced by these prototypes.

Not fully read: Content.*/Imperial/Medieval/Magic/Other/Minigames (matched the name 'Minigames' but belongs to the Medieval content; only noted as the sole user of the framework); Resources/Prototypes/Imperial/Roles/Jobs/Synthetics/ImperialBorgModules.yml (outside listed folders; only the parts using ImperialBorgs code were read); Resources/Prototypes/Imperial/Other/ErtCall/uplink and SpecialUnits/*/ErtCallUplinkCatalog.yml catalogues were counted and sampled, not read item by item; Resources/Maps/Imperial/ErtCall and JanitorsResponseTeam map files were checked for existence and references only

## Server, sponsor and support systems

### Multi-currency shop framework (reworked store)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - standard store with Goob additions at Content.Server/Store/Systems (StoreSystem.cs, StoreSystem.Goob.cs); no separate multi-currency/owner-locked variant
- **What players get:** A separate shop window, parallel to the standard uplink-style store, that items or books can open. It supports several currencies at once with coloured names and short labels, categories, refunds, withdrawing currency as physical items, purchases that grant items, abilities or ability upgrades (with level-up amounts), and shops locked to a single owner. Offers can be limited by job, department, species, antagonist role, stock, or what was bought before. In the public repo it powers the spell books of the medieval magic mode, where spells are bought with elemental essences.
- **Notes:** Essentially a forked copy of the upstream store system (server ~1300 lines plus client UI and shared prototypes). Includes an admin command for adding currency to one of these shops. Only consumer in the public repo is Medieval/Magic (spell books, essence currencies, per-spell listings), which is another area.

### Supporter (donor) perks

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none (no sponsor/donor manager found; only upstream patron credits list in Content.Client/Credits)
- **What players get:** Players who support the server are recognised when they connect. They can get past the new-player lockdown (panic bunker), get first pick when several players want the same job at round start, have extra character slots, and have their out-of-character and local-OOC chat lines shown in a personal colour. The job definition also carries a supporters-only flag, and the data model has a list of supporter-only cosmetic markings.
- **Notes:** The hooks in upstream files are present (Content.Server/Connection/ConnectionManager.cs, Chat/Managers/ChatManager.cs, Chat/Systems/ChatSystem.cs, Station/Systems/StationJobsSystem.Roundstart.cs, Preferences/Managers/ServerPreferencesManager.cs, Content.Shared/Roles/JobPrototype.cs). But the step that actually asks the external web API who is a supporter is never called in the public code (the connect handler is an empty stub), so nobody is ever recognised as a supporter as published. Depends on an external supporter API whose address is a server setting. Tier and markings fields are not consumed anywhere I found.

### Separate collision planes (phase space) - data only

- **Size:** medium · **Complete in public repo:** no
- **GraveShift:** none found
- **What players get:** Intended to let characters or objects exist on a different 'plane' so they pass through things in the normal world and only touch things on the same plane, with options for carried and pulled things to follow. In the public repo only the settings holder exists, so it has no effect.
- **Notes:** Only a component and an enum in Content.Shared/Imperial/EntityLayer; no system uses them and no prototype references them in the public repo.

### Text-to-speech voice tag (stub)

- **Size:** small · **Complete in public repo:** no
- **GraveShift:** none (no TTS system found)
- **What players get:** Intended to give characters a spoken voice by assigning them a voice id. In the public repo only the label that stores the voice id on a character exists; nothing actually speaks.
- **Notes:** Single component file in Content.Shared/Imperial/_TTS. The real TTS system is not published; the file name itself marks it as the public stand-in. Used by a few team-deathmatch role prototypes so they still load.

### Russian plural and case helpers for text

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none needed - GraveShift ships en-US locale only (Resources/Locale has only en-US); upstream English plural helper lives in Content.Shared/Localizations/ContentLocalizationManager.cs
- **What players get:** Russian-language players see item and material names in the correct grammatical form when a count is shown (for example in material amounts). No visible effect for English text.
- **Notes:** Rule-of-thumb word-ending logic with a hard-coded list of material names; the author's own comment says it was machine-generated and not trusted. Not relevant to an English-only server.

### Locale dump tool for translators (disabled)

- **Size:** small · **Complete in public repo:** no
- **GraveShift:** none
- **What players get:** Nothing for players. It was a host-only console command for dumping all translation text as a list or table to help translators; the whole file is commented out.
- **Notes:** Content.Server/Imperial/TranslateTools/Commands.cs is entirely commented out, so it does not compile into the game.

### Blocked interactions for a role

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Shared/_Shitmed/Restrict/RestrictInteractionByUserTag.cs and Content.Goobstation.Shared/Restriction/RestrictById (restrict by tag or ID rather than a per-character forbidden-target list)
- **What players get:** A character can be forbidden from touching certain kinds of objects, with exceptions, and sees a warning popup when they try. In the public repo it is applied to thieves so they cannot operate dangerous engine equipment (emitters, containment field generators, the antimatter controller, the particle accelerator console), except science emitters.
- **Notes:** Applied in the upstream thief rule (Resources/Prototypes/GameRules/subgamemodes.yml). Locale in Resources/Locale/ru-RU/Imperial/Restrictions has only a default message; the thief-specific popup key is referenced from the rule and I did not locate it in that folder.

### Non-roleplay marker icon type

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** Defines a kind of overhead status icon used to mark a character as being flagged for non-roleplay behaviour on the medieval server. On its own it does nothing; it is the icon category the medieval admin 'curse' feature uses.
- **Notes:** One prototype-class file. The icon definition and the feature that shows it live in the Medieval area (Resources/Prototypes/Imperial/Medieval/nrp.yml, Content.Shared/Imperial/Medieval/Administration/Nrp), outside this area.

### Pacifism that follows the player's mind

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (GraveShift has ordinary body-level pacifism only)
- **What players get:** A player marked this way stays unable to attack even if they move into a different body, because the no-violence rule is attached to their mind rather than to one body. In the public repo thieves get this, so a thief cannot escape pacifism by body-swapping or being cloned.
- **Notes:** Marker is given on the first interaction, then every body the mind enters becomes pacified. Applied in the upstream thief rule (Resources/Prototypes/GameRules/subgamemodes.yml).

### Everyone pacified when the round ends

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** As soon as the round-end summary appears, every player-controllable character becomes unable to attack, which stops the usual end-of-round killing spree.
- **Notes:** One small server system; always on, no setting to turn it off from config. Whether this is wanted is a server-culture choice (many servers allow end-of-round grief).

### Fork server and client settings

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has its own Discord round notification settings (Content.Shared/CCVar/CCVars.Discord.cs, Content.Server/GameTicking/GameTicker.RoundFlow.cs); the rest are tied to Imperial-only features
- **What players get:** Not a feature by itself: the list of fork-specific settings. They cover automatic vote start in the lobby, how long the end-of-round screen lasts, the supporter API address, Discord round-status notifications with an optional role ping, colours for a targeting overlay, the alert level and countdown used when the fork's energy-core engine melts down, and client limits for saved building blueprints.
- **Notes:** The settings are consumed by features in other areas (Blueprints, TargetOverlay, EnergyCore, the Corvax round-notification system, round end flow).

### Switchable items must be held to be switched on

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (GraveShift has the upstream size-toggle component at Content.Shared/Item/ItemToggle/Components/ItemToggleSizeComponent.cs but I did not find this held-only check)
- **What players get:** Items that change size when switched on (such as energy swords) can only be activated while actually held in a hand, so they cannot be turned on inside a bag or on the floor.
- **Notes:** Small partial-class addition to the upstream item system.

### Player-controlled vending machine throws at a chosen spot

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - upstream untargeted self-dispense ability (Content.Server/VendingMachines/VendingMachineSystem.cs, Resources/Prototypes/Actions/types.yml ActionVendingThrow)
- **What players get:** When a player controls a vending machine as a creature, its dispense ability becomes an aimed one: they click a spot within range and a random stocked item is thrown toward it, on a cooldown, instead of items popping out in a random direction.
- **Notes:** Replaces the upstream action on the base vending machine prototype (Resources/Prototypes/Entities/Structures/Machines/vending_machines.yml) with one defined in Resources/Prototypes/Imperial/VendingMachine/Misc/actions.yml.

### Initial-infected zombie changes

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found for these specific tweaks
- **What players get:** Players chosen as initial infected cannot attack while they are still waiting to turn. Once they turn, the zombie is guaranteed hands and the ability to drag things, loses fine object use, and takes a small amount of pressure damage in vacuum instead of being unaffected by it.
- **Notes:** Edits in upstream Content.Server/Zombies/ZombieSystem.cs plus a small extra system. Balance change rather than new content.

### Replacement map and grid save commands

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - engine's own save commands (RobustToolbox/Robust.Server/Console/Commands/MapCommands.cs)
- **What players get:** Nothing for players. Mappers and admins get substitute commands for saving a map or a single grid to a file, kept as a stopgap for when the engine's own save commands are broken.
- **Notes:** The folder's readme says it is a holding area for urgent fixes that upstream is expected to make itself. Only needed if the engine commands are broken.

### Cursor position reporting for abilities

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - cursor-guided weapon targeting exists at Content.Server/_Mono/FireControl/FireControlSystem.TargetGuided.cs; no general cursor-request helper
- **What players get:** Lets the server know where a player's mouse cursor is pointing, on request and rate-limited. Players experience it as spells and projectiles that home toward or follow their cursor in the medieval magic mode.
- **Notes:** Has its own license file in each of the three MouseInputSystem folders (contributor-specific terms). Only users in the public repo are Medieval magic systems.

### Small code utilities (colour, coordinates, faction flags, skills, engine-core lookup)

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none (not needed without the features they serve)
- **What players get:** Nothing directly. These are programmer conveniences: colour and coordinate conversions, a lookup table linking coloured team flags to team factions, a finder for the nearest energy-core engine or its terminal, and a skills helper.
- **Notes:** The skills helper is hollowed out in the public repo (its lookups return nothing), which suggests the crew-skills logic is partly withheld. The faction-flag and energy-core helpers serve features in other areas.

### Prying open an electrified door shocks you

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (GraveShift has upstream prying events in Content.Shared/Prying/Systems/PryingSystem.cs but I found no shock-on-pry handler)
- **What players get:** Forcing open a door that is electrified now shocks whoever is prying it, the same as touching it would. It closes a loophole where zombies and others could pry shocked doors safely.
- **Notes:** One event class plus edits to upstream Content.Shared/Prying/Systems/PryingSystem.cs and Content.Server/Electrocution/ElectrocutionSystem.cs.

### Hunger-and-thirst-removing implant

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Server/Implants/Systems/NutrimentPumpImplantSystem.cs
- **What players get:** A syndicate uplink implant that stops the wearer from ever getting hungry or thirsty. If the implant is removed, the needs come back.
- **Notes:** Prototypes in Resources/Prototypes/Imperial/Other/Implants; locale in Resources/Locale/ru-RU/Imperial/Implants (Russian only).

### Smoke-screen and short-range teleport implants

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has teleport-style implants in Resources/Prototypes/_Goobstation/Entities/Objects/Misc/subdermal_implants.yml (random scram; check for an aimed one); no smoke implant found
- **What players get:** Two more syndicate uplink implants. One releases a large cloud of smoke on a long cooldown; the other lets the wearer teleport to a clicked spot within about a dozen tiles on a one-minute cooldown.
- **Notes:** Built entirely from existing upstream parts (no new code), defined in Resources/Prototypes/Imperial/Other/Implants/implants.yml and uplink.yml. English names in the prototypes are placeholders; proper names are Russian-only.

### Blood splatter on the floor when hurt

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - bleeding puddles (upstream) and footprints at Content.Goobstation.Server/Footprints/FootprintSystem.cs; no hit-splatter decals found
- **What players get:** When a living character takes brute damage (cuts and stabs most, blunt hits least), small blood stains appear on the floor around them, more for bigger hits and thrown away from the attacker. There is a cap and a short cooldown so floors do not flood with marks.
- **Notes:** Enabled on all species via upstream Resources/Prototypes/Body/species_base.yml. Decal prototypes and sprites are present (Resources/Prototypes/Imperial/BloodTrail, Resources/Textures/Imperial/BloodTrail). Carries its own license file naming a specific contributor.

### Per-item sale price multiplier

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** none found
- **What players get:** Lets specific items be worth more or less than their normal value when appraised or sold to cargo. Players would only notice it as certain items selling for unusual prices.
- **Notes:** The code is hooked into upstream Content.Server/Cargo/Systems/PricingSystem.cs, but no prototype in the public repo uses the multiplier, so it has no visible effect as published.

### Gas masks that block radiation up to a limit

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Server/Radiation/Systems/RadiationProtectionSystem.cs (percentage radiation resistance, not an all-or-nothing threshold tied to masks)
- **What players get:** Certain gas masks make the wearer take no radiation damage as long as the surrounding radiation is below that mask's rating; stronger masks tolerate stronger radiation. Above the rating the mask does nothing.
- **Notes:** Used by a set of about nine masks for the fork's radiation-zone ('dead sector') content in Resources/Prototypes/Imperial/DeadSector/clothing/masks.yml; mask sprites are present under Resources/Textures/Imperial/DeadSector/masks.

Not fully read: Resources/Locale/ru-RU/Imperial/CargoResprite (matched the 'Cargo' name search but is a separate resprite locale of 4 lines, not part of the Cargo code folder; not analysed); ImperialStore client UI files and the eight purchase-condition files were skimmed by name and size rather than read line by line; No en-US locale folders exist for any of these areas; all Imperial locale found was ru-RU only

## Contributor-named folders (assorted content)

### Blood worm antagonist

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (no blood-worm antagonist; nearest are _White/Xenomorphs and Goobstation Changeling, which are different designs)
- **What players get:** A ghost-role team antagonist that arrives through the vents as a small red worm. Worms latch onto crew to drink blood into a stored pool, spend it to cocoon and evolve through three sizes, or to split into three new small worms. They can hide inside closed airlocks and ambush passers-by, crawl into a corpse and puppet it, and spectate other worms while cocooned.
- **Notes:** Includes two station-event spawn rules (staggered and all-at-once), status icons, alerts, blood HUD. Depends on the vent-crawling system below.

### Old AI computer (SCP-079 style playable entity)

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** partial - upstream Station AI (Content.Shared/Silicons/StationAi) covers remote door control and camera vision, but no energy/level/hacking loop
- **What players get:** A player-controlled stationary computer that can switch into a free-floating camera view of the facility. It spends an energy pool to flicker lights off in an area, open/close/bolt doors, and lay holographic cables to generators; generators hooked to it are hacked over time to raise its level, which strengthens its powers. Its speech is shown as coming from the nearest camera.
- **Notes:** Marked work-in-progress in its own prototype suffixes; intended for the SCP ('Nedra') event map. Uses AlertEnergy and CameraRelayChat helper components.

### Flag capture team deathmatch

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (only the upstream DeathMatch rule exists, no capture points)
- **What players get:** An event mode with up to seven factions (NT, Syndicate, USSP and four colour teams) joined via ghost roles. Players stand at a flag and channel to take it for their team; allies nearby speed it up and enemies in the zone contest it. Held flags generate points for the owning faction.

### Cyborg mercenary boss body (Smasher)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Goobstation.Shared/Sandevistan covers the speed-burst ability; no multi-target shoulder launcher or innate-weapon body
- **What players get:** A heavily augmented humanoid with extra arms that permanently hold a built-in auto shotgun, heavy machine gun and a shoulder rocket pod. The rocket pod locks onto several targets and recharges on its own. It also has a time-limited speed burst that leaves after-images, on a long cooldown.
- **Notes:** Admin/event character.

### Anomaly containment facility event (SCP-style 'Nedra')

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** A full alternate setting: a containment site with staff roles (guards, scientists, test subjects, engineers, medics, judges, management), many named response squads and hostile groups each with uniforms, armour, IDs, radios and their own equipment shops, plus a roster of playable anomalies (a fire creature, a masked entity, a plague-doctor type that turns victims, a jelly, a large reptile and others). Includes its own currency, vending machines, signage, posters, doors, paperwork and a game preset.
- **Notes:** Roughly 19,000 lines of prototypes (about 1,000 entities, 235 shop listings). Response-team shuttle maps are missing from the public repo; one station map is present under Maps/Imperial/Maps/SCP. Only skimmed, not read line by line.

### Shock mouse antagonist

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (Content.Goobstation.Shared/MouseSwarm is unrelated; closest in spirit is upstream Revenant)
- **What players get:** A ghost-role antagonist mouse that feeds on electricity. It drains powered devices (later batteries, APCs and larger power stores) to collect energy, then spends it in a personal shop on abilities: overloading nearby lights, a dash, an EMP pulse, self-heal, a damage-absorbing shield, a speed boost and a targeted lightning bolt. A final 'ascension' triggers a station-wide warning, and it drops an anomaly core on death.
- **Notes:** Shop catalogue and currency live outside the folder (Prototypes/Catalog/Imperial, Prototypes/Store/Imperial). Arrives via a migration-style game rule.

### Regular Forces / Star Corps event faction

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A military faction kit for a planet-colony setting: uniforms by branch and rank, several hardsuits including a stealth one, visors, shoulder pads, medals, branch radio channels and keys, faction airlocks, walls, lockers, energy barriers, ID/PDA, hostile and friendly NPC soldiers and mercenaries, and a trading terminal with a large catalogue (emergency gear, engineering, materials, medicine, research, security, food, entertainment, service). Also a huge set of outdoor props: wrecked vehicles, street lights, fences, concrete walls, gates, chemical barrels, telecom tower, drill rig, dark-matter crystals, flags.
- **Notes:** About 5,000 lines of prototypes. Also provides the sprite used by the orbital strike item.

### Trivium vs USSP planetary war event

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A two-sided ground-war scenario: ghost roles for commander, squad leader and soldier on each side, faction IDs, PDAs, radios, hatches, flags (some play music), platforms and artillery decoration. Soldiers earn and spend a paper currency at a faction vending shop for food, pistols, ammo and medical supplies. Includes spawners for a family of hostile alien creatures and corpse props.
- **Notes:** Artillery piece is decoration only.

### Black team and red team mercenary event factions

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** Two rival squads joined by ghost role (leader, fighter, medic each), with their own armour, clothing, backpacks, IDs, PDAs, headsets, banners, airlocks and turrets. Each buys gear through a handheld 'teleport module' shop paid in faction coins; coins come from three grades of crystal ore that respawn at timed nodes. Extras include coloured double energy swords, force-field projectors, shipping containers and a selectable borg shell that advertises the event.
- **Notes:** Around 340 shop listings across the two catalogues.

### Chemistry rework and extra medicines

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - Resources/Prototypes/_Goobstation/Reagents and Recipes/Reactions already hold some of the same medicines (formaldehyde, antihol, silver sulfadiazine, cryostylane); the exotic liquids and dyes are absent
- **What players get:** Dozens of new reagents and recipes: additional medicines and narcotics, pyrotechnic mixtures such as flash powder, unstable dark/white-matter and bluespace liquids that collapse into gravity or teleport effects, cosmetic dyes that recolour hair or tails, a revival-style reagent and a transformation reagent. Adds stronger burn and trauma kits, extra bottle fills, a large pill canister, medipens, an oxygen mask and a redesigned line of medkits.
- **Notes:** Custom reaction effects live in Content.*/Imperial/ChemistryRework, outside this area.

### Response-team shuttle call presets and shop

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - upstream ERT/CBURN/death-squad loadouts and Content.Goobstation.Server/DeathSquad; no shuttle presets or team shop
- **What players get:** Admin-callable response shuttles in several sizes with crew ghost roles (leader, medic, engineer, security, janitor, chaplain, bio-hazard and death-squad variants, plus an alternative uniform line), each with loadouts. Teams get a requisition shop paid in their own currency. A separate janitorial response team arrives with heavy cleaning gear and its own shop.
- **Notes:** Maps are present under Resources/Maps/Imperial/ErtCall and JanitorsResponseTeam. Command code lives in Content.Server/Imperial/ErtCall, outside this area.

### Modular suits (MODsuits)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Shared/ModSuits (with a module system) and Resources/Prototypes/_EinsteinEngines/Entities/Modsuits
- **What players get:** A family of sealed suits made of control unit, helmet, chestplate, gauntlets and boots that deploy from a back unit. Crew can research and build them step by step from parts, plating and a core at a dedicated fabricator, with variants per department and for command, plus Syndicate versions in the uplink, storage units and a cargo crate.
- **Notes:** Imperial's are prototype-only (no module system), so GraveShift's version is more capable.

### Crew skill definitions

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** Each job starts with a set of skills (medicine, construction, botany, cooking, hacking, piloting, shooting, research and more) grouped by difficulty; what a character can do competently depends on their job's skill set.
- **Notes:** This folder only holds the skill list and per-job assignments; behaviour is in the CrewSkills system outside this area.

### Spider queen infestation

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none (only upstream giant spiders)
- **What players get:** A ghost-role spider queen arrives by migration event and builds a hive: she lays eggs that hatch into drone, hunter, ghost and shooter spiders, spins web walls and crystals, and all spiders share a hive radio channel.
- **Notes:** Built from existing spawn-spell actions rather than new code.

### Vent crawling for small creatures

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Shared/_Starlight/VentCrawling and Content.Server/_Starlight/VentCrawling
- **What players get:** Certain creatures can climb into a vent after a short delay, move tile by tile through the pipe network while hidden from normal view, and climb out at another vent. Welded vents block entry. A mixin lets pest mobs use it as well.
- **Notes:** Imperial's version is its own implementation with tile-step movement (EntityTileMovement component), not the Starlight port.

### Faction point shop

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - generic Store system and Goobstation/Gangwars shops; nothing tied to capture points
- **What players get:** Each faction in the flag mode has a shop terminal where the points earned from held flags are spent on weapons, armour and supplies from a per-faction catalogue.
- **Notes:** Seven separate catalogues plus shared categories and a custom currency.

### Deflecting katana and throw-boost ability

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - upstream Reflect component and _Shitcode/Wizard/HighFrequencyBlade give projectile reflection; no timed swing-deflect or throw-boost
- **What players get:** A katana that, for a brief window after each swing, knocks back one incoming projectile in the swing's arc. A companion ability makes thrown items fly much harder, damaging and knocking down whoever they hit, with a cooldown alert.
- **Notes:** The throw-boost component is not attached to any public prototype, and the katana recall action is commented out.

### Orbital strike caller

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Goobstation.Shared/DropPod and Goobstation.Server/StationEvents/DropPod (pods exist, not as a bombardment tool)
- **What players get:** An admin item that calls down a barrage of pods over a chosen radius. The user can cycle the number of pods, the radius and the blast strength before firing; each pod lands and explodes after a short delay.

### Chatbot-driven NPC

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** A humanoid NPC that replies in speech to what nearby players say. Its answers are generated by an external language-model service using a short description of the speaker (name, species, job, health, gear) and the conversation history.
- **Notes:** Needs an external API key set on the component; sends player chat to a third-party service, which is a privacy/operational consideration.

### Ash tribe ghost roles

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none (GraveShift has _Lavaland but no ash-tribe role; only an unrelated ash-walker jumpsuit entry upstream)
- **What players get:** Ghost roles for a leader and members of a primitive lava-planet tribe that worship a tentacle structure, with bone armour and their own radio channel and species name.
- **Notes:** The spawners point at tribe-member mob prototypes that are not defined in the public repo; only the armour, spawners and tendril structure are present.

### Gun attachments

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (only _Lavaland item upgrades for mining tools)
- **What players get:** Guns built on a special base can take add-ons in slots: a tactical flashlight toggled by an action, a suppressor that quiets shots, and a scope. A demo rifle with all slots is included.
- **Notes:** The system code lives in the Attachments folder, outside the contributor-named folders.

### Buckshot roulette minigame

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A turn-based gambling game played with a special shotgun loaded from a sealed case holding a hidden mix of live and blank shells. Players choose to fire at themselves or an opponent, and can use one-shot gadgets: peek at the chambered shell, learn a future shell, eject a shell, flip the shell type, skip an opponent's turn, reverse turn order, double the next shot's damage, or heal.
- **Notes:** Has client visuals for the shotgun state. Shares a small 'shot is redirected at the shooter' system with the revolver below.

### Space battle team loadouts

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none specific (generic ERT/nukie gear only)
- **What players get:** Ghost-role spawners for two five-class squads (response team vs Syndicate: assault, medic, engineer, pilot, captain) for ship-to-ship fights, each with class hardsuits, packs, webbing, IDs and PDAs. Adds supporting gear: recoloured energy swords in single and double form, two pulse sniper rifles, a black assault rifle, a magazine-fed shotgun, jet-assisted magnetic boots, a fast portable recharger and a pilot rebreather.

### Metal detector gate

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (Goobstation has contraband/illegal-item tagging but no scanner gate)
- **What players get:** A powered walk-through gate that scans anyone or anything passing through, looking inside bags and pockets for contraband the carrier's ID does not permit. It chimes green when clear and alarms when it finds something; people with listed access are waved through. When emagged it shocks whoever passes and always alarms.

### Android species and ronin ghost role

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - _EinsteinEngines IPC species and _Afterlight synth parts cover the synthetic-species idea; no samurai role
- **What players get:** A non-roundstart synthetic humanoid species with blue blood, its own metabolism and a core in place of a brain. It is used for a 'masterless space samurai' ghost role bound by a short law set (obey and protect a master, guard their secrets, fight with honour) who arrives in a samurai spacesuit with an energy katana and gear that cannot be removed.

### Liminal-space ('backrooms') content

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A themed area kit: unusual walls and floor, an exit sign, a portal anomaly and hand teleporter, hostile entities (a grinning stalker, a death-moth ghost role, a bacteria creature), hazardous and soothing drinks in thermos flasks, and a harmful touch effect from glitches.

### Assorted Crook items

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none specific
- **What players get:** A grab-bag: luxury gold-trimmed outfit set, breakdance outfit, animal-costume suits with a cargo crate, double beds with about thirty large blankets, a bluespace tomato plant and its odd juice, a kvass drink, chaplain crosses/icons/holy book and a big revolver, a Syndicate laser turret with control panel, invisible and force-field walls, a steam vent, a blood-red scout hardsuit with banner, uniform pieces, floor decals and a desert sand tile.
- **Notes:** Many unrelated small items; pick individually.

### Black Shield bodyguard role

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - _Goobstation Blueshield job (Resources/Prototypes/_Goobstation/Roles/Jobs/Dignitary)
- **What players get:** A ghost-role elite bodyguard for VIPs with a dark uniform set (beret, jumpsuit, webbing, backpack, headset, PDA, modular suit), a special energy pistol and a personal ordering terminal with its own shop.

### Dark forces invasion kit

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Goobstation.Shared/Shadowling and Goobstation Nightmare are darkness-themed antagonists with different mechanics
- **What players get:** Spreading patches of living darkness that block sight and hurt anyone who is not a shadow creature, warped floor that slows movement, and rifts that periodically spawn shadow creatures. Three creature types (small, medium, large) are available as ghost roles with orders to destroy the station; the largest can devour.
- **Notes:** Pure prototype content built on existing spreading-growth, timed-spawner and contact-damage components.

### Counter-terror buy-round event kit

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A two-team shooter event: ghost-role spawns for each side at several starting-money levels, and a buy terminal with per-team catalogues of pistols, rifles, SMGs, heavy weapons, armour, grenades and ammo paid for with event credits. Includes its own gun and magazine variants balanced for the mode.

### Hardsuit auto-injector ampoules

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Goobstation.Shared/ModSuits/Modules/ModInjectModuleSystem.cs
- **What players get:** Certain hardsuits have a compartment that takes a small chemical ampoule. The wearer can open or close it and trigger an injection of the ampoule's contents into themselves with action buttons. Pre-filled ampoules of common medicines are included.

### Horror and witch event creatures

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none specific
- **What players get:** Around a dozen horror monsters with their own voices (a devil boss, knight, lancer, moose, hare, frog and others), plus a witch-themed set: dresses, hats, gloves, a scythe, familiars, three spell books that summon or transform into forest spirits and ravens, and spooky trees. Also a robe and hood for the heretic antagonist.
- **Notes:** Only prototype IDs and component lists were reviewed for these.

### Golden luxury goods, plushie crate and novelty weapons

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Content.Shared/_Shitcode/Wizard/HighFrequencyBlade for the blade; nothing for the rest
- **What players get:** Gold-plated guns, kitchenware, plants and shuttle parts sold through cargo; a crate that always contains a non-repeating selection of community plushies with rare gift variants; a high-frequency blade with sheath; a pink rifle whose rounds inject a reagent that changes the victim's speech and form; a Central Command representative suit set and shuttle furniture; extra signs and a steal objective for the warden's pistol.
- **Notes:** Includes the only code in the Other folder (unique plushie fill).

### Cosmetics: hair, tails, clothes and seasonal items

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has many ported markings (Resources/Prototypes/_Goobstation/Entities/Mobs/Customization/Markings) and Goobstation Christmas items; the faction wardrobes and documents are absent
- **What players get:** About ninety extra hairstyles, facial hair and fox/cat ear and tail markings; alternative captain, detective, warden and command clothing; a large themed wardrobe for one resort/faction setting with posters and banners; Christmas presents, snowballs and a snow-maiden outfit; and a colony-city set with three dozen printable civil documents, faction doors, furniture and shaded glasses.
- **Notes:** Document printing relies on a printer system outside this area (PrinterDoc).

### Vent monkey implant

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - polymorph implants and _Starlight vent crawling exist, but no vent-monkey item
- **What players get:** A traitor uplink implant that lets the user turn into a monkey able to travel through vents, then turn back.

### Supply case delivery

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Goobstation DropPod
- **What players get:** A case whose contents can be sent away with a verb; the items then arrive elsewhere by falling supply pod.
- **Notes:** Includes a small helper that spawns a list of items when a temporary entity expires.

### Retro grey-tider outfit and space-war weapons

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific (ordinary upstream equivalents only)
- **What players get:** A costume set styled after the older 2D station game (ID, mask, gloves, jumpsuit, PDA, shoes, toolbox), plus a few event weapons: an electric energy sword, an automatic laser pistol and a grenade magazine.

### Admin sound and shuttle-call commands

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** partial - upstream global sound admin command (Content.Server/Administration/Commands) and Goobstation.Server/DeathSquad; no preset shuttle-call command
- **What players get:** Admins can play a sound to everyone on one map only, and can call in a pre-defined response-team shuttle with its own announcement text and sound. Players experience these as event announcements and arriving squads.
- **Notes:** The 23+ task-force presets point at map files under a GM/seriozha path that is not in the public repo.

### Janitor super-gear and misc cloaks

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific
- **What players get:** Over-powered cleaning gear for events (a huge spray bottle, cleaning grenade, oversized trash bag), plus steampunk goggles, a plushie and a few cloaks.

### Character plushies (several contributors)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - upstream and _Goobstation plushies exist (Resources/Prototypes/_Goobstation/Entities/Objects/Fun), none of these characters
- **What players get:** Collectible soft toys modelled on community characters and a few game/anime figures; squeezing them makes them say one of their own lines. One of them punishes people who take particular items out of its storage.
- **Notes:** Content is specific to Imperial's community; little value in porting as is. Kolontarev also adds two 'suspicious' chemistry bottles.

### Maid cafe outfits and call bell

- **Size:** small · **Complete in public repo:** no
- **GraveShift:** partial - Content.Goobstation.Server/JanitorCallButton and PanicButton for the call-button idea; upstream maid clothing
- **What players get:** Five colour-coded maid uniforms with matching stockings and hand accessories, spawn presets for each, and a holographic bell that announces a customer needs a maid at a location.
- **Notes:** Only the text is in the public repo; no matching prototypes were found.

### World-line meter prop

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A wall device that, when examined, shows a 'world line number' derived from which map it is on. Three variants give different number ranges; purely atmospheric for an event.

### Outpost capture ghost roles

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific (generic ghost roles only)
- **What players get:** Two ghost roles for a small scenario: an NT officer who defends an outpost and a nuclear operative who attacks it, each with a preset loadout.

### Grappling arm costume, posters and cult beacon

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific (upstream grappling gun exists)
- **What players get:** A 'general' costume with a hat, cloak and a grappling-hook arm; two surveillance-themed posters; and a glowing, humming beacon structure for clockwork-cult themed events.

### Flip-down helmet visor

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (toggleable masks exist upstream; no helmet visor swap)
- **What players get:** Some helmets get a verb and action button to lower or raise the visor after a short delay, with a sound. The helmet swaps to its other form with different coverage/appearance.
- **Notes:** Used by a helmet prototype outside this folder (Prototypes/Imperial/Clothing/Helmets).

### Russian roulette revolver

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A revolver that only fires when pointed at its holder, with a status display for the cylinder. One variant kills in a way that prevents revival.

### Central Command turrets, doors and event props

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - upstream Turrets and TurretController
- **What players get:** Ballistic and energy sentry turrets for the command faction with a wall control panel, an armoured Syndicate door, a sealed hatch, an acid hazard, and a set of map-building props: barricades, grave crosses, wooden crates, shelves, signs, dark trees, an antenna, rope restraints and an oversized explosive charge.

### Alien nest props and facehugger

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Shared/_White/Xenomorphs and Content.Server/_White/Xenomorphs (far more complete)
- **What players get:** Alien-hive decoration: structural resin in several shapes, many egg variants (some hatch a facehugger or slime, some decorative), and a face-hugging creature.

### Shader mandarin joke item

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A novelty item drawn with a custom animated shader effect. No gameplay.
- **Notes:** Code is deliberately obfuscated as a joke.

### Sound-signal emotes

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific (generic emote system only)
- **What players get:** Sixteen selectable emotes that make a character emit a coded audio signal (stop, follow, drop weapon, heal, help, affirmative, negative and so on) instead of speaking, plus two radio-scan style emotes.

### Mercenary and knight armour sets

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific
- **What players get:** Two event armour lines: a covert-ops set in five roles (assault, ranger, negotiator, assassin, saboteur) with matching helmets, no-slip boots, insulated gloves and a dark energy sabre; and a knightly mercenary set with leader and king pieces and a sealed modular suit. Also alien-hive decorations (collector, cores, egg, evolution pod, acid pool, pylons).

### Poker chips

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Resources/Prototypes/_Goobstation/Objects/Fun has a poker-related item
- **What players get:** Stackable casino chips in seven colours with different values.

### Lawyer wardrobe pack

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific
- **What players get:** Eight novelty lawyer suits, four bowler hats, a trench coat, a duffel containing the set, a worn 'aristocrat' briefcase and an access-locked lawyer briefcase.
- **Notes:** File is named after a different theme than its contents.

### Explosive-round heavy sniper

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - _Goobstation has explosive/special rifle ammunition, not this rifle
- **What players get:** A rare heavy sniper rifle that fires dedicated shells which explode on impact, with its ammo box.

### Spooky mobs, tranquilizer rounds and ritual dagger

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific
- **What players get:** Three event creatures (an opaque ghost, a floating head, a moth 'god'), tranquilizer magnum cartridges in a briefcase, and a skull-handled ritual knife.

### Facility lighting, comms consoles and laser revolver

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific
- **What players get:** Dim old-style light bulbs and fixtures, two communications consoles for the containment-facility setting, a walk-through catwalk, a laser revolver for the chief engineer and a plushie.

### Flesh floor growths

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none specific (upstream flesh kudzu is similar in look)
- **What players get:** Decorative pulsing flesh patches in six looks plus a random variant, for horror maps.

### Brigmedic and maid jobs

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - _Goobstation Brigmedic job (Resources/Prototypes/_Goobstation/Roles/Jobs/Security); no maid job
- **What players get:** A security medic job with its own uniform, helmet, webbing and survival box, and a station maid job (janitor-type access) with its own outfit and job icon.

### Extra uplink items

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - _Goobstation already has smoke, scram/blink and nutriment-pump implants; rapier, mime cane-gun and hamster agent are absent
- **What players get:** New traitor purchases: smoke-cloud, hunger-suppressing and short-teleport implants; a rapier with sheath; a mime kit with a cane that hides a silent shotgun and a briefcase; a caged Syndicate hamster agent; and a rifle bundle in a duffel.

Not fully read: Content.Shared|Server|Client/Imperial/Medieval/Magic/Other - matched the name 'Other' but is part of the Medieval magic system, not the contributor folder; not reviewed; Resources/Prototypes/Imperial/Atmospherics/Other and Resources/Locale/*/advertisements/other - name matches only; not reviewed; Resources/Prototypes/Imperial/Seriozha/SCP/Fredik21/scp.yml - about 18,000 lines, skimmed by prototype type and ID sampling only; Resources/Prototypes/Imperial/Other/Sona, Witchers, Horror, ElysiumPrime, TFG - reviewed by prototype IDs and component lists, not line by line; Resources/Textures and Resources/Audio for all listed contributors - not inspected, so missing sprites/sounds were not verified; Resources/Locale/ru-RU/Imperial/XxRaay/spacewars_imperial - empty file; No dedicated Other locale folder was found; Other subfolder text lives under separately named locale folders that were not all read

## Prototype-only content and maps

### Soviet-style faction event kit (USSP)

- **Size:** large · **Complete in public repo:** partly
- **GraveShift:** none (only generic upstream Soviet hats/uniform exist)
- **What players get:** A full themed wardrobe and prop set for admin-run events featuring a Soviet-like military faction: uniforms, caps, coats, hardsuits, armbands, ranked ID cards and PDAs, a faction headset and radio channel, a pistol and a commissar laser sidearm, and a faction comms console. It also includes urban scenery (walls, windows, platforms, billboards, posters, lamp posts, memorial statues, decorative pipes), tourist clothing vendors, dossier envelopes and a named pet hamster ghost role.
- **Notes:** All sprites and parents resolve, but there is no map, game rule or spawner set in the public repo that uses it; it is a mapping/event toolkit. A faction shop catalogue for it lives in the XxRaay folder (outside this area). Many items reuse placeholder English names/descriptions.

### Security cyborg type and extra borg modules

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has a security borg chassis (Resources/Prototypes/_Goobstation/Entities/Mobs/Cyborgs/borg_chassis.yml) and its own module set; the reagent-switching borg hypo UI was not found
- **What players get:** Station cyborgs can pick a security chassis that sees security HUD icons, is flash-immune and can open criminal records, camera and crew monitor screens through built-in actions. New modules include non-lethal and researchable lethal weapon sets, door-prying jaws, a surgery tool module, a bigger janitor mop/trash bag, and a medical hypospray whose reagent can be switched through a menu.
- **Notes:** Hypospray and disguise logic in Content.*/Imperial/ImperialBorgs.

### Emergency response team cyborgs

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** none found for ERT borgs
- **What players get:** Ghost-role cyborgs that arrive with response teams in four flavours: assault, engineering, medical and a decontamination unit with a flamethrower and self-destruct module. They have their own law sets (including a death-squad variant for the AI), pulse cannon, infinite jetpack, recharging construction tool, sirens, and a team-only vendor that sells them equipment.
- **Notes:** Tied to the ERT-call feature (Content.Server/Imperial/ErtCall, maps under Resources/Maps/Imperial/ErtCall).

### Supermatter crystal engine (prototype side)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Shared/Supermatter and Resources/Prototypes/_Goobstation/Entities/Supermatter/supermatter.yml
- **What players get:** A dangerous glowing crystal power source that reacts to the gases around it (different gases cause radiation, lightning, healing, faster events or a safe shutdown), destroys things that touch it, and explodes hugely if its integrity fails. Engineers get a wall console showing its integrity, a shutdown-crystal item, and cargo crates including a build-your-own kit with instructions.
- **Notes:** Code lives in Content.*/Imperial/Power (another area). Component and sprite references resolved in my check.

### Dwarven-themed beer set and garden gnome creatures

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none (no gnome mob, gnome-polymorph reagent or these beers found)
- **What players get:** Bartenders get a set of new mixable beers with side effects: one knocks you out, one changes body temperature, one makes you glow, one makes you vomit, one recolours your markings, plus a non-alcoholic barrel orderable from cargo. A plantable gnome hat grows small playable gnome creatures (ghost roles) that spit caustic beer, and a rare vent-infestation event releases gnomes, including a very rare wizard gnome with clown-polymorph, summon and smoke spells. Traitors with certain jobs can buy a drink can that temporarily or permanently turns the drinker into a gnome.
- **Notes:** Pure YAML built on upstream reagent effects, polymorph, wizard spell events and vent-critter rule. Sprites/audio present under Textures/Imperial/DRGbeer and Audio/Imperial/gnom.

### "Bizarre cooking" food and drink pack

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** Chefs and bartenders get a batch of odd recipes: slime breads, a brain soup, novelty cookies (radioactive, burning, stupefying, one that is a ghost-role talking cookie), a human-head sandwich and plasma ice cream. There are also about fifteen strange drinks with bottles and glasses (icy, lava-hot, blood, radioactive, very strong spirits, a healing admin-only one), mostly made from a new mystery base substance.
- **Notes:** YAML only. One microwave recipe appears mis-wired (the pest-pancake recipe yields the elder cookie). Three drinks have no reaction recipe yet.

### Job-locked traitor uplink items (clown, passenger, janitor and others)

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has job-restricted uplink entries and a pie cannon (Resources/Prototypes/_Goobstation/Catalog/uplink_catalog.yml, .../Weapons/Guns/pneumatic_cannon.yml); no copy-any-stamp or telecrystal-powered toolbox found
- **What players get:** Extra traitor purchases restricted by job. Clowns can buy a self-reloading cream pie launcher and a grenade that bursts into short-lived hostile clown minions; passengers can buy a tough old grey jumpsuit and a toolbox that hits harder the more telecrystals are stored inside it; janitors get a syndicate cleaning spray. There is also a stamp that copies any other stamp it touches and can then forge any of them, and the thieving gloves return to the uplink.
- **Notes:** Stamp backed by Content.Server/Imperial/EverythingStamp; toolbox by Content.Shared/Imperial/Damage (DamageModifierStorage). Clown minion borrows a despawn effect from the Medieval folder.

### Faction-locked self-destructing syndicate hardsuits and galoshes

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** Variants of the nuclear-operative hardsuits (and a pair of trapped galoshes) that are safe for their own faction but, when someone from another faction puts them on, may start a warned countdown and then explode. This discourages crew from looting operative gear.
- **Notes:** Backed by Content.Server/Imperial/ExplosiveClothing (ClothingFactionExplosion component/system).

### Extra department and Central Command wardrobe

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has its own HoS greatcoat (Resources/Prototypes/_Goobstation/Entities/Clothing/OuterClothing/coats.yml) and many loadout cosmetics; these specific sets are absent
- **What players get:** Cosmetic and lightly armoured additions: white and 'sheriff' captain outfits, quartermaster and cargo jackets, science boots/gloves/turtleneck, paramedic boots and filled belt, a head-of-security greatcoat and shoulder mantle, a katana belt sheath, and a line of CentCom and special-operations coats, skirts, bags, glasses, flowers and a medal. A special-operations officer preset with its own uniform, PDA, ID and distinctive footsteps is included for admins.
- **Notes:** Greatcoat and mantle are marked in comments as taken from Corvax. The special-operations department is flagged as debug-only with no spawners.

### Senior department roles (security, medical, engineering, science)

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has senior-rank loadout clothing (Resources/Prototypes/_Goobstation/Loadouts/Jobs/...) but no separate senior job prototypes found
- **What players get:** Four experienced-player jobs sitting between regular staff and the department head: senior officer, senior physician, senior engineer and senior researcher. Each has playtime requirements, its own spawn point, loadout choices and gear such as a chest rig and beret for the senior officer.
- **Notes:** Uniform entity IDs for senior physician/engineer/researcher come from upstream.

### Regional inspector / internal affairs job and its department

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob's Nanotrasen Representative (Resources/Prototypes/_Goobstation/Roles/Jobs/Dignitary/nanotrasen_representative.yml) fills a similar niche
- **What players get:** A mind-shielded corporate inspector job answering to Central Command, with command-level access, its own uniform, coat, hat, shoes, headset with a dedicated key, PDA, ID, stamp, filled bags and briefcase, and a long-range fax. It sits in its own small department.

### Syndicate borg vendor, syndicate medical borg and disguise ability

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - syndicate borgs are bought through the uplink upstream/Goob; no borg vendor or borg disguise toggle found
- **What players get:** Nuclear operatives get a vending machine where telecrystals buy ghost-role syndicate cyborgs (saboteur, medical, assault). A syndicate medical borg with its own advanced hypospray is added, and a syndicate engineer borg can toggle a disguise that makes it look like a normal station engineering cyborg.
- **Notes:** Listing file has several commented-out entries (mech purchases).

### PDA messaging app with an illegal syndicate network

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** yes for the crew app - Content.Client/_DV/CartridgeLoader/Cartridges/NanoChatUi.cs (DeltaV NanoChat); the separate syndicate network variant was not found
- **What players get:** A PDA cartridge for private text chats between crew, routed through a buildable station server; chats can be printed to paper. A parallel hidden network with its own cartridge and server exists for syndicate users, plus admin versions.
- **Notes:** Appears to be a port of DeltaV's app extended with a second network; code in Content.*/Imperial/CartridgeLoader.

### Self-driven wheelchair and wheelchair-user trait

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** yes - Resources/Prototypes/_Goobstation/Entities/Objects/Vehicles/vehicles.yml and _Goobstation/Traits/disabilities.yml
- **What players get:** A foldable wheelchair the rider drives themselves, with acceleration and a horn action, printable at the medical lathe. A character trait starts a player in one. An admin-only syndicate version exists.
- **Notes:** Uses Imperial's own vehicle system (Content.Shared/Imperial/ImperialVehicle).

### Ore-fuelled plasma cutter mining guns

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** yes - Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Basic/plasma_cutter.yml
- **What players get:** Two tiers of mining energy tool that break rock with bolts, can switch to a weaker anti-creature firing mode, and are recharged by feeding them material sheets rather than a charger. The advanced one also slowly recharges itself. Both are lathe-printable for salvage.
- **Notes:** Material-refuel logic is in Content.Server/Imperial/Lavaland/MaterialEnergy.

### Non-lethal sidearm ammunition and security extras

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has many less-lethal options and an energy crossbow; no rubber pistol magazines, energy bola or pulse sniper weapon found by name
- **What players get:** Security gets rubber-bullet magazines and ammo boxes for the service pistol (normal and extended), an upgraded stun baton and a lathe-printable energy bola for snaring runners. Response teams get a pulse sniper rifle, and there is a stronger breaching charge that can be detonated by signal.
- **Notes:** The mini energy crossbow gun and its uplink entry are fully commented out; only its projectile remains.

### Furniture and decor pack

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - sofas/benches exist (Resources/Prototypes/_NF/Recipes/Construction/furniture.yml, _SimpleStation/Entities/Furniture/benches.yml); coffee tables, shipping containers and the blossom tree not found
- **What players get:** Buildable coffee tables in wood, metal and several glass types, uranium and reinforced plasma glass tables, comfy and golden couches, modular sofas, a constructible golden toilet, decorative shipping containers, globes and busts, and alternate railings. A cherry-blossom tree yields flowers that can be baked into a cake or mixed into a drink.

### Mapping building blocks: tiles, walls, doors, tanks, thrusters, vents

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - glass floor tiles and large thrusters exist upstream (Resources/Prototypes/Tiles/glass.yml, Entities/Structures/Shuttles/thrusters.yml); unbreakable walls, glass blast door and critter-proof vent not found
- **What players get:** Mostly for map makers: new wood, glass, ice and small-lattice floor tiles, crafting recipes for many decorative floor tiles that normally cannot be made, indestructible walls and windows, a see-through blast door, alternate water/fuel/cleaner tanks with random spawners, medium and large shuttle thrusters, an air vent that vent-creatures cannot use, and extra floor decals including Russian-language markings.
- **Notes:** The syndicate windoor file is entirely commented out.

### Station-specific content for three custom stations (ice planet, forge-themed station, old station)

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** none
- **What players get:** Supporting pieces for Imperial's own maps: cave floors and a sky backdrop for a planet station; trim decals, a colour palette, a gas geyser, ore-crab spawners and a militia clothing line for a second station; and for an older station a set of ghost roles (trader, smuggler, mercenaries, vagrant) with gear, names, a gang headset, plushies and a lore book.
- **Notes:** The station maps themselves are not in the public repo, and no game-map prototypes reference this content, so the ghost-role spawners and tiles have nowhere to appear without re-mapping.

### Imperial-specific maps in the public repo

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - GraveShift has its own Lavaland ruins under Resources/Prototypes/_Lavaland and its own station pool; no call-in ERT shuttle presets found
- **What players get:** The playable station rotation is the upstream set (Bagel, Box, Elkridge, Fland, Marathon, Oasis, Packed, Plasma, Reach, Exo, Snowball, Serpentcrest); none of Imperial's own stations are published. What is Imperial-specific is support maps: three response-team shuttles, a janitorial response shuttle, a respawn arena for a syndicate battle mode, a pirate-mode debug map, an energy-core test map, one anomaly-containment map and a folder of lava-planet ruins.
- **Notes:** A pirate game rule points at a shuttle map path (Maps/Imperial/Shuttles) that does not exist in the public repo. Lava-planet ruin maps look like ports of the same Lavaland content Goob uses.

### Portable fax and portable holopad

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none
- **What players get:** A hand-carried long-range fax machine and a carryable holopad, so a character can send faxes or take holo-calls away from a fixed machine. Also an extra rubber stamp for the event faction.
- **Notes:** Prototype-only, composed from upstream fax/holopad components.

### Religious headwear and holy book variant

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - upstream bible variants in Resources/Prototypes/Entities/Objects/Specific/Chapel/bibles.yml and assorted religious hats
- **What players get:** A cloth head wrap and an alternative-looking holy book that behaves like the chaplain's bible.
- **Notes:** Two tiny files.

### Explosive-round grenade-launcher carbine bundle

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - base M-90gl exists (Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Rifles/rifle.yml); no explosive-magazine variant found
- **What players get:** A syndicate bundle with a variant of the bullpup carbine that takes special magazines of small explosive rounds, plus ammo boxes and spare magazines sold separately in the uplink.

### Maintenance junk-weapons cargo crate and weapons market tab

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** Cargo can order an expensive crate of randomised improvised armour, helmets and homemade bombs, listed under a new weaponry market category.
- **Notes:** Uses upstream entity tables.

### Tactical helmet pack with flip-down visor helmet

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none for these models; toggleable masks/helmets exist generically
- **What players get:** Seven military-style helmets for a separate 'dead sector' setting, some with built-in breathing/eating block, identity hiding or radio. One model can be pulled down or lifted via an action, switching between an open and a closed version after a short delay with sound.
- **Notes:** Visor toggle uses PullableHelmet in Content.Server/Imperial/HamMaggotson. English names in the YAML are placeholders; real names come from locale.

### Captain's wardrobe vending machine

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** An access-locked vending machine that dispenses the alternative white and sheriff-style captain outfits (uniforms, berets, caps, gloves, cloaks, backpacks, sabre sheaths).

### Coroner job

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (no coroner job prototype found)
- **What players get:** A medical-department morgue specialist job with its own jumpsuit/jumpskirt (printable at the uniform printer), ID, PDA, stamp, locker and spawn point.

### Security emergency call button

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Server/PanicButton and Resources/Prototypes/_Goobstation/Entities/Objects/Specific/Security/panic_button.yml
- **What players get:** A small wearable device with limited charges. Pressing it twice (arm, then confirm) plays an alarm and broadcasts the user's name and nearest location beacon on a radio channel. It can be printed at the security lathe.
- **Notes:** Code in Content.Shared|Server/Imperial/EmergencyButton.

### Handheld atmos-alert and criminal-records monitors

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (handheld crew/station monitors exist upstream, not these two)
- **What players get:** Pocket versions of two station consoles: one shows atmospheric alarms across the station, the other lets security view and edit criminal records on the go. The security one is also a thief steal objective.
- **Notes:** Prototype-only, reusing upstream console components over wireless networking.

### Compact defibrillator

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found under that name
- **What players get:** A smaller defibrillator with a self-recharging cell, unlocked through research and printed at a lathe.

### Additional bandage types

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none by name; Goob/Shitmed has its own wound-treatment items
- **What players get:** Four extra stackable wound dressings (a basic bandage, packing bandage, elastic bandage and compression pack) with different healing profiles, intended for a separate roleplay setting.
- **Notes:** English names/descriptions are placeholders.

### Playing cards

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Shared/_EstacaoPirata/Cards (full deck/hand system)
- **What players get:** A set of about forty individual playing cards that can be flipped face-up or face-down in hand, with the face only readable when revealed.
- **Notes:** Imperial's version is single cards only (no deck or hand object) via Content.Shared/Imperial/Playablecards.

### Small novelty items

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none for these specific items
- **What players get:** A craftable double-bladed toy sword that only deals stamina damage, a re-skinned syndicate pocket AI with its own typing indicator, a joke fruit item drawn with a special shader, six community-written children's storybooks, a simple demon creature, and a debug tool that makes a random nearby object radioactive.
- **Notes:** The radiation tool and the fruit item look like test/admin toys.

### Long-playtime reward loadout items

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** partial - Goob has playtime-gated loadouts generally; these specific rewards not found
- **What players get:** Veteran players unlock special starting items by job hours: clowns get a deity-themed mask, suit and shoes, chaplains can start with a holy revolver, musicians with a super synthesizer, and heads get extra coat, mantle or glasses options.
- **Notes:** The clown outfit entities live in the ChildrenOfHonkmother folder and the revolver/synth elsewhere (outside this area); they did resolve as existing IDs.

### Extra radio channels and encryption keys

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none for these channels
- **What players get:** Around thirty additional radio channels with matching encryption keys: themed ones (expedition, cult, military, shadow, the event faction, a smuggler gang), ten numbered spare channels for events, and a set for a city-style setting (administration, bank, police, miners, shipyard and sector channels).
- **Notes:** Mostly event/admin infrastructure.

### Department-coloured long-range fax machines

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (only standard fax machines)
- **What players get:** Individually styled fax machines for each head of staff, the bridge, CentCom, the syndicate, the inspector and response teams. The CentCom one can trigger a janitorial response team call when it receives a valid request, and the captain's is a steal target.
- **Notes:** The janitor-team trigger is in Content.Server/Imperial/JanitorsResponseTeam.

### Community posters and paintings

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (community-specific art)
- **What players get:** Roughly forty player-drawn posters and paintings plus a server logo poster, with random spawner markers so mappers can scatter them around stations.
- **Notes:** Art is community-contributed and all-rights-reserved; not portable.

### Syndicate base door and locker re-skins, prisoner headset

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found for a prisoner headset
- **What players get:** Re-styled syndicate airlocks and suit storage units for operative bases, and a dedicated prisoner headset with a box of spares for the brig.

### Screen and UI shader set

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - an explosion shock-wave overlay exists (Content.Client/_Funkystation/Explosion/ExplosionShockWaveOverlay.cs)
- **What players get:** Visual effects used by other features: a shock-wave screen ripple, lightning, heat distortion around fireballs, a glitch effect, a turned-to-stone look, a pre-spawn overlay, particle and minigame visuals, and rounded-corner/gradient helpers for custom menus.
- **Notes:** Shader prototypes only; the systems that use them are in other Imperial folders (ShockWave, ImperialLightning, Medieval, Minigames, UI).

### Cybernetic eye/face markings (ported)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - cyber-limb and head augment markings exist under Resources/Prototypes/_Goobstation/Entities/Mobs/Customization/Markings/Ported
- **What players get:** Four cosmetic cybernetic head augment markings selectable for human characters in the appearance editor.
- **Notes:** Single file ported from another fork (ADT), not Imperial-original.

### Miscellaneous glue prototypes

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** n/a (support data)
- **What players get:** Nothing directly visible: two extra NPC factions (syndicate agent and central command), lathe recipe groupings that put Imperial items into existing printers, shared tags, name lists, a board for a cargo pallet console, and an action that lets a player-controlled vending machine throw its stock.
- **Notes:** Actions/ussp.yml is entirely commented out. The vending-throw action belongs to the HamMaggotson feature.

Not fully read: Resources/Maps/Lavaland (listed only; individual ruin maps not opened - belongs with the Lavaland feature); Resources/Maps/Imperial/* map files (identified by path and by the prototypes that reference them; map contents not opened); Roles/Jobs/Synthetics/borgdrobe_ert/store.yml (only skimmed; contents inferred from the sibling syndicate store and the ERT vendor prototype); RobustToolbox submodule is not checked out in the Imperial clone, so engine-level component references could not be verified (all content-level components, parent prototypes, sprites and audio in this area did resolve)

## Changes outside the Imperial folders

### Extra atmospheric gases and reactions (core enum edits)

- **Size:** large · **Complete in public repo:** yes
- **GraveShift:** partial - Goob 'Assmos' gases (BZ, Healium, Nitrium, Pluoxium) in Content.Shared/Atmos/Atmospherics.cs and Content.Server/Atmos/Reactions; no hydrogen/deuterium/noble-gas set and no reaction-suppressing gas
- **What players get:** The station atmosphere gains eight additional gases beyond the base set, including a hydrogen fuel gas that burns in fires, a heavy hydrogen isotope, two exotic produced gases, an ozone-like gas, and a pair of noble-style gases. One of them, when present above a small threshold, suppresses most other gas reactions. Scrubbers, portable scrubbers, air alarms and the gas-leak event all know about the new gases, and each has canisters, tanks and miners.
- **Notes:** Gas enum grows from 9 to 17 entries, so it conflicts directly with GraveShift's own gas numbering. Reaction classes live in Content.Server/Imperial/Atmos/Reactions; a new pipe node group is also added for an Imperial generator.

### Supporter perks wired into core systems

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial - Goob patron tiers (Content.Goobstation.Common/Patrons), join queue (Content.Goobstation.Server/JoinQueue) and RMC14 LinkAccount; no extra character slots or job-roll priority found
- **What players get:** Players flagged as supporters by an external web service can join past the player cap and panic bunker, get extra character slots on top of the server limit, and get a custom colour for their out-of-character chat name. When round-start jobs are handed out, supporters who asked for a job are picked ahead of other applicants. Jobs can also be marked supporter-only.
- **Notes:** Depends on an external supporter API whose URL is a server setting; the service itself is not in the repo. Manager code is in Content.*/Imperial/Sponsors.

### Paperwork printer with ID auto-fill

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** A lathe variant prints pre-written forms. Printed forms are stamped automatically with the station's code and the in-universe date, and an optional checkbox in the lathe window fills in the name and job from the ID card of the person printing.
- **Notes:** The checkbox label is hardcoded in Russian in the UI file. Not checked: whether every form template is present.

### Construction blueprints hook

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none for players - only an admin 'load blueprints' window (Content.Client/Administration/UI/Tabs/AdminbusTab) and research blueprints, which are different things
- **What players get:** The construction menu has an extra button that opens a blueprint window. Blueprints are saved layouts of construction ghosts kept on the player's own computer that can be placed down in one go, skipping the usual line-of-sight check for each ghost.
- **Notes:** Only the hook in base files was read here; the main code is in the Imperial/Blueprints folder (another area).

### Zombie mode adjustments

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found for these specific rules
- **What players get:** Initial infected are unable to attack during their hidden incubation period and zombies suffer from extreme pressure. Zombies cannot use handcuffs, are freed from cuffs when they turn, get shocked when prying open electrified doors, and can pull off leg snares even without usable hands. Certain targets can be made immune to zombie attacks.
- **Notes:** Supporting pieces are in Content.Server/Imperial/_SystemsSupplementation/Zombies and Content.Shared/Imperial/Zombies.

### Consent-only revolution conversions

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** Revolution leaders can be put in a mode where flashing someone no longer converts them; instead the target has to agree to join. Leaders get a different briefing explaining this.
- **Notes:** The consent prompt itself is in Content.Server/Imperial/Revolution (another area).

### Salvage expedition difficulty and faction rules

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found for faction/difficulty restrictions (GraveShift uses Lavaland-style mining instead)
- **What players get:** The expedition console offers five missions at a time, each rolled from a wider list of named difficulty levels that is shown on the console. Harder difficulties can restrict which enemy factions appear, and some factions only appear on their own planet types.
- **Notes:** Prototypes in Resources/Prototypes/Imperial/ImprovedSalvage.

### Roleplay-violation records in the database

- **Size:** medium · **Complete in public repo:** unclear
- **GraveShift:** none found (admin notes exist but not this panel)
- **What players get:** Admins get a panel, opened from the admin menu, for logging rule-breaking roleplay incidents against players and recording how each was resolved. Records are stored permanently in the server database.
- **Notes:** New database tables are declared; whether matching migrations ship was not checked. Panel code is under Imperial/Medieval or Imperial/Nrp.

### Station goal fax at round start

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** At the start of each round a randomly chosen long-term project for the crew arrives by fax, stamped by central command, at command fax machines. Admins can also send a specific goal by command.
- **Notes:** Originates from the Corvax fork; nine goal prototypes are present in Resources/Prototypes/Objectives/goals.yml.

### Pop-out windows and UI restyle hooks

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** partial - pop-out exists only for admin logs and admin camera (Content.Client/Administration/UI)
- **What players get:** In-game windows gain a button that detaches them into a separate desktop window. The settings menu has an extra tab for the fork's own options, and the fork's custom style rules are merged into the main theme.
- **Notes:** Implementation is in Content.Client/Imperial/UI and Content.Client/Imperial/Options (another area).

### Character slot handling tweaks

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** Characters that sit above the current slot limit (for example after a supporter perk expires) stay editable instead of becoming locked; only creating new ones is blocked. Saving a character no longer switches your selected character to the one you just saved.

### Lathe output resale nerf and price rework

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (no per-item price modifier component)
- **What players get:** Anything printed in a lathe is tagged so it sells for only a fraction (about a third by default) of its normal value, which stops crews printing items purely to sell them. Material value now counts towards an item's price, while liquids inside it are valued separately and are not discounted. Stored currency inside shop-type devices also counts towards sale value.

### Search that ignores Russian yo/ye spelling

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (only relevant to a Russian-language server)
- **What players get:** Searching recipes in the lathe window and the construction menu treats the two interchangeable Russian letters as the same, so a search finds an item whichever spelling is used.

### Trade pallets that pay cash and accept forbidden goods

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** A selling console can be set to drop a physical stack of money on the spot instead of paying the station account, so it works away from any station. Individual sell pads can be set to accept items that normally cannot be sold. Used for the pirate faction's trading.
- **Notes:** Part of the 'Pirates: New Horizon' content; prototypes at Resources/Prototypes/Imperial/PiratesNewHorizon.

### Tracker-based item value

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** Some loot is worth one amount while a tracking device is still fitted and a different amount once it has been removed, giving pirates a reason to strip trackers before selling.
- **Notes:** Component lives in Content.Server/Imperial/PiratesNewHorizon/GPS.

### Non-exploding power sink variant

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** A power-draining device can be configured to not blow up when its battery fills, and to use its own warning announcement text. Lets pirates use a power sink as a steady drain rather than a bomb.

### Cargo weapons account

- **Size:** small · **Complete in public repo:** unclear
- **GraveShift:** none found
- **What players get:** Cargo ordering gains a separate weapons category/account so that arms orders are gated separately from general supplies.
- **Notes:** Only the code-side list entry was verified; the matching access and market setup in prototypes was not traced.

### Per-console alert level lock

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - alert-level selectability exists in Content.Shared/AlertLevel and the comms UI, but no per-console switch was found
- **What players get:** Individual communications consoles can be set so they cannot change the station alert level, while still being usable for announcements and shuttle calls.

### Admin alarm when the antimatter engine is overfuelled

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found (only the standard admin log entry)
- **What players get:** When someone pushes the antimatter engine's fuel injection above the safe limit, online admins get a chat alert and hear a warning sound, with a cooldown so it does not spam.

### Doubled APC capacity

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none (a one-number balance change)
- **What players get:** Room power controllers can carry twice the load before tripping, so heavily equipped rooms black out less often.

### Weapon upgrade that changes the projectile

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Shared/_Lavaland/Weapons/Ranged (projectile-changing gun upgrades)
- **What players get:** Upgrade modules for the mining energy weapon can swap what kind of shot it fires, not just its damage or fire rate.

### Fire-mode switch delay and sound

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - Goob has a plasma cutter (Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Basic/plasma_cutter.yml) but no switch delay/sound found
- **What players get:** Energy weapons with several firing modes now have a short cooldown between mode switches and play a click when switched. Added for a plasma cutter tool and its advanced version.

### Melee weapons without a wide swing

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - a heavy-attack toggle exists in Content.Shared/Weapons/Melee/MeleeWeaponComponent.cs
- **What players get:** Individual melee weapons can have their wide/heavy swing turned off so they only do normal single-target hits. Used by the reworked mining weapons.

### Crawling for characters with paralysed legs

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Common/Traits/LegsParalyzedComponent.cs and Content.Goobstation.Shared/Traits/Systems/LegsParalyzedSystem.cs
- **What players get:** Characters with the paralysed-legs condition stay on the ground and crawl rather than being able to stand up; becoming a zombie removes the condition.

### Rideable vehicle seat locking

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has its own vehicles; not checked for the same seat rule
- **What players get:** While seated on one of the fork's rideable vehicles, the usual ways of unbuckling or being moved off a seat are disabled, so the rider only leaves through the vehicle's own controls.
- **Notes:** Vehicle code is in Content.*/Imperial/ImperialVehicle (another area).

### Uplink/store hooks for the team battle mode

- **Size:** small · **Complete in public repo:** unclear
- **GraveShift:** none found
- **What players get:** The shop interface gets extra behaviour used by the fork's syndicate team-battle mode, and temporary spawn invulnerability is made safe to remove.
- **Notes:** Only the hook locations were identified, not read in detail; the mode itself is in Imperial/SyndieBattle (another area).

### Spell targeting hooks for the medieval mode

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found for these hooks
- **What players get:** Toggling a targeted ability tells the fork's magic system when aiming starts and stops, spoken spell words can be shown in a custom colour, and there are new bindable keys for locking onto and rotating a spell target and for arrow-key minigames.
- **Notes:** The magic and minigame systems are in the Imperial folders (another area).

### Automatic map and mode votes in the lobby

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - a hide-tally option exists in Content.Server/Voting/VoteOptions.cs; no automatic lobby votes found
- **What players get:** Each time the server returns to the lobby, a map vote and a game-mode vote start by themselves (switchable by server setting). Running tallies for these votes are hidden so players cannot pile onto the leader.

### Configurable end-of-round restart delay

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - game.round_restart_time in Content.Shared/CCVar/CCVars.Game.cs
- **What players get:** The pause between the round ending and the server restarting is controlled by a server setting (40 seconds by default).

### Round status posts to Discord

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Discord round messages built into Content.Server/GameTicking/GameTicker.RoundFlow.cs
- **What players get:** The server posts to a Discord channel when a new lobby opens, when a round starts (with round number and map) and when it ends, optionally pinging a role.
- **Notes:** Inherited from the Corvax fork rather than written by Imperial.

### In-character slang replacement

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - the standard chat sanitiser (emoticon to emote) exists; no slang word list found
- **What players get:** Russian gamer slang and out-of-character terms typed in in-character chat are automatically replaced with in-universe wording (for example job nicknames become full job titles, and admin-related words become religious-sounding ones). Imperial added many entries to the list inherited from Corvax.
- **Notes:** Russian-language only.

### Announcement and admin-help sounds

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial - GraveShift has its own announcement sounds
- **What players get:** Station and central-command announcements use different chimes, and the admin-help notification uses the server's own sound.

### Last-words tab on the round-end screen

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** yes - Content.Goobstation.Common/LastWords, Content.Goobstation.Server/LastWords and a hook in Content.Client/RoundEnd/RoundEndSummaryWindow.cs
- **What players get:** The end-of-round summary gets an extra tab listing what characters said just before they died.
- **Notes:** Tab code is in Content.Client/Imperial/LastWords.

### Admin tool conveniences

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found for the rules button
- **What players get:** For admins only: the ban window has a button that opens the server rules, the admin menu and admin-help windows open wider, and tooltips work in the popped-out log viewer.

### Translation and fallback-language fixes

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none needed (English-language server)
- **What players get:** Text that was hardcoded in English (air alarm labels and gas names, shuttle console labels, wire letter names) is now translatable, and any missing translation falls back to English instead of showing a raw key. Character names may contain Cyrillic letters.

### Vending machines throw items at their attacker

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found
- **What players get:** When a vending machine ejects an item by throwing it, it can aim the throw at a chosen spot instead of a random direction.
- **Notes:** Only the hook was read; exact trigger for the aimed throw is in the Imperial supplementation file and was not read.

### Assorted gameplay fixes and small rule changes

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none checked individually - these are small independent patches
- **What players get:** A collection of small changes: climbing over a chasm edge no longer drops you in; buckled people cannot be gift-wrapped; cyborgs cannot be executed with the execution action; firing a grappling hook unbuckles you; picking up clothing you are wearing takes it off first; recycling a body with no blood no longer breaks the recycler; the vent-clog event cannot spew teleportation chemicals. Also a fixed job dropdown on the ID console, a ghost light fix, and arrivals no longer defaults to a planet.

Not fully read: Content.Server/Imperial, Content.Shared/Imperial, Content.Client/Imperial internals - only skimmed where a base-game hook pointed into them (Sponsors, PrinterDoc, Atmos, _SystemsSupplementation, ICCVars); the features themselves belong to other areas; Content.Server/Imperial/_UpstreamFixes (two map/grid save admin commands) - listed but not read; Content.Server.Database migrations - not checked for the roleplay-violation tables; Resources/Prototypes, Resources/Locale and Resources/Maps edits outside the Imperial folders - not scanned for Imperial markers (task scope was the three Content.* code trees); Store / SyndieBattle hook code in Content.*/Store - located but not read in detail; Content.Server/Changeling, Bible, Forensics, Lube, Wagging, Content.*/ItemRecall, EntityList, Content.Shared/FixedPoint, Metabolism - absent from GraveShift's top level but judged to be official-game folders that Goob relocated, so not inventoried; Content.Shared/Exchanger - contains a single unused leftover event, nothing player-facing; ExCable, CPUJob, FeedbackSystem, HotPotato, IP, GhostKick - these also exist in GraveShift at the same paths, so they are official code, not Imperial additions

## Found by the coverage check

### Saved construction blueprints

- **Size:** medium · **Complete in public repo:** yes
- **GraveShift:** none. Content.Shared/Research/Systems/BlueprintSystem.cs is lathe recipe blueprints and Content.Client/Administration/UI/Tabs/AdminbusTab/LoadBlueprintsWindow.xaml.cs is an admin tool, neither is a player-saved construction layout.
- **What players get:** A player can lay out construction ghosts from the build menu and save the whole arrangement under a name. The layout is stored as a file on the player's own computer, so it survives between rounds. Later they pick it from a list, see a preview on the cursor, rotate it, and place the whole set of ghosts in one click. The window also lets them delete blueprints and open the storage folder.
- **Notes:** The covered list only had the core-file hook for this, not the feature itself. Entirely client-side, about 750 lines, with limits on name length and entry count read from settings.

### Imperial UI widget kit and supporter-pass UI remnants

- **Size:** medium · **Complete in public repo:** partly
- **GraveShift:** partial. Content.Goobstation.UIKit is Goob's own UI kit, but there is no link-redirect window or pass lock label.
- **What players get:** A set of restyled interface building blocks: custom windows, buttons, checkboxes, progress bars, labels with images, clickable link text and rounded panels. It includes a confirmation window that shows an external link before opening it, a simple info window and a multiple-choice window. Players see these as the fork's own look on its custom screens, and they include a label for jobs locked behind the server's pass.
- **Notes:** The pass and roadmap screens themselves are not in the public repo. Only one leftover control from each survives (a job lock label and a rounded panel), and the kit's style names refer to the pass. The pop-out window part was already covered under the core UI restyle hooks.

### Phantomor: back-teleporting asteroid predator

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial. Content.Shared/_Lavaland/Megafauna/Systems/MegafaunaBlinkSystem.cs gives megafauna a blink move, but there is no ordinary mob that teleports behind its target.
- **What players get:** A hostile mining creature that jumps directly behind the nearest living target within about ten tiles. After the jump it shakes and cannot move or attack for a few seconds, which gives the victim a moment to react. Killing and butchering it yields a valuable bone that sells for a high price, and it carries a gene sample for the xenogenetics system.
- **Notes:** The mob prototype sits in an upstream file rather than under Prototypes/Imperial, which is why a folder-based pass missed it. It is also in the salvage faction lists (Imperial/ImprovedSalvage/factions.yml) and salvage spawners.

### Imperial options tab (lock-on and minigame keys, reticle colours)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none. It only matters alongside the target overlay and minigame systems, which GraveShift does not have.
- **What players get:** An extra tab in the settings menu for the fork's own controls. Players rebind the keys for capturing and rotating a lock-on target and the four direction keys used in minigames. They can also choose the colours of the aiming reticle and the locked-target reticle.
- **Notes:** Supporting UI for the already-covered TargetOverlay and Minigames features, about 600 lines, mostly a copy of the standard keybind tab.

### Animated eight-button radial menu

- **Size:** small · **Complete in public repo:** partly
- **GraveShift:** yes. Content.Client/UserInterface/Controls/RadialMenu.cs and SimpleRadialMenu.xaml.cs, used by emotes and heretic menus.
- **What players get:** A circular pop-up menu of up to eight icon buttons that animate outward and grow when hovered, with tooltips and a centre close button. It can open at a screen position or attached to a character in the world. In the public repo it is only reachable through a test console command.
- **Notes:** A port of an older radial menu from another fork. Nothing in the public repo opens it apart from the test command, so it looks unused or used only by private code.

### Unique random plushie fill for crates

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial. Standard storage fill and entity tables can spawn random contents, but nothing guarantees no repeated character with a rare-variant roll.
- **What players get:** A crate that fills itself with a random selection of character plushies when it spawns, never giving two of the same character. Each pick has a small chance to be a rare gift version instead of the normal one. The number of toys is limited by the crate's capacity.
- **Notes:** This is the code behind the already-covered plushie crate under Other/TFG.

### Booby-trapped storage that hurts on item removal

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** none found.
- **What players get:** A container can be set so that touching certain items inside it damages the player, with a sound and a pop-up message. A short cooldown stops it from firing repeatedly. In the public repo it is used on one character plushie.
- **Notes:** Used by Resources/Prototypes/Imperial/DeimonFly/Item/Plushie/PlushieRachelNorthwell.yml. The damage ignores resistances.

### Small XxRaay helper behaviours (speech through cameras, welcome message, energy meter, drop-on-despawn)

- **Size:** small · **Complete in public repo:** yes
- **GraveShift:** partial. Station AI in Content.Server/Silicons/StationAi speaks through its own core and holograms, and spawn-on-despawn exists for single entities; there is no camera speech relay or generic energy meter.
- **What players get:** Four small pieces that support the larger XxRaay features. An entity's speech can come out of the nearest AI camera under that camera's name instead of from its own body. A creature can show a one-time chat message to whoever takes control of it. An entity can have a regenerating energy value shown as an on-screen meter, and an entity can leave a set of items behind when it disappears.
- **Notes:** The camera relay and energy meter are used by the old AI computer (XxRaay/079 prototypes and XxRaay/alerts.yml), which was already covered; these were not listed separately.
