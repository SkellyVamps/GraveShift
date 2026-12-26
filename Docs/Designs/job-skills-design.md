# Crew skills: final design

**Status:** agreed design, ready to build. The owner's answers below are binding; the rest of this file follows them.
Points where a choice still had to be made are listed in section 14, "Judgement calls".

**How this was made:** from GraveShift's own code, `Docs/imperial-feature-inventory.md` and
`Docs/Designs/job-skills-behaviour.md`, a summary of the public wiki in our own words. No Imperial code, text, names or
art was opened. The only wiki numbers used are the three hacking chances in answer 8, which the owner allowed. The skill
names, level names, book titles, wording and job table were written independently.

**Code references** were read at commit `f59bb290eb8`; nothing was run for this document. A dagger (†) marks a reference
taken from the code survey and not read again.

---

## Owner's answers (2026-12-24, binding; they win over anything below that differs)

1. **No skill:** slower and clumsier, about 25 % longer for timed work. No blocks.
2. **Guns:** penalty only. Unfamiliar shooters spread 30 % wider; everyone else shoots as today. No gun bonus at any level.
3. **Antagonists:** those chosen as antagonists are trained (Skilled) in everything. **Converts** (revolutionaries,
   cultists and the like) keep only the skills they had.
4. **Quiet rounds:** no penalties at 15 or fewer living crew; above that, a skill has no penalty while nobody alive on
   the crew is trained in it. An antagonist's hidden training does not count for this.
5. **Learning:** a handbook takes 2 minutes and reaches Familiar; a trained person teaches up to Skilled; Expert comes only
   from the starting job.
6. **Lessons:** 3 per character per round; Passenger and Service Worker 4.
7. **Seen by:** only the player and admins.
8. **Hacking mishaps when Unfamiliar**, with the numbers published on the Imperial wiki: cutting a wire has a 60 % chance
   to bolt the door, 10 % to explode and 1 % to act as if emagged; pulsing with a multitool always bolts it. Things
   without bolts give a shock instead. No delay per wire.
9. **Crew Ledger moves:** the person keeps their own skills and is Familiar in the new job's skills while they hold it;
   moving on takes the borrowed level away.
10. **Cyborgs and the station AI:** unaffected.
11. **Starting skills:** use the list below; keep it in one file that is easy to edit, with a short guide.
12. **Bonuses outside guns:** moderate, as in the table below (Skilled about 15 %, Expert 25 to 30 %, shuttles up to
    20 %). Never faster injecting into someone who is standing.
13. **Apprentices:** yes, as the last step, and only right next to the trained person (an adjacent tile). Not for guns,
    flying or hacking.
14. **Switching on:** on from the first step.

---

## 1. The idea in short

- Each character has a level in 11 skills. The job decides the starting levels.
- **Familiar means the game works as it does today.** Below that you are slower and clumsier; above it, a little better.
  Surgery and guns differ slightly, see section 5.
- **Nothing is blocked.** An untrained person can still shoot, fly, hack, mix and operate.
- Four everyday skills (building, first aid, cooking, gardening) never start below Familiar.
- You improve during the round by reading a handbook or by being taught by someone who knows the work.
- On quiet rounds, and wherever the crew has no living specialist, penalties switch off. Bonuses stay.
- Skills last for the round and are never saved to the player's account.
- **A character with no skill record plays exactly as today.** Anything missed therefore fails harmlessly.

Skills are separate from standing points and exams. Points and exams decide **which jobs you may take**. Skills decide
**how well you do the work this round**.

---

## 2. What players see

- **On getting a job:** one chat line, such as "You are an expert in Scalpel Work. Open your character window to see your
  skills." It is also sent to ghost roles that have a job.
- **Character window:** a "Skills" section. It first shows only the skills that differ from Familiar; "Show all" opens the
  rest. Each line gives the level, what it does, and whether its penalty is switched off now and why. It also shows the
  lessons left.
- **When a penalty matters:** a short message to that player only, at most once every 30 seconds per skill. It always
  names the remedy, for example "You are not used to this weapon. A handbook or a trained colleague can teach you."
- **Handbooks:** a right-click "Study" choice. Using the book normally still opens its pages.
- **Teaching:** right-click a person and choose "Teach...". They must accept.
- **Round end:** a line naming who taught the most lessons. It gives the name and the number, never the subject.
- **Guidebook:** one page explaining the system.
- **Nobody else sees your skills**, except admins. There is no examine text.

New accounts meet the penalties most, because the jobs open to them hold few specialist skills. The mild numbers, the
quiet-round rules, the extra lesson for Passengers and Service Workers and the wording above are the answer to that.

---

## 3. Levels and skills

| Level | Meaning | How you get it |
|---|---|---|
| **Unfamiliar** | Slower and clumsier than today | Starting level for specialist skills outside your job |
| **Familiar** | Same as today | Job, handbook, teacher, or while holding a job you were moved to |
| **Skilled** | Small bonus; may teach | Job or teacher |
| **Expert** | Larger bonus; may teach | Starting job only |

"Trained" in this document means Skilled or Expert.

**Everyday skills (nobody starts below Familiar, so they never carry a penalty)**

| Skill | Covers |
|---|---|
| **Workmanship** | Construction steps, repairs, anchoring |
| **Patient Care** | Bandaging, tourniquets and scanning other people; injecting them under conditions |
| **Galley Craft** | Microwave cooking, food slicing, butchering |
| **Green Thumb** | Harvesting, plant swabs, plant scanning |

**Specialist skills (can be Unfamiliar)**

| Skill | Covers |
|---|---|
| **Marksmanship** | Spread of real guns, including mech guns |
| **Helm** | Shuttle handling and mech speed |
| **Wirecraft** | Opening wire panels; mishaps when cutting and pulsing |
| **Station Systems** | Engine controls and timed work on engine and atmospherics machines |
| **Compounding** | Pills, bottles, hand mixing, grinding |
| **Scalpel Work** | Surgery speed |
| **Lab Work** | Artifact and anomaly work |

