# SPDX-License-Identifier: AGPL-3.0-or-later

# Levels
crew-skill-level-Unfamiliar = Unfamiliar
crew-skill-level-Familiar = Familiar
crew-skill-level-Skilled = Skilled
crew-skill-level-Expert = Expert

# Skills
# Every notice names the remedy: a handbook or a teacher.
crew-skill-marksmanship-name = Marksmanship
crew-skill-marksmanship-description = Hitting what you aim at with a gun.
crew-skill-marksmanship-notice = You are not used to this weapon. Your shots spread wider than usual. A handbook or a trained colleague can teach you.
crew-skill-helm-name = Helm
crew-skill-helm-description = Flying shuttles and driving mechs.
crew-skill-helm-notice = You are not used to these controls. They answer more slowly than usual. A handbook or a trained colleague can teach you.
crew-skill-wirecraft-name = Wirecraft
crew-skill-wirecraft-description = Wire panels, and what is behind them.
crew-skill-wirecraft-notice = You are not used to working with wires. It takes you longer, and cutting or pulsing one can go wrong. A handbook or a trained colleague can teach you.
crew-skill-station-systems-name = Station Systems
crew-skill-station-systems-description = Engines, pipes and atmospherics machines.
crew-skill-station-systems-notice = You are not used to these machines. This takes you longer than usual. A handbook or a trained colleague can teach you.
crew-skill-compounding-name = Compounding
crew-skill-compounding-description = Mixing, grinding and portioning chemicals.
crew-skill-compounding-notice = You are not used to handling chemicals. You are slower than usual, and waste some when you make pills or fill bottles. A handbook or a trained colleague can teach you.
crew-skill-scalpel-work-name = Scalpel Work
crew-skill-scalpel-work-description = Surgery.
crew-skill-lab-work-name = Lab Work
crew-skill-lab-work-description = Artifacts and anomalies.
crew-skill-lab-work-notice = You are not used to work like this. It takes you longer than usual. A handbook or a trained colleague can teach you.
crew-skill-workmanship-name = Workmanship
crew-skill-workmanship-description = Building, repairing and bolting things down.
crew-skill-patient-care-name = Patient Care
crew-skill-patient-care-description = Bandaging, scanning and treating other people.
crew-skill-galley-craft-name = Galley Craft
crew-skill-galley-craft-description = Cooking, slicing and butchering.
crew-skill-green-thumb-name = Green Thumb
crew-skill-green-thumb-description = Growing and harvesting plants.

# The warning at the controls of an engine
crew-skills-engine-warning = You are not used to engine controls. Press again if you really want to open them.

# What an effect is about. Shown as "<name>: 25% longer" or "<name>: 60%".
crew-skill-effect-gun-spread = Gun spread
crew-skill-effect-shuttle-handling = Shuttle thrust, turning and braking
crew-skill-effect-mech-speed = Mech walking
crew-skill-effect-wire-cut-bolt = Cutting a wire bolts the door or shocks you
crew-skill-effect-wire-cut-blast = Cutting a wire causes a small explosion
crew-skill-effect-wire-cut-emag = Cutting a wire scrambles the machine
crew-skill-effect-wire-pulse-bolt = Pulsing a wire bolts the door or shocks you
crew-skill-effect-panel-time = Opening and closing wire panels
crew-skill-effect-engine-warning = Engine controls ask you to confirm first
crew-skill-effect-systems-time = Work on engine and atmospherics machines
crew-skill-effect-pill-waste = Extra chemicals wasted on pills and bottles
crew-skill-effect-hand-mix-time = Mixing and grinding by hand
crew-skill-effect-grinder-time = Electric grinders
crew-skill-effect-surgery-speed = Surgery
crew-skill-effect-lab-time = Anomaly scans and artifact work
crew-skill-effect-artifact-points = Research points from artifacts
crew-skill-effect-build-time = Building, repairing and anchoring
crew-skill-effect-care-time = Treating someone else
crew-skill-effect-kitchen-time = Cooking in the microwave, slicing food and butchering on the spike
crew-skill-effect-harvest-extra = One extra item from a harvest
crew-skill-effect-plant-time = Plant swabs and scans

# Effects, as <name>: <change>
crew-skills-effect-time-up = { $name }: { $percent }% longer
crew-skills-effect-time-down = { $name }: { $percent }% shorter
crew-skills-effect-speed-up = { $name }: { $percent }% better
crew-skills-effect-speed-down = { $name }: { $percent }% worse
crew-skills-effect-amount-up = { $name }: { $percent }% more
crew-skills-effect-amount-down = { $name }: { $percent }% less
crew-skills-effect-chance = { $name }: { $percent }%

# Analysis console, below the nodes when points are extracted
crew-skills-artifact-bonus = [font="Monospace" size=11][color=orange]Your Lab Work skill (+{$value})[/color][/font]

# Chat line on getting a job
crew-skills-greeting-expert = You are an expert in { $expert }. Open your character window to see your skills.
crew-skills-greeting-skilled = You are skilled in { $skilled }. Open your character window to see your skills.
crew-skills-greeting-both = You are an expert in { $expert }, and skilled in { $skilled }. Open your character window to see your skills.
crew-skills-greeting-all = You are skilled in every kind of work. Open your character window to see your skills.
crew-skills-greeting-none = Your job asks for no special training. Open your character window to see your skills.

