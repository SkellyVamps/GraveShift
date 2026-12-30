BEHAVIOUR REPORT: crew skills as described on the public Imperial Space wiki

RESULT: the guide page exists and was read in full, in Russian (last edited 18.09.2026) and in the wiki's own English version (12/09/2026). The two agree. Their GitHub was not opened. No repo files were changed.

PAGES USED
Main:
- https://wiki.imperialspace.net/ru/guides/skills
- https://wiki.imperialspace.net/en/guides/skills
Supporting:
- https://wiki.imperialspace.net/ru/roles/service/librarian (its own banner says its skill-teaching details are out of date and the skills guide wins)
- https://wiki.imperialspace.net/ru/roles/service/passenger
- https://wiki.imperialspace.net/ru/roles/service/service-worker
- https://wiki.imperialspace.net/ru/roles/antagonists/revolutionary
- https://wiki.imperialspace.net/ru/guides/shuttlepilotingconsole (only confirms that flying needs the skill)
- https://wiki.imperialspace.net/ru/guides/documentation
Read, nothing useful about skills: roles/synthetics/cyborgs, roles/ghost-roles/visitors, and guides/implants, robotics, hacking-guide, medicine, upgrade, plus /sop.
Repo source: Docs/imperial-feature-inventory.md:472-477 and 1315-1320.

The labels below are plain descriptions of activities, NOT proposed names. Tiers are called T0-T3 here. GraveShift needs its own names and wording.

1. OVERVIEW
- A character either has a skill or does not; there are no levels inside a skill.
- There are 21 skills in four difficulty tiers: 3 in T0, 3 in T1, 7 in T2, 8 in T3.
- Starting skills come from the job. More can be gained during the round.
- The guide's intro says unskilled people can still partly do things, badly and by luck. Its own table contradicts this in places: many entries are flat blocks.

2. SKILLS AND WHAT LACKING ONE DOES
T0 (every crew member starts with all three)
- First aid: applying topical healing items takes 2x as long. [slowdown]
- Simple gardening (plant, water, weed, harvest): 65% chance the plant dies while being tended. [failure chance]
- Simple building (furniture, plain walls, windows): cannot build them. [block]
T1
- Cooking: only the most trivial food can be made; grill modes and proper microwave use need the skill. [mostly block]
- Bar work: the drink dispenser opens, but substance names and amounts are hidden. [scrambled interface]
- Door/wire hacking: the wire panel opens. Cutting a wire has a 60% chance to bolt the door, 10% to explode and 1% to act like an emag. Using a multitool always bolts it. Wire colours and labels are always randomised. [failure chance + scrambled interface]
T2
- Machine and console assembly: still possible, but the result may short out and must be rebuilt. No chance given. [failure chance]
- Power work (cabling, APCs, TEG, antimatter, singularity, solars): cannot lay cable or service these. [block]
- Heavy building (reinforced walls, strong-glass tables): cannot build. [block]
- Operating atmos devices (mixers, filters, air alarms): cannot use. [block]
- Operating medical machines (cloner, hypospray, ChemMaster, reagent dispenser): cannot use. [block]
- Recognising medicines: every pill shows only a generic name. [hidden information]
- Exotic and medicinal plants: cannot grow them. [block]
T3
- Shuttle piloting, including docking: the console is partly garbled and the shuttle handles very sluggishly. No figure given. [penalty]
- Building atmos (pipes, filters, mixers): cannot build. [block]
- Robotics: the fabricator opens, but bots, borgs and mechs you assemble have some chance to spark and lose their charge at once. No chance given. [failure chance]
- Research, artifacts, anomalies: can view the research list, but trying to unlock something makes the console spark and shove you away. Other science equipment is unusable. [block]
- Making drugs: the reagent dispenser opens, but names are hidden and amounts cannot be set precisely. Separate from the T2 "medical machines" skill; the guide implies you need both to work properly. [scrambled interface]
- Firearms, including pistols and stun guns: poor accuracy. Holding the gun in both hands, or using a two-handed gun, restores accuracy, but the shooter then drops the weapon and falls over after each shot. With the skill, spread is normal. No spread figures. The text is unclear on whether the drop-and-fall applies to one-handed fire too. [penalty]
- Surgery (not brain): success chance is 0 and the attempt causes the patient severe pain. [block]
- Brain surgery: impossible without it. [block]