---

## 4. Every job and its starting skills

Everyday skills are Familiar and specialist skills are Unfamiliar unless listed.

### Station crew

| Job | Expert | Skilled | Familiar (specialist skills) |
|---|---|---|---|
| **Captain** | none | Marksmanship | Helm, Wirecraft, Station Systems |
| **Head of Personnel** | none | none | Marksmanship, Helm |
| **Head of Security** | Marksmanship | none | Helm, Wirecraft |
| **Warden** | Marksmanship | none | Wirecraft |
| **Security Officer** | none | Marksmanship | Helm |
| **Detective** | none | Marksmanship | Lab Work, Wirecraft |
| **Security Cadet** | none | none | Marksmanship |
| **Brigmedic** | none | Patient Care, Scalpel Work | Marksmanship, Compounding |
| **Security Clown** (event) | none | none | Marksmanship |
| **Chief Engineer** | Workmanship, Station Systems | Wirecraft | Helm |
| **Station Engineer** | Workmanship | Station Systems, Wirecraft | none |
| **Atmospheric Technician** | Station Systems | Workmanship | Wirecraft |
| **Technical Assistant** | none | Workmanship | Station Systems, Wirecraft |
| **Chief Medical Officer** | Scalpel Work, Patient Care | Compounding | none |
| **Medical Doctor** | none | Scalpel Work, Patient Care | Compounding |
| **Virologist** | none | Scalpel Work, Compounding, Patient Care | Lab Work |
| **Chemist** | Compounding | none | Scalpel Work |
| **Paramedic** | Patient Care | none | Scalpel Work, Helm |
| **Medical Intern** | none | none | Scalpel Work, Compounding |
| **Psychologist** | none | Patient Care | none |
| **Research Director** | Lab Work | Workmanship | Wirecraft, Station Systems, Compounding |
| **Scientist** | none | Lab Work | Compounding, Wirecraft |
| **Roboticist** | Workmanship | Helm, Wirecraft | Lab Work, Scalpel Work |
| **Research Assistant** | none | none | Lab Work |
| **Quartermaster** | none | Helm | Marksmanship |
| **Cargo Technician** | none | none | Helm |
| **Salvage Specialist** | Helm | Marksmanship | Wirecraft |
| **Shaft Miner** | none | Marksmanship | Helm |
| **Bartender** | none | Galley Craft | Marksmanship, Compounding |
| **Chef** | Galley Craft | none | none |
| **Botanist** | Green Thumb | none | Compounding |
| **Service Worker** | none | none | none; gets one extra lesson |
| **Janitor** | none | Workmanship | none |
| **Chaplain** | none | Patient Care | none |
| **Librarian** | none | none | Lab Work; special teaching role, see section 7 |
| **Lawyer, Musician, Mime, Clown** | none | none | none |
| **Reporter, Radio Host** | none | none | Wirecraft |
| **Tram Driver** | none | Helm | none |
| **Party Maker** (event) | none | Galley Craft | none |
| **Command Maid** (event) | none | Galley Craft | none |
| **Passenger** | none | none | none; gets one extra lesson |

### Visitors, Central Command and special roles

| Job | Starting skills |
|---|---|
| **Visitor** | Familiar in everything, whatever their costume |
| **Blueshield** | Skilled: Marksmanship, Patient Care. Familiar: Helm |
| **Nanotrasen Representative** | Familiar: Marksmanship, Helm |
| **Nanotrasen Career Trainer** | Skilled in everything, as a natural teacher |
| **Central Command Official, Diplomat, Government Man, Inspector** | Familiar in everything |
| **Navy Officer, Navy Captain, Undercover Navy Officer, Special Operations Officer, Outer Commander** | Expert: Marksmanship. Skilled: Helm. Familiar in the rest |
| **ERT Leader, ERT Security, Death Squad, HECU Operative** | Expert: Marksmanship. Skilled: Helm. Familiar in the rest |
| **ERT Engineer** | Expert: Workmanship, Station Systems. Skilled: Wirecraft, Marksmanship. Familiar in the rest |
| **ERT Medical** | Expert: Scalpel Work, Patient Care. Skilled: Marksmanship, Compounding. Familiar in the rest |
| **ERT Chaplain, ERT Janitor, CBURN** | Skilled: Marksmanship. Familiar in the rest |
| **Syndicate High Commander, Mercenary Captain** | Expert: Marksmanship. Familiar in the rest |
| **Conquest, Overall** | Normal play; they get a set only so none is missing |
| **Cyborg, Station AI** | Not affected |

Why some entries look unusual: the Bartender keeps a gun behind the bar and mixes by hand; the Head of Personnel runs
people, not machines; the Librarian's strength is teaching; the Warden looks after the brig's doors, the officers do not.

### The data file and its rules

All of this lives in **one file**, `Resources/Prototypes/_GraveShift/Skills/job_skills.yml`, with a short guide in
comments at the top (what a line means, how to change a level, how to add a job, how to test). One entry per job id:

- `job`: the job id. Ids that differ from the names above: Atmospheric Technician `AtmosphericTechnician`, Blueshield
  `BlueshieldOfficer`, HECU Operative `HecuOperative`, Undercover Navy Officer `NavyOfficerUndercover`, Cyborg `Borg`,
  Station AI `StationAi`. The other ids are the English name without spaces.
- `expert`, `skilled`, `familiar`: lists of skills. `base: Familiar` stands for "Familiar in the rest".
- `crew`: whether the job counts as station crew for the quiet-round rules. True for every job in the first table, and for
  Blueshield and Nanotrasen Representative, who fill station job slots. False for all others.
- `extraLessons`: 1 for Passenger and Service Worker.
- `teachesFromBooks`: true for the Librarian.
- `unaffected`: true for `Borg`, `StationAi`, `Conquest` and `Overall` (the last is only a playtime placeholder). These
  jobs give no skill record.