# Character window
crew-skills-window-title = Skills
crew-skills-window-lessons = Lessons left this round: { $count }
crew-skills-window-hidden = Your training makes you at least Skilled in everything. Nobody else can see this.
crew-skills-window-skill = { $skill }: { $level }
crew-skills-window-all-familiar = You are Familiar in everything: the work goes as it does for most people.
crew-skills-window-not-in-use = This skill does not change anything yet.
crew-skills-window-partly-in-use = Not all of this work uses the skill yet. What counts now is listed here.
crew-skills-window-normal = No change from normal.
crew-skills-window-penalty-QuietRound = No penalty now: it is a quiet round.
crew-skills-window-penalty-NoSpecialist = No penalty now: nobody aboard is trained in this.
crew-skills-window-penalty-SwitchedOff = No penalty: penalties are switched off on this server.
crew-skills-window-helped = No penalty on timed work now: someone right next to you is trained in this.
crew-skills-window-show-all = Show all
crew-skills-window-show-less = Show fewer

# Lessons: what everyone reads
crew-skills-verb-study = Study
crew-skills-verb-study-message = Learn the basics of { $skill }. It takes two minutes. Stand still and do not get hurt.
crew-skills-verb-teach = Teach...
crew-skills-lesson-learned = You are now { $level } in { $skill }. Lessons left this round: { $count }.
crew-skills-lesson-interrupted = The lesson was interrupted. It did not count.

# Lessons: only the person who learns ever reads these
crew-skills-study-start = You start to study { $skill }.
crew-skills-lesson-start = Your lesson in { $skill } begins. Stay next to your teacher.
crew-skills-lesson-apart = That lesson is no longer possible.
crew-skills-lesson-problem-NoRecord = Lessons do nothing for you.
crew-skills-lesson-problem-AlreadyKnown = You would learn nothing new from this.
crew-skills-lesson-problem-NoLessons = You have no lessons left this round.
crew-skills-lesson-problem-MustWait = Your last lesson has to sink in first. Wait { $minutes ->
        [one] one more minute
       *[other] { $minutes } more minutes
    }.
crew-skills-lesson-title = A lesson
crew-skills-lesson-question = { $teacher } offers to teach you { $skill }.
crew-skills-lesson-details = You would become { $level }. It takes { $seconds } seconds, and you have to stay next to each other. Lessons left this round: { $count }.
crew-skills-lesson-accept = Accept
crew-skills-lesson-refuse = Refuse
crew-skills-lesson-refuse-all = Refuse all lessons this round

# Lessons: what the teacher reads. None of these may depend on what the pupil knows.
crew-skills-teach-offered = You offer { $pupil } a lesson in { $skill }.
crew-skills-teach-nothing = The lesson did not take place.
crew-skills-teach-done = You finish the lesson.
crew-skills-teach-unable = They cannot take a lesson now.
crew-skills-teach-distance = Stand right next to them to teach.
crew-skills-teach-busy = Someone is already teaching them or waiting for their answer.
crew-skills-teach-wait = You asked them a moment ago. Give them a minute.

# Round end
crew-skills-roundend-teacher = [color=gold]Most lessons taught this shift:[/color] { $names } ({ $count })

# History lines for the admins
crew-skills-nothing = nothing
crew-skills-all-familiar = Familiar in everything
crew-skills-history-start = Starting set of { $job }: { $skills }
crew-skills-history-moved = Moved to { $job }; Familiar for as long as they hold it: { $skills }
crew-skills-history-hidden = Chosen as an antagonist: hidden training
crew-skills-history-hidden-lost = No longer an antagonist: hidden training ended
crew-skills-history-studied = Studied a handbook of { $skill }: now { $level }
crew-skills-history-taught = Taught { $skill } by { $teacher }: now { $level }
crew-skills-history-refuses = Refuses all lessons this round
crew-skills-history-admin-set = { $admin } set { $skill } to { $level }
crew-skills-history-admin-reset = { $admin } reset the skills to the starting set
crew-skills-history-admin-lessons = { $admin } set the lessons left to { $count }

# Admin commands
cmd-skills_show-desc = Shows the skills of a player's character: visible and effective levels, lessons left, hidden training and history.
cmd-skills_show-help = Usage: skills_show <player>
cmd-skills_set-desc = Sets the own level of a player's character in one skill, up or down.
cmd-skills_set-help = Usage: skills_set <player> <skill> <Unfamiliar|Familiar|Skilled|Expert>
cmd-skills_reset-desc = Puts a player's character back to the starting skills of its job, with full lessons.
cmd-skills_reset-help = Usage: skills_reset <player>
cmd-skills_lessons-desc = Sets how many lessons a player's character can still take this round.
cmd-skills_lessons-help = Usage: skills_lessons <player> <number>
cmd-skills-no-character = That player has no character in the round.
cmd-skills-no-record = That character has no skill record: it plays as if skills did not exist.
cmd-skills-bad-skill = Unknown skill. Known skills: { $skills }
cmd-skills-bad-level = Unknown level. Known levels: { $levels }
cmd-skills-bad-lessons = The number of lessons must be from 0 to { $max }.
cmd-skills-hint-skill = Skill
cmd-skills-hint-level = Level
cmd-skills-show-header = Job: { $job }. Moved to: { $moved }. Lessons left: { $lessons }.
cmd-skills-show-hidden = Hidden training of a chosen antagonist: yes. It never shows to other players.
cmd-skills-show-not-hidden = Hidden training of a chosen antagonist: no.
cmd-skills-show-skill = { $skill } ({ $id }): { $visible }, counts as { $effective }
cmd-skills-show-history = [{ $time }] { $text }
cmd-skills-set-done = { $skill } is now { $level }.
cmd-skills-reset-done = Skills reset to the starting set.
cmd-skills-lessons-done = Lessons left: { $count }.