3. STARTING SKILLS BY JOB (all also have T0)
Security
- HoS, Warden, senior officer: piloting, firearms
- Officer, Detective, Cadet: firearms
- Brig medic: firearms, medicine recognition, medical machines
Medical
- CMO: drug making, surgery, brain surgery, medicine recognition, medical machines
- Doctor (also surgeon, senior doctor, coroner): surgery, brain surgery, medicine recognition, medical machines
- Chemist: drug making, medicine recognition, medical machines
- Paramedic, Intern: medicine recognition, medical machines
- Psychologist: medicine recognition
Science
- RD, senior researcher, roboticist, Scientist: robotics, research, drug making, surgery, brain surgery, machine assembly, medicine recognition, heavy building, medical machines, atmos operation, hacking
- Research Assistant: research, drug making, machine assembly, medicine recognition, medical machines, heavy building, hacking
Engineering
- The guide's two senior engineer roles, Atmos Tech: piloting, atmos building, atmos operation, machine assembly, power, heavy building, hacking. (By its place in the list one of these looks like the Chief Engineer; that is my reading.)
- Engineer: the same minus atmos building
- Technical Assistant: power, heavy building, machine assembly, hacking
Cargo
- QM, Cargo Tech: piloting
- Salvage: piloting, firearms, heavy building, machine assembly, hacking
Service / command / other
- Botanist: exotic plants. Chef: cooking. Bartender: firearms, bar work
- HoP: cooking, bar work (no firearms or piloting listed)
- Captain: firearms, piloting, research, atmos operation, medical machines, power, heavy building, medicine recognition, hacking
- Blueshield: firearms, piloting, medicine recognition, medical machines
- CentCom representative: firearms, piloting
- Passenger, service worker: nothing beyond T0 (from their role pages)
- Not in the table: Librarian (can teach anything, see 4), Janitor, Clown, Mime, Chaplain, Lawyer, Musician, Reporter. Presumably T0 only, but the guide does not say so.

4. LEARNING FROM MANUALS
- One manual per skill. Some are on library shelves; the rest come from the librarian. The librarian page (partly outdated) adds a vending machine stocking manuals for every skill, fewer copies for harder ones, usable mainly by the librarian and command, with replacements ordered through cargo.
- Self-study: hold the manual, right-click yourself, choose the teach option, wait out the progress. Normally T0 and T1 only.
- With a teacher: the teacher holds the manual and uses the same option on the pupil. T2 and T3 normally require this, and the teacher must have the skill.
- Exception: Captain and Librarian can teach any skill from a manual without having it.
- Speed: a teacher is 3x faster than self-study. No absolute times are given.
- Low population: with 30 or fewer characters that have the skill system, T2 and T3 can be self-taught, but only inside the library.
- Some T2/T3 skills need an easier skill first. The guide does not say which.
- A learned skill's manual shows a tick when examined.

5. LIMIT: LEARNING BUDGET
- 12 points per character at round start. Cost: T0 = 0, T1 = 1, T2 = 2, T3 = 3. So at most four T3 skills, or six T2.
- The guide reads as if everyone has the full 12 whatever their job, i.e. starting skills appear not to be charged. It does not say so outright.
- No way to forget a manual-taught skill or regain points is mentioned.

6. SECOND ROUTE: SKILL IMPLANTS
- Single-skill implants. Each department head has a box for their department in their locker.
- Skill is granted at once, but is lost after 20 minutes unless you do work that uses it; doing so makes it permanent.
- Several at once split the timer: 2 = 10 minutes each, 4 = 5 minutes each.
- They appear to bypass the 12-point budget (offered as the way round it), but a closing note says neither route has a limit, which conflicts with section 5. Treat as unclear.

7. RESTRICTED SKILLS (a roleplay rule, not described as enforced by code)
- The librarian needs a written request before teaching: power, atmos operation, atmos building, firearms, robotics, research, drug making.
- Librarian page: the request carries the stamps of the relevant department head and the HoP; at red alert or above, a head's verbal approval is enough. Ignoring the rule can be charged as negligence.
- A training certificate form exists, and job-transfer forms may ask for it. Transfers are not described as granting skills automatically; the guide expects the person to be trained.

8. SPECIAL CASES
- Seeing skills: examine a character, then open the skills entry.
- Antagonists: most have every skill, but examining them does not reveal the full list.
- Revolutions: head revolutionaries have all skills; converts keep only what they had.
- All skills: syndicate agents, nuclear operatives, pirates, ERT, CBURN, RCU, death squad, special operations officer.
- Borgs: skills depend on their starting configuration and can be expanded. The linked borg page no longer has that section, so there is no detail. The inventory doc mentions an upgrade chip (line 476).
- Visitors: their page says nothing about skills. Unknown.

9. ONLY IN THE INVENTORY DOC, NOT ON THE WIKI (line 476)
Cargo literature crates by name, cards loaded through a brain implant, the borg upgrade chip, a library access level, admin commands. The brain-implant cards may be an older or different form of the implants in section 6; I could not confirm.

10. NUMBERS PUBLISHED
2x healing time; 65% plant death; hacking 60% / 10% / 1%, multitool bolts 100%; surgery 0%; teacher 3x faster; low-population threshold 30; budget 12 with costs 0/1/2/3; implant 20 minutes divided by the number injected.
NOT PUBLISHED (we must choose, and balance numbers go to the owner): study and teaching durations, gun spread, shuttle handling penalty, short-out chance for machines and robots, the prerequisite list, manual stock counts, borg and visitor skills.

11. NOTES FOR THE DESIGN
- CLAUDE.md allows wiki summaries in our own words and use of the wiki's published numbers. Docs/claude-handoff.md:83 still says to design "from Docs/imperial-feature-inventory.md only". CLAUDE.md looks like the later, broader rule, but the handoff line should be reconciled.
- Order: Docs/claude-handoff.md:80-81 and Docs/Designs/voice-and-exam-notes.md:17 record the owner's later answer that voice comes before skills. The current request, "Start job skills", appears to change that; the coordinator may want to record it.
- The wiki does not describe any link between skills and their points/exam system.
- I did not check any of this against GraveShift code; this part covers behaviour only.