There are 73 job prototypes and all are listed. A test reads the jobs **from the prototype manager**, not from files, and
fails if one has no entry, if an entry names an unknown job, or if a cyborg or AI job (one with a job entity) is not
marked `unaffected`.

---

## 5. What each level changes

"Time" means how long the action takes; "longer" and "shorter" are compared with today.

| Activity | Unfamiliar | Familiar | Skilled | Expert |
|---|---|---|---|---|
| **Marksmanship:** gun spread, pellets included | 30% wider | today | today | today |
| **Helm:** shuttle thrust, turning, braking | 25% weaker | today | 10% stronger | 20% stronger |
| **Helm:** mech walking speed | 15% slower | today | 5% faster | 10% faster |
| **Wirecraft:** cutting a wire | mishaps, see below | today | today | today |
| **Wirecraft:** pulsing with a multitool | always a mishap | today | today | today |
| **Wirecraft:** opening or closing the panel | 25% longer | today | 20% shorter | 35% shorter |
| **Station Systems:** opening engine controls | warning; press again | today | today | today |
| **Station Systems:** timed work on engine and atmos machines | 25% longer | today | 15% shorter | 25% shorter |
| **Compounding:** pills and bottles at the ChemMaster | 10% extra reagent wasted | today | today | today |
| **Compounding:** hand mixing and hand grinding | 25% longer | today | 15% shorter | 30% shorter |
| **Compounding:** electric grinders | today | today | 15% shorter | 30% shorter |
| **Scalpel Work:** surgery speed | 1.0x (today) | 1.25x | 1.5x | 2.0x |
| **Lab Work:** anomaly scans and timed artifact work | 25% longer | today | 15% shorter | 30% shorter |
| **Lab Work:** research points from artifacts | today | today | 5% more | 10% more |
| **Workmanship:** construction steps, repairs, anchoring | not used | today | 15% shorter | 25% shorter |
| **Patient Care:** treating someone else | not used | today | 15% shorter | 30% shorter |
| **Galley Craft:** cooking, slicing, butchering | not used | today | 15% shorter | 30% shorter |
| **Green Thumb:** harvesting | not used | today | 20% chance of one extra item | 40% chance of one extra item |
| **Green Thumb:** swabs and scans | not used | today | 15% shorter | 30% shorter |

These numbers sit in one data file, `Resources/Prototypes/_GraveShift/Skills/skill_effects.yml`.

### Guns

- **Only a penalty.** Skilled and Expert change nothing about shooting. They matter for teaching and for the specialist
  rule in section 6.
- The 30% is applied **once per shot**. A single bullet or beam gets it through the aim angle. A shotgun's pellets are
  spread around the direction before recoil (`SharedGunSystem.Trauma.cs:87` and `:243-244`), so the aim angle does not
  reach them and the pellet fan is widened by 30% instead.
- The effect grows with sustained fire and is close to nothing on accurate guns. Worked out from the prototypes, as the
  furthest a shot can stray to either side:

| Weapon | Today, first shot to sustained fire | Unfamiliar |
|---|---|---|
| Mk58 pistol | 1.0 to 8.5 degrees | 1.3 to 11.1 degrees |
| AK rifle, wielded | 0.5 to 8.0 | 0.7 to 10.4 |
| Drozd, wielded | 1.0 to 9.0 | 1.3 to 11.7 |
| Drozd, not wielded | 10.5 to 16.0 | 13.7 to 20.8 |
| Disabler and Mosin (wielded) | 0.5 to 1.0 | 0.7 to 1.3 |
| Standard buckshot, whole pellet fan, before the gun's own modifier | 15 | 19.5 |

  Disablers therefore need no exemption: an untrained person can still defend themselves with one.
- **Tool-like guns have no penalty:** mining tools (kinetic accelerators, plasma cutters), anomaly particle guns,
  grappling guns, syringe guns, water guns and toys. They carry a marker component on their base prototype.
- **Mech guns** use the pilot's level.

### Hacking mishaps

These apply only to an Unfamiliar person whose penalty is active. There is no delay per wire.

- **Cutting a wire:** one roll after a successful cut. 60%: the door bolts. 10%: a small explosion. 1%: the thing acts as if
  emagged. 29%: nothing more.
- **Pulsing with a multitool:** the door always bolts.
- **Mending** never causes a mishap.
- **Things without bolts** give the person a shock wherever a door would bolt. The explosion and emag chances stay the
  same.
- The wire's normal effect happens first, then the mishap. If the wire itself shocks the person and the cut fails, there
  is no mishap roll.
- **Bolting** uses `TrySetBoltDown` with `requirePower: false`, so "always" also holds for a door without power. An
  already bolted door stays bolted.
- **The shock** is that of an electrified door (7.5 damage, 5 seconds, from the defaults of `ElectrifiedComponent`; the
  call takes whole numbers, so 8). Insulated gloves protect, as today.
- **The explosion** must not break the floor or open the room to space: `QueueExplosion` with `maxTileBreak: 0` and
  `canCreateVacuum: false`. **Its strength was not in the answers.** The provisional value is total 4, slope 1, at most
  2 per tile, set by the settings in section 9. That is 30 damage on the exact tile, about 45 for a body with parts
  because of Goob's `explosion.vital_multiplier`, and clearly less beside it.
- **The emag** raises the normal emag event with no emag item: the interaction type first, then the access type if nothing
  handled it. It respects the emag-immune tag and marks the thing emagged in the same cases as a real emag. A powered,
  closed airlock opens as it does with a real one.
- **Many cuts at once** (a modified client; hacking has no delay): an explosion or emag result can come from only one cut
  per person in a quarter of a second. The other cuts keep their 60%.
- Every mishap is written to the admin log with its result.

### Surgery

