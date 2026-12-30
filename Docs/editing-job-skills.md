# How to edit the job skills

Which job starts with which skills is one plain text file. You can change it without touching any code.

## The file

`Resources/Prototypes/_GraveShift/Skills/job_skills.yml`

Open it in a plain text editor (Notepad or VS Code, not Word). It has one entry for each job:

```yaml
  - job: Bartender
    skilled: [ GalleyCraft ]
    familiar: [ Marksmanship, Compounding ]
    crew: true
```

The spaces at the start of the lines matter: two before `- job:`, four before the other lines.

## Levels and skills

The levels, from worst to best: `Unfamiliar`, `Familiar`, `Skilled`, `Expert`.

| Write this | Players see | Kind |
|---|---|---|
| `Marksmanship` | Marksmanship | specialist |
| `Helm` | Helm | specialist |
| `Wirecraft` | Wirecraft | specialist |
| `StationSystems` | Station Systems | specialist |
| `Compounding` | Compounding | specialist |
| `ScalpelWork` | Scalpel Work | specialist |
| `LabWork` | Lab Work | specialist |
| `Workmanship` | Workmanship | everyday |
| `PatientCare` | Patient Care | everyday |
| `GalleyCraft` | Galley Craft | everyday |
| `GreenThumb` | Green Thumb | everyday |

A skill you do not list is **Unfamiliar** if it is a specialist skill and **Familiar** if it is an everyday skill.

## The lines of an entry

| Line | Meaning |
|---|---|
| `job:` | The id of the job, not the name players see. Capital letters count |
| `expert: [ ... ]` | Skills the job starts with at Expert |
| `skilled: [ ... ]` | Skills the job starts with at Skilled |
| `familiar: [ ... ]` | Skills the job starts with at Familiar |
| `base: Familiar` | Every skill you do not list is at least Familiar |
| `crew: true` | People with this job count as station crew. Only they count for "15 or fewer living crew" and for "somebody aboard is trained in this" |
| `extraLessons: 1` | Lessons on top of the usual number |
| `teachesFromBooks: true` | Can teach the basics of any subject while holding its handbook |
| `unaffected: true` | No skills at all: the job plays like the normal game. For cyborgs and the station AI |

Leave a line out if you do not need it.

## Common changes

- **Raise or lower a level:** move the skill to another list of the same job. A skill belongs in one list only.
- **Take a skill away:** delete it from its list.
- **List several skills:** put a comma between them, `[ Helm, Wirecraft ]`.
- **Add a job:** copy an entry, write the new job's id after `job:` and change the lists. Every job in the game needs an
  entry; a test tells you if one is missing.

Near the top of the file, `antagonistLevel` is the level chosen antagonists have at least in every skill, without it
showing to anyone else.

## What a level changes

The numbers are in `Resources/Prototypes/_GraveShift/Skills/skill_effects.yml`, with an explanation at the top. For example
`skilled: 0.85` in an effect of the kind `Time` means 15% shorter. Leave the `inUse:` lines to whoever writes the code: they
say whether the game reads the effect yet.

`apprentices: true` in an effect means that its penalty is lifted while someone trained in the skill is on a tile right next to
the worker. The agreed list is work on engine machines, mixing and grinding by hand, and lab work; a test checks it.

The handbooks are in `Resources/Prototypes/_GraveShift/Skills/handbooks.yml` and their pages in
`Resources/Locale/en-US/_GraveShift/skills/handbooks.ftl`. The cargo crate and its price are in `handbook_supply.yml`. How
often a bookshelf holds a handbook is the `prob:` line marked `GraveShift` in
`Resources/Prototypes/Catalog/Fills/Books/bookshelf.yml`: `0.2` means one shelf in five.

A gun that should shoot the same for everyone, such as a tool, a toy or the nail gun, gets the line `- type: CrewSkillToolGun` among its
components, in its own file. Everything based on it follows. A real gun that is based on such a gun gets the same line with
`exempt: false` under it, as `RevolverCapGunFake` has. Bows count as real guns, so they do not have the line.

## Settings that need no file change

These can be changed on a running server in the console, for example `cvar graveshift.skills.small_crew 20`. To keep a
change after a restart, put it in the server's configuration file.

| Setting | Default | What it does |
|---|---|---|
| `graveshift.skills.enabled` | `true` | Master switch. Off means the game plays as it did before skills |
| `graveshift.skills.strength` | `1` | Scales bonuses, penalties and mishap chances. `0.5` halves them, `0` removes them |
| `graveshift.skills.penalties` | `true` | Off gives bonuses only |
| `graveshift.skills.small_crew` | `15` | No penalties at or below this many living crew. `0` turns the rule off |
| `graveshift.skills.need_specialist` | `true` | No penalty in a skill while nobody alive on the crew is trained in it |
| `graveshift.skills.lessons` | `3` | Lessons for each character in a round, before the extra ones of a job |
| `graveshift.skills.mishap_blast` | `4` | Strength of the explosion of a hacking mishap, `0` for none |
| `graveshift.skills.mishap_blast_max` | `2` | The most of it that can hit one tile, `0` for no explosion |

## Mistakes to avoid

- Use spaces, never the Tab key.
- Write skill and job ids exactly as they are, with their capital letters and without spaces.
- Leave no spaces at the ends of lines, and end the file with exactly one line break.

A mistake can lose the whole file. The game then runs, but nobody has any skills, so always run the check.

## Check your changes

Run these in PowerShell from the main GraveShift folder.

```
dotnet build --configuration Release
dotnet run --project Content.YAMLLinter --configuration Release --no-build
dotnet test Content.IntegrationTests --configuration Release --no-build -- NUnit.ConsoleOut=0 NUnit.Where="test =~ CrewSkillDataTest"
```

The linter should end with `No errors found`. It reports an unknown job or skill with the file and line. The test finds jobs
without an entry, jobs listed twice and a skill in two lists of one job.

Some other tests expect the present levels of a few jobs. If one fails after a deliberate change, ask for the test to be
updated.

## Putting the change into the game

Editing the file does not change a server that is already running. Build and package the game again, put the new version on
the server and restart it. Players need the client files from the same build.

## Looking at and changing one player

For administrators, in the console:

- `skills_show <player>`: every level, the lessons left, hidden training and how each level came about
- `skills_set <player> <skill> <level>`: for example `skills_set SomeName Helm Skilled`
- `skills_reset <player>`: back to the starting skills of the job, with full lessons and no waiting time
- `skills_lessons <player> <number>`: how many lessons are left