The game uses **whichever is better, the existing component or the skill**, and never changes the component
(`SharedSurgerySystem.Steps.cs:926-944`). Everyone with a job bonus keeps today's speed: Medical Intern, Paramedic and
Chemist 1.25x, Medical Doctor and Brigmedic 1.5x, Virologist 1.75x (better than Skilled), Chief Medical Officer 2.0x.
The same holds for the antagonist, abductor and medical cyborg components (1.5x or 2.0x) and the autodoc.

Unfamiliar is today's 1.0x, so surgery has no extra penalty: it already takes 25% longer than at Familiar.

**Who operates faster than today:**

| Who | Today | New |
|---|---|---|
| ERT Medical | 1.0x | 2.0x |
| Nanotrasen Career Trainer | 1.0x | 1.5x |
| Roboticist | 1.0x | 1.25x |
| Visitor, Central Command Official, Diplomat, Government Man, Inspector | 1.0x | 1.25x |
| Navy Officer, Navy Captain, Undercover Navy Officer, Special Operations Officer, Outer Commander | 1.0x | 1.25x |
| The other ERT roles, Death Squad, HECU Operative, CBURN | 1.0x | 1.25x |
| Syndicate High Commander, Mercenary Captain | 1.0x | 1.25x |
| Chosen antagonists without a better component | their job's speed | at least 1.5x |
| Anyone who studies the handbook, or is moved to a job with Scalpel Work | 1.0x | 1.25x |
| Anyone taught to Skilled | 1.0x or 1.25x | 1.5x |
| A cloned medic (today the job bonus is lost in cloning) | 1.0x | their skill level's speed |

### Patient Care

- Covers bandages and ointments, putting on and taking off tourniquets, and the health scanner, **on someone else**.
- **Injecting and drawing blood** get the bonus only if the target, when the action starts, is lying down, in critical
  condition, or buckled to a medical bed, stasis bed or operating table. Someone standing is never injected faster.
  Moving liquid between containers uses the same event and is excluded.
- **Not covered:** CPR (a shorter cycle would also heal, revive and slow rot more per minute), defibrillators, treating
  yourself, and loading people into a cryo pod.

### Workmanship and Station Systems

- **Workmanship gives its bonus to** construction steps, repairs with a tool, and anchoring.
- **Never to:** prying, cuffing, stripping, breaking locks, taking things apart, unanchoring, cutting cables, lifting
  floor tiles, sealing doors and lockers with a welder, manual bolting, or removing encryption keys. Those can be
  break-ins or sabotage. Welding counts only as a construction step or a repair.
- A construction step counts as building when its edge leads **further from the graph's start node**; a step that leads
  back, or whose direction is unclear, gets no bonus. See step 2.
- **Station Systems replaces Workmanship** when the target carries the marker component for engine and atmospherics
  machines. It adds pipe layer changes and vent screws. The same split holds: the bonus goes only to building, repairing,
  anchoring and those two adjustments; the 25% penalty applies to all listed work on these machines. The supermatter
  sliver is not covered.
- **Engine controls** are the antimatter engine and the particle accelerator. The first press gives a warning; a second
  press opens the window.

### Other details

- **Correct dose, more waste.** An unfamiliar chemist's pills and bottles hold the right amount. The machine then takes up
  to 10% extra from the same source and destroys it. If less is left, it takes what there is and never refuses the job.
- **Electric grinders** are shared by chemistry, kitchen and bar, so they get only the bonus and never the penalty.
  Automatic mode has no user and stays normal.
- **Hand mixing** covers stirring, shaking and the centrifuge, not the Bible.
- **Butchering on the meat spike** counts only for a dead body. Hooking and unhooking are unchanged.
- **Food slicing** covers tool refining only when the target is food.
- **Artifact points:** the bonus is added to the credited points only, never to the value marked as consumed. It depends
  on who presses Extract, and that person's console shows the estimate with their bonus.
- **An unskilled co-pilot** weakens only their own input. When two people steer, the game averages them, as today.
- **Stacking.** Skill multiplies with tool speed, injuries, cybernetic hands and similar effects. Skill alone never cuts
  more than half of the time.
- **One skill per action.** Every timed action belongs to at most one skill.

---

## 6. When penalties are off

A penalty applies only if **all** of these are true:

1. The master setting and the penalty setting are on.
2. There are **more than 15** living crew.
3. **Someone alive on the crew is trained in that skill** (Skilled or Expert).
4. The person is not working beside a trained colleague (section 7, apprentices).

Hacking mishaps, the engine warning and the ChemMaster waste count as penalties. Bonuses always stay. Surgery has no
penalty to lift.

**Who counts as living crew:** a connected player in a living body whose mind got a job marked `crew`. Critical counts as
alive. Cyborgs, the AI, ERT, Central Command, visitors, ghost roles without a crew job, and crew whose mind is now in a
cyborg or AI do not count. The existing `CountLivingCrew` (`MeritSystem.cs:527-545`) counts everyone with a job, so it is **not** reused.

**Who counts as a specialist:** the same people, by their **visible** level (starting job, lessons, admin edits). An
antagonist's hidden training never counts. A borrowed level is only Familiar and does not count either.

**Timing:** checked when the round starts and then every minute. A change must hold for two checks in a row, so rules do
not flicker when someone dies and is cloned. This keeps the limit at exactly 15, with no second number.

The skills window gives the reason ("quiet round" or "nobody aboard is trained in this") and never names anyone.

---

## 7. Learning

### Limits

- **3 lessons** per character per round; Passenger and Service Worker **4**, decided by the starting job. Gaining one level
  uses one lesson.
- Wait **3 minutes** between lessons.
- A failed or interrupted lesson costs nothing.
- Lessons raise the character's **own** level. A borrowed level (section 8) does not count as a step already taken.

### From a handbook

- One handbook per skill, 11 in all, with our own titles and covers.
- Study for **2 minutes** to go from Unfamiliar to Familiar. Books go no further.
- Moving or being hurt interrupts it. Books are reusable.
- **Where to find them:** a chance on every filled bookshelf, one crate from cargo with a full set, and three random
  handbooks in the Librarian's bag.
- The crate matters: shelves range from 2 to 61 per map, and Hike, Shoukou and Reach have no Librarian. It also answers
  someone hoarding the shelf copies.

### From a teacher

- The teacher must be trained in the subject by their **visible** level, awake, and on an adjacent tile for the whole
  lesson.
- Unfamiliar to Familiar takes **45 seconds**; Familiar to Skilled takes **2 minutes**. Nobody can be taught to Expert.
- **The Librarian** can teach any subject up to Familiar while holding its handbook, even without knowing it. This belongs
  to the job held now, so it follows a job move.
- **The menu lists what the teacher can teach, never what the pupil lacks.** The pupil then gets a question with the
  subject and may accept or refuse.
- If the lesson would be useless, or the pupil has no lessons left or must wait, **only the pupil** is told why. The
  teacher sees the same neutral "The lesson did not take place." as for a refusal or a timeout.
- The pupil may also choose "Refuse all lessons this round". The teacher sees the same neutral line.
- One request per teacher and pupil every 60 seconds, and one open request per pupil. No requests to someone who is
  cuffed, critical, asleep or dead.

### Apprentices (last build step)

- An Unfamiliar person doing **timed work** on a tile adjacent to someone trained in it has no penalty.
- It covers Station Systems work, hand mixing and grinding, and Lab Work. It does not cover guns, flying, hacking (panels
  included), the engine warning or the ChemMaster.
- The colleague must be conscious, and only their visible level counts. A chosen antagonist with hidden training gives no
  cover, because that would give them away.
- It tells the apprentice that somebody nearby is trained, but not who. That is part of the rule the owner agreed.

---

## 8. Special cases

| Who or what | Rule |
|---|---|
| **Chosen antagonists** (traitors, head revolutionaries, nuclear operatives and so on) | A hidden training layer: at least Skilled in all 11 skills. The visible level stays what it was |
| **Converts** (revolutionaries, cultists, thralls, zombies, gang members) | No layer. They keep what they had |
| **Cyborgs and station AI** | Unaffected. A person's own skills return if they get a body back |
| **Ghost roles without a job** | Unaffected, unless chosen as antagonists |
| **Ghost roles with a job** (ERT, Blueshield) | Get their row in section 4 when the job is given |
| **Visitors** | Familiar in everything |
| **Late joiners** | Same as round start, with a full set of lessons |
| **Crew Ledger or ID console move** | See below |
| **Cloning, brain swaps, polymorph, mind swap, possession** | Skills follow the mind |
| **Remote control and other visits** | The visited body has no record and plays as today. Your own body keeps yours |
| **Respawning as a new character** | A new mind, so it starts fresh |
| **Creatures, turrets, automatic machines** | Unaffected |

### The hidden training layer

- **Chosen** means: went through the game's antagonist selection **and** holds an antagonist mind role. That covers round
  start, late join, midround and admin-made antagonists. The abductee role is excluded by name in the data, because an
  abductee is a victim. Converts receive a role without selection, so they never get the layer.
- It is a floor stored on the mind and applied whenever levels are worked out, so the order of selection, job and spawn
  does not matter. It ends if the last antagonist role is removed.
- **Never revealed by:** the specialist rule, the teaching menu, lesson results, apprentices, the round-end line, or any
  message to another player. An antagonist can teach only what their visible level allows, and can be taught like anyone
  else.
- The antagonist's own window shows the visible levels and one line saying that their training makes them Skilled in
  everything. `skills_show` tells admins.
- **What cannot be hidden:** the results themselves. Someone watching a traitor Passenger hack without a mishap, or seeing
  a short progress bar, may draw conclusions. That follows from answers 3 and 8.

### Job moves

- The person keeps their own skills. While they hold the new job they are at least **Familiar** in every skill that job's
  row lists.
- The borrowed level belongs to the **current** assignment. The next move replaces it, and moving back removes it, so a
  tour through many jobs collects nothing.
- What they learned from lessons in the meantime stays.
- Moves need the standing points system. If it is off, there are no moves and everything else works.

---

## 9. Settings

| Setting | Default | What it does |
|---|---|---|
| `graveshift.skills.enabled` | on | Master switch. Off means the game behaves exactly as today |
| `graveshift.skills.strength` | 1.0 | Scales every bonus, penalty and mishap chance. 0.5 halves them, 0 removes them |
| `graveshift.skills.penalties` | on | Off gives a "bonuses only" server |
| `graveshift.skills.small_crew` | 15 | At or below this many living crew, no penalties. 0 turns this rule off |
| `graveshift.skills.need_specialist` | on | No penalty in a skill while no living crew member is trained in it |
| `graveshift.skills.lessons` | 3 | Lessons per character per round, before a job's extra ones |
| `graveshift.skills.mishap_blast` | 4 | Total strength of the hacking explosion. 0 turns it off |
| `graveshift.skills.mishap_blast_max` | 2 | Its highest strength on one tile |

All are server settings and all can be changed during a round. Clients never need them, because the server sends each
player finished results (section 11). Pulsing "always" bolts at any strength above 0; the three cutting chances are
multiplied by the strength.

---

## 10. Admin tools

- `skills_show <player>`: visible level and effective level of each skill, lessons left, how each level was gained, and
  whether the hidden layer applies.
- `skills_set <player> <skill> <level>`: change one skill's own level, up or down.
- `skills_reset <player>`: back to the job's starting set, with full lessons.
- `skills_lessons <player> <number>`: set the lessons left.
- The admin log records starting sets, lessons, teachers, job-move changes, the hidden layer, mishaps and admin edits.

Commands act on the character's mind, so a change survives cloning. They need the same admin right as the merit commands.

---

## 11. How it is built

### Data and calculation

- **Server-only record on the mind:** starting levels, learned levels, borrowed levels with the job they come from, the
  hidden layer, lessons used, next lesson time, "refuse all", and the history for admins.
- **Visible level** = the best of starting (or admin-set), learned and borrowed.
- **Effective level** = the best of the visible level and the hidden layer. Only effects use it.
- **The server works out the final factors** from the effective level, the strength, the penalty rules and the apprentice
  state, and puts them on `CrewSkillsComponent` on the body. The component uses `SendOnlyToOwner => true`, as
  `LanguageSpeakerComponent.cs:20` does, so no other client can read it, not even a modified one.
- It carries the finished factors, which penalties are off and why, and what the owner's window shows. It holds nothing
  about other people, and the owner's client gets no rule to work out itself, so prediction always matches.
- It is refreshed when a level, job, role, setting, quiet-round state or apprentice state changes, and removed when the
  mind leaves the body. Cyborg and AI bodies never get one.
- **Performance:** a dictionary from event type to skill, built once at start and looked up once when a timed action
  starts. Shuttles read a cached number from the pilot's component; no event is raised per tick.

### Hooks for giving skills

- **Starting set:** `RoleAddedEvent`, raised for every mind role (`SharedRoleSystem.cs:176-177`). If the mind has a job
  role and no starting set yet, and the job is not `unaffected`, the set is given. This covers normal spawns
  (`ServerGameTicker.Spawning.cs:355-362`) and ghost roles (`GhostRoleSystem.cs:710-713`). `PlayerSpawnCompleteEvent` is
  not used: ghost roles never raise it. When an existing job role is overwritten, no event is raised and nothing changes.
- **Hidden layer:** `AfterAntagEntitySelectedEvent` (`ServerAntagSelectionSystem.cs:563`) marks the mind. The layer is
  active while the mark is set and `MindIsAntagonist` is true. Some rules add their role in a handler of that same event,
  so `RoleAddedEvent` and `RoleRemovedEvent` also trigger a refresh.
- **Body changes:** `MindGotAddedEvent` and `MindGotRemovedEvent` (`MindSystem.cs:268` and `:315`). Visits raise neither.
- **Job moves:** a new small event at the end of `Move` (`MeritSystem.Reassignment.cs:660-825`), marked `GraveShift`. It
  covers the Crew Ledger and accepted ID console moves.

### Timed work: an explicit list

`GetDoAfterDelayMultiplierEvent` is raised on the user in shared code (`SharedDoAfterSystem.cs:289-295`). It does not say
which action runs, so it gains an optional `DoAfterArgs` field: two small marked edits. The skill system then:

1. takes the event from the arguments and, if it is a `ToolDoAfterEvent`, uses its `WrappedEvent`
   (`SharedToolSystem.cs:184` and `:348`), because every tool action is wrapped;
2. looks its type up in the list below. **A type that is not listed is untouched**, so new actions are safe by default;
3. checks the extra condition, and multiplies by the factor.

| Skill | Event types | Condition |
|---|---|---|
| Workmanship | `ConstructionInteractDoAfterEvent` | step is constructive |
| Workmanship | `RepairDoAfterEvent`, `TryAnchorCompletedEvent` | none |
| Workmanship | `ESToggleAnchorDoAfterEvent` | target is not anchored yet |
| Station Systems | the four above and `TryUnanchorCompletedEvent` | target has the machine marker; bonus only for building, repair and anchoring |
| Station Systems | `TrySetNextPipeLayerCompletedEvent`, `TrySettingPipeLayerCompletedEvent`, `VentScrewedDoAfterEvent` | none |
| Wirecraft | `WirePanelDoAfterEvent` | none |
| Patient Care | `HealingDoAfterEvent`, `TourniquetDoAfterEvent`, `RemoveTourniquetDoAfterEvent`, `HealthAnalyzerDoAfterEvent` | target is another mob |
| Patient Care | `InjectorDoAfterEvent` | another mob that is down, critical or on a medical bed |
| Compounding | `ReactionMixDoAfterEvent` | mixer does stirring, shaking or centrifuging |
| Compounding | `HandheldGrinderDoAfterEvent` | none |
| Lab Work | `ScannerDoAfterEvent`, `XATInteractWithDoAfterEvent`, `XATToolUseDoAfterEvent` | none |
| Galley Craft | `SpikeButcherDoAfterEvent` | victim is dead |
| Galley Craft | `ToolRefineDoAfterEvent` | target is food |
| Green Thumb | `BotanySwabDoAfterEvent`, `PlantAnalyzerDoAfterEvent` | none |

Deliberately absent: `SurgeryDoAfterEvent` (section 5 handles it, so it would count twice), `CPRDoAfterEvent`,
`WeldFinishedEvent`, `CableCuttingFinishedEvent`, `TileToolDoAfterEvent`, `ForceOpenLockDoAfterEvent`,
`CryoPodPryFinished`, `DoorPryDoAfterEvent`, `EncryptionRemovalFinishedEvent`, all cuffing and stripping events, and
`AwaitedDoAfterEvent` (placing a new building carries no details).

- The system subscribes on `CrewSkillsComponent`. `BodyComponent` with this event is already taken by the body relay.
- Actions that set `MultiplyDelay = false` (RCD, defibrillator, mech entry and others) are not reached and stay so.
- `UseToolEvent` is raised with the length before the multiplier (`SharedToolSystem.cs:199`). Its listeners, such as
  welding sparks, must be checked in step 2.

---

## 12. Deliberately left out

- **Hard blocks** of any kind, and random disasters other than the hacking mishaps in answer 8.
- **A delay per wire.** The unused delay branch in `WiresSystem.cs:714-725` stays unused. It has a fault (a second click
  can leave a wire stuck in the queue), which must be fixed first if anyone ever switches it on.
- **Any gun bonus**, reloading, wielding and recoil.
- **Chemical reaction results.** The game does not know who caused a reaction.
- **Cheaper chemical dispensing.** The energy dispenser refunds power by content, so a discount would create free power
  (`EnergyReagentDispenserSystem.cs:164` and `:189-195`†).
- **Lathes.** They are shared and do not remember who ordered an item.
- **Melee, handcuffing, prying, stripping, defibrillators and CPR.**
- **Treating yourself, and emergency pens used on yourself.**
- **The one-button mining and labour shuttles**, and ship gunnery consoles.
- **Rapid construction devices (RCD).** Goob deliberately fixed their timing.
- **The first moment of placing a new building.** Later building steps are covered.
- **Extra help for interns and cadets.** Answer 6 fixes who gets more lessons, so the job table stays as it is.
- **Skill implants, paid skills, permanent progress, and any link between exams and skills.**

---

## 13. Build steps

Each step can be released alone. All sit behind the master switch, which is **on from the first step**. The full build,
the YAML linter and the integration tests must pass every time. New files go in
`Content.Goobstation.{Common,Shared,Server,Client}/_GraveShift/Skills/`, `Resources/Prototypes/_GraveShift/Skills/`,
`Resources/Locale/en-US/_GraveShift/` and `Content.IntegrationTests/Tests/_GraveShift/Skills/`. Edits to existing files are
minimal and marked `GraveShift`.

### Step 1: Foundation

Skill list, job file with its guide, settings, record, owner-only component, quiet-round rules, hidden layer, character
window, chat line, admin commands, guidebook page.

- **Window:** `GetCharacterInfoControlsEvent`, `Content.Client/CharacterInfo/CharacterInfoSystem.cs:44-49`.
- **Patterns to follow:** `MeritCVars.cs:18`, `MeritCommands.cs:21`†.
- **Tests:**
  - every job from the prototype manager has an entry; cyborg and AI jobs are `unaffected`;
  - a normal spawn, a late joiner and an **ERT ghost role** get the right levels, once;
  - skills survive a body change; cyborg bodies and characters with no record have no component; a visited body has none;
  - a **second client never receives the component**;
  - quiet-round rule at 15 and 16 crew, with ERT and a cyborg present and not counted;
  - specialist rule: off with no trained person alive, on with one, and an antagonist's hidden training does not count;
  - round-start and **late-join** antagonists are effectively Skilled while the visible level is unchanged; a role added
    late still works; a converted Passenger and an abductee get nothing;
  - master switch, strength and penalty settings refresh the component at once.

### Step 2: Timed work

The list in section 11.

- **Construction direction:** `ConstructionInteractDoAfterEvent` does not say whether a step builds or dismantles. The edge
  is known in `HandleEdge` (`ConstructionSystem.Interactions.cs:144`), so record there whether the edge's target lies
  further from the graph's `Start` than the current node (by `ConstructionGraphPrototype.Path`), and pass it on with the
  event. No start, no path or equal distance means "not constructive".
- **Anchoring:** `TryAnchorCompletedEvent` and `TryUnanchorCompletedEvent` are private to `AnchorableSystem` (`:441`), so
  they must be made visible to the list: a marked edit.
- **Medical bed:** `StasisBedComponent`, `OperatingTableComponent`, or a new marker on the `MedicalBed` prototype.
  `HealOnBuckle` will not do, because ordinary beds and resin nests have it.
- **Machine marker:** a new component on the base prototypes of pipes and atmospherics devices, antimatter engine parts and
  particle accelerator parts.
- **Watch for:** self-healing rewrites its delay (`HealingSystem.cs:175-177`); "someone else" avoids this. Clamp the factor
  above zero, since an action with no time becomes instant.
- **Tests:** a listed tool action through the wrapper; an unlisted one (lock bypass, cryo pod prying) unchanged; panel
  opening counts as Wirecraft only; building faster and dismantling unchanged; anchoring faster and unanchoring unchanged;
  prying and cuffing unchanged; a bandage on someone else faster and on yourself unchanged; an injection into a **standing**
  target unchanged and into one lying down faster; container transfer unchanged; CPR unchanged; an Expert with a cybernetic
  hand gets both factors once; a mob without a record unchanged; client and server agree on the duration.

### Step 3: Surgery

- **Hook:** `GetSurgeryDuration`, `SharedSurgerySystem.Steps.cs:926-944`: use the better of the component and the skill.
- **Tests:** every medical job keeps at least today's speed and the Virologist keeps 1.75x; ERT Medical is 2.0x; the bonus
  counts once; the values of antagonists, medical cyborgs and the autodoc are unchanged.

### Step 4: Guns

- **Aim:** `GetRecoilModifiersEvent`, `SharedGunSystem.Trauma.cs:387-396`. Pattern: `RecoilAbsorberSystem.cs:62-68`.
- **Pellets:** `SharedGunSystem.Trauma.cs:240-244`. Add the shooter to `GunGetAmmoSpreadEvent` and raise it on the shooter
  too: marked edits.
- **Mech guns:** the game treats the mech as the shooter, so a handler on `MechComponent` reads the pilot from `PilotSlot`.
- **Tests:** 1.3 when Unfamiliar and exactly 1.0 at every other level; pellet fan 1.3 and applied once; measured spread for
  a pistol, rifle, sniper and shotgun; mech guns use the pilot; tool-like guns, creatures and turrets unchanged; no penalty
  for a chosen antagonist; client and server agree.

### Step 5: Flying and mechs

- **Shuttles:** `Content.Server/Physics/Controllers/MoverController.cs:432-453`. The pilot is known in the loop but
  discarded. Multiply strafe, turning and braking by the cached factor of that pilot.
- **Mechs:** nothing listens for speed changes on mechs yet. Add a `MechComponent` handler for
  `RefreshMovementSpeedModifiersEvent` that reads the pilot, and refresh on entry, on exit, when the pilot is removed from
  the slot by other means such as teleport, and when a seated pilot's skills change.
- **Tests:** an unfamiliar pilot has weaker thrust; idle people at a console have no effect; two pilots average; mech speed
  resets after leaving and after a teleport; a pilot who learns while seated speeds up.

### Step 6: Machines without a timed action

- **Pills and bottles:** `ChemMasterSystem.cs:245` and `:290`, after a successful withdrawal.
- **Microwave:** `MicrowaveSystem.Cooking.cs:128`. Change only the real end time, because recipes match on the chosen timer.
- **Electric grinder:** pass the user from `OnStartMessage` into `StartGrinder` (`SharedReagentGrinderSystem.cs:190-263`).
- **Harvest:** `PlantHarvestSystem.cs:122-134`. The code is predicted, so use a predicted roll with its own seed (plant,
  user and tick), not the one that picks the produce. A plant that harvests itself has no record.
- **Artifact points:** `ArtifactAnalyzerSystem.cs:35-46`, the credited points only, and the same factor in the console
  estimate.
- **Tests:** pill dose is right and the waste is 10%, also with a nearly empty source; the recipe still works at the shorter
  time; an Unfamiliar user and automatic mode grind at normal speed; harvest counts match on client and server;
  self-harvest is normal; the consumed artifact value is unchanged by the bonus.

### Step 7: Hacking mishaps and engine controls

- **Wires:** raise a new event on the user in `UpdateWires` (`WiresSystem.cs:731-819`), only after a successful cut or
  pulse. The mishap runs on the server.
- **Engine controls:** `UserOpenActivatableUIAttemptEvent` (`ActivatableUISystem.cs:164-181`) with a marker component on the
  antimatter engine and the particle accelerator. The check runs again for every re-predicted tick and once more when the
  server gets the open message (`ActivatableUISystem.Events.cs:131-141`). So store the machine and warning time in the
  owner-only component, accept a press only from 0.5 to 10 seconds after the warning, and never warn or cancel on a silent
  check.
- **Tests:** each cutting result with a fixed roll; a pulse always bolts, also without power; a thing without bolts shocks
  and insulated gloves protect; the explosion breaks no floor; the emag respects the immune tag; Familiar people, chosen
  antagonists and quiet rounds have no mishaps; hacking is still instant; one press on a connected client leaves the
  window shut and the second opens it; the right-click menu gives no message.

### Step 8: Learning and job moves

- **Books:** new items based on `BookBase` (`Resources/Prototypes/Entities/Objects/Misc/books.yml:3-6`).
- **Supply:** `Resources/Prototypes/Catalog/Fills/Books/bookshelf.yml:14-33`, a new crate beside the existing book crate, and
  the Librarian's bag (`Roles/Jobs/Service/librarian.yml:21-32`). No map edits.
- **Teaching:** a right-click action on another person. Pattern: `CPRSystem.cs:44-66`.
- **Texts:** let every notice in `skills.ftl` end with "A handbook or a trained colleague can teach you." again (section
  2), show "Lessons left this round: ..." at the top of the window section (`CrewSkillsControl`), and take "There are no
  lessons to take yet" out of the guide page. All three were left out until lessons exist.
- **Round-end line:** pattern at `MeritSystem.cs:176` and `:1505`.
- **Tests:** book and teacher limits; interruption costs nothing; lesson cap of 3 and 4; waiting time; no teaching to
  Expert; Librarian rule; the teaching menu and the teacher's message are **identical** for a pupil who lacks the skill, has
  it, or is a chosen antagonist; request limit, "refuse all" and no requests to cuffed people; an antagonist cannot teach
  from hidden training; a chain of **three different jobs** leaves only the last job's borrowed levels, and moving back
  leaves none; learned levels stay.

### Step 9: Apprentices

- The server refreshes the state on the owner-only component about once a second for people with an active penalty. The
  short delay is accepted.
- **Tests:** works on an adjacent tile, not two tiles away; not when the colleague is unconscious or in a cyborg body; not
  for guns, flying or hacking; an antagonist's hidden training gives no cover.

---

## 14. Judgement calls

Chosen while finishing this document. None changes an answer above; all are easy to change.

1. **Explosion strength** (answer 8 gives only the chance): provisional, small, no hull damage, in the settings. **The owner
   should confirm it.**
2. **One roll per cut**, so the three results exclude each other. The wire's normal effect happens first.
3. **"Always bolts" is taken literally**, also for a door without power. A shock replaces only the bolting.
4. **Mending** has no mishap, because the answer names only cutting and pulsing.
5. **Shotguns** widen the pellet fan by the same 30% as other guns; the earlier proposal said 15%.
6. **Surgery** has no extra penalty: today's untrained speed is already 25% longer than Familiar.
7. **Levels that flicker:** two checks in a row replace the earlier "3 above the limit", which would have made the limit 18
   on the way up.
8. **Blueshield and Nanotrasen Representative count as crew**, because they fill station job slots.
9. **Chosen antagonists include those with their own body**, such as nuclear operatives. The earlier text left them out;
   answer 3 does not. Abductees are not counted as antagonists here.
10. **Workmanship** gives nothing for dismantling, unanchoring or sealing doors with a welder, to avoid helping break-ins.
11. **Station Systems** slows an untrained person on all listed work on marked machines, but its bonus skips dismantling.
12. **Electric grinders** have only the bonus, because kitchen, bar and chemistry share them.
13. **The meat spike** bonus needs a dead body; hand mixing leaves out the Bible.
14. **Lessons raise your own level**, not the borrowed one. The Librarian's ability follows the current job; the number of
    lessons follows the starting job.
15. **Kept from the proposal without a separate answer:** 45 seconds and 2 minutes for teaching, 3 minutes between lessons,
    a message at most every 30 seconds, the Librarian rule, the engine warning, and the round-end mention (name and number
    only). New: 60 seconds between requests to the same person.
16. **The job table was not changed**, although a review found the Psychologist, Chaplain and Janitor generous and interns
    thin. Answer 11 says to use it.
17. **Handbooks are not printable** on the document printer. The cargo crate already makes supply independent of one job.
