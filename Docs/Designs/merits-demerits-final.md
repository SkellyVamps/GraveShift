# Merits and demerits ("Service Record") - FINAL design

> **Superseded (2026-12-23).** The merits-and-demerits rules below were replaced by the standing points rebuild:
> `Docs/Designs/standing-points-design.md` (its "Owner answers" section is binding), written from
> `Docs/Designs/standing-points-behaviour.md`. This file is kept as history. Do not build from it.

Target: GraveShift working tree at `B:\SS14\Graveshift` as read on 2026-12-22, engine RobustToolbox 299.2.1.

Status: design only, revised once after review and a second time after the owner answered the eight decisions
(`Docs/Designs/owner-decisions.md`, section "Merits and demerits"; section 11 lists what changed each time). The
owner's answers are now the shipped defaults, and the two extras (command exam, department audit) are specified in
full in 2.18 and 2.17. Nothing in the repository was changed except this file, and nothing was built, run or tested.
Citations are of two kinds. Those without a tag were opened and read for this document. Those tagged **(map)** come
from earlier code-reading notes and were not re-opened; re-check their line numbers before relying on them. Nothing
here has been compiled.

Clean-room statement: produced only from the short feature brief in the task and from GraveShift's own code (official
SS14 plus Goob). The other server's repository, wiki, website and videos were not opened, searched or recalled, no web
search or fetch was used, and `Docs/imperial-feature-inventory.md` was left unopened. All names, numbers, wording and
structure are ours.

This file is self-contained. It merges three proposals: the base is the smallest one (one ledger table, a gate that
sits beside playtime), with round-end filing and the public commendation list taken from the roleplay proposal and the
ledger-backed limits, antagonist latch and audit trail taken from the abuse-resistant proposal. Section 7 lists what
was dropped and why.

---

## 0. Summary

Service Record gives every crew account a standing in each department, made of MERITS and DEMERITS (an entry is
worth 1 to 3 points). Only
players hand them out: a department head for crew of their own department, and the Captain, Head of Personnel and
Station AI for anyone. Authority and department come from the job a player joined as, never from the ID card. Each
entry has a preset reason and an optional short note. A giver may record up to 3 merit points and 3 demerit points
for one person per round, in one entry or several (owner decision of 2026-12-22, which replaces the budgets of D4
and D6; 11.3); a department's standing cannot read below -3. An authority can also read the record of anyone they
may record for, and the Head of Personnel, the Captain and the AI can assign a crew member to another department
for the rest of the round. Entries are filed at the end of the round, and every entry counts: nothing is struck for antagonist rounds
(owner decision D7; the striking mechanism stays in the code behind a setting that ships switched off). Everything
is stored in one new database table. Players read their record in a PDA app or with the `merits` command, which also
works in the lobby and for the AI. Admins can view, grant and void.

Job gating is on from the first day (D2). Eleven jobs need standing: the five department heads 5 in their own
department, the Head of Personnel 8 in total, the Captain 12 in total, and Warden, Atmospheric Technician, Chemist
and Salvage Specialist 3 in their own department (D3). The seven command jobs need merits only: their playtime
hours are dropped (D1). The four senior jobs and every other job keep their hours exactly as today. A gated job
stays open to everyone while fewer than 3 accounts qualify for it, so command cannot be left permanently empty and a
new server starts with every job open. Nothing else about playtime, whitelists or role bans changes.

Two extras are built with it (D8). The **command exam** (2.18): ten questions about this station's command
procedures, taken in the Service Record window from the lobby or in game; passing it once is part of qualifying for
the seven command jobs. The **department audit** (2.17): an occasional event in which a ghost-role inspector from
Central Command arrives, is assigned one department at random, and after at least 15 minutes may commend it (+1 for
the department's head), reprimand it (-1 for the head) or report no finding.

One module, `_GraveShift/Merits`: about 47 new files counting tests, seven small marked edits to existing source files
plus two marked lines in event tables, one migration per database engine (the extras need no second one).

---

## 1. Player-facing behaviour

All numbers are the shipped defaults; each is a CVar (2.4) or a field of the rules prototype (2.5).

### 1.1 Standing

- One standing per account per department, for the seven crew departments: Cargo, Civilian, Engineering, Medical,
  Science, Security, Service. A total is the plain sum of the seven.
- An entry is worth 1 to 3 points: +1 to +3 for a merit, -1 to -3 for a demerit. The giver picks the amount (1.3).
- Merits never expire. A demerit stops counting 30 days after it was issued (it stays visible in the history, marked
  "lapsed"). Standing may be negative, but a department's standing never reads lower than -3 (the floor), however
  many demerits are on record.
- Standing changes only when an entry is **filed**, which happens at round end (1.4). Only filed entries count.

### 1.2 Who may issue, read and reassign

Rewritten on 2026-12-22 for the owner's decisions of that day (11.3). Budgets are gone.

| Giver's job (the job they joined the round as) | May record for, and may read the record of |
|---|---|
| Chief Engineer | crew who are **currently in** Engineering and are not authorities themselves |
| Chief Medical Officer | Medical |
| Research Director | Science |
| Head of Security | Security |
| Quartermaster | Cargo |
| Head of Personnel, Captain, Station AI | anyone who can receive, the six heads included |

- A department head (the six head jobs) can receive only from a station-wide authority. Nobody records for
  themselves or for another character of their own account.
- **Limit:** per giver account, per receiver account, per round: at most **3 merit points** and at most
  **3 demerit points**, in one entry or several. Never per department and never per character: a second character
  of either player gets no second allowance, and neither does a move to another department. Both numbers are
  settings (`per_receiver_merits`, `per_receiver_demerits`, 0 to 10; 0 switches a kind off). There is no budget
  per giver, no cap on what one person can receive in a round, and no limit across rounds except the 72-hour
  reciprocal rule. The Station AI has the same limits as everyone.
- **Current department.** An entry goes to the department the receiver is in **now**: the primary department of
  the job they joined as, unless they were reassigned this round (below). Entries already recorded keep the
  department they were recorded under.
- Cannot receive: Captain (no primary department), silicons, Central Command and response-team jobs, ghost roles,
  anyone without a job. Blueshield, NT Representative, Career Trainer and Command Maid neither record nor
  receive.
- A crew member who has been turned into a cyborg, or whose brain sits in a man-machine interface, neither records
  nor receives from then on (silicons have no part, 1.7). Entries recorded before that stand.

**Reading another person's record.** Whoever you may record an entry for, you may open; nobody else. A department
head is shown only their own department's part of a crew member's record (that department's standing and
entries). The Captain, the Head of Personnel and the AI are shown the whole record. Shown per entry: date,
department, amount, reason, state, the giver's character name and job, and the note. Never shown to an authority:
lapsed demerits, entries an admin voided, struck entries, command exam results (only "exam passed"), and the name
and note on an administrative entry. The person is not told that their record was opened. Nobody can open the
record of someone who cannot receive entries (the Captain, the AI, cyborgs); admins have `merits_show`. When one
player has had two characters in a round, only the newest one's record can be opened.

**Reassignment.** A crew member's department for the rest of the round can be changed in two ways:

- At the ID card console: when a job **preset** of another department is written to the ID card the character
  spawned with, their service record moves with it. A job title typed by hand moves nobody, a replacement or blank
  card moves nobody, and a job inside the same department moves nobody. Whoever passes the console's own access
  check can do it; the service record does not look at who that is.
- With the **Assign department** control on the Crew records tab, which the Head of Personnel, the Captain and
  the Station AI have. It offers the seven departments and "Back to (their own department)".

A move changes where the person's future entries go and who their head is. It never makes anyone a giver, never
makes anyone the head an audit answers to, and never moves a head, the Captain or the AI. The moved person is
told in chat (the console notice names nobody; the app notice names the assigner), and so are the heads of the
department they left and the one they joined. The old head loses reach at once. There is no wait after a move:
the head of the department someone was moved into can record for them at once (owner's answer to Q6,
2026-12-22, 11.5; the 10-minute wait that was first built is still there behind
`graveshift.merits.moved_in_wait`, off). An assignment ends with the round and does not carry to a new
character.

**Demotion at the ID card console** (owner's answer to Q3, 2026-12-22, 11.5). A department head, Head of
Personnel or Captain whose own card, the one they spawned with, is written to another job at the ID card console
stops being an authority: they cannot record entries, open records or assign, and the Crew records tab leaves
their window. They are told so in chat, in a line that names nobody. They are not moved: their own record and
department stay as they were. Only writing that card back to the job they joined as restores it. The console can
only take authority away: a card written to a head's job makes nobody a head, not even a demoted one. (Switch:
`graveshift.merits.console_demotes`, on.)

### 1.3 How it is issued

The giver opens the Service Record (PDA app, the `merits` console command, or for the AI an action button), goes to
the **Crew records** tab, and picks a crew member from a list the server builds from real minds (name and job from
the mind, not from an ID or a face). Picking a name opens that person's record above the form (1.2). The giver
then picks Merit or Demerit, an **amount** from 1 up to what they have left for that person, one of four preset
reasons, and may add a note of up to 200 characters.

- Merit reasons: Exemplary work, Above and beyond, Teamwork, Life saved.
- Demerit reasons: Negligence, Insubordination, Misconduct, Abandoned post.

One entry is one line of the record whatever its amount ("+3"). A giver may make several entries for one person,
for different reasons, while the points stay within the limit. The tab shows the limit, what the giver has given
the picked person this shift ("2 of 3 merits, 0 of 3 demerits"), and behind each name on the list what they got
from this giver ("+2 / -0"). The picked name stays picked after an entry.

The receiver at once gets a private chat line ("Chief Engineer Ada Vance recorded a MERIT for you in Engineering:
Teamwork. It is filed at the end of the shift.", or "recorded 3 MERITS for you"), if they are connected. The giver
gets a confirmation that says how much of the limit is used ("You have given them 2 of 3 merits this shift.").
Nothing is announced to anyone else during the round.

The list is the real crew: every mind that joined with a crew job, with its true character name and true job. This is
accepted and stated openly: it tells an authority the same thing the crew manifest does at round start (someone
claiming a job with a forged ID is not on it), and it keeps listing crew who died, went to cryo or took a ghost role,
so a name leaving the list never signals anything.

Refusals (each with its own short message to the giver; the messages say nothing about antagonists or about what
another player is doing now), in the order they are checked:

- the round is not running, or is younger than 10 minutes;
- the giver is dead, a ghost, a cyborg or brain, or not in their own body; the giver has no authority;
- the receiver cannot receive (1.2), is the giver, or is outside the giver's department as it is now;
- the receiver joined less than 10 minutes ago;
- only with `moved_in_wait` on, which it is not as shipped (11.5): for a department head, the receiver was
  moved into the department less than 10 minutes ago;
- fewer than 5 living crew are connected;
- no such reason, or the note rule is not met;
- the amount is not between 1 and the limit, or it would take what this giver has given this person this round
  above the limit (an entry an admin later voids still uses its points for that round);
- merits only: this receiver gave the giver a merit in the last 72 hours.

### 1.4 Filing at round end, antagonist rounds

- Entries are **pending** during the round and visible as such to the receiver. At round end they are **filed** and
  count from then on. An admin showing the scoreboard early changes nothing.
- **Everything counts** (owner decision D7): an entry is filed whether or not its giver or its receiver was an
  antagonist that round. Nothing is struck.
- The mechanism for striking is still built and stays behind the setting `graveshift.merits.antag_rule`, which
  ships as `none`. If the owner ever sets it to `receiver` or `both`, an entry whose receiver (or whose giver or
  receiver) held an antagonist role at any moment of that round is **struck** at round end (kept in the ledger,
  worth nothing), nothing is shown as struck before the round has really ended, and a Station AI whose laws were
  changed is not treated as an antagonist (2.5). With the shipped value none of that ever happens.
- The round-end summary gets a section "Commendations this shift" listing filed merits (receiver, department, reason
  with the amount, as in "Teamwork +3", and the giver's job). Demerits are never listed publicly.
- Playtime and Goob's antagonist roll weighting are not touched: an antagonist round still counts toward hours.

### 1.5 Job gating

On from the first day (`graveshift.merits.gate` true, owner decision D2). Eleven jobs are gated (D3):

| Job | Needs | Playtime hours |
|---|---|---|
| Chief Engineer, Chief Medical Officer, Research Director, Head of Security, Quartermaster | standing 5 in their own department, and the command exam | none (D1) |
| Head of Personnel | total standing 8, and the command exam | none (D1) |
| Captain | total standing 12, and the command exam | none (D1) |
| Warden | standing 3 in Security | as today |
| Atmospheric Technician | standing 3 in Engineering | as today |
| Chemist | standing 3 in Medical | as today |
| Salvage Specialist | standing 3 in Cargo | as today |

"Merits only" (D1) covers the seven command jobs: their hour requirements are dropped (how: 3.1), and the one
requirement they have that is not about hours (no Felinids) stays. The four senior jobs keep the hours they need
today on top of the standing, and every other job unlocks by hours exactly as before.

Locked jobs show the reason in the lobby job list and the late-join menu, for example "Needs a standing of 5 in
Engineering (you have 2)." or "Pass the command exam first." Every other job, every antagonist role and every ghost
role is unaffected.

Safety valve: a gated job is open to everyone (any hours it has still apply) while fewer than 3 accounts on the
server qualify for it. To qualify for a senior job is to have the standing; to qualify for a command job is to have
the standing **and** a passed command exam (2.18). This breaks the circle "heads need merits, merits need heads": on
a new or small server every gated job is open until 3 players have qualified for it, then it locks by itself for
everyone else, and it reopens if the pool ever shrinks below 3. The count is taken at every round start, and again
whenever an admin changes a record or a player passes the exam. Until the first count after a server start has
finished, every gated job is open.

### 1.6 Looking at the record

- PDA app "Service Record" on every crew PDA given out at spawn, the **Service Record** button on the lobby screen
  (owner decision, 2026-12-22; 11.2 item 17), and the console command `merits` (works in the lobby, as a ghost, as
  a borg; the lobby button runs it). All show the same thing for whoever is looking: **My record** (standing per department,
  total, progress toward each gated job, the last 50 entries with date, department, amount, reason, note, giver's name
  and job, and state: pending, filed, struck, lapsed, voided; when the player has a department this round, a first
  line says which department their entries count toward and, if they were moved, where from) and, for authorities
  in a running round, **Crew records** (1.2, 1.3).
  Everyone also has the tab **Command exam** (2.18); an audit inspector has the tab **Audit** (2.17).
- A borrowed or stolen PDA shows the borrower's own record, never the PDA owner's. Besides the player and the
  admins, only an authority who may record for the player can read their record, and only the part of 1.2.

### 1.7 Edge cases

| Case | Behaviour |
|---|---|
| No heads on station | Only Captain, Head of Personnel and AI can issue. With none of them, nobody can; nothing else breaks. Hours keep working as today. |
| Low population | Issuing is closed below 5 living connected crew. Viewing still works. |
| Ghosts, dead crew | A dead or ghosted **receiver** can still be given an entry (it was earned alive). A dead or ghosted **giver** cannot issue. |
| Dead crew member who took a ghost role | Still in the list and can still be given an entry for their crew character; it is stored against their account. (The game detaches the account from the old crew mind when the player enters a new one, `Content.Server/Mind/MindSystem.cs:348-363`, but keeps the original owner, `:369`; the receiver's account is read from either.) |
| SSD or disconnected receiver | Allowed (this is what "Abandoned post" is for). The entry is written to the database at once; the chat line is skipped. |
| Crew mind deleted (admin wipe, respawn) | Not in the list any more. |
| Clones | Cloning keeps the same mind, so job, authority and record follow the clone. |
| Disguises, stolen or edited ID cards | No effect on authority: it comes from the job the mind joined as. An in-round promotion at the ID console grants no authority. A job preset of another department written to the card a character spawned with does move that character's department for the rest of the round (1.2). |
| Mind swap | Authority follows the mind into the new body: a head whose mind was swapped into another body keeps issuing from there, and whoever now sits in the head's old body gains nothing. |
| Admin or other player controlling a body temporarily | A mind that is visiting another entity cannot issue. |
| Head turned into a cyborg, or brain in a man-machine interface | Nothing removes the job from the mind (the only code that removes a job role is an admin command, `Content.Server/Roles/RemoveRoleCommand.cs:48`), so the feature checks the body: a mind whose job is an ordinary crew job and whose body is a cyborg chassis or a borg brain neither issues nor receives. A bare organic brain outside a body was not checked by reading; the play test covers it. |
| Station AI with changed laws | Keeps its authority; its entries count like any other (1.4). |
| Antagonist rounds | Everything counts (1.4, D7). |
| Round ends, server restarts without a round end, crash | Round end files. A forced restart files during cleanup. After a crash the leftover entries are filed at the next round start; until then they count for nothing. (Only if `antag_rule` is ever switched on: the antagonist rule is applied in all three cases, after a crash through a mark written to the database, invisibly to players, the moment a party to a pending entry became an antagonist.) |
| An admin shows the round-end scoreboard mid-round | Nothing is filed or struck and nothing is added to that scoreboard. |
| Receiver has no stored player row (guest without a fixed id) | The entry cannot be stored; the giver is told and the points are given back. |
| Several game servers on one database | Supported: a server only ever resolves leftover entries of its own earlier rounds, and pending entries never count anywhere. |
| Admin as giver | Admins use `merits_grant`, which is not limited and is logged. |

---

## 2. Architecture

Shape: a **ledger** (one table, insert-only apart from a status column), a **server manager** that caches each
connected player's rows, a **server system** that owns the rules of a round, a **server gate system** that only ever
removes jobs, and a **client system** that caches the player's own state and feeds one window control used by both the
PDA app and the standalone window. All traffic is owner-only networked entity events, the shape of Goob Achievements
(`Content.Goobstation.Shared/Achievements/AchievementEvents.cs:19-32`,
`Content.Goobstation.Server/Achievements/AchievementSystem.cs:83-86`). The PDA cartridge carries no state of its own.

Why this shape, from code read:

- A merit gate cannot be a `JobRequirement`: `Check` receives only the profile and the playtime dictionary, and the
  whole pipeline is switched off by `game.role_timers` (client: `CheckRoleRequirements`,
  `Content.Client/Players/PlayTimeTracking/JobRequirementsManager.cs:188-193`). `JobWhitelistSystem`
  (`Content.Server/Players/JobWhitelist/JobWhitelistSystem.cs:23-78`) is the template for a separate gate with its own
  switch.
- Cartridge UI state is per PDA and `CartridgeUiReadyEvent` has no actor (map), and a Goob edit stops a reopened app
  from getting a fresh ready event unless it is the crew manifest
  (`Content.Client/CartridgeLoader/CartridgeLoaderBoundUserInterface.cs:41-50`). Networked events carry the sender's
  session, so "my own record" needs no PDA plumbing and the same control serves the AI, which has no PDA.
- The database classes are partial classes in `Content.Server.Database` and `Content.Server`; partials cannot cross
  assemblies, so the database layer sits beside Goob's `*.Goob.cs` files. **This is a stated deviation from the folder
  convention.**

### 2.1 New files

C# - `Content.Goobstation.Shared/_GraveShift/Merits/` (namespace `Content.Goobstation.Shared._GraveShift.Merits`):

| File | Contents |
|---|---|
| `MeritCVars.cs` | `[CVarDefs] MeritCVars` (2.4) |
| `MeritRulesPrototype.cs` | `MeritRulesPrototype`, `MeritJobGate` (2.5) |
| `MeritAssignEvents.cs` | `IdCardJobWrittenEvent`, raised by the ID card console (2.6, 2.9.2) |
| `MeritEvents.cs` | Net events and their data records, `MeritEntryKind`, `MeritEntryStatus`, `MeritJobLockQueryEvent`, `MeritOpenRecordActionEvent` (2.6) |
| `MeritMath.cs` | Pure static helpers shared by both sides (2.7) |

C# - `Content.Goobstation.Server/_GraveShift/Merits/` (namespace `Content.Goobstation.Server._GraveShift.Merits`):

| File | Contents |
|---|---|
| `MeritManager.cs` | IoC manager: per-user cache, database calls (2.8) |
| `MeritSystem.cs` | Round rules: roster, issue, per-person limits, antagonist latch, filing, notices, state pushes, PDA install, AI action (2.9) |
| `MeritSystem.Viewing.cs` | Opening another crew member's record (2.9.1) |
| `MeritSystem.Reassignment.cs` | Department per mind: ID card console hook and the Assign control (2.9.2) |
| `MeritSystem.Watch.cs` | Admin alerts and the running round's numbers (2.9.3) |
| `MeritGateSystem.cs` | The three job-gate subscriptions (2.10) |
| `MeritCommands.cs` | `merits_show`, `merits_grant`, `merits_void`, `merits_stats`, `merits_given`, `merits_pairs` (2.12) |

C# - `Content.Goobstation.Client/_GraveShift/Merits/` (namespace `Content.Goobstation.Client._GraveShift.Merits`):

| File | Contents |
|---|---|
| `MeritClientSystem.cs` | Cached state, requests, lock query answer, window toggle (2.11) |
| `MeritRecordControl.xaml` + `.xaml.cs` | The control with its tabs: My record, Command exam, Audit, Crew records (2.11) |
| `MeritRecordWindow.cs` | `DefaultWindow` hosting the control |
| `MeritRecordUi.cs` | `UIFragment` for the PDA hosting the control |
| `MeritsCommand.cs` | Client console command `merits` |

Database (deviation, see above):

| File | Contents |
|---|---|
| `Content.Server.Database/Model.GraveShift.cs` | `partial class ServerDbContext` (DbSet, `GraveShiftOnModelCreating`), entity `MeritEntry` |
| `Content.Server/Database/ServerDbBase.GraveShift.cs` | Queries |
| `Content.Server/Database/ServerDbManager.GraveShift.cs` | `partial interface IServerDbManager` additions and wrappers |
| `Content.Server.Database/Migrations/Sqlite/<ts>_GraveShiftMerits.cs` + `.Designer.cs` | Sqlite migration |
| `Content.Server.Database/Migrations/Postgres/<ts>_GraveShiftMerits.cs` + `.Designer.cs` | Postgres migration |

Data:

| File | Contents |
|---|---|
| `Resources/Prototypes/_GraveShift/Merits/rules.yml` | `meritRules` `Default` |
| `Resources/Prototypes/_GraveShift/Merits/cartridge.yml` | `MeritRecordCartridge`, `ActionMeritsOpenRecord` |
| `Resources/Prototypes/_GraveShift/Roles/requirement_overrides.yml` | `jobRequirementOverride` `GraveShiftMeritHeads` (inert unless named by a CVar; 3.1) |
| `Resources/Prototypes/_GraveShift/Guidebook/merits.yml` | `guideEntry` `ServiceRecord` |
| `Resources/Locale/en-US/_GraveShift/merits/merits.ftl` | All text |
| `Resources/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml` | Guidebook page |

Tests - `Content.IntegrationTests/Tests/_GraveShift/Merits/`: `MeritRulesPrototypeTest.cs`, `MeritMathTest.cs`,
`MeritIssueTest.cs` (also holds the abstract `MeritGameTest`), `MeritGateTest.cs`, `MeritClientTest.cs`,
`MeritCommandTest.cs`, `MeritDatabaseTest.cs`.

The files of the two extras are listed with them: department audit in 2.17.6 (7 new files and one more test file),
command exam in 2.18.7 (4 new files and one more test file). Both also add to files of this table; those additions
are named there.

Every new hand-written file starts with the SPDX header in the form its type needs. Generated migration files carry
none (the existing ones do not).

### 2.2 Existing files touched (each edit marked `GraveShift`)

| File | Exact edit | Why |
|---|---|---|
| `Content.Server.Database/Model.cs`, line 319 (`GoobOnModelCreating(modelBuilder); // Goob`) | Add the next line: `GraveShiftOnModelCreating(modelBuilder); // GraveShift - merits ledger` | Hook for the new partial |
| `Content.Goobstation.Server/IoC/ServerGoobContentIoC.cs`, inside `Register()` (lines 22-29) | Add `instance.Register<MeritManager>(); // GraveShift` and the `using` | Same bare registration as `AchievementManager` (line 24); `IPostInjectInit` does the rest |
| `Content.Client/Players/PlayTimeTracking/JobRequirementsManager.cs`, method `IsAllowed(JobPrototype job, ...)`, between the `CheckRoleRequirements` block (lines 153-155) and `return true;` (line 157) | Add: `// GraveShift - merits gate` / `var meritLock = new MeritJobLockQueryEvent(job.ID);` / `_entManager.EventBus.RaiseEvent(EventSource.Local, ref meritLock);` / `if (meritLock.Reason != null) { reason = meritLock.Reason; return false; }` plus `using Content.Goobstation.Shared._GraveShift.Merits;` | Lock reason in lobby and late-join. `Content.Client` already references `Content.Goobstation.Shared` (`Content.Client/Content.Client.csproj:23`); the by-ref broadcast overload is `RaiseEvent<T>(EventSource, ref T)` (`RobustToolbox/Robust.Shared/GameObjects/EntityEventBus.Broadcast.cs:70`). Hours are checked first, so a new player still sees the hours reason. |
| Same file, after the `Updated` event (line 36) | Add `public void NotifyUpdated() => Updated?.Invoke(); // GraveShift - lets the merits client refresh job lists` | `Updated` is what the late-join menu and lobby rebuild on (map: `LateJoinGui.cs:67`, `LobbyUIController.cs:70`); an event can only be invoked from inside its class |
| `Content.Shared.Database/LogType.cs`, after `Paint = 10006, // Goobstation` (line 525) | Add `/// <summary>Merits and demerits issued, filed, struck, granted or voided.</summary>` / `GraveShiftMerits = 20001, // GraveShift` | Own admin-log type. 20001 opens a GraveShift range clear of Goob's 10001-10006. Values are never reused (file line 5). |
| `Content.Client/Lobby/UI/LobbyGui.xaml`, inside `HeaderContainer`, between the `ServerName` label and `LinksButton` | Add a comment line `<!-- GraveShift: opens the Service Record ... -->` and `<cc:CommandButton Name="ServiceRecordButton" Access="Public" Command="merits" Text="{Loc 'merits-lobby-button'}" ToolTip="{Loc 'merits-lobby-button-tooltip'}" StyleClasses="HullPlate" />` | Lobby button for the Service Record (owner decision, 9.1 item 20; 11.2 item 17). It runs the `merits` console command, so there is no second code path and no code-behind. |
| `Resources/Prototypes/Guidebook/command.yml`, `children:` of `Command` (today one child, `StationGoals`) | Add `  - ServiceRecord # GraveShift` | Registers the page |
| `Resources/Prototypes/GameRules/events.yml`, `BasicCalmEventsTable`, after the station-goal selector (lines 39-40) | Add `    - !type:NestedSelector # GraveShift - department audit` / `      tableId: MeritAuditEventsTable` | Module B (2.17): lets the event schedulers pick the audit |
| `Resources/Prototypes/GameRules/roundstart.yml`, the table that already nests `StationGoalEventsTable` (lines 504-505) | The same two lines | Module B: the same for the dynamic preset. As for the station goal, never the table inside `DynamicRule` (`Resources/Prototypes/_GraveShift/GameRules/station_goals.yml:3-6`) |
| `Content.Server/Access/Systems/IdCardConsoleSystem.cs`, method `TryWriteToTargetId` (added 2026-12-22, 11.3) | Two blocks marked `GraveShift`: before the job is looked up, remember the job the card stood for (the station record's job, else the job stored on the card, else none); after the job is written to the record or the card and before the access checks, raise `IdCardJobWrittenEvent(card, previousJob, newJob, actor)` | The service record follows a job change made at the console (2.9.2). The console knows nothing about merits; the access checks can return although the job is already written, hence the position |
| `Content.Server.Database/Migrations/Sqlite/SqliteServerDbContextModelSnapshot.cs` and `.../Postgres/PostgresServerDbContextModelSnapshot.cs` | Two inserted blocks each (2.3) | Written by the migration tool |

No official job YAML, no PDA YAML, no silicon YAML and no map file is edited. "Merits only" (D1) needs no edit to
an existing file either: the default of `game.role_timer_override` is changed from our own code (2.8, 3.1).

### 2.3 Database

**Entity** (`Model.GraveShift.cs`, copying the attribute style of `Content.Server.Database/Model.Goob.cs:27-45`):

```csharp
public abstract partial class ServerDbContext
{
    public DbSet<MeritEntry> MeritEntry { get; set; } = default!;

    private static void GraveShiftOnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MeritEntry>()
            .HasOne(e => e.Receiver)
            .WithMany()
            .HasForeignKey(e => e.ReceiverUserId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

[Table("gs_merit_entry")]
[Index(nameof(ReceiverUserId))]
[Index(nameof(GiverUserId), nameof(IssuedAt))]
[Index(nameof(RoundId), nameof(Status))]
public sealed class MeritEntry
{
    [Key] public int Id { get; set; }
    [Required, ForeignKey("Receiver")] public Guid ReceiverUserId { get; set; }
    public Player Receiver { get; set; } = default!;
    public Guid? GiverUserId { get; set; }                       // plain column, no FK; null = admin or system
    [Required, StringLength(64)] public string Department { get; set; } = default!;
    public int Amount { get; set; }
    public int Kind { get; set; }                                // MeritEntryKind
    public int Status { get; set; }                              // MeritEntryStatus
    [Required, StringLength(64)] public string ReasonId { get; set; } = default!;
    [StringLength(200)] public string? Note { get; set; }
    [StringLength(64)] public string? GiverName { get; set; }     // character name at the time
    [StringLength(64)] public string? GiverJob { get; set; }      // job prototype id at the time
    [StringLength(64)] public string? ReceiverName { get; set; }  // character name at the time
    public int RoundId { get; set; }                             // plain column, no FK; can be 0
    public DateTime IssuedAt { get; set; }                       // always DateTime.UtcNow
}
```

`Kind` and `Status` are plain `int` because `Content.Server.Database` references only `Content.Shared.Database`
(`Content.Server.Database/Content.Server.Database.csproj:25`); the enums live in `MeritEvents.cs` and are cast.
The giver has no foreign key so that erasing a giver's player row never deletes other players' history; the receiver's
rows go with the receiver.

**Queries** (`ServerDbBase.GraveShift.cs`, copying `Content.Server/Database/ServerDbBase.Goob.cs:11-68`:
`await using var db = await GetDb(cancel)`, `AsNoTracking`, `NormalizeDatabaseTime` on every `IssuedAt` read,
`ExecuteUpdateAsync` for status changes). No `Task.Run` or delays inside: the test pool runs the database
synchronously (`Content.Server/Database/ServerDbManager.cs:1339-1375`; on a real server every call goes through
`Task.Run`, `:1346`, so nothing may assume a call has finished when it returns).

"Open" below means status Pending or Flagged (2.6).

| Method | Does |
|---|---|
| `Task<List<MeritEntry>> GetMeritEntriesAsync(NetUserId receiver, CancellationToken cancel)` | All rows received by the user, newest first |
| `Task<List<MeritEntry>> GetMeritEntriesGivenAsync(NetUserId giver, DateTime since, CancellationToken cancel)` | Rows the user gave since a time (for the admin watch window: the pair alert and the pair count in the log line; no limit reads it) |
| `Task<MeritEntry?> GetMeritEntryAsync(int id)` | One row (admin) |
| `Task<int?> AddMeritEntryAsync(MeritEntry entry)` | First `await db.DbContext.Player.AnyAsync(p => p.UserId == entry.ReceiverUserId)`; when false return `null` without touching the table. Otherwise `Add`, `SaveChangesAsync`, return the new id. A `try/catch (DbUpdateException)` around the save returns `null` as a last resort only; the normal "no player row" path never reaches it. |
| `Task SettleMeritEntriesAsync(int roundId, IReadOnlyCollection<int> struckIds)` | Open rows of the round: ids in the list become Struck, the rest Filed (two `ExecuteUpdateAsync` calls, struck first) |
| `Task<List<(int Id, int Status)>> FileStaleMeritEntriesAsync(int serverId, int currentRoundId)` | Leftovers of this server's earlier rounds: open rows whose `RoundId` is lower than `currentRoundId` **and** belongs to a `Round` row with that `ServerId` (`Content.Server.Database/Model.cs:730-745`). Pending becomes Filed, Flagged becomes Struck. Returns the changed ids with their new status. Rows of other servers and rows with no round row are left alone. |
| `Task<bool> SetMeritEntryStatusAsync(int id, int status)` | Admin void / restore; also used to flag one row |
| `Task<List<(Guid User, string Department, int Sum)>> GetMeritStandingSumsAsync(DateTime demeritCutoff, CancellationToken cancel)` | Filed standing per user and department (for `merits_stats` and the gate's safety valve); demerits older than the cutoff are left out. Only rows of kind Award, AdminGrant or Audit are summed (exam rows carry the department text `Command` and amount 0 and must not appear). The floor is applied by the caller. |
| `Task<List<Guid>> GetMeritExamPassersAsync(CancellationToken cancel)` | Module C: the distinct receivers that have a row with kind Exam, `ReasonId == "ExamPassed"` and status Filed (for the safety valve's count) |

Why the existence check instead of catching the failed insert: Entity Framework logs a failed command and a failed
save at Error level itself, and this repository forwards those to the `db.ef` sawmill at Error
(`ServerDbManager.cs:1482-1498`). That would fail the test pool (failure level Warning,
`Content.IntegrationTests/Pair/TestPair.cs:90`) and write Error lines in production. It also removes any dependence
on SQLite enforcing the foreign key on the hand-opened in-memory connection (`ServerDbManager.cs:1433-1437`), which
was not confirmed by reading.

The two extras add no table and no column: the audit writes ordinary rows of kind Audit, and the exam stores passes
and fails as rows of kind Exam (2.18.4). The migration below is therefore the only one.

`ServerDbManager.GraveShift.cs` adds the same nine to `partial interface IServerDbManager` and wraps each as
`Content.Server/Database/ServerDbManager.Goob.cs:18-34` does (`DbReadOpsMetric.Inc()` or `DbWriteOpsMetric.Inc()`,
then `RunDbCommand(() => _db.X(...))`). Nothing is needed in `ServerDbSqlite.cs` or `ServerDbPostgres.cs` (map).

**Migrations.** Name `GraveShiftMerits`; timestamps must sort after each folder's own newest migration:
`20261011201401_Achievements` in `Migrations/Sqlite/` and `20261011201409_Achievements` in `Migrations/Postgres/`
(listing read). A hand-written migration must be named after its own folder's predecessor and its Designer must carry
the matching `[Migration("<timestamp>_GraveShiftMerits")]` id (form at
`Content.Server.Database/Migrations/Sqlite/20261011201401_Achievements.Designer.cs:13-15`). Generate with the house
script from inside `Content.Server.Database/`:
`./add-migration.ps1 GraveShiftMerits` (it runs `dotnet ef migrations add` for `SqliteServerDbContext` then
`PostgresServerDbContext`; file read). It writes the four migration files and edits both snapshots. Review the diff:
the snapshots are already hand-merged (map), so the tool may also emit unrelated differences; keep only the
`gs_merit_entry` parts and report anything else to the owner.

Expected `Up` body, Sqlite (types and annotation style from
`Content.Server.Database/Migrations/Sqlite/20261011201401_Achievements.cs:14-46`):

```csharp
migrationBuilder.CreateTable(
    name: "gs_merit_entry",
    columns: table => new
    {
        gs_merit_entry_id = table.Column<int>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
        receiver_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
        giver_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
        department = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
        amount = table.Column<int>(type: "INTEGER", nullable: false),
        kind = table.Column<int>(type: "INTEGER", nullable: false),
        status = table.Column<int>(type: "INTEGER", nullable: false),
        reason_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
        note = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
        giver_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
        giver_job = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
        receiver_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
        round_id = table.Column<int>(type: "INTEGER", nullable: false),
        issued_at = table.Column<DateTime>(type: "TEXT", nullable: false)
    },
    constraints: table =>
    {
        table.PrimaryKey("PK_gs_merit_entry", x => x.gs_merit_entry_id);
        table.ForeignKey(
            name: "FK_gs_merit_entry_player_receiver_user_id",
            column: x => x.receiver_user_id,
            principalTable: "player",
            principalColumn: "user_id",
            onDelete: ReferentialAction.Cascade);
    });
// plus CreateIndex: IX_gs_merit_entry_receiver_user_id (receiver_user_id),
// IX_gs_merit_entry_giver_user_id_issued_at (giver_user_id, issued_at),
// IX_gs_merit_entry_round_id_status (round_id, status). Down: DropTable.
```

Postgres is the same with the type map of `.../Postgres/20261011201409_Achievements.cs:15-47`: `integer`, `uuid`,
`character varying(64)` / `character varying(200)`, `timestamp with time zone`, the id column annotated
`.Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn)`, and the extra
`using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;`. The names above are what the repository's snake-case naming
produced for Achievements; take the generator's output as the truth if it differs.

Each snapshot gains an entity block in alphabetical entity order (`Content.Server.Database.MeritEntry`, after
the tool decides the exact position) and a
relationship block in the second half, in the shape of the Achievements blocks
(`SqliteServerDbContextModelSnapshot.cs:20-55` and `:1894-1905`; Postgres positions per map `:29-66`, `:1989-2000`).

If `dotnet ef` is not available: hand-write the two migration `.cs` files from the bodies above, add the two blocks to
each snapshot by copying the Achievements blocks and substituting properties, and make each `.Designer.cs` a copy of
its updated snapshot with the Designer header of the Achievements Designer.

**What checks the result.** A snapshot that does not match the model is not a quiet drift here. Neither context
silences Entity Framework's pending-model-changes warning (`Content.Server.Database/ModelPostgres.cs:23-30` and
`ModelSqlite.cs:31-38` ignore two unrelated warnings only), the project is on EF Core 10
(`Directory.Packages.props:14-20`), and both engines migrate at startup
(`Content.Server/Database/ServerDbPostgres.cs:44-55`, `ServerDbSqlite.cs:53-70`). On that version a mismatch makes
the migrate call fail, so the startup task faults and every database call fails with it (EF behaviour stated from
knowledge of the library, not from a file here; the tests below make it visible either way).

- Sqlite: `ServerDbSqliteTests.TestNoPendingDatabaseChanges`
  (`Content.IntegrationTests/Tests/Preferences/ServerDbSqliteTests.cs:112-120`). The whole fixture builds its own
  database with `snapshot: false` (`:64-73`), which calls `Migrate()`, so it runs every Sqlite migration from an empty
  database and **every** case in it is red between plan steps 2 and 3, not only that one.
- Postgres: new test `MeritDatabaseTest.PostgresSnapshotMatchesModel` (5.7). It builds
  `new PostgresServerDbContext(new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql("Server=localhost").Options)`,
  the same options the design-time factory uses (`Content.Server.Database/DesignTimeContextFactories.cs:13-20`), and
  asserts `Database.HasPendingModelChanges()` is false (the call the Sqlite test reaches through
  `Content.Server/Database/ServerDbBase.cs:2321-2324`). It compares model and snapshot and should need no connection;
  confirm that at its first run. Run it once **before** step 2: if it is already red on the untouched tree, stop and
  tell the owner, because that is an existing fault and not ours to paper over.

### 2.4 CVars (`MeritCVars`)

In `Content.Goobstation.Shared` like `StationGoalCVars`
(`Content.Goobstation.Shared/_GraveShift/StationGoals/StationGoalCVars.cs:10-18`). Two must reach the client, so they
are `CVar.SERVER | CVar.REPLICATED` like `game.role_whitelist` (map: `CCVars.Game.cs:139-158`); the rest are
`CVar.SERVERONLY`.

| CVar | Default | Flags | Meaning |
|---|---|---|---|
| `graveshift.merits.enabled` | `true` | replicated | Master switch: issuing, notices, PDA install, state. Off = feature inert, records kept. |
| `graveshift.merits.gate` | `true` (D2) | replicated | Whether standing (and, for command jobs, the exam) locks the jobs listed in the rules prototype |
| `graveshift.merits.replace_hours` | `true` (D1) | server | Read once at server start: when true and `game.role_timer_override` is empty, its default becomes `GraveShiftMeritHeads`, which drops the hour requirements of the seven command jobs (2.8, 3.1) |
| `graveshift.merits.note_mode` | `"optional"` | replicated | `off`, `optional`, `required` (required = at least 10 characters) |
| `graveshift.merits.antag_rule` | `"none"` (D7) | server | `none`, `receiver`, `both`: whose antagonist round strikes an entry. `none` = everything counts |
| `graveshift.merits.min_crew` | `5` | server | Living connected crew needed to issue |
| `graveshift.merits.min_round_minutes` | `10` | server | Round age, and receiver's time since joining, needed to issue |
| `graveshift.merits.per_receiver_merits` | `3` | server | Most merit points one giver account may record for one receiver account in a round. Read as 0 to 10; 0 = nobody can record merits |
| `graveshift.merits.per_receiver_demerits` | `3` | server | The same for demerit points |
| `graveshift.merits.watch_window_days` | `7` | server | How far back a connected giver's own entries are kept in memory, for the pair alert and `merits_given`. Limits nothing |
| `graveshift.merits.watch_pair_merits` | `9` | server | Admin alert: one giver has given one account this many merit points inside the window (0 = off) |
| `graveshift.merits.watch_round_demerits` | `9` | server | Admin alert: one giver's demerit points this round reach this (0 = off) |
| `graveshift.merits.watch_receiver_merits` | `9` | server | Admin alert: one account's merit points this round, from all givers, reach this (0 = off) |
| `graveshift.merits.watch_round_moves` | `6` | server | Admin alert: one player has moved people between departments this many times this round (0 = off) |
| `graveshift.merits.hard_floor` | `false` | server | Question Q2 (11.3), answered 2026-12-22: the floor is display only, so this stays off. When true, a demerit that would take the receiver's sum in that department below the floor is refused |
| `graveshift.merits.console_demotes` | `true` | server | Question Q3, answered 2026-12-22 (11.5; it was `false` until then): a head whose own spawn card is rewritten to another job at the ID card console loses authority (recording, opening records, assigning) until it is written back to the job they joined as. When false, authority follows the joined job whatever the card says |
| `graveshift.merits.moved_in_wait` | `false` | server | Question Q6, answered 2026-12-22 (11.5; it was `true` until then): no wait. When true, a department head waits `min_round_minutes` before recording for someone moved into their department |
| `graveshift.merits.reciprocal_hours` | `72` | server | A merit is refused if the receiver gave the giver one this recently (0 = off) |
| `graveshift.merits.demerit_lapse_days` | `30` | server | Demerits older than this stop counting (0 = never lapse) |
| `graveshift.merits.standing_floor` | `-3` | server | Lowest value one department's standing can read |
| `graveshift.merits.gate_min_qualified` | `3` | server | Safety valve: a gated job is open while fewer accounts than this meet its requirement (0 = valve off) |
| `graveshift.merits.roundend_summary` | `true` | server | Whether filed merits are listed at round end |

| `graveshift.merits.exam_required` | `true` (D8) | server | Module C: whether a passed command exam is part of qualifying for the gates marked `exam` (2.18) |
| `graveshift.merits.exam_retry_minutes` | `30` | server | Module C: wait after a failed attempt (0 = none) |
| `graveshift.merits.audit_enabled` | `true` (D8) | server | Module B: whether the audit event does anything when a scheduler picks it (2.17). The admin command works either way. |
| `graveshift.merits.audit_min_department_crew` | `3` | server | Module B: living connected crew a department needs to be audited |
| `graveshift.merits.audit_wait_minutes` | `10` | server | Module B: how long the inspector ghost role stays on offer |
| `graveshift.merits.audit_min_minutes` | `15` | server | Module B: time on station before the inspector may commend or reprimand |

The defaults in code are the owner's answers, so a server with no merit lines in its config runs as decided:
`gate` true (D2), `replace_hours` true (D1), `antag_rule` `none` (D7), `min_crew` 5 (D5), the limits that
replaced D4 and D6 (`per_receiver_merits` 3, `per_receiver_demerits` 3), and both extras on (D8). The four settings
of D4 (`receiver_round_cap`, `pair_window_days`, `pair_window_merits`, `pair_window_demerits`) were **deleted**,
not switched off. A server config file that still names one is harmless as far as the engine's code reads: an
unknown name is stored as an unregistered value that nothing reads
(`RobustToolbox/Robust.Shared/Configuration/ConfigurationManager.cs`). That was read, not tried on a running
server. The two limits are read when an entry is recorded, so a change mid-round applies at once, and a change
re-sends state to everyone; wherever "left" is shown it is `max(0, limit - given)`. Why `gate` can be true in code without changing how the integration test pool and `JobTest` behave: a test
server's database is empty, so fewer than `gate_min_qualified` accounts qualify for every gate and the safety valve
holds all of them open (2.10); before the first count has finished everything is open as well. Tests that want a
real lock switch the valve off in their body (5.4). The floor is applied on the server only; clients receive
finished numbers. The exam and audit CVars are server-only: what the client needs of them arrives in
`MeritStateEvent` (2.6).

### 2.5 Rules prototype

```csharp
[Prototype]                                              // kind: meritRules
public sealed partial class MeritRulesPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public List<ProtoId<DepartmentPrototype>> Departments = new();
    [DataField] public Dictionary<ProtoId<JobPrototype>, List<ProtoId<DepartmentPrototype>>> Heads = new();
    [DataField] public List<ProtoId<JobPrototype>> StationWide = new();
    [DataField] public List<ProtoId<JobPrototype>> Assigners = new();   // who gets the Assign department control
    [DataField] public List<MeritJobGate> Gates = new();
    [DataField] public List<string> MeritReasons = new();
    [DataField] public List<string> DemeritReasons = new();
    [DataField] public List<ProtoId<JobPrototype>> ActionJobs = new();
    [DataField] public List<EntProtoId> IgnoredAntagRoles = new();   // mind role prototypes the antagonist latch skips
    [DataField] public List<ProtoId<DepartmentPrototype>> AuditDepartments = new();   // module B (2.17)
}
[DataDefinition] public sealed partial class MeritJobGate
{
    [DataField(required: true)] public ProtoId<JobPrototype> Job;
    [DataField] public ProtoId<DepartmentPrototype>? Department;   // null = total over all departments
    [DataField(required: true)] public int Standing;
    [DataField] public bool Exam;                                  // module C: qualifying also needs a passed command exam
}
```

The kind is shared (the client needs gates and reasons), so no client `RegisterIgnore` is needed (compare the
server-only `achievement` kind, `Content.Goobstation.Client/Entry/EntryPoint.cs:28`). Code reads the single instance
`Default` through a `ProtoId<MeritRulesPrototype>` constant in `MeritMath`.

`Resources/Prototypes/_GraveShift/Merits/rules.yml` (job and department ids verified in
`Resources/Prototypes/Roles/Jobs/departments.yml`; `StationAi` in its Silicon list):

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later
- type: meritRules
  id: Default
  departments: [ Cargo, Civilian, Engineering, Medical, Science, Security, Service ]
  heads:
    ChiefEngineer: [ Engineering ]
    ChiefMedicalOfficer: [ Medical ]
    ResearchDirector: [ Science ]
    HeadOfSecurity: [ Security ]
    Quartermaster: [ Cargo ]
    HeadOfPersonnel: [ Service, Civilian ]
  stationWide: [ Captain, HeadOfPersonnel, StationAi ]
  # Who gets the Assign department control. Department heads never do.
  assigners: [ Captain, HeadOfPersonnel, StationAi ]
  gates:
  # Question Q1, answered by the owner on 2026-12-22: the thresholds stay 3 / 5 / 8 / 12.
  # Command (owner decision D3: 5 / 8 / 12), each also needs the command exam (D8)
  - { job: ChiefEngineer, department: Engineering, standing: 5, exam: true }
  - { job: ChiefMedicalOfficer, department: Medical, standing: 5, exam: true }
  - { job: ResearchDirector, department: Science, standing: 5, exam: true }
  - { job: HeadOfSecurity, department: Security, standing: 5, exam: true }
  - { job: Quartermaster, department: Cargo, standing: 5, exam: true }
  - { job: HeadOfPersonnel, standing: 8, exam: true }
  - { job: Captain, standing: 12, exam: true }
  # Senior roles (D3: 3 in their own department); they keep their playtime requirements
  - { job: Warden, department: Security, standing: 3 }
  - { job: AtmosphericTechnician, department: Engineering, standing: 3 }
  - { job: Chemist, department: Medical, standing: 3 }
  - { job: SalvageSpecialist, department: Cargo, standing: 3 }
  meritReasons: [ ExemplaryWork, AboveAndBeyond, Teamwork, LifeSaved ]
  demeritReasons: [ Negligence, Insubordination, Misconduct, AbandonedPost ]
  actionJobs: [ StationAi ]
  ignoredAntagRoles: [ MindRoleSubvertedSilicon ]
  auditDepartments: [ Cargo, Engineering, Medical, Science, Security, Service ]
```

The four senior job ids and their departments were verified for this revision: `Warden`
(`Resources/Prototypes/Roles/Jobs/Security/warden.yml:4`) is listed only under `Security`
(`Resources/Prototypes/Roles/Jobs/departments.yml:101-113`), `AtmosphericTechnician`
(`Jobs/Engineering/atmospheric_technician.yml:4`) only under `Engineering` (`departments.yml:65-73`), `Chemist`
(`Jobs/Medical/chemist.yml:4`) only under `Medical` (`:76-87`) and `SalvageSpecialist`
(`Jobs/Cargo/salvage_specialist.yml:4`) only under `Cargo` (`:4-12`); none of the four is in `Command`, which is the
only one of these departments marked `primary: false` (`:45-50`), so each has exactly one department and it is its
primary one. Their existing requirements are playtime only, plus the Felinid rule on the Warden
(`warden.yml:8-21`, `atmospheric_technician.yml:8-11`, `chemist.yml:8-11`, `salvage_specialist.yml:8-11`), and are
left untouched.

`MindRoleSubvertedSilicon` (`Resources/Prototypes/Roles/MindRoles/mind_roles.yml:125-135`) inherits `antag: true`
from `BaseMindRoleAntag` (`:11-20`) and is added to any silicon whose laws are changed by emag, ion storm or a
subverted law provider (`Content.Server/Silicons/Laws/SiliconLawSystem.cs:124-131, 178-195, 229-235`;
`Content.Shared/Silicons/Laws/SharedSiliconLawSystem.cs:78-79`). The list matters only when `antag_rule` is not
`none`, which it is by default (D7): with the rule switched on and without this list, a random ion storm would
strike everything the AI recorded that round.

`auditDepartments` leaves out Civilian on purpose: Passengers and Visitors are not a department anyone runs.

A job in `stationWide` uses the station-wide scope even if it is also a key of `heads` (Head of Personnel). A job
that is a key of `heads` or listed in `stationWide` can receive only from a station-wide giver, and is never moved
to another department (1.2).

The prototype has no budgets any more (`MeritBudget`, `headBudget`, `stationWideBudget` and `budgetOverrides` were
deleted on 2026-12-22, 11.3): how many points a giver may record is the two settings of 2.4. `assigners` is kept
apart from `stationWide` so that the two lists can differ later.

### 2.6 Events and data (`MeritEvents.cs`)

```csharp
public enum MeritEntryKind : byte { Award = 0, AdminGrant = 1, Audit = 2, Exam = 3 }   // Audit, Exam: modules B and C
public enum MeritEntryStatus : byte { Pending = 0, Filed = 1, Struck = 2, Voided = 3, Flagged = 4 }
// Flagged = pending, and a party to it became an antagonist this round. Server and database only: every
// MeritEntryData sent to a client carries Pending instead, so the mark reveals nothing during the round.

[Serializable, NetSerializable]
public sealed record MeritEntryData(int Id, string Department, int Amount, MeritEntryKind Kind,
    MeritEntryStatus Status, bool Lapsed, string ReasonId, string? Note, string? GiverName, string? GiverJob,
    int RoundId, DateTime IssuedAt);

[Serializable, NetSerializable]
public sealed record MeritRosterEntry(int Token, string Name, string JobId, string Department,
    string? MovedFrom,                       // home department when the person is assigned elsewhere, else null
    int MeritsGiven, int DemeritsGiven);     // by this viewer's account, this round

[Serializable, NetSerializable]
public sealed record MeritAuthorityData(bool StationWide, List<string> Departments,
    int MeritLimit, int DemeritLimit,        // the two settings, clamped to 0..10
    bool CanAssign,                          // the job is in rules.Assigners and the viewer is a fit giver
    List<MeritRosterEntry> Roster);

[Serializable, NetSerializable] public sealed class MeritStateRequestEvent : EntityEventArgs;           // client -> server

[Serializable, NetSerializable]                                                                        // server -> owner
public sealed class MeritStateEvent(Dictionary<string, int> standing, List<MeritEntryData> history,
    MeritAuthorityData? authority, List<string> waivedGates, MeritExamData exam, MeritAuditData? audit = null,
    string? department = null, string? movedFrom = null) : EntityEventArgs { /* readonly fields */ }
// department: where the player's own entries go now (null in the lobby or without a tracked job);
// movedFrom: their home department when they are assigned elsewhere.

[Serializable, NetSerializable]                                                                        // client -> server
public sealed class MeritIssueRequestEvent(int token, bool demerit, string reasonId, string? note, int count = 1)
    : EntityEventArgs { ... }

// Opening another person's record (2.9.1)
[Serializable, NetSerializable] public sealed class MeritViewRequestEvent(int token) : EntityEventArgs { ... }   // client -> server
public enum MeritViewStatus : byte { Ok, Refused, Busy, Unavailable }
[Serializable, NetSerializable]
public sealed record MeritViewData(string Name, string JobId, string Department, string? MovedFrom,
    bool Full,                               // station-wide viewer: every department is in Standing
    Dictionary<string, int> Standing,        // floor applied; only the departments this viewer may see
    bool ExamPassed,
    List<MeritEntryData> History,            // filtered, then cut to 50, newest first; every Id is 0
    int MeritsGiven, int DemeritsGiven);     // by this viewer's account, this round
[Serializable, NetSerializable]                                                                        // server -> asker only
public sealed class MeritViewResultEvent(int token, MeritViewStatus status, MeritViewData? data) : EntityEventArgs { ... }

// Reassignment (2.9.2)
[Serializable, NetSerializable]                                                                        // client -> server
public sealed class MeritAssignRequestEvent(int token, string? department) : EntityEventArgs { ... }   // null = back home
[Serializable, NetSerializable]                                                                        // server -> assigner
public sealed class MeritAssignResultEvent(bool success, string message) : EntityEventArgs { ... }

// MeritAssignEvents.cs, raised by the ID card console (2.2, 2.9.2)
[ByRefEvent] public readonly record struct IdCardJobWrittenEvent(
    EntityUid Card, ProtoId<JobPrototype>? PreviousJob, ProtoId<JobPrototype> NewJob, EntityUid Actor);

[Serializable, NetSerializable]                                                                        // server -> giver
public sealed class MeritIssueResultEvent(bool success, string message) : EntityEventArgs { ... }

[Serializable, NetSerializable] public sealed class MeritOpenWindowEvent : EntityEventArgs;             // server -> one client

[ByRefEvent] public struct MeritJobLockQueryEvent(ProtoId<JobPrototype> job)                            // client-local
{ public readonly ProtoId<JobPrototype> Job = job; public FormattedMessage? Reason; }

public sealed partial class MeritOpenRecordActionEvent : InstantActionEvent;                            // action button
```

`Token` is an opaque number the server hands out per mind (a counter that is not reset between rounds, so a token
of an old round never names anyone in a later one), so account ids of other players are never sent. `history` is at most 50 entries, newest first; `standing` has one key per tracked department, floor
already applied. `waivedGates` lists the job ids whose gate the safety valve currently holds open (2.10).
`MeritIssueResultEvent.message` is already localised by the server.

The extras extend this file's `MeritStateEvent` with two more fields, both defined with their modules:
`MeritExamData Exam` (2.18.5; never null) and `MeritAuditData? Audit` (2.17.5; null for everyone but an inspector
with a running audit). The kinds `Audit` and `Exam` of `MeritEntryKind` above are the ones they write.

### 2.7 Shared helpers (`MeritMath`)

- `static int Standing(IEnumerable<(string Department, int Amount, MeritEntryKind Kind, MeritEntryStatus Status, DateTime IssuedAt)> rows, string department, DateTime nowUtc, int lapseDays, int floor)`:
  sums `Amount` over rows of that department where the kind is Award, AdminGrant or Audit, the status is **Filed**
  and the row has not lapsed, then returns `Math.Max(sum, floor)`. Pending and Flagged rows never count, whatever
  round they are from; leftovers of a crashed round are turned into Filed or Struck by the server at the next round
  start (2.9) and count only after that. A row has lapsed when `Amount < 0`, `lapseDays > 0` and
  `IssuedAt < nowUtc - lapseDays`.
- `static bool MeetsGate(MeritJobGate gate, IReadOnlyDictionary<string, int> standing, out int have)`: `have` is
  `standing[gate.Department]` (0 when missing) or, with no department, the sum of all values; true when
  `have >= gate.Standing`.
- `static bool TryGetGate(MeritRulesPrototype rules, ProtoId<JobPrototype> job, out MeritJobGate gate)`: first gate
  for that job.
- `const string RulesId = "Default"`.
- `const string HoursOverrideId = "GraveShiftMeritHeads"` (the `jobRequirementOverride` of 2.13; used by 2.8).
- `const string ExamDepartment = "Command"`, `const string ExamPassedReason = "ExamPassed"`,
  `const string ExamFailedReason = "ExamFailed"` (2.18.4).

### 2.8 `MeritManager` (server IoC manager)

`public sealed partial class MeritManager : IPostInjectInit`, dependencies written
`[Dependency] private IServerDbManager _db = default!;` (no `readonly`), plus `UserDbDataManager`, `ILogManager`,
`IConfigurationManager`, `ServerDbEntryManager` (for this server's database id,
`Content.Server/Database/ServerDbEntryManager.cs:31`; the game ticker uses the same property when it creates a round,
`Content.Server/GameTicking/ServerGameTicker.GamePreset.cs:251-255`). Copies `Content.Goobstation.Server/Achievements/AchievementManager.cs:28-68`.

State: `Dictionary<NetUserId, PlayerMerits> _players`, where `PlayerMerits` holds `List<MeritEntry> Received`
(newest first) and `List<MeritEntry> GivenRecent`.

| Member | Behaviour |
|---|---|
| `PostInject` | sawmill `merits`; `_userDb.AddOnLoadPlayer(Load)`, `AddOnFinishLoad(FinishLoad)`, `AddOnPlayerDisconnect(Drop)` (`Content.Server/Database/UserDbDataManager.cs:132-145`); then `ApplyHoursOverrideDefault()` |
| `ApplyHoursOverrideDefault()` | Owner decision D1. If `_cfg.GetCVar(MeritCVars.ReplaceHours)` and `_cfg.GetCVar(CCVars.GameRoleTimerOverride) == ""`: `_cfg.OverrideDefault(CCVars.GameRoleTimerOverride, MeritMath.HoursOverrideId)` (`RobustToolbox/Robust.Shared/Configuration/ConfigurationManager.cs:662-689`: it replaces the default only, so a value set in the server's config file, even an empty one, still wins, and it fires the value-changed callbacks when the effective value changes). Nothing else. See 3.1 for why this is the place. |
| `bool HasPassedExam(NetUserId)`, `DateTime? LastExamFail(NetUserId)` | Module C, from the cached `Received` rows: a row of kind Exam with status Filed and `ReasonId` `ExamPassed`; the newest `IssuedAt` among rows of kind Exam, status Filed, `ReasonId` `ExamFailed`. False / null when not loaded. |
| `Load(session, cancel)` | `GetMeritEntriesAsync` and `GetMeritEntriesGivenAsync(since = UtcNow - watch_window_days)`; `cancel.ThrowIfCancellationRequested()`; store. Empty results are normal. It must not throw for any data reason: an exception in a load callback disconnects the player (map: `UserDbDataManager.cs:93-103`). |
| `FinishLoad(session)` | `PlayerLoaded?.Invoke(session)` |
| `Drop(session)` | Remove from `_players`. Nothing to flush: every write went to the database when it happened. |
| `event Action<ICommonSession>? PlayerLoaded` | The system pushes the first state on it |
| `bool TryGetRows(NetUserId, out IReadOnlyList<MeritEntry> received)` | False when not loaded |
| `IReadOnlyList<MeritEntry> GetGivenRecent(NetUserId)` | Empty when not loaded |
| `Dictionary<string, int> GetStanding(NetUserId)` | One key per `rules.Departments`, through `MeritMath.Standing` with the floor; all zero when not loaded |
| `async Task<int?> AddEntry(MeritEntry entry)` | `await _db.AddMeritEntryAsync(entry)` inside try/catch (log at **Info**, never Warning or Error, and return `null`: any server warning fails an integration test). On success set `entry.Id`, insert at the head of the receiver's `Received` if loaded and of the giver's `GivenRecent` if loaded. |
| `Task Settle(int roundId, IReadOnlyCollection<int> struckIds)` | **Cache first, synchronously, before the first `await`:** every cached row of that round that is Pending or Flagged becomes Struck (id in the list) or Filed. Then the database call. After it returns, the same pass once more (it catches a player whose rows were loaded in between). Callers may therefore push state to clients immediately after calling it, without awaiting. |
| `Task<bool> SetStatus(int id, MeritEntryStatus status)` | Same order: the cached row (if any) is changed synchronously and its old status remembered, then the database call; if that returns false the cached row is put back. |
| `async Task<int> FileStale(int currentRoundId)` | `await _entry.ServerEntity` for the server id, `FileStaleMeritEntriesAsync(server.Id, currentRoundId)`, then apply each returned `(id, status)` to the cached row with that id. Returns the count. |
| `GetStandingSums(...)`, `GetExamPassers()`, `GetEntry(id)`, `GetEntriesOffline(NetUserId)` | Pass-throughs for the gate's count and the admin commands |

Why cache first: on a real server the database call runs on the thread pool (`ServerDbManager.cs:1346, 1359`), so a
caller that fires the call and then sends state would send the old state. The test pool hides this because calls
complete synchronously there (`Content.IntegrationTests/PoolManager.Cvars.cs:17`).

Awaited database calls are followed by game-state changes, as other managers here do; treat "continuations run on the
main thread" as an assumption to confirm at the first build (Risk 4).

### 2.9 `MeritSystem` (server entity system)

`public sealed partial class MeritSystem : EntitySystem`. Dependencies: `MeritManager`, `IPlayerManager`,
`IPrototypeManager`, `IConfigurationManager`, `IChatManager`, `IAdminLogManager`, `ServerGameTicker`,
`SharedMindSystem`, `SharedJobSystem`, `SharedRoleSystem`, `MobStateSystem`, `InventorySystem`,
`CartridgeLoaderSystem`, `SharedActionsSystem`, `IGameTiming`, `MeritGateSystem`.

"Account" below always means `mind.UserId ?? mind.OriginalOwnerUserId` (`Content.Shared/Mind/MindComponent.cs:38, 45`):
the player who owns or first owned the mind. The per-person limits, the alerts and the antagonist latch are all
keyed by account.

The class is `partial` and lives in four files: `MeritSystem.cs` (this section), `MeritSystem.Viewing.cs` (2.9.1),
`MeritSystem.Reassignment.cs` (2.9.2) and `MeritSystem.Watch.cs` (2.9.3). The text below was rewritten on
2026-12-22 where the limits, viewing and reassignment changed it (11.3).

Round state (all cleared on `RoundRestartCleanupEvent`):

- `Dictionary<(NetUserId Giver, NetUserId Receiver), (int Merits, int Demerits)> _pairRound`: the points a giver
  account has recorded for a receiver account this round. This is the limit.
- `_givenThisRound` per giver account (merit points, demerit points, the set of receivers): alerts and
  `merits_stats` only.
- `Dictionary<NetUserId, (int Merits, int Demerits)> _receivedThisRound`: no longer a cap; it feeds one alert and
  `merits_stats`.
- `_alerted`: the alerts already raised this round, so that each is raised once (2.9.3).
- Viewing: `_viewsThisRound`, `_lastViewRequest`, `_viewInFlight` (2.9.1).
- Reassignment: `_assigned` (mind to assignment), `_cardToMind` (the ID card a mind spawned with), `_movesOf`,
  `_movesBy`, `_lastAssignRequest`, `_demoted`, `_movesThisRound` (2.9.2).
- `HashSet<NetUserId> _antagThisRound`
- `Dictionary<NetUserId, TimeSpan> _joinedAt`
- `Dictionary<EntityUid, TimeSpan> _mindJoinedAt` (the same moment by mind; only the audit reads it, 2.17.4)
- `List<MeritEntry> _roundEntries` (everything issued this round, with database ids)
- `Dictionary<int, EntityUid> _tokenToMind`, `Dictionary<EntityUid, int> _mindToToken` (both cleared), and
  `int _nextToken`, which is **not** reset: a token of an old round never names anyone in a later round.
- `int _settledRound` (the id of the round whose entries have been settled, 0 when none; exposed as the public
  read-only property `SettledRound` for tests)

Constants: `private static readonly EntProtoId OpenRecordAction = "ActionMeritsOpenRecord";` and
`private static readonly EntProtoId RecordCartridge = "MeritRecordCartridge";`. Prototype ids are never passed as
string literals: `AddAction`'s id parameter is marked `[ForbidLiteral]`
(`Content.Shared/Actions/SharedActionsSystem.cs:770-773`), which raises an analyzer warning for a literal.

Subscriptions:

| Event | Handler |
|---|---|
| `MeritStateRequestEvent` (network) | `SendState(args.SenderSession)` |
| `MeritIssueRequestEvent` (network) | Resolve the token to a mind, call `TryIssue` with the request's `Count`, answer with `MeritIssueResultEvent` |
| `MeritViewRequestEvent` (network) | `HandleView(session, token)` (2.9.1) |
| `MeritAssignRequestEvent` (network) | `HandleAssign(session, token, department)` (2.9.2) |
| `IdCardJobWrittenEvent` (by-ref, broadcast; raised by the ID card console, 2.2) | `OnIdJobWritten` (2.9.2) |
| `PlayerSpawnCompleteEvent` (`Content.Shared/GameTicking/PlayerSpawnCompleteEvent.cs:16-24`: `Mob`, `Player`, `JobId`) | Record `_joinedAt[user] = RoundDuration()` and, for the session's mind, `_mindJoinedAt[mind]` the same. Remember the ID card the character spawned with (`RememberSpawnCard`, 2.9.2). If enabled: install the PDA app (below); if `JobId` is in `rules.ActionJobs`, `AddAction(ev.Mob, OpenRecordAction)` (overloads at `Content.Shared/Actions/SharedActionsSystem.cs:770-818`). Then `SendState(ev.Player)`. |
| `RoleAddedEvent` (broadcast; raised with `broadcast: true`, `Content.Shared/Roles/SharedRoleSystem.cs:176-177`) | If `HasCountedAntagRole(ev.MindId, ev.Mind)` (below) add the mind's account to `_antagThisRound`, then `FlagEntriesOf(account)` (below). Latching is needed because a removed antagonist role is forgotten (`SharedRoleSystem.cs:393-412`). |
| `RoundStartingEvent` (`Id`, `Content.Shared/GameTicking/Events/RoundStartingEvent.cs:15`; raised at `Content.Server/GameTicking/ServerGameTicker.RoundFlow.cs:394-395`) | Start `RoundStartHousekeeping(ev.Id)` (not awaited): `await _manager.FileStale(id)`; `await _gate.Recount()`; then `SendState` to every loaded session if either changed anything. |
| `RoundEndTextAppendEvent` (by-ref; raised inside `ShowRoundEndScoreboard`, `ServerGameTicker.RoundFlow.cs:486-496`) | **Return at once unless `_ticker.RunLevel == GameRunLevel.PostRound`.** The real round end sets PostRound before it shows the scoreboard (`:465-469`); the admin command `throwscoreboard` calls `ShowRoundEndScoreboard()` directly with no run-level change (`Content.Server/Administration/Commands/ThrowScoreboardCommand.cs:27`), and must neither settle nor get the commendation section. Otherwise `Settle()`, then if `roundend_summary` add the heading and one line per filed merit of the round. |
| `RoundRestartCleanupEvent` (`ServerGameTicker.RoundFlow.cs:733-734`, before entities are flushed) | `Settle()` (it does nothing when no open entry is left), then clear round state |
| `MeritOpenRecordActionEvent` (broadcast: `SubscribeLocalEvent<MeritOpenRecordActionEvent>`) | The session of `args.Performer` gets `RaiseNetworkEvent(new MeritOpenWindowEvent(), session)`; `args.Handled = true`. The action system raises an instant action's event on the performer (or the action's container) **and always broadcasts it** (`SharedActionsSystem.cs:665-673`), so a broadcast subscription needs no component on the mob. |
| `MeritManager.PlayerLoaded` (C# event, hooked in `Initialize`, unhooked in `Shutdown`) | `SendState(session)` inside `try/catch` that logs at Info. This runs inside the user-data load, where any exception disconnects the player (`Content.Server/Database/UserDbDataManager.cs:66-103`), and it can run before the session's content data exists: the load is started (`Content.Server/GameTicking/ServerGameTicker.Player.cs:48`) before the content data is assigned (`:52-57`), and in the test pool the load completes synchronously. |
| `Subs.CVar` for every CVar in 2.4 | Cache the values. A change of `per_receiver_merits`, `per_receiver_demerits` or `console_demotes` re-sends state to everyone. |

Public methods:

- `bool TryGetAuthority(EntityUid mindId, out bool stationWide, out List<ProtoId<DepartmentPrototype>> departments)`:
  job from `SharedJobSystem.MindTryGetJobId` (`Content.Shared/Roles/Jobs/SharedJobSystem.cs:253-266`); station-wide
  if in `rules.StationWide`, else head if a key of `rules.Heads`. There is no budget. It is decided by the job the
  mind joined as and is not changed by a move. (With `console_demotes` on, the default since 11.5, a mind whose own spawn
  card was rewritten to another job has none.)
- `bool IsFitGiver(EntityUid mindId, out MindComponent? mind, out NetUserId account)`: the mind has a `UserId`, owns
  an existing body, is not visiting another entity, and that body is not a ghost, not dead and passes the body
  rule. Recording, viewing and assigning all call it; the network handlers also require that the mind is the
  sender's own (`session.GetMind()`) and that the account is the sender's.
- `bool TryGetReceiver(EntityUid mindId, out NetUserId account, out ProtoId<DepartmentPrototype> department)`: the
  mind has an account (`UserId`, else `OriginalOwnerUserId`: a dead crew member who entered a ghost role has had
  `UserId` cleared on the crew mind, `Content.Server/Mind/MindSystem.cs:348-363`, but keeps the original owner,
  `:369`), a job, `SharedJobSystem.TryGetPrimaryDepartment` (`SharedJobSystem.cs:107-125`) returns a department
  listed in `rules.Departments`, and `PassesBodyRule` holds. Never `TryGetDepartment`, which returns `Command` for
  some heads (map). The **job's own** primary department must be tracked (so the Captain, silicons and Central
  Command cannot be assigned into receiving); the department returned is the **current** one from
  `TryGetMeritDepartment` (2.9.2). The roster, the scope check and the department of a new row follow it.
- `bool PassesBodyRule(EntityUid mindId, MindComponent mind)`: true when the mind's job prototype has a `JobEntity`
  (`Content.Shared/Roles/JobPrototype.cs:103`; Station AI and cyborg jobs spawn as their own entity,
  `Resources/Prototypes/Roles/Jobs/Science/borg.yml:17, 34`), or when the mind owns no entity, or when the owned
  entity has neither `BorgChassisComponent` nor `BorgBrainComponent`
  (`Content.Shared/Silicons/Borgs/Components/`; the man-machine interface carries `BorgBrain`,
  `Resources/Prototypes/Entities/Objects/Specific/Robotics/mmi.yml:25-31`). The job-entity exemption is what keeps
  the Station AI, whose own brain entity derives from the positronic brain (`silicon.yml:432-433`, `mmi.yml:123`),
  able to issue. Whether a mind follows a brain into the interface was not read; if it does not, the rule is simply
  never triggered there.
- `bool HasCountedAntagRole(EntityUid mindId, MindComponent mind)`: true when any entity in
  `mind.MindRoleContainer.ContainedEntities` has a `MindRoleComponent` with `Antag` true
  (`Content.Shared/Roles/Components/MindRoleComponent.cs:20`) and a prototype id that is not in
  `rules.IgnoredAntagRoles`. This replaces `SharedRoleSystem.MindIsAntagonist` (`SharedRoleSystem.cs:651-657`), which
  cannot skip a role.
- `bool RuleStrikes(MeritEntry row)`: by `antag_rule`: `none` false; `receiver` when the receiver's account is in
  `_antagThisRound`; `both` when the receiver's or the giver's is. **The shipped value is `none` (D7), so this
  returns false for every row**: nothing is ever marked Flagged by `TryIssue` or `FlagEntriesOf`, `Settle` strikes
  nothing, and everything is filed. The latch (`_antagThisRound`), the Flagged status and `FileStale`'s
  "Flagged becomes Struck" stay in the code as described, so that changing the one CVar is all it takes to switch
  the rule on; they cost one hash-set insert per antagonist role and are covered by tests that set the CVar (5.3).
- `void FlagEntriesOf(NetUserId account)`: every row of `_roundEntries` that is Pending and for which `RuleStrikes`
  is now true becomes Flagged (`_ = _manager.SetStatus(row.Id, Flagged)`). No state is pushed and nothing is logged
  to players: the mark exists so that the antagonist rule survives a crash (see `FileStale`).
- `int CountLivingCrew()`: sessions with an attached entity that is neither a ghost nor dead and whose mind has a job
  (the test `StationGoalSystem.CountCrew` applies,
  `Content.Goobstation.Server/_GraveShift/StationGoals/StationGoalSystem.cs:158-175`, without its event bias).
- `List<MeritRosterEntry> BuildRoster(EntityUid giverMind)`: enumerate `MindComponent` entities; keep those that pass
  `TryGetReceiver`, whose account is not the giver's, are in the giver's scope, and (if the target's job is a head or
  station-wide job) only when the giver is station-wide. Name = `MindComponent.CharacterName`
  (`MindComponent.cs:70`), else the job name. Sorted by department then name. Tokens are assigned on first sight.
  The roster is deliberately the full, true crew list (1.3). An account that has two crew minds in one round (an
  admin respawn) appears once per character; the limits are per account, so both lines show the same "given"
  numbers. Each entry carries `MovedFrom` and what this viewer's account has given that account this round. The
  roster is also the set of people whose record the viewer may open (2.9.1).
- `bool TryIssue(EntityUid giverMind, EntityUid receiverMind, bool demerit, string reasonId, string? note, out string message, int count = 1)`
  (the network handler passes the sender's own mind; tests pass minds directly). The checks, in this order:
  1. enabled, rules loaded;
  2. `RunLevel == InRound` and `RoundDuration() >= min_round_minutes`
     (`Content.Shared/GameTicking/GameTicker.cs:60-62, 84-86`);
  3. `IsFitGiver`;
  4. authority (the joined job, less a demotion at the ID card console, 11.5);
  5. `TryGetReceiver`; not the giver and not the giver's account;
  6. in scope by the receiver's **current** department; a head or station-wide job only from a station-wide giver;
  7. the receiver's `_joinedAt` at least `min_round_minutes` ago (no recorded join time passes);
  8. for a department head (not station-wide): the receiver was not moved into the department less than
     `min_round_minutes` ago (`merits-issue-fail-moved`; switch `moved_in_wait`, Q6: off as shipped, so this
     check passes everyone unless a server switches it on);
  9. `CountLivingCrew() >= min_crew`;
  10. `reasonId` is in the list for the kind; note per `note_mode` (trim, drop control characters, cut to 200,
      `off` discards it, `required` needs 10);
  11. `count` is from 1 to the limit of the kind (`merits-issue-fail-amount`), and what the pair has in
      `_pairRound` plus `count` does not exceed the limit (`merits-issue-fail-limit` with `given`, `limit`,
      `left`). With `hard_floor` on (Q2) a demerit that would take a connected receiver's sum in that department
      below the floor is refused (`merits-issue-fail-floor`);
  12. merits only: the reciprocal rule (rows in the giver's own `Received` whose `GiverUserId` is the receiver's
      account, of kind Award, `Amount > 0`, not Voided, inside the hours). It tests `Amount > 0`, so a row worth 3
      blocks like a row worth 1.

  The limit refusal carries numbers about the pair, so it stays after the scope check: a head never learns
  numbers about a person outside their department (test `LimitRefusalComesAfterScope`).
  On pass: add `count` to `_pairRound`, `_givenThisRound` and `_receivedThisRound`; build **one row**
  (`Kind = Award`, `Amount = demerit ? -count : count`, `Department` = the current department,
  `RoundId = ticker.RoundId`, `IssuedAt = DateTime.UtcNow`, `ReceiverUserId` = the receiver's account, names and
  giver job from the minds, `Status = Flagged` when `RuleStrikes(row)` already holds, else `Pending`); start
  `FinishIssue` (not awaited) and return true with `merits-issue-ok` (`given`, `limit`, `kind`). One row per entry
  needs no schema change: `Amount` was always an integer and every reader sums it. An admin voids an entry whole.
- `async Task FinishIssue(...)`: `await _manager.AddEntry(row)`. On `null`: give the points back to all three
  counters (`ReleaseReservation`, floor 0) and send the giver `merits-issue-fail-storage`. Only a failed store
  gives points back: an entry an admin voids later still uses its points for that round. On success: add to
  `_roundEntries`; **if `_settledRound == row.RoundId`** (the insert finished after the round was settled) settle
  this one row now, so no entry of a properly ended round is ever left open. Then the admin log line
  (`LogType.GraveShiftMerits`, Low) with the amount and the pair's totals ("issued 3 merits to ... (pair this
  round: 3 of 3; pair in 7 days: 6)"); the alerts of 2.9.3; the private chat line to the receiver
  (`BuildNotice` passes `Math.Abs(row.Amount)`, the text is plural-aware) when
  `IPlayerManager.TryGetSessionById` finds them; `SendState` to both.
- `RecordSystemEntry` (audit verdicts, 2.17) stays outside every counter and every alert.
- `void Settle()`: works per entry, so it may be called any number of times. Takes every row of `_roundEntries` that
  is still Pending or Flagged; if there is none it only records `_settledRound = ticker.RoundId` and returns.
  `struck` = ids of those for which `RuleStrikes` holds, judged now from `_antagThisRound` (the Flagged mark is not
  consulted here; memory is authoritative while the server is up).
  `_ = _manager.Settle(roundId, struck)` (the manager changes the cached rows before it awaits, 2.8, so the next
  line sends the new state); one admin-log line with counts ("N entries filed (+M merit points, -D demerit
  points, G givers, R moves), S struck"); `SendState` to every loaded session. Sets `_settledRound`.
- `void SendState(ICommonSession session)`: standing from the manager; history = first 50 cached rows mapped to
  `MeritEntryData` (Flagged is sent as Pending; notes passed through as plain text; the client escapes them);
  `waivedGates` from the gate system; authority = null unless enabled, in a running round and `TryGetAuthority`
  passes for the session's own mind, else scope, the two limits, `CanAssign` and `BuildRoster`; `Department` and
  `MovedFrom` of the player's own mind (null when it cannot receive). `RefreshAuthorities()` sends state to every
  authority session after a spawn or a move. The mind is read with the
  null-tolerant `session.GetMind()` (`Content.Shared/Players/PlayerDataExt.cs:28-30`); no mind means no authority.
  `RaiseNetworkEvent(state, session)`.
- `Task AdminGrant(NetUserId user, ProtoId<DepartmentPrototype> department, int amount, string adminName, string? note)`,
  `Task<bool> AdminSetVoided(int entryId, bool voided)`: used by the commands and by tests, and part of this class
  from its first version (plan step 5). They write through the manager (which changes the cache before awaiting),
  log with `LogImpact.Medium`, start a gate recount, and `SendState` the affected player if connected.

PDA install (in the spawn handler): `InventorySystem.TryGetSlotEntity(mob, "id", out var pda)`
(`Content.Shared/Inventory/InventorySystem.Equip.cs:726`), `TryComp<CartridgeLoaderComponent>`, then
`CartridgeLoaderSystem.InstallProgram((pda, loader), RecordCartridge, deinstallable: false)`
(`Content.Shared/CartridgeLoader/CartridgeLoaderSystem.Programs.cs:110-125`). It returns false when the PDA's disk is
full (`UsedDiskSpace >= DiskSpace`, same lines); that is ignored silently, and the `merits` command remains.

#### 2.9.1 Viewing another person's record (`MeritSystem.Viewing.cs`)

Rule: whoever you may record an entry for, you may open; nobody else. The roster the server builds is that set, so
there is no second permission table. Nothing from the client is trusted but the token.

- `bool CanView(viewerMind, targetMind, out targetAccount, out department, out stationWide, out departments)`: the
  feature is on; run level `InRound`; `IsFitGiver(viewerMind)`; `TryGetAuthority(viewerMind)`; the target exists;
  `TryGetReceiver(targetMind)` (open question Q4: this one condition is why the Captain, the AI and cyborgs
  cannot be opened); the target's account is not the viewer's; `InScope` with the target's current department. The
  answer is the same for every reason it is false. `CanViewAs` adds the session checks for a network request.
- `Task<MeritViewResultEvent?> HandleView(session, token)` (the body of the network handler; tests call it):
  1. At most one request per 0.5 s of real time per player (`ViewInterval`) and one database read in flight; over
     either the answer is `Busy`. A request is never dropped without an answer.
  2. No mind, unknown token or `CanView` false: `Refused`, no data. An unknown token, a person outside the
     department and a person who cannot receive are indistinguishable.
  3. One record per account: if the account has more than one mind that can receive this round, only the newest
     (`_mindJoinedAt`, else the higher entity id) is openable; an older character answers `Unavailable`. Two roster
     lines must not open the same history, which would prove that two characters are one player.
  4. Rows: a connected receiver's rows are in memory (`MeritManager.TryGetRows`, this round's pending rows
     included). Otherwise one database read (`MeritManager.GetEntriesOffline`). Nothing of other people's rows is
     cached.
  5. Around the read the round id, the viewer's mind, the target mind and the target account are pinned. After it
     all of these must still hold, the session must still be in that mind, the token must still name that mind,
     and `CanView` must pass again with the same account; anything else is `Refused`. The in-flight mark is
     cleared in a `finally`; nothing is sent to a session that has disconnected.
  6. A database exception is logged at Info and answered `Unavailable`.
  7. The answer goes to that session only. The view is counted in `_viewsThisRound` (for `merits_stats`); views
     are not written to the admin log, and the person is not told.
- `static List<MeritEntryData> ViewableRows(rows, stationWide, departments, nowUtc, lapseDays, max = 50)` is the
  one place that decides what an authority reads (open question Q7). Order: drop hidden rows; for a head keep only
  rows of a department they head; cut to 50. Filter first, cut last, so a head is never shown an empty history
  because the newest 50 rows belong to another department.

| Row | Owner sees | Authority sees |
|---|---|---|
| Pending, this round (Flagged is sent as Pending) | yes | yes |
| Filed and counting | yes | yes |
| Filed demerit that has lapsed | yes, marked | no |
| Voided by an admin | yes, marked | no |
| Struck (only if `antag_rule` is ever on) | yes, marked | no |
| Command exam rows | yes | no; only `ExamPassed` |
| Rows of a department the viewer does not head, pending ones included | n/a | no for a head; yes for Captain, HoP, AI |

  Every row is sent with `Id` 0 (the id is a global running number). Administrative rows are sent without the
  giver's name and without the note: they hold an admin's account name and free text. Standing is computed from
  all rows and then reduced to the departments the viewer may see. The hidden rows are exactly the rows that do
  not count, so what is shown adds up to the standing shown (unless the floor applies).
- There is no unprompted push of a view. After the giver's own entry or a move the viewer gets `SendState`; the
  client asks again by the rule of 2.11, through the full check.

Cost: a connected person costs nothing. A disconnected person costs one read of their whole received history per
view, at most two a second per authority. With one row per entry an account gains a handful of rows a round, so
this is accepted; if the table grows, a "newest N plus sums" query is the follow-up.

#### 2.9.2 Reassignment (`MeritSystem.Reassignment.cs`)

- `bool TryGetMeritDepartment(mindId, out department, out home)`: the department a mind's entries are stored
  under: the assignment in `_assigned`, else the primary department of its job (`home`). Used by `TryGetReceiver`,
  `CountLivingCrewByDepartment` (a moved worker counts where they work, for the audit draw) and `DepartmentsOf`
  (home **and** current: an inspector audits neither). `TryGetAuthority`, `AuditReceivers` and `MeritGateSystem`
  are untouched: they go by the joined job and by the department column of stored rows.
- `IsMovable(mindId)`: false for a mind that joined as an authority (the six heads, Captain, AI). One condition
  for both paths (Q5: not asked, stays as built).
- **ID card console.** `IdCardConsoleSystem.TryWriteToTargetId` raises `IdCardJobWrittenEvent(card, previousJob,
  newJob, actor)` when it has written a job preset, before its access checks (which can return although the job is
  already written). `RememberSpawnCard` stores at spawn which card stands for which mind: the entity in the `id`
  slot, or the card inside the PDA there. `OnIdJobWritten`, in order: feature on and `InRound`; the card is a
  known spawn card; `PreviousJob == null`: nobody moves, one Low log line (a card whose station record is gone
  makes the console's window send its default job with every save, a rename included; the write stores the job on
  the card, so a second, deliberate change works); `PreviousJob == NewJob`: nothing; the mind is an authority: one
  Low log line, nothing else; the new job's primary department is not tracked or the mind cannot receive:
  nothing; else `Assign`. (For a mind that joined as an authority the order is different since 11.6: the
  authority branch, `OnAuthorityJobWritten`, comes before the two early returns, so that a write-back restores
  and a hand-picked job demotes also when the card names no previous job.)
- **Assign control.** `MeritAssignResultEvent HandleAssign(session, token, department)`: at most one request per
  2 s per player (`merits-assign-fail-busy`); feature on and `InRound`; the sender's own mind is a fit giver whose
  job is in `rules.Assigners`; the token resolves to a mind that can receive and is not the assigner's account;
  the target is movable (`merits-assign-fail-head`); `department` is null (back home) or equals, by exact
  comparison, one id of `rules.Departments` (the raw string is never used as a prototype id, logged or echoed);
  it differs from the current one (`merits-assign-fail-same`). Every other refusal is `merits-assign-fail`. No
  round-age rule and no crew minimum; a disconnected target can be assigned.
- `Assign(mind, to, actor, console)`: sets, replaces or (for the home department) removes the assignment with the
  round time; counts the move for the person and for the actor; Medium admin log line (who, whom, from, to, the
  person's move count); the two move alerts of 2.9.3; a chat line to the moved person (`merits-assign-notice-app`
  names the assigner, `merits-assign-notice-console` names nobody and says how to undo it); a chat line to every
  connected, living authority who heads the old or the new department (`merits-assign-notice-head`, with a
  by-clause on the app path; not sent to the assigner, who has the answer in the window); state to the moved
  person and to every authority.
- A move to the current department does nothing and tells nobody. A new job that is a head job moves the person to
  that department as an ordinary member. An assignment is per mind and ends with the round.

#### 2.9.3 Admin alerts and the running round (`MeritSystem.Watch.cs`)

No removed limit came back. What admins get instead, each alert once per key per round, as a Medium admin log line
and `IChatManager.SendAdminAlert`:

- `watch_pair_merits`: one giver has given one account this many merit points inside `watch_window_days` (kind
  Award, amount above 0, not voided; audit rows never count);
- `watch_round_demerits`: one giver's demerit points this round;
- `watch_receiver_merits`: one account's merit points this round, from all givers;
- the third move of one person in a round, and `watch_round_moves` moves by one player.

The first three default to 9, three full allowances, so the owner's own example (the best worker 3, the rest 1,
plus the Captain's 3 for the same person) raises none. Admin logging is switched off in the test pool, so the
system keeps test-visible copies: `RecentLog` (the last 200 lines it wrote), `AlertsThisRound` and the event
`NoticeSentForTest`.

### 2.10 `MeritGateSystem` (server)

A copy of the shape of `JobWhitelistSystem.cs:23-78`, with `ImmutableArray<MeritJobGate> _gates` cached from the
rules prototype and refreshed on `PrototypesReloadedEventArgs`.

- `bool Qualifies(NetUserId user, MeritJobGate gate)`: `MeritMath.MeetsGate(...)` on the user's standing, and, when
  `gate.Exam` and `exam_required`, also `MeritManager.HasPassedExam(user)` (2.18).
- `bool IsLocked(NetUserId user, ProtoId<JobPrototype> job)`: false when `gate` or `enabled` is off, when the job has
  no gate, when `IsWaived(job)`, or when the manager has no rows loaded for the user (**missing data means not
  locked, and logs nothing**; the playtime gate's error log on unloaded data, map
  `PlayTimeTrackingSystem.cs:247-251`, would fail tests); otherwise `!Qualifies(user, gate)`.
- Safety valve. State: `Dictionary<ProtoId<JobPrototype>, int> _qualified`, `bool _counted`.
  `async Task Recount()`: `GetStandingSums(UtcNow - demerit_lapse_days)` and, when `exam_required`,
  `GetExamPassers()`; build each account's standing per department (floor applied), and for each gate count the
  accounts for which `MeetsGate` holds and which, for a gate with `Exam` while `exam_required`, are among the
  passers; store, set `_counted`, and return whether the waived set changed. Called once from `Initialize` (not
  awaited), from `MeritSystem`'s round-start housekeeping after leftovers are filed, after every admin grant or void
  and after every passed exam. Two grouped queries per round.
  `bool IsWaived(job)`: `gate_min_qualified > 0 && (!_counted || _qualified[job] < gate_min_qualified)`. **Before the
  first count has finished every gate is waived** while the valve is on: the gate is on by default (D2), and a
  server whose first count is still running, or whose database is slow, must not lock the whole crew out of eleven
  jobs for the first seconds of its life. With the valve off (`gate_min_qualified` 0) nothing is ever waived.
  `IReadOnlyList<string> WaivedJobs()` feeds `MeritStateEvent`.
  The count is of accounts on record, not of players online: it answers "can this server staff the job at all",
  which is the question the circular dependency raises.
- `StationJobsGetCandidatesEvent` (`NetUserId Player`, `List Jobs`;
  `Content.Server/Station/Events/StationJobsGetCandidatesEvent.cs:9-10`): walk `ev.Jobs` backwards and `RemoveSwap`
  locked ones.
- `IsRoleAllowedEvent` (`Content.Server/GameTicking/Events/IsRoleAllowedEvent.cs:13-24`): return when `ev.Jobs` is
  null; set `Cancelled = true` if any listed job is locked. Antag lists are ignored. Ghost roles raise this event too
  (`Content.Server/Ghost/Roles/GhostRoleSystem.cs:559-568`); they are affected only if a ghost role names one of the
  eleven gated jobs. None of the ghost roles read for this design does; the audit inspector (2.17) names no job.
- `GetDisallowedJobsEvent` (`ICommonSession Player`, `HashSet Jobs`;
  `Content.Server/GameTicking/Events/GetDisallowedJobsEvent.cs:10`): add every locked gate job.

The system only ever removes or blocks; it never re-adds a job another subscriber or a role ban removed.

### 2.11 Client

`MeritClientSystem : EntitySystem` (pattern `Content.Goobstation.Client/Achievements/AchievementsSystem.cs:5-30`):

- `MeritStateEvent? State`, `event Action? StateUpdated`, `event Action<bool, string>? IssueResult`.
- The one crew record an authority has open: `int? ViewToken`, `MeritViewData? Viewed`, `MeritViewStatus? ViewStatus`
  (null while the first answer is awaited), `event Action? ViewUpdated`; `event Action<bool, string>? AssignResult`;
  `event Action<int, MeritViewStatus>? ViewAnswered` (every answer as it arrives, for tests).
- Dependencies: `JobRequirementsManager` (registered as itself, `Content.Client/IoC/ClientContentIoC.cs:62`),
  `IBaseClient`, `IConfigurationManager`, `IPrototypeManager`.
- `Initialize`: subscribe the three server events and `MeritJobLockQueryEvent` (by-ref, broadcast); hook
  `IBaseClient.RunLevelChanged` and call `RequestState()` when the new level is `ClientRunLevel.InGame`
  (`RobustToolbox/Robust.Client/BaseClient.cs:297-325`); `Subs.CVar` on `gate` and `enabled` calling
  `_jobReqs.NotifyUpdated()`.
- On `MeritStateEvent`: store, `StateUpdated`, `_jobReqs.NotifyUpdated()`.
- On `MeritJobLockQueryEvent`: nothing when `gate` or `enabled` is off, `State` is null, the job has no gate or the
  job is in `State.WaivedGates`; otherwise build the reason from up to two lines joined by a line break: if
  `MeetsGate` fails, `merits-lock-department` (`need`, `have`, `department` = the department's localised name) or
  `merits-lock-total` (`need`, `have`); if the gate has `Exam`, `State.Exam.Required` and not `State.Exam.Passed`,
  `merits-lock-exam` (no variables, 2.18.8). With at least one line set
  `Reason = FormattedMessage.FromMarkupPermissive(text)`. The variables are exactly the ones the strings use
  (2.14); a variable the string names but the call does not pass is reported as a localisation error on the
  client.
- `RequestState()`, `Issue(token, demerit, reasonId, note, count = 1)`, `ToggleWindow()` (creates or closes
  `MeritRecordWindow`; `MeritOpenWindowEvent` calls it, which is how the Station AI's action button opens the same
  window with everything below).
- `ViewRecord(token)` makes a token the open record and sends `MeritViewRequestEvent`; asking for the record that
  is already open fetches it again and leaves what is shown in place. `ClearView()` forgets it.
  `Assign(token, department)` sends `MeritAssignRequestEvent` (null = back to their own department).
  `RosterEntry(token)` and `IsAuthorityJob(jobId)` (a key of `heads` or listed in `stationWide`) are helpers for
  the window.
- On `MeritViewResultEvent`: an answer whose token is not `ViewToken` is dropped. `Busy`: what is on screen stays
  and the request is sent again 0.6 s later (`ViewRetryDelay`, from `Update`; the system sets
  `UpdatesOutsidePrediction`). `Ok`: `Viewed` is the data. `Refused` or `Unavailable`: `Viewed` is null and the
  status says which.
- **The held record is cleared** when its token is no longer on the roster of a new state (the person was moved
  out of reach, or the player is no authority any more, which includes the end of the round), on
  `RoundRestartCleanupEvent`, when the client leaves the game, and when the window lets go of the name.
- **Re-ask rule** (`SyncView`, on every state): if a record is open and its roster entry's `Department`,
  `MeritsGiven` or `DemeritsGiven` differ from the held data, the record is requested again. This covers the
  giver's own new entry and a move without any server push. Entries by other givers show when the name is picked
  again.

`MeritRecordControl`: tab **My record** (when the state has a `Department`, first the line
`merits-record-department` or `-moved`; then a row per department with standing, a row per gate "Chief Engineer:
2 / 5", for exam gates followed by "exam passed" or "exam not passed", then the history list; notes are plain
labels and never read as markup); tab **Command exam** (2.18.6), always present; tab **Audit** (2.17.5), present
only when `State.Audit != null`; tab **Crew records** (it was "Issue"), present only when
`State.Authority != null`. It subscribes to `StateUpdated`, `IssueResult`, `ViewUpdated` and `AssignResult` while
attached and calls `RequestState()` when shown.

The Crew records tab is one scroll container holding one column (a PDA window is narrow; nothing is side by side).
Top to bottom:

1. `LimitLabel`: "Per crew member, each shift: up to 3 merits and 3 demerits from you." (`merits-issue-limit`).
2. `RosterList`, at least 120 high. A row is name, job and department; "moved from Engineering" is added inside
   the brackets when `MovedFrom` is set, and the tail "+2 / -0" when either number is above 0. One name is picked
   at a time. Picking a name calls `ViewRecord`.
3. `ViewBox`, visible while a name is picked: the heading "Record of (name)"; while the answer is awaited
   "Fetching the record..."; on a refusal "That record is not open to you." or "That record cannot be opened right
   now."; else the department line (with "moved from"), "Command exam: passed" when it is, for a department head
   the line "Showing Engineering only." (`merits-view-partial`), the standing rows (the total only for a
   station-wide viewer), the gate rows and the history. The same builders as My record fill it
   (`PopulateStanding`, `PopulateGates`, `PopulateHistory` take a container and the data). Gate progress is drawn
   only for gates the viewer has numbers for: department gates whose department is in `Standing`, and the two
   total gates (Head of Personnel, Captain) only when `Full`.
4. `GivenLabel`: "Given by you this shift: 1 of 3 merits, 0 of 3 demerits." (`merits-issue-given`), for the picked
   name.
5. The form: Merit / Demerit; `AmountBox` with one toggle button per point up to the limit of the picked kind,
   those above what is left greyed out, the lowest one picked by default and again after an entry or a new name;
   reason; note (hidden when `note_mode` is `off`); `FullLabel` ("You have given them all 3 merits this shift.")
   and a greyed "Record it" when nothing is left. "Record it" sends the amount.
6. `AssignBox`, only when `Authority.CanAssign` and the picked person's job is not an authority's: an
   `OptionButton` with "Back to (home)" first when the person is assigned elsewhere, then the tracked departments
   without the current one and without the home, and the button "Assign". The entries are rebuilt only when the
   picked person or their department changes, so a choice survives a new state.
7. `ResultLabel`: the answer to the last entry or assignment, or the hint "Pick a crew member." It is a wrapping
   rich-text label filled as plain text (an answer carries a character name).

After a successful entry the name stays picked (the owner's flow is "this one 3, the next one 1"), the note is
cleared and the amount goes back to 1. A window that is closed lets go of its name and of the open record. If two
service record windows are open (the PDA program and the `merits` window) they share the one open record: picking
a name in one makes the other let go of its own.

`MeritRecordUi : UIFragment` (base `Content.Client/UserInterface/Fragments/UIFragment.cs:19-39`; a fragment living in
the Goob client assembly and referenced from YAML already exists:
`Content.Goobstation.Client/JanitorMap/JanitorMapUi.cs:18-37`): `Setup` creates the control, `GetUIFragmentRoot`
returns it, `UpdateState` does nothing.

`MeritsCommand`: `[AnyCommand] sealed partial class MeritsCommand : LocalizedCommands`, `Command => "merits"`,
toggles the window (pattern `Content.Goobstation.Client/Achievements/AchievementsCommand.cs:7-18`). Unlike that
command, which goes through a UI controller, ours needs an entity system, and a client console command also exists
on the main menu where entity systems are not running. So `Execute` resolves it with
`IEntitySystemManager.TryGetEntitySystem<MeritClientSystem>(out var merits)`
(`RobustToolbox/Robust.Shared/GameObjects/IEntitySystemManager.cs:95`) and, when that fails, writes
`cmd-merits-not-connected` to the shell and returns.

Lobby button (owner decision, 2026-12-22): `Content.Client/Lobby/UI/LobbyGui.xaml` gains one marked element in the
header row of the right-hand panel, before "Links": a `CommandButton` named `ServiceRecordButton` with
`Command="merits"`, the label `merits-lobby-button` and the tooltip `merits-lobby-button-tooltip`. It has no code of
its own: `CommandButton` runs the console command, so the button and the command are one code path. (`Content.Client`
cannot reference `Content.Goobstation.Client`, hence the command's name as text; `MeritLobbyTest` pins that it equals
`MeritsCommand.Name`.) The lobby menu's Achievements entry is the same pattern.

### 2.12 Admin commands (`MeritCommands.cs`)

Six `[AdminCommand(AdminFlags.Admin)] sealed partial class ... : LocalizedEntityCommands`, in the style of
`Content.Goobstation.Server/_GraveShift/StationGoals/StationGoalCommand.cs:18-31`. Offline players are resolved with
`IPlayerLocator.LookupIdByNameOrIdAsync` (`Content.Server/Administration/PlayerLocator.cs:66`).

| Command | Does |
|---|---|
| `merits_show <player>` | Standing per department, total, and the last 30 entries with ids, state, giver name and giver account id. When a department's true sum is below the floor the standing line adds "(sum N)" |
| `merits_grant <player> <department> <amount> <reason...>` | One row: `Kind = AdminGrant`, `Status = Filed`, `GiverUserId = null`, `GiverName` = admin name, `ReasonId = "AdminGrant"`, note = the text. Any non-zero amount from -50 to 50. |
| `merits_void <entryId>` | Voids a row, or restores a voided one. A restored row is Filed, except an entry of the running round that is not settled yet: that one is open again and is filed with the rest at round end (11.4) |
| `merits_stats` | For each of the eleven gates: how many accounts currently qualify (standing from `GetMeritStandingSumsAsync`, and for exam gates the passers) and whether the safety valve is holding it open. With the gate on from day one (D2) this is how the owner sees which jobs have already locked. Then the running round from memory: one line with entries, points, givers and moves, one line with record views and how many authorities made them, and up to five lines "Giver (player) (job): +m / -d to k people". |
| `merits_given <player> [days=30]` | What that account recorded for others, newest first, with a total per receiver (`GetMeritEntriesGivenAsync`) |
| `merits_pairs [days=30] [min=6]` | Giver and receiver pairs with at least `min` merit points in the period, largest first, at most 20. One grouped query (`GetMeritPairSumsAsync`, no schema change). **It scans the table**: the existing index is `(GiverUserId, IssuedAt)` and cannot be used without a giver. Acceptable for a command an admin runs by hand; it is deliberately not part of `merits_stats`. |

Each logs through `IAdminLogManager.Add(LogType.GraveShiftMerits, LogImpact.Medium, ...)`. The extras add
`merits_exam` (2.18.9) and `merits_audit` (2.17.7) to the same file's style, in their own files.

### 2.13 Prototypes

`Resources/Prototypes/_GraveShift/Merits/cartridge.yml` (cartridge shape from
`Resources/Prototypes/Entities/Objects/Devices/cartridges.yml:13-28`; action shape from `ActionAIViewLaws`,
`Resources/Prototypes/Actions/station_ai.yml:19-34`; entity names and descriptions are plain strings, a house rule):

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later
- type: entity
  parent: BasePDACartridge
  id: MeritRecordCartridge
  name: service record cartridge
  description: A program that shows your merits and demerits.
  components:
  - type: Sprite
    state: cart-y
  - type: UIFragment
    ui: !type:MeritRecordUi
  - type: Cartridge
    programName: merits-program-name
    icon:
      sprite: Objects/Misc/books.rsi
      state: book_icon

- type: entity
  parent: BaseMentalAction
  id: ActionMeritsOpenRecord
  name: Service Record
  description: Open the crew service record.
  components:
  - type: Action
    itemIconStyle: NoItem
    useDelay: 0.5
  - type: Sprite
    sprite: Objects/Misc/books.rsi
    layers:
    - state: book_icon
  - type: InstantAction
    event: !type:MeritOpenRecordActionEvent
```

`Resources/Prototypes/_GraveShift/Roles/requirement_overrides.yml` (format of
`Resources/Prototypes/Roles/requirement_overrides.yml:3-18`). It repeats the one non-playtime requirement each of the
seven jobs has today (the inverted Felinid `SpeciesRequirement`; read in all seven job files), because an override
replaces a job's whole set (`Content.Shared/Roles/SharedRoleSystem.cs:713-719`):

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later
# Owner decision D1: the seven command jobs need merits only, so their playtime requirements are dropped.
# Live by default: the server makes this id the default of game.role_timer_override at start
# (graveshift.merits.replace_hours, MeritManager). Another id, or an empty value, set for
# game.role_timer_override in the server config wins over it.
- type: jobRequirementOverride
  id: GraveShiftMeritHeads
  jobs:
    Captain: &noFelinid
    - !type:SpeciesRequirement
      inverted: true
      species:
      - Felinid
    HeadOfPersonnel: *noFelinid
    HeadOfSecurity: *noFelinid
    ChiefEngineer: *noFelinid
    ChiefMedicalOfficer: *noFelinid
    ResearchDirector: *noFelinid
    Quartermaster: *noFelinid
```

If the YAML linter rejects anchors, write the block out seven times. The four senior jobs are deliberately absent:
an override replaces a job's whole requirement set, and they keep theirs (D1 names the command jobs only).

`Resources/Prototypes/_GraveShift/Guidebook/merits.yml`: `guideEntry` `ServiceRecord`, `name: guide-entry-service-record`,
`text: "/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml"` (shape of the existing
`Resources/Prototypes/_GraveShift/Guidebook/station_goals.yml`).

### 2.14 Locale - `Resources/Locale/en-US/_GraveShift/merits/merits.ftl`

**The file is authoritative. The first design's listing stood here; it was removed (11.4) because it still
showed deleted texts.**
Changed since (11.3): deleted `merits-issue-budget`, `merits-issue-fail-budget`, `-fail-repeat`, `-fail-cap`,
`-fail-pair`, `-fail-pair-demerit`; rewritten `merits-tab-issue` ("Crew records"), `merits-issue-ok`,
`merits-notice-merit` and `merits-notice-demerit` (plural on `$count`), `merits-roundend-line` (adds the amount);
new `merits-word-merits`, `merits-word-demerits`, `merits-issue-limit`, `-given`, `-full`, `-amount`,
`-roster-row-given`, `-roster-moved`, `merits-issue-fail-amount`, `-fail-limit`, `-fail-moved`, `-fail-floor`,
`merits-view-*` (heading, department, department-moved, loading, fail, unavailable, partial, exam-passed),
`merits-record-department`, `-department-moved`, `merits-assign-*` (heading, confirm, back, ok, fail, fail-head,
fail-same, fail-busy, notice-app, notice-console, notice-head, by), and the command keys of `merits_given`,
`merits_pairs`, `merits_stats` (round, views, giver) and `merits_show` (sum).


Player-written notes are inserted into chat and UI only through escaped arguments. The same file also holds the
keys of the two extras, listed with them (2.17.8 and 2.18.8). `merits-state-struck` stays although nothing is struck
by default (D7): rows can still reach that state when the owner switches the antagonist rule on.

### 2.15 Guidebook - `Resources/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml`

**The file is authoritative. The first design's listing stood here; it was removed (11.4) because it still
described budgets.** Since 2026-12-22 (11.3) the page says
that the department is the one joined in unless reassigned; that an entry has an amount and that up to three
merits and three demerits may be recorded for one crew member per shift, in one entry or several; that the AI
opens the same window with its action button; and it has two new sections, "Reading a crew member's record" and
"Reassignment" (a hand-typed job title moves nobody; a head is never moved; a head waits ten minutes).
Since the owner's answers to Q3 and Q6 (11.5) the page no longer speaks of a wait ("The head of your new
department can record entries for you as soon as you are moved."), says that no ID card makes anyone a head, and
has a section "Demotion": a head whose own card is written to another job at the ID card console can no longer
record entries, open crew records or assign departments until that card is written back to the job they joined
as.

### 2.16 Art and sound

None. The cartridge and the action reuse `Objects/Devices/cartridge.rsi` state `cart-y` and
`Objects/Misc/books.rsi` state `book_icon`, both already used by the notekeeper cartridge.

### 2.17 Module B - department audit (owner decision D8: built)

An occasional event: Central Command sends one inspector, played by a ghost, to look at one department. The
inspector's verdict moves the standing of that department's head by 1 (owner decision, 2026-12-22: the head only;
as first built it was everyone in the department, see 11.2 item 18). It adds files, two marked event-table lines
(2.2) and four public methods on `MeritSystem`; the ledger, `Settle` and the gate are used unchanged.

#### 2.17.1 Player-facing behaviour

1. **The offer.** At some point from minute 20 of a round with at least 10 players, the event schedulers may pick
   the audit (at most once per round, and by no means every round: its weight is a quarter of the station goal's).
   A ghost role "Department inspector" then appears in the ghost role list, raffled over 30 seconds like other
   raffled roles. Nothing is announced yet. If nobody takes it within 10 minutes the offer is withdrawn silently
   and nothing else happens that round. A raffle that is under way when the 10 minutes run out is allowed to
   finish; the offer goes only once no raffle is running.
2. **Arrival.** The winner appears as a Central Command inspector at the station's arrivals point (one of the
   station's late-join spawn points; a random station tile if the map has none): a human in a Central Command
   uniform with a clipboard, a Central Command headset, and an ID that opens the ordinary doors of every department
   and nothing more (no armoury, vault, head offices or AI core). No weapon. At that moment one department is drawn
   at random from Cargo, Engineering, Medical, Science, Security and Service, among those with at least 3 living
   connected crew, and never one the inspector's player belonged to as crew earlier in the round. Everyone hears:
   "Central Command has sent Inspector NAME to audit DEPARTMENT. Their findings will go on the service record of
   the department's head." The inspector is told the department and that the verdict cannot be given for 15 minutes.
3. **The audit.** The inspector walks the department, watches, asks questions. They have no job, no standing, and
   cannot give ordinary merits or demerits. An action button opens their Service Record window, which has an
   **Audit** tab: the department, a countdown, and three buttons.
4. **The verdict.** Once, at any time after the 15 minutes while alive: **Commend** (one merit for the head of
   the department), **Reprimand** (one demerit for the head) or **No finding** (nothing recorded; this one is also
   allowed before the 15 minutes, so an inspector who must leave can close the audit). The verdict is announced to
   everyone ("Central Command audit of DEPARTMENT: commended. A merit goes on the service record of the
   department's head." / "reprimanded. A demerit goes ..." / "no finding."), the head gets a private chat line,
   and the round-end summary carries one line with the result.
5. **Who is affected: the head only** (owner decision, 2026-12-22). The head of a department is the job that the
   rules prototype's `heads` table names for it, the same table that says who may record entries for whom:
   Chief Engineer for Engineering, Chief Medical Officer for Medical, Research Director for Science, Head of
   Security for Security, Quartermaster for Cargo, Head of Personnel for Service. Nobody else in the department
   gets an entry, and the Captain never does (Command is not audited, and the Captain is the head of no audited
   department). The edge cases, each the simplest rule that holds up:
   - **No head.** If nobody joined the round as that department's head, the verdict is still given and announced,
     nothing is recorded, and the announcement, the inspector's answer and the round-end line all say so
     ("... The department has no head on record this shift, so nothing is recorded."). The audit is not cancelled
     and not redirected to anyone else: an acting head, the Captain or the crew.
   - **Head dead, gone or ghosted.** Still receives it, as dead and departed crew did before: the head ran the
     department that was inspected, and leaving the round must not be a way out of a reprimand.
   - **Head joined less than 10 minutes before the verdict.** Gets nothing (the rule against collecting an audit
     merit by joining late); for the announcement this counts as no head. The time is that of the head's own
     character, not of the account: a head who died and was spawned again as someone else shortly before the
     verdict (an admin's respawn, a respawn rule) still receives it, in keeping with the rule above.
   - **Head found, entry cannot be stored** (an account without a player row, or a database failure; rare). The
     public announcement has gone out by then and says the merit or demerit goes on the head's record. It is
     not corrected; the inspector's Audit tab, the admin log and the round-end line show that nothing was
     stored. Accepted: the announcement cannot wait for the database.
   - **Head turned into a cyborg.** Gets nothing (the body rule, 1.2); counts as no head.
   - **Head is the inspector's own account.** Cannot happen by the draw (2.17.1 item 2) and is skipped in any
     case; counts as no head.
   - **More than one account held the head's job in the round** (one head left, a second was hired): each gets
     the entry. One entry per account.
   - **Acting heads** (an ID upgraded during the round) are not heads here: what counts is the job the player
     joined as, as everywhere in this feature (1.2).
   - **Service** goes to the Head of Personnel, stored under Service. **Civilian** and **Command** are never
     audited, so the Head of Personnel's second department and the Captain raise no question.
6. **How it counts.** The entries are ordinary pending entries: filed at round end, visible in the history as
   "Audit commendation" or "Audit reprimand" with the inspector's name, voidable by an admin. A reprimand is a
   demerit: it lapses after 30 days and the department floor of -3 applies. They stay outside every counter:
   they use nothing of anyone's per-person limit, count towards no admin alert and no watch window, and are
   outside the 72-hour reciprocal rule.
7. **No verdict.** If the inspector dies, leaves or simply never decides, nothing is recorded and nothing further
   is announced.

Interaction with the minimum crew (D5): the event does not start, and Commend and Reprimand are refused, while
fewer than 5 living crew are connected. Interaction with antagonist rounds (D7): everything counts. If the owner
ever switches `antag_rule` on, an audit entry is struck by the same rule as any other, with the inspector's account
as the giver.

#### 2.17.2 Scheduling (how the event is started)

The same mechanism as the station goal, read in `Resources/Prototypes/_GraveShift/GameRules/station_goals.yml` and
`Content.Goobstation.Server/_GraveShift/StationGoals/StationGoalRuleSystem.cs:15-23`: a game rule entity with a
`StationEvent` component, placed in its own entity table, which is nested into `BasicCalmEventsTable` and
`DynamicGameRulesTable` (2.2). The schedulers apply `EventManagerSystem.CanRun`
(`Content.Server/StationEvents/EventManagerSystem.cs:433-445`: minimum players, earliest start, and further down
the once-per-round limit). Unlike the station goal there is **no safety net**: the audit is meant to be occasional,
so if no scheduler picks it, it does not happen. An admin can start it with `merits_audit` (2.17.7).

#### 2.17.3 How the inspector arrives

Read for this pass: `Content.Server/Ghost/Roles/GhostRoleSystem.cs:777-812` (`OnSpawnerTakeRole`) and `:603-622`
(`GhostRoleInternalCreateMindAndTransfer`). A marker entity carrying `GhostRole` and `GhostRoleMobSpawner` offers
the role; when a ghost takes it the system spawns the mob prototype at the marker, raises
`GhostRoleSpawnerUsedEvent(Spawner, Spawned)` on the mob and broadcast
(`Content.Shared/Ghost/GhostRoleSpawnerUsedEvent.cs:9`, raise at `GhostRoleSystem.cs:794-795`), then creates a mind
for the player, sets its user and transfers it into the mob (which raises `MindAddedMessage` on the mob,
`Content.Shared/Mind/Components/MindContainerComponent.cs:133`), and deletes the marker. The pattern "marker plus a
`MobHuman` child with a `Loadout`" already exists in the repository
(`Resources/Prototypes/_Goobstation/NTR/interns.yml:33-80`). The body therefore exists only once someone plays it:
nothing stands around to be killed or looted while the offer is open. The ghost role names no job, so the mind gets
only the neutral ghost-role mind role (`Content.Server/Ghost/Roles/Components/GhostRoleComponent.cs:75`,
`Resources/Prototypes/Roles/MindRoles/mind_roles.yml:33-38`): the inspector has no job, is not counted as living
crew (2.9 `CountLivingCrew` counts minds with a job), cannot receive entries and has no issuing authority.

The alternatives were read and not taken: a random-humanoid spawner (`RandomHumanoidSystem.cs:31-66`) creates the
body at once, before anyone plays it; the existing Central Command official and Goob "Inspector" loadouts
(`Resources/Prototypes/Roles/Jobs/CentComm/official.yml:32-56`,
`Resources/Prototypes/_Goobstation/Roles/Jobs/CentComm/centralcommand.yml:230-241`) carry all-access IDs and, for the
official, a filled holster, which is too much for a role any ghost can win.

#### 2.17.4 Server: `MeritAuditRuleComponent`, `MeritInspectorComponent`, `MeritAuditRuleSystem`

```csharp
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(MeritAuditRuleSystem))]
public sealed partial class MeritAuditRuleComponent : Component
{
    [DataField] public EntProtoId Spawner = "MeritInspectorSpawner";
    [DataField] public ProtoId<DepartmentPrototype>? ForcedDepartment;   // set by merits_audit
    [DataField] public bool AdminSent;                                   // set by merits_audit: skip the CVar and crew checks
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan OfferEnds;
    // Runtime state, not data fields:
    public EntityUid? SpawnerEntity;
    public EntityUid? Inspector;
    public NetUserId? InspectorAccount;
    public string InspectorName = string.Empty;
    public ProtoId<DepartmentPrototype>? Department;
    public TimeSpan? ArrivedAt;                                          // round time
    public MeritAuditVerdict? Verdict;
    public int Heads;                                                    // receivers found; 0 = the department had no head
    public int Affected;                                                 // entries stored
}

[RegisterComponent] public sealed partial class MeritInspectorComponent : Component
{
    public EntityUid Rule;
    public bool Arrived;
}
```

`MeritInspectorComponent` is added at run time only (never in YAML), so an inspector mob spawned by hand is inert.

`public sealed partial class MeritAuditRuleSystem : StationEventSystem<MeritAuditRuleComponent>` (base class
`Content.Shared/StationEvents/Events/StationEventSystem.cs`, which provides `Station`, `ChatSystem`, `Timing` and
`Sawmill`). Dependencies: `MeritSystem`, `ServerGameTicker`, `IConfigurationManager`, `IPrototypeManager`,
`IRobustRandom`, `SharedActionsSystem`, `MobStateSystem`, `IAdminLogManager`, `IPlayerManager`, `IChatManager`,
`ChatSystem` (server).

| Member | Behaviour |
|---|---|
| `EntityUid? StartAudit(ProtoId<DepartmentPrototype>? department, bool adminSent, string? adminName = null)` | The one way a rule is added and started by hand (the admin command and the tests use it): `GameTicker.AddGameRule(Rule, force: true)`, set `ForcedDepartment` and `AdminSent`, admin-log when `adminSent`, `GameTicker.StartGameRule`. Returns the rule entity, or null when it could not be added. |
| `bool IsAuditRunning()` | True when an active rule exists that is not `Abandoned`. |
| `Started` (override) | `base.Started`. Unless `AdminSent`: set `Abandoned` and return when `enabled` or `audit_enabled` is off, when the run level is not InRound, or when `MeritSystem.CountLivingCrew() < min_crew`. Then, for everyone: the same when `ForcedDepartment` is null and `EligibleDepartments(null)` is empty, or when no arrival point is found. Otherwise spawn `Spawner` there, store `SpawnerEntity`, set `OfferEnds = Timing.CurTime + audit_wait_minutes`, write one admin-log line. The rule is **not** ended inside `Started` (ending a rule while whoever started it is still working with it proved fragile): an abandoned rule ends on its next update and does not count as running meanwhile. It still counts as the round's one occurrence; that is accepted. |
| `bool TryGetArrivalPoint(out EntityCoordinates coords)` | `TryGetRandomStation(out var station)` (`Content.Shared/GameTicking/Rules/GameRuleSystem.Goob.cs:20`). Collect every entity with `SpawnPointComponent` whose `SpawnType` is `SpawnPointType.LateJoin` (`Content.Shared/Spawners/Components/SpawnPointComponent.cs:9-37`) and whose `Station.GetOwningStation(uid)` (`Content.Shared/Station/Systems/StationSystem.cs:276`) is that station; pick one at random and use its transform coordinates. With none: `Station.TryFindRandomTile(out _, out _, out _, out coords)`, the call `RandomSpawnRule` makes (`Content.Server/StationEvents/Events/RandomSpawnRule.cs:19-23`). No map file is touched. |
| `ActiveTick` (override) | If `Abandoned`: end the rule (`GameTicker.EndGameRule`). Else if `Inspector == null`, `Timing.CurTime >= OfferEnds` and the marker has no `GhostRoleRaffleComponent` (no raffle under way; the raffle has its own 30-second limit and is removed when everyone leaves it): admin-log "nobody took the role" and end the rule. |
| `Ended` (override) | `base.Ended`. When `Inspector == null` and the marker still exists: `QueueDel(SpawnerEntity)`. So an offer nobody took goes with its rule however the rule ended (expiry, abandonment, an admin ending it). |
| `GhostRoleSpawnerUsedEvent` (broadcast subscription) | Find the active rule whose `SpawnerEntity == ev.Spawner`; none: return. Set `Inspector = ev.Spawned` and add `MeritInspectorComponent { Rule }` to the mob. |
| `MeritInspectorComponent, MindAddedMessage` (directed) | Return when `Arrived`. Set it, then `Arrive(rule, mob, args.Mind.Comp.UserId)`. The mind's user is already set when this is raised (`GhostRoleSystem.cs:615-619`: create, set user, transfer). |
| `void Arrive(...)` | `Department = ForcedDepartment ?? random of EligibleDepartments(account)`. With none: private line `merits-audit-brief-none` to the player and the rule ends (the player keeps the body as a plain visitor; there is no Audit tab). Otherwise set `InspectorAccount`, `InspectorName` (the mob's entity name), `ArrivedAt = ticker.RoundDuration()`; announce `merits-audit-announce-arrival` with the call the station goal uses (`Content.Goobstation.Server/_GraveShift/StationGoals/StationGoalSystem.Delivery.cs:187-190`: a filtered announcement to everyone who has joined the game, so miners off-station hear it too); private line `merits-audit-brief`; `AddAction(mob, OpenRecordAction)` with the same `EntProtoId` constant as the AI's button (2.9); `MeritSystem.SendState(session)`. |
| `List<ProtoId<DepartmentPrototype>> EligibleDepartments(NetUserId? exclude)` | Each id of `rules.AuditDepartments` for which `MeritSystem.CountLivingCrewByDepartment()` has at least `audit_min_department_crew`, minus `MeritSystem.DepartmentsOf(exclude)` when an account is given. |
| `MeritAuditVerdictRequestEvent` (network) | `TryVerdict(args.SenderSession, ev.Verdict, out var message)`; answer with `MeritIssueResultEvent(success, message)`. |
| `bool TryVerdict(ICommonSession session, MeritAuditVerdict verdict, out string message)` | Checks in order, each with its own message: feature enabled; the session's attached entity has `MeritInspectorComponent` and its rule still exists with a `Department` (`merits-audit-fail-not-inspector`); the session's user is `InspectorAccount` (the same message: someone else put into the body cannot rule); `Verdict == null` (`merits-audit-fail-done`); run level InRound; the entity is not dead (`merits-issue-fail-giver`). For Commend and Reprimand also: `RoundDuration() >= ArrivedAt + audit_min_minutes` (`merits-audit-fail-early`, with the minutes left) and `CountLivingCrew() >= min_crew` (`merits-issue-fail-crew`). Then `Apply`. |
| `void Apply(...)` | `Verdict = verdict`. For Commend or Reprimand: for each `(account, mindId)` of `MeritSystem.AuditReceivers(Department, InspectorAccount)` build a row (`Kind = Audit`, `Amount = +1 / -1`, `Department`, `ReasonId = "AuditCommended"` / `"AuditReprimanded"`, `GiverUserId = InspectorAccount`, `GiverName = InspectorName`, `GiverJob = null`, `ReceiverName` from the mind, `RoundId`, `IssuedAt = DateTime.UtcNow`, `Status` Pending, or Flagged when `RuleStrikes` holds) and hand it to `MeritSystem.RecordSystemEntry(row, noticeKey)`, which returns a task saying whether the entry was stored; `Heads` = the number of receivers (the department's head; 0 when it has none), `Affected` = the number stored (an account without a player row gets none). While the database has not answered `Affected` is the number of receivers, and is corrected, with an admin-log line and a fresh state for the inspector, once every write has returned. Announce `merits-audit-announce-commended` / `-reprimanded` / `-none`, or `-commended-no-head` / `-reprimanded-no-head` when `Heads` is 0. Admin log at `LogImpact.Medium`: the inspector's player, department, verdict, heads, entries. `SendState` to the inspector. End the rule. |
| `AppendRoundEndText` (override) | When `Verdict != null`: one line `merits-audit-roundend` (department, verdict word, count), or `merits-audit-roundend-no-head` for a commendation or reprimand with `Heads` 0. It is called for ended rules too (`StationGoalRuleSystem.cs:36-43` relies on the same). |
| `MeritAuditData? GetAuditData(ICommonSession session)` | For `MeritSystem.SendState`: null unless the session's attached entity has `MeritInspectorComponent` with a living rule that has a `Department` and the session's user is `InspectorAccount`. |

Additions to `MeritSystem` (2.9), all public:

- `Dictionary<ProtoId<DepartmentPrototype>, int> CountLivingCrewByDepartment()`: the loop of `CountLivingCrew`,
  keyed by `TryGetPrimaryDepartment` of the mind's job.
- `HashSet<ProtoId<DepartmentPrototype>> DepartmentsOf(NetUserId account)`: the primary departments of every mind
  whose account (2.9) is the given one and which has a job. This is what keeps a dead engineer who wins the role
  from auditing Engineering.
- `List<(NetUserId Account, EntityUid Mind)> AuditReceivers(ProtoId<DepartmentPrototype> department, NetUserId? inspector)`:
  the head of the department only (owner decision, 2026-12-22): every mind with an account whose job is a key of
  `rules.Heads` whose department list contains that department, which passes the body rule, whose `_mindJoinedAt` (the
  join time of that mind, not of the account, so a later spawn of the account does not move it) is
  at least `min_round_minutes` ago (no recorded join time passes), whose account is not the inspector's; one entry
  per account. Empty when the department has no head. (As first built: every mind for which `TryGetReceiver`
  returned that department.)
- `void RecordSystemEntry(MeritEntry row, string noticeKey)`: the tail of `FinishIssue` without reservations:
  `AddEntry`; on `null` (no player row) skip silently; else add to `_roundEntries`, settle at once if the round was
  already settled, send the receiver the notice if connected, `SendState` the receiver. No counter is read or
  written: not the per-person limit, not the giver's or the receiver's round numbers, not an alert.
- `SendState` fills `MeritStateEvent.Audit` from `MeritAuditRuleSystem.GetAuditData(session)`. The two systems
  depend on each other; entity systems may.

Round cleanup needs nothing: game rule entities and the inspector are deleted with the round.

#### 2.17.5 Events, data and the Audit tab

In `Content.Goobstation.Shared/_GraveShift/Merits/MeritAuditEvents.cs`:

```csharp
public enum MeritAuditVerdict : byte { NoFinding = 0, Commended = 1, Reprimanded = 2 }

[Serializable, NetSerializable]
public sealed record MeritAuditData(string Department, int SecondsUntilVerdict, MeritAuditVerdict? Verdict, int Affected);

[Serializable, NetSerializable]                                                    // client -> server
public sealed class MeritAuditVerdictRequestEvent(MeritAuditVerdict verdict) : EntityEventArgs
{ public readonly MeritAuditVerdict Verdict = verdict; }
```

The answer reuses `MeritIssueResultEvent`. `MeritRecordControl` gets the **Audit** tab when `State.Audit != null`:
the department's localised name, the line `merits-audit-wait` while `SecondsUntilVerdict > 0` (the client counts
down locally from the state's arrival), three buttons (Commend and Reprimand disabled until the countdown ends; all
three disabled once `Verdict` is set, replaced by `merits-audit-done`), a confirmation step ("Record it") and the
result label. `MeritClientSystem` gains `AuditVerdict(MeritAuditVerdict)`.

#### 2.17.6 Files

| File | Contents |
|---|---|
| `Content.Goobstation.Shared/_GraveShift/Merits/MeritAuditEvents.cs` | 2.17.5 |
| `Content.Goobstation.Server/_GraveShift/Merits/Audit/MeritAuditRuleComponent.cs` | 2.17.4 |
| `Content.Goobstation.Server/_GraveShift/Merits/Audit/MeritInspectorComponent.cs` | 2.17.4 |
| `Content.Goobstation.Server/_GraveShift/Merits/Audit/MeritAuditRuleSystem.cs` | 2.17.4 |
| `Content.Goobstation.Server/_GraveShift/Merits/Audit/MeritAuditCommand.cs` | 2.17.7 |
| `Resources/Prototypes/_GraveShift/Merits/audit.yml` | 2.17.8 |
| `Resources/Prototypes/_GraveShift/GameRules/merit_audit.yml` | The table and the rule (2.17.8) |
| `Content.IntegrationTests/Tests/_GraveShift/Merits/MeritAuditTest.cs` | 5.10 |

Edited for this module: `MeritSystem.cs` (four methods, one state field), `MeritEvents.cs` (`MeritStateEvent.Audit`),
`MeritClientSystem.cs`, `MeritRecordControl`, `MeritCVars.cs`, `MeritRulesPrototype.cs` and `rules.yml`
(`auditDepartments`), `merits.ftl`, the guidebook page, and the two event tables of 2.2. The two server components
appear in YAML only on the game rule; the client ignores component types it does not know
(`Content.Client/Entry/EntryPoint.cs:105`), as it does for the station goal's rule component.

#### 2.17.7 Admin command

`merits_audit [department]` (`[AdminCommand(AdminFlags.Admin)]`, `LocalizedEntityCommands`): refuses when an audit
rule is already active or the round is not running; otherwise adds the game rule `MeritDepartmentAudit`, sets
`AdminSent` and, if a department was given (it must be one of `auditDepartments`), `ForcedDepartment`, then starts
it (through `MeritAuditRuleSystem.StartAudit`, 2.17.4). A rule that finds it has nowhere to send the inspector is
marked abandoned and the command prints `cmd-merits-audit-failed`. A forced audit skips the CVar and crew-count checks
at the start; the 15 minutes and the minimum crew at verdict time still apply. An unwanted verdict is undone with
`merits_void` per entry; the admin log line of the verdict names the round and the count.

#### 2.17.8 Prototypes and locale

`Resources/Prototypes/_GraveShift/GameRules/merit_audit.yml` (shape of `station_goals.yml:8-29`):

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later
# Department audit: nested into BasicCalmEventsTable (GameRules/events.yml) and DynamicGameRulesTable
# (GameRules/roundstart.yml). Never the table inside DynamicRule (it skips EventManagerSystem.CanRun).
- type: entityTable
  id: MeritAuditEventsTable
  table: !type:AllSelector
    children:
    - id: MeritDepartmentAudit

- type: entity
  parent: BaseGameRule # no start delay
  id: MeritDepartmentAudit
  components:
  - type: StationEvent
    weight: 5
    earliestStart: 20
    minimumPlayers: 10
    maxOccurrences: 1 # once per round
    duration: null # ends itself: offer expired, no department, or verdict given
    occursDuringRoundEnd: false
    eventType: Neutral
  - type: GameRule
    chaosScore: 0
  - type: MeritAuditRule
```

`Resources/Prototypes/_GraveShift/Merits/audit.yml` (marker shape from
`Resources/Prototypes/Entities/Markers/Spawners/ghost_roles.yml:18-39`; mob shape from `interns.yml:70-80`; PDA
child shape from `Resources/Prototypes/_Goobstation/Entities/Objects/Devices/pda.yml:221-227`; ID sprite layers
from `CentcomIDCard`, `Resources/Prototypes/Entities/Objects/Misc/identification_cards.yml:695-714`). Every item
and sprite named exists today; nothing new is drawn:

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later
- type: entity
  parent: MarkerBase
  id: MeritInspectorSpawner
  name: ghost role spawn point
  suffix: department inspector
  components:
  - type: GhostRole
    name: ghost-role-information-merit-inspector-name
    description: ghost-role-information-merit-inspector-description
    rules: ghost-role-information-merit-inspector-rules
    raffle:
      settings: default
  - type: GhostRoleMobSpawner
    prototype: MobHumanMeritInspector
  - type: Sprite
    sprite: Markers/jobs.rsi
    layers:
    - state: green
    - state: centcom

- type: entity
  parent: MobHuman
  id: MobHumanMeritInspector
  name: department inspector
  suffix: Human
  components:
  - type: RandomHumanoidAppearance
    randomizeName: true
  - type: Loadout
    prototypes: [ MeritInspectorGear ]
  - type: MindShield
  - type: AntagImmune

- type: startingGear
  id: MeritInspectorGear
  equipment:
    jumpsuit: ClothingUniformJumpsuitCentcomOfficial
    shoes: ClothingShoesBootsLaceup
    head: ClothingHeadHatCentcomcap
    back: ClothingBackpackSatchelLeather
    belt: BoxFolderCentComClipboard
    ears: ClothingHeadsetAltCentCom
    id: MeritInspectorPDA

- type: entity
  parent: CentcomPDA
  id: MeritInspectorPDA
  name: department inspector's PDA
  components:
  - type: Pda
    id: MeritInspectorIDCard

- type: entity
  parent: IDCardStandard
  id: MeritInspectorIDCard
  name: department inspector's ID card
  components:
  - type: Sprite
    layers:
    - state: centcom
    - sprite: Interface/Misc/job_icons.rsi
      offset: -0.09375, 0.0625
      state: Nanotrasen
  - type: IdCard
    jobTitle: merits-inspector-job-title
    jobIcon: JobIconNanotrasen
  # Department doors and maintenance only. No Command: that tag also opens the communications console and
  # the teleporter console.
  - type: Access
    tags: [ Maintenance, Engineering, Medical, Research, Security, Cargo, Service ]
```

The ID carries no `Command` access. An earlier revision of this block listed it; `Command` is what the
communications computer and the station teleporter console check (`Resources/Prototypes/Entities/Structures/
Machines/Computers/computers.yml`, `ComputerComms` and the teleporter console), so a raffled ghost role could have
made announcements, changed the alert level and called or recalled the evacuation shuttle. That contradicted
2.17.1 item 2 and 2.17.9, and `Command` is not one of the `auditDepartments`. The inspector therefore cannot open
the bridge doors; whether they should is an owner question (9.1 item 25). `AuditPrototypesAreConsistent` pins the
seven tags.

To check when writing the file (each is a one-line fix if wrong): that the `green` and `centcom` states of
`Markers/jobs.rsi` layer as on the existing markers; that `MobHuman` accepts the clipboard in the belt slot (Goob's
`InspectorGear` does the same, `centralcommand.yml:240`); that the seven access ids are the level ids and not the
group ids of the same name (`Resources/Prototypes/Access/*.yml` defines both); that the entity spawn tests accept a
`MobHuman` child with `MindShield` (the Central Command humanoid settings add the same component,
`Resources/Prototypes/_Goobstation/Entities/Mobs/Player/admeme.yml:13-14`).

Locale, appended to `merits.ftl`:

```ftl
ghost-role-information-merit-inspector-name = Department inspector
ghost-role-information-merit-inspector-description = Central Command has sent you to audit one department of the station. Watch it work, then commend it, reprimand it, or report no finding. A commendation or reprimand goes on the record of the department's head.
ghost-role-information-merit-inspector-rules = You are not an antagonist. You are an impartial official: do not take sides, do not do the crew's work for them, and judge only what you see during your visit.
merits-inspector-job-title = Department Inspector

merits-tab-audit = Audit
merits-audit-department = Department under audit: { $department }
merits-audit-wait = You may commend or reprimand in { $minutes } min.
merits-audit-commend = Commend the department
merits-audit-reprimand = Reprimand the department
merits-audit-none = No finding
merits-audit-done = Your verdict is on record.
merits-audit-ok = { $count ->
    [0] The verdict is announced, but the entry for the department's head could not be stored.
    [one] Recorded for the department's head.
   *[other] Recorded for the department's { $count } heads.
}
merits-audit-ok-no-head = The verdict is announced. The department has no head on record this shift, so no entry was recorded.
merits-audit-ok-none = Recorded: no finding.
merits-audit-fail-not-inspector = You are not conducting an audit.
merits-audit-fail-done = You have already given your verdict.
merits-audit-fail-early = Too early. You may commend or reprimand in { $minutes } min.

merits-audit-brief = You are auditing { $department }. Watch how the department works. After { $minutes } minutes, open your Service Record and give your verdict on the Audit tab. A commendation or reprimand goes on the service record of the department's head, and of nobody else. You cannot change it afterwards.
merits-audit-brief-none = No department can be audited this shift. You are free to look around the station.
merits-audit-announce-arrival = Central Command has sent Inspector { $name } to audit { $department }. Their findings will go on the service record of the department's head.
merits-audit-announce-commended = Central Command audit of { $department }: commended. A merit goes on the service record of the department's head.
merits-audit-announce-commended-no-head = Central Command audit of { $department }: commended. The department has no head on record this shift, so nothing is recorded.
merits-audit-announce-reprimanded = Central Command audit of { $department }: reprimanded. A demerit goes on the service record of the department's head.
merits-audit-announce-reprimanded-no-head = Central Command audit of { $department }: reprimanded. The department has no head on record this shift, so nothing is recorded.
merits-audit-announce-none = Central Command audit of { $department }: no finding.
merits-audit-roundend = Audit of { $department }: { $verdict } ({ $count ->
    [0] nothing recorded
    [one] recorded for the department's head
   *[other] recorded for { $count } heads of the department
})
merits-audit-roundend-no-head = Audit of { $department }: { $verdict } (no head on record, nothing recorded)
merits-audit-verdict-commended = commended
merits-audit-verdict-reprimanded = reprimanded
merits-audit-verdict-none = no finding

merits-reason-AuditCommended = Audit commendation
merits-reason-AuditReprimanded = Audit reprimand
merits-history-giver-audit = Recorded by Inspector { $name }, Central Command
merits-notice-audit-commended = Inspector { $name } commended { $department }. As its head, a MERIT is recorded for you; it is filed at the end of the shift.
merits-notice-audit-reprimanded = Inspector { $name } reprimanded { $department }. As its head, a DEMERIT is recorded for you; it is filed at the end of the shift.

cmd-merits_audit-desc = Starts a department audit: an inspector ghost role whose verdict moves the standing of one department's head by 1.
cmd-merits_audit-help = Usage: merits_audit [department]
cmd-merits-audit-running = An audit is already running.
cmd-merits-audit-no-round = No round is running.
```

#### 2.17.9 Abuse limits

| Abuse | Limit |
|---|---|
| A friend takes the role to boost a department's head | The inspector does not choose the department (random draw at arrival); the role is raffled, not first come; the effect is 1 point for one player (the head); at most one audit per round, and only in some rounds |
| A crew member of the department dies, takes the role and commends their own department | Departments the inspector's account belonged to this round are never drawn; the inspector's own account is never among the receivers |
| Drive-by verdict | Commend and Reprimand need 15 minutes on station and 5 living crew |
| Collecting the audit merit by joining late as the head | The head must have joined at least 10 minutes before the verdict |
| A head leaving the round to dodge a reprimand | A head who died, left or ghosted still gets the entry |
| Someone else in the inspector's body (mind swap, admin control) | The verdict is accepted only from the account that took the role |
| A spiteful reprimand | It is one demerit: lapses in 30 days, floor -3, voidable; every verdict is in the admin log with the inspector's account, which is also stored as the giver of each entry (shown by `merits_show`) |
| Killing the inspector to dodge a reprimand | Works (no verdict, nothing recorded); it is an ordinary in-round crime against a Central Command official and is left to Security and the server rules |
| The inspector misuses the visit | No weapon; department-door access only; mindshielded and exempt from antagonist selection; the ghost-role rules text says they are an impartial non-antagonist |

Not defended against: an inspector who commends or reprimands without having looked. That is a judgement, like a
head's merit, and has the same remedies (admin log, `merits_void`).

### 2.18 Module C - command exam (owner decision D8: built)

A short written test on how this station is commanded. Passing it once is part of qualifying for the seven command
jobs. It adds files and stores its results in the ledger of 2.3, so there is no second migration.

#### 2.18.1 Player-facing behaviour

- **Where.** The Service Record window has a tab **Command exam** for everyone. The window opens from the PDA app,
  from the AI's action button, from the lobby screen's **Service Record** button (owner decision, 2026-12-22), and
  with the console command `merits`, which works in the lobby, as a ghost and in game (2.11). So the exam can be taken before ever joining a round. No new art: the tab is text, radio buttons and
  two buttons.
- **What.** "Start" draws 10 questions from a pool of 25 (2.18.3), each with four answers in a shuffled order. The
  player picks one answer per question and presses "Hand in". 8 or more right answers pass.
- **Open book.** Every question is answered by the Standard Operating Procedures pages and the Service Record and
  Station Goals pages of the in-game guidebook, and the player may read them while answering. There is no time
  limit. The exam checks that a future head has read the procedures; it is not a secret, and its answer key ships
  in the game files like all other game text.
- **Result.** The result shows the score, not which answers were wrong. A pass is permanent and is shown on the tab
  and beside each command job on the My record tab. After a fail the next attempt is possible 30 minutes later; the
  tab shows the time left. Passes and fails appear in the history as entries without points.
- **One attempt at a time.** Leaving the window or the server does not cancel an attempt and does not count as a
  fail: "Start" shows the same questions again until they are handed in (or the server restarts, which discards the
  open attempt without a fail). So a player cannot re-roll for easier questions.
- **Already passed.** The tab says so and offers no new attempt.

#### 2.18.2 How it composes with the gate

- The exam belongs to the seven gates marked `exam: true` in the rules prototype (2.5): the five department heads,
  the Head of Personnel and the Captain. The four senior jobs do not need it.
- While `graveshift.merits.exam_required` is true, **qualifying** for such a job means standing and a passed exam
  (2.10 `Qualifies`). There is one notion of "qualifies", used both for the lock and for the safety valve.
- Therefore the owner's rule from D2 covers the exam too: a command job stays open to everyone, exam or not, while
  fewer than 3 accounts qualify for it. On a new server nobody is stopped by the exam; once 3 accounts have the
  standing and the pass, the job locks for everyone who lacks either, and the job list says which: the standing
  line, the line "Pass the command exam first.", or both.
- Why the exam is folded into the valve rather than checked on its own: checked alone it would lock all seven
  command jobs for every player on the first day until each had sat it, which contradicts "command can never end up
  empty" and would also break every existing test that spawns a head (`JobTest` assigns Captain to fresh test
  players). Folded in, an empty database means every gate is open.
- With `gate` off nothing locks, exam included. With `exam_required` off the exam can still be taken and is still
  recorded, but counts for nothing.
- A pass has no points: it never changes standing (`MeritMath.Standing` skips kind Exam) and is not a merit.

#### 2.18.3 The question pool

`[Prototype] public sealed partial class MeritExamPrototype : IPrototype` (kind `meritExam`), in
`Content.Goobstation.Shared/_GraveShift/Merits/MeritExamPrototype.cs`:

```csharp
[IdDataField] public string ID { get; private set; } = default!;
[DataField(required: true)] public List<string> Questions = new();   // question ids
[DataField] public int QuestionsPerAttempt = 10;
[DataField] public int PassMark = 8;
```

`Resources/Prototypes/_GraveShift/Merits/exam.yml`: one instance `Default` listing the 25 ids below. Text lives in
the locale file under fixed keys: `merits-exam-q-<id>` is the question, `merits-exam-q-<id>-a1` to `-a4` the
answers, and **`-a1` is always the right one**. The server shuffles the four per attempt, so the position on screen
says nothing. This keeps the prototype free of an index that could drift from the text.

The questions are ours, written for this document from the pages named in brackets (all under
`Resources/ServerInfo/_Goobstation/Guidebook/SoP/` unless a path is given). They ask what the page says; they do not
quote it. The owner approves the wording (9.1). In FTL form, to be appended to `merits.ftl`:

```ftl
# [StandardProcedures/CommandSuccession.xml]
merits-exam-q-succession = The Captain is lost for good. Who is first in line to become Acting Captain?
merits-exam-q-succession-a1 = The Head of Personnel
merits-exam-q-succession-a2 = The Head of Security
merits-exam-q-succession-a3 = The Nanotrasen Representative
merits-exam-q-succession-a4 = Whoever reaches the bridge first
merits-exam-q-vip-command = May the Nanotrasen Representative or the Blueshield Officer take command of the station?
merits-exam-q-vip-command-a1 = No. They never hold a command position here
merits-exam-q-vip-command-a2 = Yes, whenever there is no Captain
merits-exam-q-vip-command-a3 = Only the Blueshield Officer, and only on red alert
merits-exam-q-vip-command-a4 = Yes, if the heads vote for it
merits-exam-q-succession-skip = You are next in line for Acting Captain but do not want the post. What applies?
merits-exam-q-succession-skip-a1 = You may decline, with a valid reason, and the next in line is asked
merits-exam-q-succession-skip-a2 = You must accept; the list cannot be skipped
merits-exam-q-succession-skip-a3 = You pick anyone you like to take your place
merits-exam-q-succession-skip-a4 = The post stays empty until Central Command sends a Captain
# [StandardProcedures/HiringTransfers.xml, Jobs/Command/CaptainSOP.xml]
merits-exam-q-acting-title = With no Chief Engineer aboard, an engineer is promoted to lead Engineering. What is their title?
merits-exam-q-acting-title-a1 = Acting Chief Engineer
merits-exam-q-acting-title-a2 = Chief Engineer
merits-exam-q-acting-title-a3 = Senior Engineer
merits-exam-q-acting-title-a4 = Their old title; only the access changes
merits-exam-q-acting-who = Who should be appointed Acting Head of a department that has no head?
merits-exam-q-acting-who-a1 = A member of that department
merits-exam-q-acting-who-a2 = A Security Officer, to keep order
merits-exam-q-acting-who-a3 = The Nanotrasen Representative
merits-exam-q-acting-who-a4 = The first crew member who asks
merits-exam-q-acting-approval = Who approves a promotion to Acting Head of a department?
merits-exam-q-acting-approval-a1 = The Captain or Acting Captain
merits-exam-q-acting-approval-a2 = The Head of Personnel alone, since they print the ID
merits-exam-q-acting-approval-a3 = A vote of the department
merits-exam-q-acting-approval-a4 = Nobody; the most senior member simply takes over
merits-exam-q-vip-promote = Can the Captain promote a crew member to Nanotrasen Representative or Blueshield Officer?
merits-exam-q-vip-promote-a1 = Not without authorisation from Central Command
merits-exam-q-vip-promote-a2 = Yes, the Captain may fill any post on the station
merits-exam-q-vip-promote-a3 = Yes, if the Head of Personnel agrees
merits-exam-q-vip-promote-a4 = Only when the post has been empty for the whole shift
merits-exam-q-new-command = Someone is newly hired into Security or Command. What should happen before they start?
merits-exam-q-new-command-a1 = They are mindshielded and checked for implants and contraband
merits-exam-q-new-command-a2 = They are issued a weapon from the armoury
merits-exam-q-new-command-a3 = They are announced over the station's communications console
merits-exam-q-new-command-a4 = Nothing; the new ID is all they need
# [Jobs/Command/CaptainSOP.xml]
merits-exam-q-captain-security = A Captain spends the shift patrolling and making arrests like an officer. Is that correct conduct?
merits-exam-q-captain-security-a1 = No. The Captain manages the station; acting as Security without good reason can cost them the post
merits-exam-q-captain-security-a2 = Yes. The Captain is the highest-ranking security officer
merits-exam-q-captain-security-a3 = Yes, as long as the Head of Security is told
merits-exam-q-captain-security-a4 = Only on green alert
merits-exam-q-disk = Where does the nuclear authentication disk belong?
merits-exam-q-disk-a1 = On the Captain's person, at all times
merits-exam-q-disk-a2 = Locked in the vault
merits-exam-q-disk-a3 = With the Head of Security
merits-exam-q-disk-a4 = In the Captain's locker
merits-exam-q-captain-leave = When may the Captain leave the station?
merits-exam-q-captain-leave-a1 = Only with specific permission from Central Command
merits-exam-q-captain-leave-a2 = Whenever the Head of Personnel is left in charge
merits-exam-q-captain-leave-a3 = For salvage trips, if they carry a radio
merits-exam-q-captain-leave-a4 = Never, under any circumstances
merits-exam-q-local-first = Two heads are in a dispute that is disrupting the shift. What does the Captain do first?
merits-exam-q-local-first-a1 = Try to settle it on the station before involving Central Command
merits-exam-q-local-first-a2 = Fax Central Command at once and wait
merits-exam-q-local-first-a3 = Dismiss both heads
merits-exam-q-local-first-a4 = Call the evacuation shuttle
# [Jobs/Command/HeadOfPersonnelSOP.xml]
merits-exam-q-hop-access = A scientist asks the Head of Personnel for access to Engineering. What is needed?
merits-exam-q-hop-access-a1 = The Chief Engineer's authorisation
merits-exam-q-hop-access-a2 = Nothing; access is the Head of Personnel's to give
merits-exam-q-hop-access-a3 = The Research Director's authorisation
merits-exam-q-hop-access-a4 = A fee paid into the station account
merits-exam-q-hop-security = No Head of Security is aboard. Who may authorise a transfer into Security?
merits-exam-q-hop-security-a1 = The Captain or the Warden
merits-exam-q-hop-security-a2 = The Head of Personnel, on their own judgement
merits-exam-q-hop-security-a3 = Any Security Officer
merits-exam-q-hop-security-a4 = Nobody until a Head of Security arrives
merits-exam-q-hop-captain-access = Who may the Head of Personnel give Captain-level access?
merits-exam-q-hop-captain-access-a1 = Only the Acting Captain
merits-exam-q-hop-captain-access-a2 = Any head of staff who asks
merits-exam-q-hop-captain-access-a3 = Themselves, for emergencies
merits-exam-q-hop-captain-access-a4 = The Blueshield Officer
# [StandardProcedures/FiringDemotion.xml]
merits-exam-q-dismiss-id = A crew member is fully dismissed. What happens to their ID?
merits-exam-q-dismiss-id-a1 = It is marked Terminated and cut down to maintenance access
merits-exam-q-dismiss-id-a2 = It is destroyed and they get none
merits-exam-q-dismiss-id-a3 = Nothing; they are simply told to stop working
merits-exam-q-dismiss-id-a4 = It keeps its access but loses the job title
merits-exam-q-dismiss-who = Who authorises a dismissal or demotion in ordinary circumstances?
merits-exam-q-dismiss-who-a1 = The relevant head of staff or the Captain
merits-exam-q-dismiss-who-a2 = Any two members of the department
merits-exam-q-dismiss-who-a3 = Security, after an arrest
merits-exam-q-dismiss-who-a4 = The Head of Personnel alone
# [Jobs/Command/CommandSOP.xml]
merits-exam-q-heads-arrest = A head who is not the Head of Security is attacked and overpowers the attacker. What may they do?
merits-exam-q-heads-arrest-a1 = Detain the attacker and hand them to Security; sentencing is not theirs
merits-exam-q-heads-arrest-a2 = Set a brig time themselves
merits-exam-q-heads-arrest-a3 = Nothing; only Security may restrain anyone
merits-exam-q-heads-arrest-a4 = Search the whole department for accomplices
# [Jobs/Command/ChiefEngineerSOP.xml, ChiefMedicalOfficerSOP.xml, QuartermasterSOP.xml, ResearchDirectorSOP.xml, HeadOfSecuritySOP.xml]
merits-exam-q-ce-first = The shift has just started and you are Chief Engineer. What comes before anything else?
merits-exam-q-ce-first-a1 = Getting the station's engine set up and supplying power
merits-exam-q-ce-first-a2 = Handing out building permits
merits-exam-q-ce-first-a3 = Setting up atmospherics yourself
merits-exam-q-ce-first-a4 = Taking the fire axe out of its case
merits-exam-q-cmo-mixtures = A chemist wants to make an explosive mixture. When may the Chief Medical Officer allow it?
merits-exam-q-cmo-mixtures-a1 = With the Captain's consent, or in a clear and urgent danger to the station
merits-exam-q-cmo-mixtures-a2 = Whenever the chemist promises to be careful
merits-exam-q-cmo-mixtures-a3 = Never, whatever the situation
merits-exam-q-cmo-mixtures-a4 = If Science asks for it in writing
merits-exam-q-qm-weapons = On a quiet shift someone asks Cargo to order Security weapons. Whose permission does the Quartermaster need?
merits-exam-q-qm-weapons-a1 = The Head of Security's or the Captain's
merits-exam-q-qm-weapons-a2 = None; the Quartermaster decides all orders
merits-exam-q-qm-weapons-a3 = The Head of Personnel's
merits-exam-q-qm-weapons-a4 = The person paying for it
merits-exam-q-rd-laws = The Research Director wants to change the station AI's laws. What approval is needed?
merits-exam-q-rd-laws-a1 = The Captain's and another head's; the Captain's alone if there is no other head
merits-exam-q-rd-laws-a2 = None; the AI belongs to Science
merits-exam-q-rd-laws-a3 = The AI's own agreement
merits-exam-q-rd-laws-a4 = A majority of the Science department
merits-exam-q-hos-overrule = May the Head of Security overrule the Captain?
merits-exam-q-hos-overrule-a1 = Only when the Captain's decision plainly breaks procedure or Space Law, and Central Command is then told
merits-exam-q-hos-overrule-a2 = Always, in matters of security
merits-exam-q-hos-overrule-a3 = Never, whatever the order
merits-exam-q-hos-overrule-a4 = Only on red alert
# [StandardProcedures/EarlyEvacuationSOP.xml]
merits-exam-q-early-launch = When may the evacuation shuttle be launched early?
merits-exam-q-early-launch-a1 = Only when there is an immediate threat to the shuttle itself
merits-exam-q-early-launch-a2 = As soon as all heads are aboard
merits-exam-q-early-launch-a3 = When most of the crew ask for it
merits-exam-q-early-launch-a4 = Whenever the Captain is tired of waiting
# [Resources/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml, this design]
merits-exam-q-record-scope = You are Chief Engineer and saw outstanding work by a doctor. How can it reach their service record?
merits-exam-q-record-scope-a1 = Tell the Captain, the Head of Personnel or the Chief Medical Officer; you can only record entries for Engineering
merits-exam-q-record-scope-a2 = Record a merit yourself; any head may commend anyone
merits-exam-q-record-scope-a3 = Print a commendation form; the paper counts as a merit
merits-exam-q-record-scope-a4 = It cannot; only the AI records merits
```

That is 25 questions: 3 on succession, 5 on hiring and promotion, 4 on the Captain, 3 on the Head of Personnel, 2
on dismissal, 1 on command conduct, 5 on the department heads, 1 on evacuation and 1 on the Service Record. Facts
used, with where each was read: succession order and the two Central Command roles never commanding, declining a
succession (`StandardProcedures/CommandSuccession.xml`); "Acting" title, appointing from the department, approval by
the Captain, Central Command roles, mindshield on hiring (`StandardProcedures/HiringTransfers.xml`,
`Jobs/Command/CaptainSOP.xml` items 2 and 11); Captain not acting as Security, the disk, leaving the station,
resolving locally (`CaptainSOP.xml` items 1, 6, 7, 8); department access, Security transfers, Captain access
(`Jobs/Command/HeadOfPersonnelSOP.xml` items 1, 2); terminated IDs and who authorises
(`StandardProcedures/FiringDemotion.xml` items 1, 3); heads may detain but not sentence
(`Jobs/Command/CommandSOP.xml` item 2); engine first (`ChiefEngineerSOP.xml` item 1); dangerous mixtures
(`ChiefMedicalOfficerSOP.xml` item 3); Security orders (`QuartermasterSOP.xml` item 4); AI laws
(`ResearchDirectorSOP.xml` item 5); overruling the Captain (`HeadOfSecuritySOP.xml` item 5); early launch
(`StandardProcedures/EarlyEvacuationSOP.xml` item 1); the last from section 1.2 of this design. If an SOP page is
later changed, the matching question is changed with it; `ExamIsConsistent` (5.1) only checks form, not truth.

#### 2.18.4 Storage (no migration)

Options considered: (a) a boolean column on `player` (an edit to an official table and its migration history),
(b) a new table `gs_merit_exam` (a second table, a second pair of snapshot blocks), (c) rows in `gs_merit_entry`.
(c) is the smallest correct one and is used: the table of 2.3 already has every column needed, the kind value
`Exam` was reserved from the start, the per-player cache already loads the rows, and admins get view and void for
free. **The migration of 2.3 is unchanged and there is no further one.**

A finished attempt writes one row through `MeritManager.AddEntry`:

| Column | Value |
|---|---|
| `ReceiverUserId` | the player's account |
| `GiverUserId`, `GiverJob` | null |
| `GiverName` | null (an admin's name for `merits_exam ... pass`) |
| `Department` | `MeritMath.ExamDepartment` (`"Command"`; text only, the column has no foreign key) |
| `Amount` | 0 |
| `Kind` | `Exam` |
| `Status` | `Filed` at once (nothing waits for round end; an attempt in the lobby has no round) |
| `ReasonId` | `ExamPassed` or `ExamFailed` |
| `Note` | the score, for example `8/10` |
| `ReceiverName` | the session's name |
| `RoundId` | `ticker.RoundId` (0 before the first round; the column is a plain number) |
| `IssuedAt` | `DateTime.UtcNow` |

Consequences checked against the rest of the design: `MeritMath.Standing` and `GetMeritStandingSumsAsync` take only
kinds Award, AdminGrant and Audit (2.3, 2.7), so the rows never touch standing; `FileStaleMeritEntriesAsync` and
`Settle` take only open rows, and these are Filed; the pair-limit and reciprocal counts take kind Award with a giver
(2.9); the receiver's per-round slots are in-memory counters the exam never touches. "Passed" is: a row of kind
Exam, `ReasonId` `ExamPassed`, status Filed. Voiding that row with `merits_void` revokes the pass; voiding a fail
row removes its retry wait. A guest without a stored player row cannot have a result stored (2.3 `AddEntry` returns
null); the player is told (`merits-exam-fail-storage`) and may simply sit it again.

#### 2.18.5 Events and data

In `Content.Goobstation.Shared/_GraveShift/Merits/MeritExamEvents.cs`:

```csharp
[Serializable, NetSerializable]                        // part of MeritStateEvent; never null
public sealed record MeritExamData(bool Required, bool Passed, int RetrySeconds, int Questions, int PassMark);

[Serializable, NetSerializable]                        // one question of an attempt; Order = the four answer numbers (1-4) as shown
public sealed record MeritExamQuestion(string Id, byte[] Order);

[Serializable, NetSerializable] public sealed class MeritExamStartRequestEvent : EntityEventArgs;          // client -> server

[Serializable, NetSerializable]                                                                            // server -> owner
public sealed class MeritExamQuestionsEvent(List<MeritExamQuestion> questions) : EntityEventArgs { ... }

[Serializable, NetSerializable]                                                                            // client -> server
public sealed class MeritExamSubmitEvent(byte[] chosen) : EntityEventArgs { ... }    // per question: position picked (0-3)

[Serializable, NetSerializable]                                                                            // server -> owner
public sealed class MeritExamResultEvent(bool finished, bool passed, int score, int total, string message) : EntityEventArgs { ... }
```

The client sends back positions, not answer numbers; the server maps a position through the attempt's `Order` and
counts those that map to 1. The exam is not secret from a modified client: `Order` is sent, and by the convention
of 2.18.3 answer 1 is the right one, so the position where `Order` is 1 is the right position (and the answer texts
ship in the locale files anyway). That is accepted, in line with 2.18.1: the exam is an open-book reading check on
the honour system, and nothing is built to make it resist a modified client. Doing so would mean keeping both the
key and the answer texts on the server and sending resolved text per position, which is a different design; it is
listed for the owner in 9.1 item 17. `message` is localised by
the server and is used for refusals (`finished` false) and for the result line.

#### 2.18.6 Server `MeritExamSystem`, client

`Content.Goobstation.Server/_GraveShift/Merits/MeritExamSystem.cs`, `public sealed partial class MeritExamSystem :
EntitySystem`. Dependencies: `MeritManager`, `MeritSystem`, `MeritGateSystem`, `ServerGameTicker`,
`IPrototypeManager`, `IRobustRandom`, `IConfigurationManager`, `IAdminLogManager`.

State: `Dictionary<NetUserId, List<MeritExamQuestion>> _attempts`. **Not** cleared on round restart (an attempt begun
in the lobby survives the round starting); entries are removed on hand-in, and the dictionary dies with the server.
An entry is a few dozen bytes; no cap is needed beyond one per account.

| Member | Behaviour |
|---|---|
| `MeritExamStartRequestEvent` (network) | `TryStart(args.SenderSession.UserId, out var questions, out var message)`; send `MeritExamQuestionsEvent`, or `MeritExamResultEvent(finished: false, ..., message)` |
| `bool TryStart(NetUserId user, out List<MeritExamQuestion> questions, out string message)` | Refuse, in order: feature off (`merits-issue-fail-disabled`); the manager has no rows loaded for the user, or the user's last hand-in is still being stored (`merits-exam-fail-loading`); `HasPassedExam` (`merits-exam-fail-passed`); `exam_retry_minutes > 0` and `LastExamFail + retry > UtcNow` (`merits-exam-fail-wait`, minutes left, rounded up). If `_attempts` has the user, return that attempt. Otherwise draw `QuestionsPerAttempt` distinct ids from the prototype at random, give each a random permutation of 1-4, store and return. Works at any run level, with or without a mind. |
| `MeritExamSubmitEvent` (network) | `TrySubmit(user, ev.Chosen, out var result)`; send the result |
| `bool TrySubmit(NetUserId user, IReadOnlyList<byte> chosen, ...)` | Refuse, in order, without ending the attempt: feature off (`merits-issue-fail-disabled`); a hand-in of this user is still being stored (`merits-exam-fail-loading`); `HasPassedExam` (`merits-exam-fail-passed`; this one drops the attempt); the retry wait is running (`merits-exam-fail-wait`); no open attempt, or `chosen` not exactly one valid position (0-3) per question (`merits-exam-fail-incomplete`). Otherwise remove the attempt, add the user to `_storing`, count, `passed = score >= PassMark`, build the row of 2.18.4 and start `Finish` (not awaited). |
| `async Task Finish(...)` | `await _manager.AddEntry(row)`, and in a `finally` remove the user from `_storing`. On `null`: result with `merits-exam-fail-storage`. Else admin log at `LogImpact.Low` ("{player} passed / failed the command exam, 8/10"), result with `merits-exam-passed` or `merits-exam-failed`; on a pass `await _merits.RecountAndPush()` (recount, then state to everyone, since the waived jobs may have changed); `MeritSystem.SendState(session)` if connected. |
| `MeritExamData GetExamData(NetUserId user)` | For `SendState`: `Required` = `exam_required`, `Passed`, `RetrySeconds` (0 when none), and the two numbers from the prototype |
| `Task<bool> AdminPass(NetUserId user, string adminName)`, `Task<int> AdminReset(NetUserId user)` | 2.18.9 |

`MeritSystem.SendState` fills `MeritStateEvent.Exam` from `GetExamData`. Rate limiting: a start request returns the
open attempt, and a hand-in either ends it (and starts the retry wait on a fail) or is refused without a database
write. One window had to be closed for this to hold on a real database: the fail row reaches the manager's cache
only when the write returns, which is a later tick (`ServerDbManager.RunDbCommand` uses `Task.Run`), so between
hand-in and that moment neither the wait nor a pass can be read from the rows. `HashSet<NetUserId> _storing` holds
the accounts in that window; `TryStart` and `TrySubmit` refuse while an account is in it. Without it a modified
client that sent hand-in and start together got a fresh attempt each time, with no wait and one ledger row per
cycle. The test database answers within the call, so `HandInBeingStoredBlocksNewAttempt` holds the write open
through the test hook `MeritManager.BeforeStoreForTest`.

Client: `MeritClientSystem` gains `event Action<List<MeritExamQuestion>>? ExamQuestions`,
`event Action<MeritExamResultEvent>? ExamResult`, `StartExam()`, `SubmitExam(byte[] chosen)`. The **Command exam**
tab of `MeritRecordControl`:

- idle: the intro `merits-exam-intro` (with the two numbers), then one of: `merits-exam-status-passed`,
  `merits-exam-status-wait` (minutes, counted down locally), or the Start button; under it `merits-exam-status-need`
  or `merits-exam-status-optional` according to `State.Exam.Required`;
- running: a scroll container with, per question, a label `Loc.GetString($"merits-exam-q-{id}")` and four radio
  buttons in one `ButtonGroup` whose texts are `merits-exam-q-{id}-a{Order[i]}`; "Hand in" enabled when every
  question has a choice;
- after the result: the message, then back to idle with the new state.

The history list shows a row of kind Exam as `merits-history-row-exam` (date, result, score from the note) instead
of the points line.

#### 2.18.7 Files

| File | Contents |
|---|---|
| `Content.Goobstation.Shared/_GraveShift/Merits/MeritExamPrototype.cs` | 2.18.3 |
| `Content.Goobstation.Shared/_GraveShift/Merits/MeritExamEvents.cs` | 2.18.5 |
| `Content.Goobstation.Server/_GraveShift/Merits/MeritExamSystem.cs` | 2.18.6, and the `merits_exam` command class at its end or in `MeritCommands.cs` |
| `Resources/Prototypes/_GraveShift/Merits/exam.yml` | `meritExam` `Default` |
| `Content.IntegrationTests/Tests/_GraveShift/Merits/MeritExamTest.cs` | 5.9 |

Edited for this module: `MeritCVars.cs` (two CVars), `MeritRulesPrototype.cs` and `rules.yml` (`exam` on gates),
`MeritEvents.cs` (`MeritStateEvent.Exam`), `MeritMath.cs` (three constants), `MeritManager.cs` (two helpers and a
pass-through), the database partials (`GetMeritExamPassersAsync`), `MeritGateSystem.cs` (`Qualifies`, the count),
`MeritSystem.cs` (`SendState`), `MeritClientSystem.cs`, `MeritRecordControl`, `MeritCommands.cs`, `merits.ftl`, the
guidebook page. The `meritExam` kind is shared, so the client needs no ignore line. No existing official or Goob
file is edited for the exam.

#### 2.18.8 Locale

Appended to `merits.ftl`, besides the 125 question lines of 2.18.3:

```ftl
merits-tab-exam = Command exam
merits-exam-intro = { $questions } questions on how this station is commanded. { $pass } right answers pass. Everything asked is in the Standard Operating Procedures of the guidebook, and you may read them while you answer.
merits-exam-status-passed = You have passed the command exam.
merits-exam-status-wait = You can try again in { $minutes } min.
merits-exam-status-need = A passed exam is part of qualifying for the command jobs.
merits-exam-status-optional = The exam is not required at present.
merits-exam-start = Start
merits-exam-submit = Hand in
merits-exam-passed = Passed: { $score } of { $total }.
merits-exam-failed = Not passed: { $score } of { $total }. You can try again in { $minutes } min.
merits-exam-fail-loading = Your record is still loading. Try again in a moment.
merits-exam-fail-passed = You have already passed.
merits-exam-fail-wait = You can try again in { $minutes } min.
merits-exam-fail-incomplete = Answer every question first.
merits-exam-fail-storage = Your result could not be stored. You may sit the exam again.

merits-lock-exam = Pass the command exam first (Service Record button in the lobby, or console command: merits).
merits-gate-exam-passed = exam passed
merits-gate-exam-missing = exam not passed
merits-reason-ExamPassed = Command exam passed
merits-reason-ExamFailed = Command exam not passed
merits-history-row-exam = { $date } - { $reason } ({ $score })

cmd-merits_exam-desc = Marks the command exam as passed for a player, or clears their exam results.
cmd-merits_exam-help = Usage: merits_exam <player> <pass|reset>
```

#### 2.18.9 Admin override

`merits_exam <player> <pass|reset>` (`[AdminCommand(AdminFlags.Admin)]`; offline players resolved as in 2.12):

- `pass`: if the account has not passed, writes a pass row (2.18.4) with `GiverName` = the admin's name and
  `Note = "admin"`. For trusted or returning command players.
- `reset`: sets every row of kind Exam of that account that is not already Voided to Voided, pass and fails alike,
  through `MeritManager.SetStatus`. The player may sit the exam again at once.

Both log at `LogImpact.Medium`, start a gate recount and push state to the player if connected. `merits_void
<entryId>` also works on a single exam row, and `merits_show` lists exam rows with their ids. Switching the whole
requirement off is `graveshift.merits.exam_required false`.

---

## 3. Interaction with existing systems and what must not break

### 3.1 Playtime gating

- Untouched. `PlayTimeTrackingSystem` and `MeritGateSystem` are independent subscribers of the same three events;
  either can remove a job, neither can add one. With `gate` off the merit system removes nothing; with it on (the
  default) it removes a gated job only from a player who does not qualify, and only once 3 accounts do.
- `game.role_timers` off (as in the test pool, map: `PoolManager.Cvars.cs:24`) switches hours off and leaves the
  merit gate under its own CVar.
- Inverted trainee lock-outs, species and hair requirements stay as they are (they live in the playtime pipeline).
- **"Merits only" for the seven command jobs (owner decision D1) is the shipped default.** The mechanism is the
  existing requirement override: `game.role_timer_override` names a `jobRequirementOverride` prototype, and
  `SharedRoleSystem.GetRoleRequirements` then returns that prototype's set for the jobs it lists
  (`Content.Shared/CCVar/CCVars.Game.cs:151-152`, `Content.Shared/Roles/SharedRoleSystem.cs:37, 50-60, 713-719`).
  Our prototype `GraveShiftMeritHeads` (2.13) lists the seven command jobs with only their Felinid rule.
  - The config line that makes it live, for a server that prefers to state it:
    ```toml
    [game]
    role_timer_override = "GraveShiftMeritHeads"
    ```
  - No such line is needed. The CVar's default in the official file is the empty string, and we do not edit that
    file: at server start `MeritManager` replaces the default from our own code with
    `IConfigurationManager.OverrideDefault` (2.8), guarded by our CVar `graveshift.merits.replace_hours` (default
    true). So the repository ships "merits only" with **no edit to any official or Goob file**. The CVar is
    replicated, and the server sends every replicated CVar's effective value to a client when it connects
    (`RobustToolbox/Robust.Shared/Configuration/NetConfigurationManager.cs:160-191`), so the lobby shows the same
    requirements the server enforces.
  - Why code and not a config preset: presets under `Resources/ConfigPresets/` are loaded only when the server's
    own config names them in `config.presets` (`Content.Server/Entry/EntryPoint.cs:220-240`), which is again a line
    the host must write. Why not edit the default in `CCVars.Game.cs`: it would work (one marked line) but is an
    edit to an official file that every upstream sync can conflict with; the fallback, if `OverrideDefault` turns
    out not to behave as read (Risk 17), is exactly that one line.
  - To go back to "hours as today, plus merits": `graveshift.merits.replace_hours = false`, or an explicit
    `role_timer_override = ""` in the server config (an explicit value, even an empty one, wins over a default).
  - Only one override can be active. If the host names another one (`Reduced` is the only other in the repository,
    `Resources/Prototypes/Roles/requirement_overrides.yml`), that one wins and the command jobs keep their hours.
  - The test pool runs with `game.role_timers` off, so the changed default has no effect on existing tests;
    `HoursOverrideIsShippedDefault` (5.1) checks it directly.
- The four senior jobs (Warden, Atmospheric Technician, Chemist, Salvage Specialist) are not in the override and
  keep every hour requirement they have today; their standing requirement comes on top.
- Antagonist selection calls the playtime check directly and bypasses the three events (map:
  `ServerAntagSelectionSystem.API.cs:44-46`), so the merit gate never affects antagonist rolls. Goob's roll weighting
  by overall playtime is untouched because playtime accrual is untouched.

### 3.2 Job whitelists and role bans

- Whitelists: separate manager and CVar; unchanged. On the client the order becomes ban, whitelist, hours, merits.
- Role bans are applied by the callers outside the three events (map: `ServerGameTicker.Spawning.cs:143-145,
  237-239`). The merit gate never re-adds a job and does not assume bans were already filtered.
- Nothing automatic happens to a banned player's record or to entries a banned head handed out; admins use
  `merits_void`.

### 3.3 Goob features

- Goob Achievements and Goobcoins (`ServerCurrency`) are not read or written. No merit is ever bought or sold; patron
  tiers have no effect on standing, budgets or gates, and standing has no effect on patron features.
- The Goob crew-manifest refresh edit in the cartridge loader is not touched; our app does not depend on cartridge
  UI state.
- The existing medals in head lockers and the document printer's commendation form stay pure roleplay props; the
  guidebook does not claim they do anything.

### 3.4 Other

- Ghost roles: the gate looks only at the eleven gated job ids. The audit inspector is a ghost role without a job
  (2.17.3) and goes through the ordinary ghost-role raffle.
- Station events: the audit is one more rule in the calm events table, at a low weight, once per round at most. It
  does not touch the station goal's rule or its safety net.
- Station records, ID cards, the ID console: not read. In-round promotions change nothing here.
- PDAs: one more program in the unremovable container of PDAs worn at spawn. PDAs spawned any other way (lockers,
  vendors, mapped) do not get it.
- Round-end summary: one extra section, only when at least one merit was filed.
- Replays and SS14.Admin: a new table and a new admin-log type; SS14.Admin compatibility with an unknown log type
  was not checked (Risk 9).
- Personal data tools `Tools/dump_user_data.py` and `Tools/erase_user_data.py` do not know the new table (they
  already miss Goob's tables, map). Receiver rows vanish with the player row (cascade); rows a player **gave** keep
  their account id in `giver_user_id`. Follow-up, not part of this build.

---

## 4. Balance and anti-abuse

Rewritten on 2026-12-22 for the owner's decisions of that day (11.3): budgets, the one-entry rule, the shared
receiver cap and the 7-day pair limits are gone; the limit is 3 merit points and 3 demerit points per giver
account, per receiver account, per round. **No removed limit came back.** What was added instead is admin
visibility (2.9.3, 2.12) and one reused rule (a head waits 10 minutes before recording for someone just moved
into their department). **That rule was switched off by the owner on 2026-12-22 (Q6, 11.5),** and a head who is
demoted at the ID card console now loses authority (Q3, 11.5); the two rows marked below were rewritten for it.

Shipped thresholds, for reference: senior jobs 3 in one department, department heads 5, Head of Personnel 8 in
total, Captain 12 in total.

### 4.1 What is now possible

| Pattern | Before | Now |
|---|---|---|
| One head and one friend in the department | 1 a round, 2 per 7 days | **3 a round, every round.** Senior job after 1 round, head gate (5) after 2. |
| One friend and every giver in reach (head, Captain, HoP, AI) | 3 a round (shared cap) | **12 a round**: the Captain's 12 in a single shift if four players agree; 9 a round for a head. |
| A head and the whole department | 3 merits a round in all | 3 for every member, every round. A department of 8 can all pass the head gate in 2 rounds; the "fewer than 3 qualify" valve then closes early in a server's life. (Q1) |
| Rings (A commends B, B commends C, C commends A) | limited by budgets | Not caught: the reciprocal rule sees direct pairs only. Needs three authorities. |
| Two friends who take turns as head | 2 per 7 days each way, 72-hour rule | 3 per round one way; the other way blocked for 72 hours. **The reciprocal rule is the only cross-round rule left.** |
| Grudge demerits from one giver | 1 per 7 days | **-3 every round.** One giver holds a department's standing at the floor for good. |
| Pile-on | 3 demerits a round (shared cap) | Up to -12 a round in one department (four givers). |
| **Hidden debt** | a few points at most | Standing is `max(sum, -3)`: the floor is how the number reads, the sum keeps falling. Ten rounds of -3 are -30; the person reads -3 and stays there for 30 days whatever they earn. The floor does **not** protect against pile-ons. (Q2; switch `hard_floor`) |
| Demerits in a department the person never worked in | not possible | A move lets a giver place up to -3 in another department; totals (HoP 8, Captain 12) are the sum of floored departments, so the total drops by up to 3 per department. Bounded by the per-giver limit. |
| Station AI (5 hours of cyborg time to play) | 1 and 1 a round | 3 and 3 for every person on the station, reads everyone's record, moves anyone. Owner decision; the alerts are the answer. |
| Fired or angry head | 2 demerits a round | -3 to every member of the department and their records, until someone writes the head's own card to another job at the ID card console: from then on nothing, until it is written back (Q3, answered 2026-12-22; switch `console_demotes`, on). Taking the ID away without rewriting it changes nothing. |
| Friend carried through departments by a colluding assigner | not possible | Each further head adds 3 in that head's department, at once (the 10-minute wait was removed by the owner on 2026-12-22, Q6; switch `moved_in_wait`), and needs that head to take part. The assigner's own 3 do not renew with a move. What remains is the admin log line of every move and the two move alerts. |
| Move to dodge a demerit | not possible | An assigner moves a friend out of a head's reach. The old head is told who did it; Captain, HoP and AI still reach the person. Entries already recorded stay. |
| Move used as griefing (stolen command ID plus the victim's own spawn card) | not possible | Redirects future entries only, grants nothing, the person and both heads are told, the app undoes it, alerts on the third move and on 6 moves by one player. |
| Move used to tip the audit draw | not possible | Moving three people makes a department eligible or not for an audit (3 living crew). Logged only. |
| Reading people's records | impossible | A head reads their own department's part of their own crew; Captain, HoP and AI read everyone who can receive. Notes and giver names are shown; lapsed, voided and struck rows, exam failures, admin names and admin notes are not. |
| Linking two characters to one player | weakly (the old "already recorded for them" answer) | The "+N / -N" tail and the limit follow the account, so a second character shows what the giver gave the first. The history itself is openable for the newest character only (2.9.1). |

### 4.2 What still holds each back

| Abuse | What remains |
|---|---|
| Forged authority (stolen, edited or agent ID; acting head) | Authority, viewing and assigning from the mind's joined job; targets from a server-built list; every token re-checked; moves never grant authority. The ID card console can only take authority away (11.5), and only from the owner of the card that is written. |
| Reading a record one should not | `CanView` on every request and again after the database read, with round, viewer mind, target mind and account pinned; one uniform refusal; tokens never reused across rounds. |
| Flooding one person | 3 per kind per giver per person per round, by account, across departments and characters. |
| Trading | 72-hour reciprocal rule, unchanged. |
| Join, collect, leave; dead-hour farming | Round age 10, receiver joined 10 minutes ago, 5 living crew, unchanged. |
| Collecting from several heads by moving | Every move at Medium in the admin log; two move alerts. (No wait any more: owner's answer to Q6, 11.5. The 10-minute wait per department moved into is behind `moved_in_wait`.) |
| Instant lobbying | Nothing counts until round end, unchanged. |
| The same pair every round | **No rule.** Alert `watch_pair_merits`, `merits_given`, `merits_pairs`, `merits_void`. |
| Grudge and pile-on demerits | 30-day lapse; demerits never lock an ordinary job; the floor on the reading only. **No rate rule.** Alert `watch_round_demerits`; `merits_show` prints the true sum; `merits_void`. |
| Antagonists buying or framing | Not defended against by default: owner decision D7 is that everything counts. The stricter behaviour is one CVar away (`antag_rule`). |
| Command emptied by the gate itself | Safety valve: a gated job is open while fewer than 3 accounts qualify (1.5); everything is open until the first count after a server start has finished. |
| Farming through the department audit | 2.17.9. Audit rows use no counter and raise no alert. |
| Cheating the command exam | Not a goal: it is an open-book test (2.18.1). |
| Abusive notes | 200 characters, control characters stripped, shown as plain text, in the admin log. Now also read by the receiver's head and by Captain, HoP and AI; a voided row vanishes for everyone but its owner. |
| Request flooding | View: one per 0.5 s and one read in flight per player. Assign: one per 2 s. Both answered, never dropped. |
| Anything else | Every entry is a permanent row with giver, time and round; every issue, move, filing and admin action is in the admin log; `merits_void` undoes one entry. |

Pace: a head can now give every member of the department 3 merit points every round. The thresholds were set for
about one merit every other round and are **unchanged** (Q1, answered 2026-12-22: keep them): a liked regular reaches a senior job
(3) in one round, a head job (5) in two, and Captain (12) in one round if four givers agree. Because the gate is
on from the first day (D2), a new server still starts with every gated job open; each job locks by itself when
its third account qualifies, which now happens much sooner.

Not defended against, by design (admin judgement instead): the same pair every round; several authorities each
demeriting the same player; rings of three authorities; antagonists (D7); a law-changed AI; coerced heads;
alternate accounts (address or hardware matching was rejected, section 7). Also accepted: the Crew records list
is the true crew list (1.3), and an authority reads the notes and giver names on the records in their reach.

## 5. Tests

All under `Content.IntegrationTests/Tests/_GraveShift/Merits/`. Any server warning or error fails a test, so the
feature logs only at Info or Debug.

### 5.1 `MeritRulesPrototypeTest : GameTest`

- `RulesAreConsistent`: `Default` exists; every department id, every job id in `heads`, `stationWide`, `assigners`,
  `gates`, `actionJobs` resolves; every assigner is a real job and is in `stationWide`; every department of a head is in `departments`; every head job's primary
  department (`TryGetPrimaryDepartment`) is among its listed departments; every gate with a department names a
  listed one, and that department is the gate job's primary department; all gate standings are positive (there are
  no budgets any more); reason lists are non-empty and disjoint; every id in `auditDepartments` is in `departments`.
- `DefaultsMatchOwnerDecisions`: pins the owner's answers so a later edit cannot drift from them silently. CVar
  defaults read from the `CVarDef`s: `gate` true (D2), `gate_min_qualified` 3 (D2), `replace_hours` true (D1),
  `antag_rule` `none` (D7), `min_crew` 5 (D5), `per_receiver_merits` 3 and `per_receiver_demerits` 3 (the decision
  that replaced D4 and D6), the watch defaults (7 days, 9, 9, 9, 6), `exam_required` and `audit_enabled` true (D8).
  Rules prototype: `assigners` is Captain, HeadOfPersonnel, StationAi; `StationAi` in `stationWide`; exactly eleven
  gates: the five department heads at 5 in their department, `HeadOfPersonnel` at 8 and `Captain` at 12 with no
  department, all seven with `exam`, and `Warden`/Security, `AtmosphericTechnician`/Engineering, `Chemist`/Medical,
  `SalvageSpecialist`/Cargo at 3 without `exam` (D3).
- `HoursOverrideIsShippedDefault` (connected pair): on the server and on the client
  `GetCVar(CCVars.GameRoleTimerOverride)` is `GraveShiftMeritHeads`; on both sides
  `SharedRoleSystem.GetRoleRequirements` for each of the seven command jobs contains no `DepartmentTimeRequirement`,
  `RoleTimeRequirement` or `OverallPlaytimeRequirement`, and for `Warden`, `AtmosphericTechnician`, `Chemist` and
  `SalvageSpecialist` it is the job prototype's own set. No Error was logged (an unknown override id logs one,
  `SharedRoleSystem.cs:58-59`).
- `ExamIsConsistent` (module C): `meritExam` `Default` exists; question ids are unique; there are at least
  `QuestionsPerAttempt` of them; `1 <= PassMark <= QuestionsPerAttempt`; for every id the five keys
  `merits-exam-q-<id>` and `-a1` to `-a4` resolve, and the four answers are pairwise different.
- `AuditPrototypesAreConsistent` (module B): `MeritDepartmentAudit` has `StationEventComponent` with
  `MaxOccurrences` 1 and `MeritAuditRuleComponent`; its `Spawner` prototype exists and has `GhostRoleComponent` and
  `GhostRoleMobSpawnerComponent` whose prototype exists; `MeritAuditEventsTable` exists.
- `LocaleIsComplete`: every reason id has `merits-reason-<id>`; every `merits-issue-fail-*` key used by the code
  resolves (`amount`, `limit`, `moved` are new; `budget`, `repeat`, `cap`, `pair`, `pair-demerit` are gone); the
  six deleted keys are absent and neither the locale file nor the guidebook page contains "budget"; every new key
  of the limits, the view and the assignment resolves, the texts with values are filled without a leftover
  placeholder, and the two notices have their forms for 1 and for 3; `merits-lock-department` formatted with exactly `need`, `have`, `department` and `merits-lock-total`
  with exactly `need`, `have` produce text that contains no unresolved `{ $` placeholder and raise no localisation
  error.
- `OverrideKeepsNonPlaytimeRequirements`: for each job in `GraveShiftMeritHeads`, every requirement of the job
  prototype that is not a `DepartmentTimeRequirement`, `RoleTimeRequirement` or `OverallPlaytimeRequirement` has an
  equal-typed entry in the override. (Read the job's own set from `JobPrototype.Requirements`, not through
  `SharedRoleSystem.GetRoleRequirements`: the override is active by default and that call would return it.) The
  override lists exactly the seven command jobs and none of the four senior jobs.
- `CartridgeAndActionSpawn`: both prototypes exist and the cartridge has `CartridgeComponent`.

### 5.2 `MeritMathTest` (plain `[TestFixture]`, no game pair)

`Standing`: filed rows sum; pending, flagged, struck and voided rows never count, whatever their round; a demerit
older than the lapse does not count and a merit of any age does; lapse 0 never lapses; Exam rows are ignored; five
filed demerits with floor -3 read -3, and one merit on top still reads -3 (the floor applies to the sum, it does not
erase demerits). `MeetsGate`: department gate, total gate, missing department reads 0, negative standings.

### 5.3 `MeritIssueTest : MeritGameTest`

`MeritGameTest : GameTest` is abstract with the pool settings of `StationGoalGameTest`
(`Content.IntegrationTests/Tests/_GraveShift/StationGoals/StationGoalRuleTest.cs:36-44`: `Dirty = true`,
`DummyTicker = false`, `Connected = true`, `Map = PoolManager.TestStation`) and `[SidedDependency(Side.Server)]`
fields for `MeritSystem`, `MeritGateSystem`, `MeritManager`, `ServerGameTicker`, `SharedMindSystem`,
`SharedRoleSystem`, `IServerDbManager`. Helpers:

- `SetJob(mindId, job)`: `SharedRoleSystem.MindAddJobRole(mindId, jobPrototype: job)` and nothing else. It rewrites
  the job in place when the mind already has a job role and adds one otherwise
  (`Content.Shared/Roles/SharedRoleSystem.cs:108-128`). No removal first: removing a role the mind does not have logs
  a Warning (`:393-402`), which fails the test. **The mind must already own an entity** before any role is added:
  adding a role to a mind without one logs an Error (`:180-194`). This applies to the antagonist and subverted-silicon
  roles in the tests below as well.
- `MakeCrew(job, writePlayerRow = true)`: returns the session, the mind and the user id.
  1. `var session = await Server.AddDummySession();` (`RobustToolbox/Robust.UnitTesting/RobustIntegrationTest.cs:906-935`).
     A mind can only be given a user the server has player data for: `MindSystem.SetUserId` logs an Error and
     leaves the mind without a user otherwise (`Content.Server/Mind/MindSystem.cs:335-339`; `CreateMind` calls it,
     `Content.Shared/Mind/SharedMindSystem.cs:222-231`). A dummy session creates that data
     (`RobustToolbox/Robust.Server/Player/PlayerManager.cs:191-196`), gets content data from the ticker
     (`Content.Server/GameTicking/ServerGameTicker.Player.cs:52-57`) and has its user data loaded, so `MeritManager`
     holds rows for it.
  2. If `writePlayerRow`: `UpdatePlayerRecordAsync` (`Content.Server/Database/ServerDbManager.cs:153`). A dummy
     connects as a guest, and the connection manager stores a player row only for logins with a fixed user id
     (`Content.Server/Connection/ConnectionManager.cs:163-166`).
  3. On the server: spawn `MobHuman` on the station grid, `CreateMind(session.UserId, name)`, `TransferTo(mind, mob)`,
     then `SetJob`. In that order.

  A dummy session is **not** spawned by the game on its own in a running round: `AddDummySession` only sets the
  status Connected (`RobustIntegrationTest.cs:931`), and the ticker spawns a player only on the status InGame
  (`ServerGameTicker.Player.cs:83-90`). Every existing test that uses dummies starts them in the lobby and then
  starts the round (`Content.IntegrationTests/Tests/Round/JobTest.cs:226-237`,
  `Tests/GameRules/TraitorRuleTest.cs:37, 74-97`). So the dummy has no mind yet when step 3 runs, and creating its
  first mind does not trip the "user already has a mind" assertion (`MindSystem.cs:365`). Never create a second mind
  for a user without the first having been released (the `GhostRoleReceiver` test does exactly that on purpose:
  `SetUserId` releases the old mind itself, `MindSystem.cs:359-363`).
- The test client's own mind (it is spawned in the running round) is used as a giver where one giver is enough; its
  player row is written with `UpdatePlayerRecordAsync` in the fixture's set-up helper (Risk 7).
- `OpenIssuing()`: called first in each test body: `await OverrideCVar(Side.Server, MeritCVars.MinRoundMinutes, 0)`
  and the same for `MinCrew` (`Content.IntegrationTests/Fixtures/GameTest.CVars.cs:59-63`). **No class-level
  `[EnsureCVar]` anywhere in these fixtures, and no test repeats a CVar in an attribute:** class and method
  attributes are concatenated (`Content.IntegrationTests/Fixtures/GameTest.cs:180-186`) and each adds to a dictionary
  keyed by CVar name (`GameTest.CVars.cs:24-38`), so the same CVar twice throws in set-up. Tests that need another
  value call `OverrideCVar` in the body.

| Test | Asserts |
|---|---|
| `HeadIssuesInsideDepartment` | Player set to `ChiefEngineer`; `TryIssue` to a `StationEngineer` is true; a Pending row exists in the database for the receiver with Engineering, +1, the round id; the receiver's standing is still 0 |
| `HeadCannotIssueOutsideDepartment` | Same giver, `MedicalDoctor` target: false, no row |
| `StationWideIssuesAnywhere` | `Captain` to `MedicalDoctor`: true, department Medical |
| `HeadOnlyFromStationWide` | A `HeadOfSecurity` receiver mind is refused for a second `HeadOfSecurity` giver mind (and is absent from that giver's roster) and accepted for a `Captain` giver |
| `NoAuthorityNoSelfNoJoblessTarget` | `Passenger` giver false; giver's own mind false; a mind with no job false; a `Captain` target false |
| `PerReceiverLimit` (was `BudgetAndRepeat`) | A Chief Engineer records +1 then +2 for one engineer (two rows, amounts 1 and 2); +1 more is refused with `fail-limit`; -3 for the same engineer passes; +3 in one entry for each of four more engineers passes |
| `GiversHaveSeparateLimits` (was `ReceiverCap`) | Captain, Head of Personnel and Chief Engineer each record +3 for one engineer: nine points pending |
| `NoWeeklyLimit`, `ReciprocalRuleStillHolds` (were `PairWindowAndReciprocal`) | Two filed +3 rows from the giver inside 7 days: a new +3 passes. A filed merit from the receiver to the giver inside 72 hours blocks a merit; a past row worth +3 blocks like one worth +1 |
| `DemeritLimitPerReceiver` (was `DemeritPairWindow`) | -3 passes, -1 more is refused; a filed demerit 3 days old does not block |
| `AmountOutOfRangeIsRefused` | 0, -1 and 4: `fail-amount`, no row |
| `LimitIsPerAccountNotPerCharacter` | +3; the receiver's account gets a second crew mind; +1 for it is refused |
| `LimitFollowsCVar` | Limit 1: a second +1 is refused; limit 0: refused at once. Lowered mid-round below what was given: neither the roster entry nor the refusal text carries a negative number |
| `LimitRefusalComesAfterScope` | With `per_receiver_merits` 0 a Chief Engineer's request for a doctor is answered `fail-scope`, not `fail-amount` or `fail-limit` |
| `OwnerExample` | A head gives the best engineer 3, four others 1 each, one 2 demerits; after settle the standings are 3, 1, 1, 1, 1 and -2; no alert was raised |
| `NoticeCarriesAmount` | The receiver's notice is singular for 1 and names "3" for 3 |
| `WatchAlertsFireOnce` | `watch_round_demerits` 3: the third point writes exactly one alert line, a fourth none; `watch_pair_merits` 2 with one seeded filed merit 3 days old: the next merit alerts |
| `VoidedEntryKeepsItsPoints` | A pending +3 is voided; +1 more is still refused |
| `HardFloorSwitch` | The non-default side of question Q2 (`hard_floor` on); the owner chose display only |
| `RoundAgeAndCrewFloor` | In the body, `OverrideCVar(min_round_minutes, 10)`: refused at round start; back to 0 and `OverrideCVar(min_crew, 5)` on the near-empty test station: refused |
| `NoteModes` | `off` stores null; `optional` stores the trimmed note; `required` refuses a short note; a 300-character note is cut to 200; control characters are removed |
| `FilingAtRoundEnd` | After issues, one of them worth 3, `MeritSystem.Settle()`: the rows are Filed in the database, the receiver's standing is +3, `SettledRound` equals the round id; a second `Settle()` changes no row and sends nothing new |
| `RoundEndListsCommendations` | The round-end line of an entry worth 3 carries "+3"; demerits are not listed |
| `StationAiHasSameLimits` (was `StationAiHasSmallBudget`) | The AI records +3 and -3 for one engineer and +3 for a second |
| `ScoreboardMidRoundDoesNotSettle` | Issue; while the run level is InRound raise a `RoundEndTextAppendEvent` by reference on the server event bus (what `ShowRoundEndScoreboard()` does, `ServerGameTicker.RoundFlow.cs:494-496`): the row is still Pending in the database, `SettledRound` is 0, the event's text has no commendation heading. A further issue afterwards still works, and a later `Settle()` files both. |
| `AntagonistEntriesCountByDefault` | Owner decision D7. Give the receiver mind (it owns a body) an antagonist mind role, then remove it; issue with the shipped `antag_rule` (`none`): the stored row is Pending, never Flagged; settle: Filed and the receiver's standing is +1. The same with an antagonist **giver**: Filed. |
| `AntagRuleStrikesWhenSwitchedOn` | The mechanism behind the CVar still works. `OverrideCVar(antag_rule, "both")` in the body, then as above: the stored row is Flagged, and the state sent to the receiver's session shows it as Pending; settle: Struck and standing is 0. With `receiver` and an antagonist **giver**: Filed. |
| `LawChangedAiIsNotStruck` | `OverrideCVar(antag_rule, "both")` in the body (with the shipped `none` there is nothing to test). A `MakeCrew(StationAi)` mind issues a merit to a `StationEngineer`; then `MindAddRole(aiMind, "MindRoleSubvertedSilicon", silent: true)` (the call the law system makes, `Content.Server/Silicons/Laws/SiliconLawSystem.cs:234`): the row stays Pending; settle: Filed. Control: a mind role prototype with `antag: true` that is not on the ignore list, on the same giver, gives Struck. |
| `GhostRoleReceiver` | A `MakeCrew(StationEngineer)` receiver; then `CreateMind(sameUserId)` moves the user to a second mind, which clears `UserId` on the crew mind. The crew mind is still in a `ChiefEngineer`'s roster; `TryIssue` is true; the row's `ReceiverUserId` is the original account. |
| `BorgedHeadHasNoAuthority` | A `ChiefEngineer` mind transferred into a spawned cyborg chassis entity: `TryIssue` fails with `merits-issue-fail-giver` and it is absent from a `Captain`'s roster. A `StationAi` mind is not affected by the body rule. (Pick the chassis prototype when writing the test; if spawning one logs warnings on the test map, add `BorgChassisComponent` to the `MobHuman` body instead.) |
| `OfflineReceiver` | `await Server.RemoveDummySession(session)` (`RobustIntegrationTest.cs:940-948`) on a `MakeCrew` receiver: `TryIssue` true, row stored against the account, no exception |
| `NoPlayerRow` | A receiver without a player row: `TryIssue` is true, then after the insert is refused the pair counter (not a budget) is given back: +3 for the same receiver reaches the store again; no row exists, and no Warning or Error was logged |
| `CrashLeftoversAreResolved` | Insert one Pending and one Flagged row carrying the id of an earlier round of this server (take a real id: the current round's, then `RestartRound`). Before round start neither counts toward standing. After the next round start: Pending is Filed and counts, Flagged is Struck (a Flagged row can only exist if `antag_rule` was on when it was written; the resolution does not depend on the CVar's present value). A Pending row whose round id has no round row, or a higher id than the current round, is untouched. |

### 5.4 `MeritGateTest : MeritGameTest`

No class-level CVar attribute (5.3). The gate is on by default (D2), and on a fresh test database the safety valve
holds every gate open, so a test that wants a real lock must switch the valve off. A helper
`GateOn(minQualified = 0, exam = false)` called in the test body does
`OverrideCVar(Side.Server, MeritCVars.GateMinQualified, minQualified)` and
`OverrideCVar(Side.Server, MeritCVars.ExamRequired, exam)` and then `await Gate.Recount()`. The exam is off in
these tests so that standing alone decides; the exam's part in the gate is tested in 5.9.

- `GateRemovesAndAllows` (`GateOn()`, valve off): standing 0: a `StationJobsGetCandidatesEvent` with `[ChiefEngineer, StationEngineer]`
  raised on the server comes back with only `StationEngineer`; `IsRoleAllowedEvent` for `ChiefEngineer` is cancelled
  and for `StationEngineer` is not; `GetDisallowedJobsEvent` contains the eleven gated jobs. After
  `AdminGrant(user, Engineering, 5)`: `ChiefEngineer` passes all three; `Captain` still fails; after grants making
  the total 12, `Captain` passes. `Warden` is locked at Security standing 2 and open at 3.
- `DefaultsLockNothingOnAFreshServer` (no helper, every CVar at its shipped value): nobody qualifies for anything,
  so none of the three events is altered for a standing-0 player and `WaivedJobs()` lists all eleven jobs. This is
  the state every other test in the repository runs in.
- `NothingIsLockedBeforeTheFirstCount`: on a `MeritGateSystem` whose `_counted` is false (reset through a test-only
  internal method `ResetCountForTest()`), with the valve at 3, a standing-0 player is not locked; with the valve at
  0 the player is locked.
- `GateOffChangesNothing` (`OverrideCVar(Side.Server, MeritCVars.Gate, false)` and the valve at 0): none of the
  three events is altered.
- `ValveHoldsGateOpenWhileFewQualify` (`GateOn(minQualified: 2)`): with nobody qualified `ChiefEngineer` is not
  locked for a standing-0 player and `WaivedJobs()` contains it. After `AdminGrant` of 5 Engineering to two
  `MakeCrew` accounts (each grant recounts) it is locked for the standing-0 player and open for the two.
  `HeadOfSecurity`, for which still nobody qualifies, stays waived.
- `UnknownUserIsNotLocked`: a `NetUserId` that was never loaded is not locked and nothing is logged.
- `AntagListsAreIgnored`: an `IsRoleAllowedEvent` with only antags is not cancelled.

### 5.5 `MeritClientTest : MeritGameTest`

- `StateReachesClient`: after an admin grant the client `MeritClientSystem.State` shows the standing and the entry.
- `LobbyLockReason`: `GateOn()`, standing 0: client `JobRequirementsManager.IsAllowed(ChiefEngineer prototype, null,
  out reason)` is false and the reason contains "5" and the localised department name, with no localisation error
  logged on the client; after a grant of 5 and a few ticks it is true. With the valve at 2 and nobody qualified: true
  (the job is in the state's `WaivedGates`). `OverrideCVar` of `gate` to false on the server: true.
- `PlayerLoadedBeforeContentData`: covered implicitly by every connected test (the pair's client connects with the
  load completing synchronously); the assertion is simply that the client is still connected and no Error was logged
  after set-up.
- `CartridgeInstalledAtSpawn`: the test player's PDA (inventory slot `id`) contains an entity with prototype
  `MeritRecordCartridge` in `preinstalled-program-container`.
- `AuthorityShowsRoster`: player set to `ChiefEngineer` with one `StationEngineer` mind: after `RequestState` the
  state's `Authority.Roster` has exactly that mind, `MeritLimit` 3, `DemeritLimit` 3, `MeritsGiven` 0, `CanAssign`
  false and the player's own `Department`; after an entry worth 2 sent the way the window sends it, the roster
  entry's `MeritsGiven` is 2.
- `RoundEndTakesAuthorityAway`, `LateJoinerReachesRoster`: as before.
- `IssueFormAsksForACrewMember`: the form says "Pick a crew member." until a name is picked; after an entry the
  name is still picked and "Record it" still works; after the last point it is greyed out.
- `WindowOpensAndCloses`: the window builds with the record and the form, survives a new state, and the PDA
  fragment hosts the same control.
- `PickingANameShowsTheirRecord` (a `ChiefEngineer` and an engineer with one Engineering and one Medical entry):
  before a name is picked there is no record panel, three amount buttons with "1" picked and the limit line;
  picking the name shows "Fetching the record..." and then the heading, the department line, one standing row and
  one history row (Engineering only), the line "Showing Engineering only.", no total, only the two Engineering
  gates, the given line "0 of 3", and no Assign control. After an entry worth 1, **without a click**, the given
  line reads 1 of 3, the roster row ends "+1 / -0", the pending row is in the panel (two rows, every id 0) and the
  third amount is greyed out. After an entry worth 2 every amount and "Record it" are greyed out and the line
  "You have given them all 3 merits this shift." shows. When the round ends the panel is empty and nothing is held.
- `TwoQuickSelectionsShowTheSecond`: two names picked in one tick: only the second stays picked; the answers the
  client got include the first name's `Ok` (dropped) and the second name's `Busy` (asked again), and the last is
  the second name's `Ok`; the panel shows the second person's record and never stays on "Fetching the record...".
  Letting go of the name closes the record.
- `AssignControlOnlyForAssigners`: a `ChiefEngineer` never gets the Assign control. The same player as
  `HeadOfPersonnel` has the line naming their own department on My record, gets no control with nobody picked and
  none for a picked head, and for an engineer is offered every tracked department but Engineering. Assigning to
  Medical through the client system: the answer line is `merits-assign-ok`, the roster row says "moved from
  Engineering", the open record is fetched again and says so too, and the options now start with the way back
  and offer neither Medical nor Engineering. Assigning back (null) restores the first list.
- `MovedCrewLeavesThePanel` (the client half of `MeritViewTest.OldHeadLosesTheRecordAfterAMove`): a head has an
  engineer's record open; the engineer is moved to Medical at the ID card console: the roster is empty, the panel
  is hidden and holds no heading, standing or history, nothing is held by the client system, and asking for the
  record anyway is answered `Refused`.
- `AiActionOpensCrewRecords`: the test player with the `StationAi` job; the server raises
  `MeritOpenRecordActionEvent` for their body (what the action button does): the window opens, the state is
  station-wide with `CanAssign`, picking an engineer shows the Assign control and the whole record (seven standing
  rows, the total, both rows, no "Showing ... only" line); closing the window lets go of the record. (A station AI
  that joined the way players do is tested on the server side in `MeritViewTest.StationAiViewsAndAssigns`.)
- `DemotedHeadLosesCrewRecords` (11.5, default settings): the test player is a Chief Engineer with an engineer's
  record open on Crew records; their own card is written to Medical Doctor at the ID card console. Without the
  client asking, its state has no authority part, the Crew records tab is hidden and the window is on My record,
  the roster and the panel are empty and nothing is held by the client system; the real view and issue messages
  from the client are answered `Refused` and `merits-issue-fail-authority` and no row is stored. The card is
  written back: the tab, the roster and the record are there again and an entry is recorded.

Not covered by a test: pressing the amount buttons, "Record it" and "Assign" themselves (the tests send what
those buttons send, through `MeritClientSystem`), and how the tab looks at a PDA's width.

### 5.6 `MeritCommandTest : MeritGameTest`

`merits_grant` writes a Filed AdminGrant row and changes standing; `merits_void` on it makes standing drop and a
second call restores it; `merits_show` and `merits_stats` run without error for a known player, and `merits_stats`
prints the round lines; `ShowPrintsTheTrueSum`: a sum below the floor is printed beside the floored standing;
`GivenAndPairs`: `merits_given` lists a seeded entry, `merits_pairs 30 2` lists a pair with two merit points and
not one with one, bad arguments print the help; bad department and bad amount print the error keys.

### 5.7 `MeritDatabaseTest`

- `PostgresSnapshotMatchesModel` (plain `[TestFixture]`, no game pair): as specified in 2.3. To confirm at its first
  run: that it needs no database connection, and that `UseNpgsql` resolves from the test project (it references
  `Content.Server`, which brings the provider in). If either fails, tell the owner rather than dropping the test;
  the fallback is the same assertion run from a small console step in `Content.Server.Database`.

### 5.8 Existing tests that exercise the feature

- `ServerDbSqliteTests` (the whole fixture migrates from an empty database; `TestNoPendingDatabaseChanges` compares
  model and snapshot): Sqlite migration and Sqlite snapshot.
- `Content.YAMLLinter`: rules, cartridge, action, override, guide entry.
- `EntityTest` spawn sweeps and `PrototypeSaveTest`: the cartridge and the action entity.
- `GuideEntryPrototypeTests`: the page.
- `LogTypeTests` (map: `Content.Tests/Shared/Administration/Logs/LogTypeTests.cs:13-23`): the new value is unique.
- `JobTest`, `StationJobsTest` and every test that spawns a player: must pass unchanged with every merit CVar at its
  shipped value (gate on, exam required, hours override active) and the spawn-time PDA install active. They do,
  by design: the pool runs with `game.role_timers` off (`Content.IntegrationTests/PoolManager.Cvars.cs:24`), and
  on an empty database every gate is held open by the valve (5.4 `DefaultsLockNothingOnAFreshServer`). No line is
  added to the pool's CVar list and no test outside the feature is changed. Two of the feature's own earlier
  tests each gained one set-up line when the exam was built (`MeritClientTest` and `MeritCommandTest` set
  `exam_required` false for a case that is about standing alone); their assertions are unchanged.
- `Content.YAMLLinter`, `EntityTest` and `PrototypeSaveTest` also cover the audit's rule, marker, mob, PDA and ID
  and the exam prototype.

### 5.9 `MeritExamTest : MeritGameTest` (module C)

The server methods `TryStart` and `TrySubmit` are called directly; a helper `RightAnswers(questions)` returns, for
each question, the position whose `Order` value is 1, and `WrongAnswers` any other position.

| Test | Asserts |
|---|---|
| `StartDrawsDistinctQuestions` | `TryStart` returns `QuestionsPerAttempt` questions with distinct ids from the prototype, each `Order` a permutation of 1-4 |
| `OpenAttemptIsStable` | A second `TryStart` before handing in returns the same ids and orders; it still does after `RestartRound` |
| `PassStoresRowAndState` | Hand in all right answers: a row of kind Exam, `ExamPassed`, Filed, amount 0 exists for the account; `HasPassedExam` is true; the client's `State.Exam.Passed` is true; every department's standing is unchanged; a further `TryStart` is refused with `merits-exam-fail-passed` |
| `PassMarkIsTheBoundary` | `PassMark` right answers pass; `PassMark - 1` (on a second account) fail |
| `FailBlocksRetry` | Hand in all wrong: an `ExamFailed` row; `TryStart` is refused with `merits-exam-fail-wait`; after `OverrideCVar(exam_retry_minutes, 0)` it is accepted, with a newly drawn attempt |
| `IncompleteHandInKeepsAttempt` | A hand-in with too few answers, or a position 4, is refused, writes no row, and the attempt is still open |
| `ExamIsPartOfQualifying` | `GateOn(minQualified: 0, exam: true)`. An account with Engineering standing 5 and no pass is locked for `ChiefEngineer`; after passing it is open. `Warden` (no `exam`) is open at Security 3 without a pass. With `exam_required` false the first account is open without a pass. |
| `ValveCountsExam` | `GateOn(minQualified: 2, exam: true)`. Two accounts with Engineering 5 but no pass: `ChiefEngineer` is still waived. After both pass (each pass recounts) it is locked for a standing-0 player. |
| `LobbyLockReasonNamesExam` (client) | `GateOn(exam: true)`, the client's account at Engineering 5 without a pass: `JobRequirementsManager.IsAllowed(ChiefEngineer, ...)` is false and the reason is the `merits-lock-exam` text only; at standing 0 the reason has both lines; no localisation error on the client |
| `ClientRoundTrip` (client) | `MeritClientSystem.StartExam()` raises `ExamQuestions` with the right count; `SubmitExam` with positions computed on the server side raises `ExamResult` with `Passed` |
| `AdminPassAndReset` | `merits_exam <player> pass` makes `HasPassedExam` true; `reset` voids pass and fail rows alike, `HasPassedExam` is false and `TryStart` is accepted at once; `merits_void` on a pass row revokes it and a second call restores it |
| `NoPlayerRowIsTold` | An account without a player row hands in: no row, the result message is `merits-exam-fail-storage`, no Warning or Error logged |
| `HandInBeingStoredBlocksNewAttempt` | With the write held open (`BeforeStoreForTest`): `TrySubmit` then `TryStart` in the same tick, and again some ticks later: both starts refused with `merits-exam-fail-loading`, a second hand-in refused, no new attempt. After the write returns: one row, and `TryStart` is refused with `merits-exam-fail-wait` |
| `HandInIsCheckedAgain` | A fail row, then a pass row, put on the record while an attempt is open: the hand-in is refused with the wait message, then with `merits-exam-fail-passed`; no further row |
| `DisabledFeatureRefuses`, `DisabledFeatureRefusesHandIn` | With `enabled` off: `TryStart` is refused; a hand-in of an attempt opened earlier is refused, writes nothing and keeps the attempt, which can be handed in once the feature is on again |
| `AdminPassAndResetOffline` | `merits_exam <name> pass` and `reset` on an account whose session was removed: one pass row with the admin note, then voided |
| `ExamTabShowsAttempt` (client) | The tab shows one box per question with four answers, "Hand in" disabled while nothing is answered, and goes back to idle with the result |

### 5.10 `MeritAuditTest : MeritGameTest` (module B)

Helpers: `OpenIssuing()` (5.3) and `OverrideCVar` of `audit_min_department_crew` to 1 and `audit_min_minutes` to 0
in the body where a test needs a verdict; `StartAudit(department = null)` adds and starts the rule the way
`merits_audit` does; `TakeRole(session)` calls the ghost role system's take-over for the spawner's role identifier
with a dummy session (if driving the raffle from a test proves awkward, the test instead spawns the mob at the
marker, raises `GhostRoleSpawnerUsedEvent` itself and transfers a `CreateMind` mind into the mob, which exercises
the same two handlers). "Living crew" in these tests are `MakeCrew` minds with bodies and connected dummy sessions.

| Test | Asserts |
|---|---|
| `RuleSpawnsOffer` | After `StartAudit()` with three living engineers: one `MeritInspectorSpawner` exists on the station grid with a registered ghost role; nothing was announced; the rule is active |
| `NoEligibleDepartmentEndsRule` | With `audit_min_department_crew` 3 and one engineer: the scheduler-started rule ends at once and no spawner exists |
| `DisabledOrTooFewCrewEndsRule` | `audit_enabled` false, then `min_crew` 5 on the small test station: a rule started without `AdminSent` ends at once; with `AdminSent` it spawns the offer |
| `OfferExpires` | With `audit_wait_minutes` 0, after a few ticks: spawner deleted, rule ended, no row written |
| `ArrivalAssignsDepartment` | After `TakeRole`: the mob has `MeritInspectorComponent`, the inspector's mind has no job, the rule's `Department` is the only eligible one, the session's `State.Audit` names it, the action `ActionMeritsOpenRecord` is on the mob, and `CountLivingCrew()` did not rise |
| `OwnDepartmentIsNeverDrawn` | The session that takes the role first had a `StationEngineer` crew mind this round; Engineering and Medical are both eligible: the department is Medical. With only Engineering eligible: no department, the rule ends, `State.Audit` is null. |
| `VerdictTooEarlyAndTooFewCrew` | With `audit_min_minutes` 15: Commend is refused with `merits-audit-fail-early`, No finding is accepted. Separately, with `min_crew` 5: Commend refused with `merits-issue-fail-crew`. No row either time. |
| `CommendWritesRowForHeadOnly` (was `CommendWritesOneRowPerAccount`) | A `ChiefEngineer`, a `Captain`, two engineers (one dead, one whose session was removed) and a doctor; Commend of Engineering: exactly one Pending row of kind Audit, +1, Engineering, `AuditCommended`, `GiverUserId` the inspector's account, for the chief; none for the engineers, the doctor, the Captain or the inspector; the test client's chat shows the announcement. The verdict uses none of the chief's allowance as a receiver: the Captain can still record +3 for the chief after it. |
| `NoHeadRecordsNothing` (both verdicts) | Engineering has two engineers and no chief; the Captain, the Head of Personnel and the Head of Security are aboard. Commend / Reprimand succeeds with `merits-audit-ok-no-head`; no row for anyone; `Heads` and `Affected` 0; the verdict is set and the rule ended; the chat shows the `-no-head` announcement and not the ordinary one; the round-end text has the `merits-audit-roundend-no-head` line; a second verdict is refused |
| `DeadOrGoneHeadStillReceives` | Two accounts held `ChiefEngineer`, one dead, one whose session was removed: a Reprimand writes a -1 row for each and none for the engineer |
| `ServiceVerdictGoesToHeadOfPersonnel` | Commend of Service with a `HeadOfPersonnel`, a `Bartender`, a `Captain` and a `ChiefEngineer`: one row, for the Head of Personnel, stored under Service |
| `EveryAuditedDepartmentHasOneHeadJob` | Each id of `auditDepartments` is in the department list of exactly one key of `heads` |
| `ReprimandRespectsFloor` | A head at Engineering -3 (admin grant) gets the row, and the standing still reads -3 |
| `LateJoinerIsSkipped` | With `min_round_minutes` 10: a chief whose join time is under 10 minutes gets no row, and the verdict answers with `merits-audit-ok-no-head` |
| `OneVerdictOnly` | A second verdict is refused with `merits-audit-fail-done`; the rule has ended; the round-end text contains the `merits-audit-roundend` line |
| `OnlyTheInspectorAccountRules` | A different session's mind transferred into the inspector's body: `TryVerdict` is refused with `merits-audit-fail-not-inspector` |
| `DeadInspectorCannotRule` | The inspector's body killed: refused; no row |
| `RespawnedHeadStillReceives` | With `min_round_minutes` 1: a chief who has been aboard for over a minute is spawned again by `Respawn` as a passenger: a Reprimand still writes the -1 row for the account, `Heads` and `Affected` 1 |
| `AuditEndedWithoutVerdictIsOver` | An admin ends the rule of an audit that has an inspector: a verdict is refused with `merits-audit-fail-not-inspector`, `GetAuditData` is null, no verdict and no row is recorded, the player keeps the body, and no error is logged |
| `AuditRowsUseNoCounters` (was `AuditRowsDoNotTripPairLimits`) | With `per_receiver_merits` 1: an audit merit from an account, then an ordinary +1 from the same account as a head, passes; with `watch_pair_merits` 1 the audit row raises no alert |
| `AdminCommand` | `merits_audit Engineering` starts a rule with `ForcedDepartment`; a second call prints `cmd-merits-audit-running`; an unknown department prints `cmd-merits-bad-department` |
| `RaffleOutlastsOffer` | With `audit_wait_minutes` 0 a ghost asks for the role in the tick the offer is made, through `GhostRoleSystem.Request` (the real raffle): the offer is still there a second later, and after the raffle's 30 seconds the ghost is in the inspector's body with a department |
| `AbandonedRaffleLetsOfferExpire` | The same, but the ghost leaves the raffle: the offer is withdrawn and the rule ends |
| `AffectedCountsStoredEntries` | Two accounts that held the head's job, the writes held open and one of them made to fail: the verdict answers with 2 (heads); once the writes return `Affected` is 1, the round-end line says "(recorded for the department's head)" and the inspector's client state says 1 |
| `AffectedLeavesOutFailedEntry` | The same with a database that answers at once: the verdict answers with 1 |

### 5.11 `MeritViewTest : MeritGameTest` (opening another person's record)

Helpers in `MeritGameTest`: `View(session, token)` and `Assign(session, token, department)` call
`MeritSystem.HandleView` and `HandleAssign`, the bodies of the network handlers, with the session (a dummy session
has no client to send a message from) and first let the rate limit's real time pass; `HoldView` / `ReleaseView`
hold a database read open through `MeritManager.BeforeOfflineReadForTest`; `WriteJob(card, previous, job)` raises
`IdCardJobWrittenEvent`; `MakeRealAi()` joins a player as the Station AI the way the game does.

| Test | Asserts |
|---|---|
| `HeadSeesOwnDepartmentOnly` | An engineer with filed rows in Engineering and Medical: `Ok`, `Full` false, `Standing` has only Engineering, the history only the Engineering row |
| `HeadDoesNotSeePendingRowsOfOtherDepartments` | A pending Medical row of this round is absent for the Chief Engineer |
| `FilterComesBeforeTheCap` | 60 filed Medical rows newer than one Engineering row: the Chief Engineer's history has exactly that one row |
| `HeadCannotOpenOutsideDepartment` | A doctor's token, another head's token and an unknown token all answer `Refused` with no data |
| `StationWideSeesEverything` | Captain: seven departments, both rows, `Full` |
| `NobodyElseCanView` | Passenger and Station Engineer: `Refused` |
| `UnfitAuthorityCannotView` | A dead Chief Engineer, a ghost, a head in a cyborg chassis: `Refused` |
| `HidesLapsedVoidedStruckAndExam` | One of each on the target: none in the view, `ExamPassed` true; the owner's own client state still lists them |
| `AdminRowsCarryNoNameOrNote` | A `merits_grant` row arrives with its amount, no giver name and no note |
| `ViewCarriesNoIds` | Every entry id is 0 and the serialised data contains neither user id as text |
| `PendingRowsAreShownAndFlaggedReadsPending` | |
| `OfflineReceiverIsReadFromDatabase` | The receiver's session is removed: `Ok` with their rows, including one recorded after they left |
| `ViewIsRecheckedAfterTheDatabase` and five more (`...RoundEnd`, `...NewRound`, `...ViewerDied`, `...TargetMoved`, `...ViewerLeft`) | With the read held open: unchanged world, `Ok`; the round ended, a new round with a new crew member, the viewer killed, the target moved out of the department: `Refused`; the viewer gone: nothing is sent and nothing throws |
| `TokensAreNotReusedAcrossRounds` | A token of round N resolves to nobody in round N+1 |
| `ViewRateLimit` | Two requests at once: the second is `Busy`; a request while a held read is in flight is `Busy`; after release a new request is `Ok` |
| `OnlyTheNewestCharacterOfAnAccountIsOpenable` | The older mind answers `Unavailable`, the newer `Ok` |
| `OldHeadLosesTheRecordAfterAMove` | The Chief Engineer has the record open, the person is moved to Medical: the next request is `Refused`, the CMO's is `Ok` with `MovedFrom`, and the old head's client roster no longer holds the token (the window's half is `MeritClientTest.MovedCrewLeavesThePanel`) |
| `StationAiViewsAndAssigns` | A really spawned Station AI records +3, opens the record (`Full`) and assigns a department; nobody opens the AI's own record |

### 5.12 `MeritAssignTest : MeritGameTest` (reassignment)

| Test | Asserts |
|---|---|
| `ConsoleJobChangeMovesTheRecord` | `IdCardJobWrittenEvent(card, StationEngineer, MedicalDoctor)` for a spawned engineer's card: the receiver department is Medical; on the CMO's roster with `MovedFrom`, off the Chief Engineer's; a new entry is stored under Medical; an earlier pending Engineering row is still Engineering; after settle the standings are Engineering 1, Medical 1 |
| `ConsoleWriteThroughTheRealConsole` | A real console entity with cards in its slots receives `WriteToTargetIdMessage` with a job: the person is moved, also when the access list is rejected (the job is written before that return); with an empty privileged slot: not moved |
| `NameOrAccessEditMovesNobody` | A write with no job: nothing |
| `CardWithoutRecordIsNotMovedByARename` | The card's station record is removed; a write carrying the default job with no previous job: nobody moves, one log line; a second write with a real job moves them |
| `SameJobIsIgnored`, `SameDepartmentIsIgnored` | Atmospheric Technician for an engineer: nothing, nobody told |
| `UnknownCardMovesNobody`, `UntrackedJobMovesNobody` | A card nobody spawned with; a write to Captain |
| `HomeDepartmentRestores` | Writing a job of the home department removes the assignment |
| `HeadsAreNeverMoved` | With `console_demotes` set to off (not the default since 11.5): a Chief Engineer's own card written to Medical Doctor: authority unchanged, no assignment |
| `ConsoleDemotesSwitch` | The switch of Q3 flipped during a round: off (set by the test), the write changes nothing; switched on, the head is no authority until the card is written back. Pins the default, on |
| `DemotedHeadLosesAuthorityUntilWrittenBack` | Default settings (11.5). A Chief Engineer's own card written to Medical Doctor: no authority, not moved, no move counted, recording refused with `fail-authority`, opening refused, `GetAuthorityData` null, one chat line to the head that names nobody, one Medium log line; the Captain is unaffected. Written on to Passenger and to Chief Medical Officer: still none (the console never grants). Written back to Chief Engineer: all of it again, with the points given before still counted |
| `DemotedAssignerCannotAssignUntilWrittenBack` | Default settings (11.5). A Head of Personnel's own card written to Passenger: Assign (to a department and back) refused with `merits-assign-fail`, recording and opening refused, no authority state; the same for a Captain; written back: `CanAssign` again and a move succeeds |
| `AssignedHeadJobGrantsNoAuthority` | An engineer's card written to Chief Medical Officer: moved to Medical, no authority, not among the audit's receivers for Medical |
| `AppAssignNeedsAnAssigner` | Chief Engineer and Passenger refused; a dead Head of Personnel refused; HoP, Captain and AI succeed; `CanAssign` true only for those three |
| `AppAssignRefusesHeadsSelfAndBadDepartments` | A head target; the assigner's own account; department "Command", an empty string, an unknown id and a 10 000 character string: refused, and no log line contains the raw string |
| `AppAssignBackRestores`, `AssignRateLimit`, `AssignWorksForADisconnectedTarget` | Null department restores; a second request inside 2 s is `fail-busy`; a target whose player left can be assigned |
| `HeadRecordsForNewlyMovedAtOnce` | Default settings (11.5), in a round 20 minutes old with `min_round_minutes` 10: the head of the new department records at once for someone moved at the console and for someone moved with the Assign control, and opens their record |
| `MovedInWaitForHeads` | With `moved_in_wait` set to on (not the default since 11.5): right after a move the new head is refused with `fail-moved`, the Captain is not; after the wait the head succeeds; a restore has no wait; switched off again there is no wait (Q6). Pins the default, off |
| `MoveNearRoundEndDoesNotBlockStationWide` | |
| `LimitSurvivesAMove` | HoP records +3, moves the person, +1 more is refused |
| `MoveNotices` | The console notice names no character and says how to undo; the app notice names the assigner; the heads of the old and the new department each hear one line, an uninvolved head none; one Medium log line |
| `MoveAlerts` | The third move of one person alerts once; with `watch_round_moves` 2 an assigner's second move alerts |
| `MoveCountsForAuditDraw` | Three engineers moved to Medical change the living-crew count per department; an account's departments hold both |
| `AssignmentIsPerMind` | A second character of the account has none; a round restart clears all |

Two of these tests age the round by moving the ticker's round start back through reflection (`AgeRound`): nothing
else makes ten minutes pass in an integration test.

---

## 6. Implementation plan (each step builds)

1. **Shared data.** `MeritCVars`, `MeritRulesPrototype`, `MeritEvents`, `MeritMath`; `rules.yml`; locale file. Add
   `MeritRulesPrototypeTest.RulesAreConsistent` and `MeritMathTest`. Build, linter.
2. **Database model and queries.** First add `MeritDatabaseTest.PostgresSnapshotMatchesModel` and run it on the
   untouched tree (it must be green; if not, stop, 2.3). Then `Model.GraveShift.cs`, the `Model.cs` line,
   `ServerDbBase.GraveShift.cs`, `ServerDbManager.GraveShift.cs`. Build. (The pooled tests create the schema from
   the model, `Content.IntegrationTests/PoolManager.Cvars.cs:18`, so everything up to step 8 can be tested before the
   migration exists. Between this step and the next, **every** `ServerDbSqliteTests` case and the new Postgres test
   are red, and a real server would not start. Do not stop here.)
3. **Migrations.** Run `add-migration.ps1 GraveShiftMerits`, review, keep only the new table. Run
   `ServerDbSqliteTests` and `MeritDatabaseTest`. If the tool is missing, stop and tell the owner before
   hand-writing (2.3).
4. **Manager.** `MeritManager`, IoC line. Build.
5. **Log type, issuing and the gate system.** `LogType` line; `MeritGateSystem` (the issuing system depends on it
   for the waived list and the recount); `MeritSystem` without PDA and action parts but **with `AdminGrant` and
   `AdminSetVoided`**, which the gate and client tests call. `MeritIssueTest`. Build, run.
6. **Gate tests.** `MeritGateTest`.
7. **Admin commands.** `MeritCommands.cs` (thin wrappers over the two methods from step 5); `MeritCommandTest`.
8. **Client.** `MeritClientSystem`, control, window, `merits` command, the two `JobRequirementsManager` edits.
   `MeritClientTest.StateReachesClient`, `LobbyLockReason`, `AuthorityShowsRoster`.
9. **PDA app and AI action.** Cartridge and action prototypes, `MeritRecordUi`, spawn-time install and action grant.
   `CartridgeInstalledAtSpawn`, `CartridgeAndActionSpawn`.
10. **Override prototype, hours default and guidebook.** `requirement_overrides.yml`, then (only once that prototype
    exists: an unknown id logs an Error) `MeritCVars.ReplaceHours`, `MeritMath.HoursOverrideId` and
    `MeritManager.ApplyHoursOverrideDefault`; guide entry, page, `command.yml` line.
    `OverrideKeepsNonPlaytimeRequirements`, `HoursOverrideIsShippedDefault`, `DefaultsMatchOwnerDecisions` (its exam
    and audit lines are added in steps 11 and 12). Build, linter, and run `JobTest` and `StationJobsTest` once here:
    this is the step that changes two shipped defaults.
11. **Module C, command exam** (2.18). In this order, each building:
    a. shared: `MeritExamPrototype`, `MeritExamEvents`, the three `MeritMath` constants, the two CVars,
       `MeritStateEvent.Exam`; `exam.yml`; the question and UI locale keys. `ExamIsConsistent`.
    b. database and manager: `GetMeritExamPassersAsync` in the three database partials (a query only; **no
       migration**, and `ServerDbSqliteTests` must stay green, which proves the model did not change),
       `MeritManager.HasPassedExam`, `LastExamFail`, `GetExamPassers`.
    c. gate: `MeritJobGate.Exam` is read (`Qualifies`, the count in `Recount`); the `exam: true` flags are already in
       `rules.yml` from step 1 and were inert until now.
    d. server: `MeritExamSystem`, `SendState` fills `Exam`, `merits_exam`. `MeritExamTest` server cases.
    e. client: the tab, `StartExam`/`SubmitExam`, the exam line in the lock query and on the gate rows.
       `LobbyLockReasonNamesExam`, `ClientRoundTrip`.
    f. guidebook section. Build, linter, the merit tests, `JobTest`.
12. **Module B, department audit** (2.17). In this order, each building:
    a. shared: `MeritAuditEvents`, the four CVars, `MeritStateEvent.Audit`; `auditDepartments` is already in
       `rules.yml` from step 1.
    b. `MeritSystem`: `CountLivingCrewByDepartment`, `DepartmentsOf`, `AuditReceivers`, `RecordSystemEntry` (refactor
       `FinishIssue` to share its tail), and the `Kind == Award` filter in the pair and reciprocal counts if step 5
       did not already write it. Re-run `MeritIssueTest`.
    c. server: the two components, `MeritAuditRuleSystem`, `merits_audit`; `merit_audit.yml` and `audit.yml`; locale.
       `AuditPrototypesAreConsistent`, `MeritAuditTest`. Linter.
    d. the two marked event-table lines (2.2). Run the `TestEventScheduler` cases on their own (CLAUDE.md: they can
       exhaust memory in one process) and the station goal tests: the new rule must not change what they assert.
    e. client: the Audit tab and `AuditVerdict`. Guidebook section.
13. **Full pass.** Release build, linter, whole integration suite. Then a play test with two clients on the dev
    server: issue as a head from the PDA, check the receiver's notice, end the round, check filing and the round-end
    section; run `throwscoreboard` mid-round and check nothing is filed; with the shipped defaults check that every
    gated job is open in the lobby (valve), then `merits_grant` three accounts into qualifying for one job and check
    it locks for a fourth with the right lobby and late-join text; check a command job shows no hour requirement
    and Warden still shows its hours; take the exam from the lobby with `merits`, fail once, check the wait, pass,
    check the lock text loses its exam line; `merits_audit`, take the inspector role as a ghost, check arrival point,
    gear, door access, announcement, the Audit tab's countdown, a verdict and the entries; join as AI and check the
    action button opens the window and the roster lists crew (Risk 5); run `merits` on the main menu and check it
    only prints a message; borg a head and remove a brain and check neither can issue (1.7).
14. **Production config** (owner): nothing is required, the defaults are the owner's answers. Check only that the
    server's config does not already set `game.role_timer_override` to something else (3.1).

Steps 1 to 10 are the core, 11 is module C and 12 is module B, in that order: the exam touches the gate that the
core has just built, the audit is independent of the exam and adds the only new edits to official data files.
Fields that the modules read but the core's data files carry (`exam` on gates, `auditDepartments`, the modules'
CVars) are written in step 1 so that `rules.yml` and `MeritCVars.cs` are final from the start.

---

## 7. Risks and open technical questions

1. **Postgres is checked only at the model level.** A Postgres snapshot that does not match the model stops a
   Postgres server from starting at all (2.3), so this is a serious failure mode, not a cosmetic one. The new
   `PostgresSnapshotMatchesModel` test catches a snapshot mismatch without a database. It does not prove that the
   migration's SQL runs: that still shows only when a Postgres server starts. Which engine production uses was not
   confirmed from files. Mitigation: tool-generated migration, side-by-side review against the Achievements pair,
   and a first start against a copy of the production database if it is Postgres.
2. **Migration tool.** Whether `dotnet ef` is installed here is unknown; the snapshots are hand-merged and Designers
   lag behind them (map), so the tool may emit unrelated drift.
3. **Not compiled.** Signatures were read from source. To confirm at the first build: the by-ref broadcast
   subscription for `MeritJobLockQueryEvent` on the client; `AddAction` overload choice with an `EntProtoId`
   argument; the implicit `EntProtoId` to string conversion at `InstallProgram`; the exact name of the cyborg chassis
   and borg brain components' namespace; `OverrideCVar` with string CVars; YAML anchors in the override file. (The
   action event question is closed: it is broadcast, 2.9.)
4. **Threading assumption.** Game state is touched after awaited database calls (as `AchievementManager` and other
   managers do after loads). If continuations do not return to the main thread, queue the follow-up through the
   system's `Update`.
5. **Station AI path is unverified in game.** The action is granted in code to the mob the AI job spawns; whether it
   shows on the AI's action bar while the brain sits in the core needs the play test. Fallback that always works:
   the `merits` console command.
6. **PDA disk space.** `InstallProgram` refuses when a PDA already holds `DiskSpace` (8) programs. Fills replace the
   base list per PDA type (map); the fullest fill was not counted reliably. A full PDA simply lacks the app.
7. **Test players.** The connecting test client is a guest too, so it most likely has no `player` row; the fixture
   writes one (5.3). Not confirmed by running: that `UpdatePlayerRecordAsync` is harmless when a row already exists;
   that a mind keeps its `UserId` after `RemoveDummySession` (if the engine drops it, the receiver is still resolved
   through the original owner, which the design supports); that spawning `MobHuman` and transferring a dummy's mind
   into it logs nothing at Warning or above on the test station.
8. **Bootstrap (the gate is on from the first day, D2).** Department heads need standing that only a head, the Captain, the Head
   of Personnel or the AI can give, and those are gated themselves, so on a new or small server the pool of
   qualified accounts could stay at zero. The safety valve (1.5, 2.10) answers this in code: a gated job is open
   while fewer than 3 accounts qualify. Remaining weakness: the valve counts accounts on record, not players who
   still play; if the 3 qualified accounts for a job all leave the community, the job stays locked for everyone else
   until an admin grants standing or raises `gate_min_qualified`. `merits_stats` shows the counts.
9. **Upstream and tooling.** Future syncs can conflict in `JobRequirementsManager.cs`, `LogType.cs`, `Model.cs` and
   both snapshots; if the client edit is lost the server still refuses the job but the lobby shows it as open.
   SS14.Admin's handling of log type 20001 was not checked.
10. **Crash window.** Leftovers of a crashed round are filed at the next round start. With the shipped `antag_rule`
    (`none`, D7) that is all. Only if the rule is switched on: leftovers are resolved with the antagonist rule,
    from the Flagged mark. Two small gaps remain: an entry whose party became an antagonist in the instant before
    the crash may not have had its mark written yet, and the mark records the `antag_rule` in force when it was set.
    Both are accepted.
11. **Antagonist latch covers mind roles only.** Free-agent ghost roles and the wizard "Survivor" role also carry
    the antagonist flag (`Resources/Prototypes/Roles/MindRoles/mind_roles.yml:48-56`; Survivor per map) but have no
    job, so they never give or receive. A crew member made Survivor would be latched. The subverted-silicon role is
    skipped through `ignoredAntagRoles`; any other role the owner wants skipped goes into the same list.
12. **Low activity.** If heads rarely issue, standing stays near zero and the gate, once on, starves command. This is
    a community question more than a code one; the round-end commendation list is the incentive.
13. **Citations tagged (map)** were not re-opened in this pass.
14. **Several servers on one database.** Whether production does this is not stated anywhere read. The design no
    longer depends on the answer: leftovers are resolved per server and pending entries count nowhere. A round id
    lower than the current one on the same server is treated as ended; two processes that register under the same
    server name would break that, as they already break round bookkeeping.
15. **Round-start housekeeping in the lobby.** Players who connect before the first round start after a crash see
    the leftovers as pending until that round starts; then they are resolved and state is pushed.
16. **Body rule coverage.** The cyborg and man-machine-interface check rests on two components read in prototypes;
    how a mind moves when a brain is removed, placed in an interface or put in a chassis was not read. The play test
    in step 13 decides whether a further component has to be added to the rule.
17. **Hours default set from code (D1).** `ApplyHoursOverrideDefault` (2.8) rests on three things read but not
    run: that the CVar definitions of `Content.Shared` are registered when a Goob-side manager's `PostInject` runs;
    that no client is connected yet (a default changed later is not re-sent: `OverrideDefault` carries a "make
    flags work" note, `ConfigurationManager.cs:668`); and that a config preset loaded afterwards
    (`Content.Server/Entry/EntryPoint.cs:220-240`, also a default) does not name the same CVar, since the later
    default wins. `HoursOverrideIsShippedDefault` checks the first two on the test pair. If the call throws or the
    client does not see the value, move the call to `MeritGateSystem.Initialize`; if that fails too, the fallback is
    one marked line changing the default in `Content.Shared/CCVar/CCVars.Game.cs:152`. Also: a server whose config
    already names another override silently keeps hours on the command jobs (3.1); step 14 checks for it.
18. **Gate on from day one (D2).** The first lock happens without anyone switching anything: the round after the
    third account qualifies for a job, that job closes to everyone else. Players will meet this as "I could be
    Warden yesterday". The lock text says what is missing, and `merits_stats` shows the counts, but the owner should
    expect the questions. The valve counts accounts that ever qualified, not active players (Risk 8).
19. **Senior jobs and the pace of merits (D3).** A department head has 3 merits a round for the whole department,
    so a threshold of 3 for Warden, Atmospheric Technician, Chemist and Salvage Specialist is reachable only where
    heads are regularly played and use their budget. Until 3 accounts qualify the job is open; after that, a
    department with rarely played heads could keep a senior job closed to newcomers for a long time. Remedies are
    data, not code: the `standing` numbers in `rules.yml`, `gate_min_qualified`, or `merits_grant`.
    (Written for the first build, when a head had a budget of 3 merits a round. Since 11.3 a head can record up
    to 3 merit points per person per round, so the threshold is reached sooner; see open question Q1.)
20. **Exam folded into the valve.** While a command job is held open by the valve nobody is made to take the exam,
    so on a young server heads will play without having sat it. That is the price of "command is never empty" and
    of leaving every existing test untouched (2.18.2). An owner who wants the exam enforced regardless can lower
    `gate_min_qualified`, which also tightens the standing lock; a separate switch for the exam alone is not built.
21. **Exam content.** The 25 questions restate Goob's SOP pages as they read on 2026-12-22. If the owner rewrites an
    SOP, the question must follow by hand; no test can check that. Two questions were kept deliberately general
    because the page itself is loose (`acting-approval`: the page also allows contacting Central Command;
    `hos-overrule`: the page says "Captain/Nanotrasen Representative").
22. **Audit, not run.** Read but not executed: that a `MobHuman` child with `Loadout` equips on spawn through the
    ghost-role spawner path as it does for Goob's interns; that `MindAddedMessage` arrives after
    `GhostRoleSpawnerUsedEvent` with the user set (it follows from `GhostRoleSystem.cs:793-800, 615-619`); how a
    raffle in progress behaves when the marker is deleted at the 10-minute mark; that late-join spawn points on the
    station grid exist on every map in rotation (the fallback is a random station tile, which can be an awkward
    place to arrive); that the access level ids open the doors intended. All are in the play test of step 13.
23. **Audit and the event tables.** The two table lines are the only new edits to official data files, and future
    syncs can conflict there as they can for the station goal's lines beside them. The rule's weight (5) was chosen
    by comparison with the station goal (20) and one Goob calm event read (`MothroachSpawn`, 4); how often it
    really fires under each scheduler was not measured.

Dropped from the proposals, and why:

- *Merits waive hours ("hybrid fast track")*: needs edits inside the official playtime pipeline at three server call
  sites and in the client loop, and a client/server mismatch there silently refuses a job. A separate gate plus the
  existing override mechanism gives "on top of hours" and "instead of hours" with no pipeline edits.
- *One-time grant of merits from existing hours*: extra idempotency machinery for a one-off; `merits_grant` and a
  late gate switch cover the launch.
- *Address and hardware-id matching, account-age rule*: blocks households, trivially evaded, and reads personal data
  for a game mechanic.
- *Demerit lock-out of ordinary jobs ("under review")*: a lock needs a guaranteed way back; lapsing demerits and a
  command-only gate avoid the question.
- *Right-click verbs on bodies*: targets a body, not a mind (disguises), and the AI cannot interact with crew.
- *Issuing through cartridge UI state, EUI windows*: two transports for one screen; networked events serve PDA, AI
  and lobby alike.
- *Withdraw button, contest button, pattern alerts, department-wide announcement, senior-crew fallback, freeze
  command, automatic ban handling*: all possible later on this ledger; none is needed for a sound first version.

---

## 8. Owner decisions

**All eight are ANSWERED** (owner, 2026-12-22; recorded in `Docs/Designs/owner-decisions.md`, section "Merits and
demerits"; they are binding and override any different default that an earlier version of this file had). The
questions are kept as they were asked, each followed by the answer and by where the design carries it.

**D1. Once the merit requirement is switched on, do command jobs still need playtime hours as well?**
(Whatever you pick, only the seven command jobs are affected. Every other job keeps unlocking by hours exactly as
today.)
- *Yes: hours as today, plus merits* (was recommended).
- *No: merits only* - the seven command jobs drop their hour requirements.

**ANSWERED: merits only.** The seven command jobs drop their hour requirements; their Felinid rule stays. Live by
default with no config line (`graveshift.merits.replace_hours` true makes `GraveShiftMeritHeads` the default of
`game.role_timer_override`): 1.5, 2.4, 2.8, 2.13, 3.1, test `HoursOverrideIsShippedDefault`, Risk 17.

**D2. When does the merit requirement start locking command jobs?**
(In every option a command job stays open to everyone while fewer than 3 players on the server qualify for it.
Without that rule, heads would need merits that only heads can give, and command could end up permanently empty.)
- *Off at launch; you switch it on later* (was recommended).
- *On from day one* - command jobs start open under the rule above and lock by themselves once 3 players qualify.
- *Never* - merits stay a record with no effect on jobs.

**ANSWERED: on from day one.** `graveshift.merits.gate` is true in code, `gate_min_qualified` 3; everything is open
until the first count has finished: 1.5, 2.4, 2.10, tests `DefaultsLockNothingOnAFreshServer` and
`NothingIsLockedBeforeTheFirstCount`, Risk 18.

**D3. Which jobs need standing, and how much?**
- *Command only: department heads 5 in their department, Head of Personnel 8 in total, Captain 12 in total* (was
  recommended).
- *Command only, lower: 3 / 5 / 8*.
- *Command only, higher: 8 / 12 / 20*.
- *Command at 5 / 8 / 12, plus four senior roles (Warden, Atmospheric Technician, Chemist, Salvage Specialist) at 3
  in their own department*.

**ANSWERED: command at 5 / 8 / 12 plus the four senior roles at 3 in their own department.** Eleven `gates` lines
in `rules.yml`, job ids and departments verified: 1.5, 2.5, test `DefaultsMatchOwnerDecisions`, Risk 19. The senior
roles keep their hours (D1 names the command jobs only).

**D4. How many entries may an authority record?**
- *Per round: heads 3 merits and 2 demerits; Captain and Head of Personnel 4 and 2; one crew member can receive at
  most 3 of each. Toward the same player within 7 days: at most 2 merits and 1 demerit* (was recommended).
- *Tighter - per round: heads 2 and 1; Captain and Head of Personnel 3 and 1; at most 2 of each received. Same
  player within 7 days: 1 merit and 1 demerit*.
- *Looser - per round: heads 5 and 3; Captain and Head of Personnel 6 and 3; at most 5 of each received. Same player
  within 7 days: 3 merits and 2 demerits*.

**ANSWERED: standard** (the first option). It shipped as `headBudget` 3/2, `stationWideBudget` 4/2 (2.5);
`receiver_round_cap` 3, `pair_window_days` 7, `pair_window_merits` 2, `pair_window_demerits` 1 (2.4).

**SUPERSEDED on 2026-12-22 by a later owner decision** (`Docs/pending-decisions.md`, 11.3): a giver may record up
to 3 merit points and 3 demerit points for one person per round, in one entry or several, and that is the only
limit on amounts. The budgets per giver, the one-entry rule, the cap on what one person can receive in a round
and the 7-day pair limits were deleted with their settings and prototype fields. Now: `per_receiver_merits` 3,
`per_receiver_demerits` 3 (2.4).

**D5. How many crew must be on the station before entries can be recorded?**
(On a quiet server a high number can switch the feature off for most rounds; a low number makes it easier for two
friends to farm merits on an empty station. The round must be 10 minutes old in every option.)
- *5 living crew* (was recommended).
- *3 living crew*.
- *No minimum*.

**ANSWERED: 5 living crew.** `graveshift.merits.min_crew` 5 (2.4). The department audit uses the same number for
starting and for a verdict (2.17.1).

**D6. May the Station AI record merits and demerits?**
- *Yes, with a small budget: 1 merit and 1 demerit per round* (was recommended).
- *No* - Captain and Head of Personnel are the only station-wide authorities.
- *Yes, with the same budget as the Captain*.

**ANSWERED: yes, small budget.** It shipped as `StationAi` in `stationWide` and `actionJobs`,
`budgetOverrides.StationAi` 1/1 (2.5).

**SUPERSEDED on 2026-12-22 by the same later decision** (11.3): the "yes" stands, the small budget does not.
There are no budgets any more, so the Station AI has the limits everyone has (3 and 3 per person per round), reads
the records of everyone who can receive, and has the Assign department control. `StationAi` is in `stationWide`,
`assigners` and `actionJobs`.

**D7. What happens to entries from a round in which someone was an antagonist?**
- *Struck if the giver or the receiver was an antagonist that round. A Station AI whose laws were changed (ion
  storm, tampering) does not count as an antagonist* (was recommended).
- *The same, but a law-changed AI does count: everything it recorded that round is struck, including entries from
  before its laws changed*.
- *Struck only if the receiver was an antagonist*.
- *Everything counts*.

**ANSWERED: everything counts.** `graveshift.merits.antag_rule` ships as `none`; nothing is struck. The design
already had this CVar, so the striking mechanism (latch, hidden Flagged mark, `ignoredAntagRoles`) is kept behind it
rather than removed, and is tested with the CVar set: 1.4, 2.4, 2.9 `RuleStrikes`, section 4, tests
`AntagonistEntriesCountByDefault` and `AntagRuleStrikesWhenSwitchedOn`, 9.1 items 10 and 15.

**D8. Build the optional extras now?**
- *Neither yet* (was recommended).
- *Add the command exam* - a short test a player must pass once before any command job (module C).
- *Add the department audit* - an inspector event whose verdict moves one department's standing by 1 (module B;
  needs a further short design pass on how the inspector arrives).
- *Both*.

**ANSWERED: both.** Module C is specified in 2.18 and built in plan step 11; module B had its design pass and is
specified in 2.17, built in plan step 12. What they add that players will notice, and that no answer covers, is in
9.1 items 16 to 27.

How each answer is set, and how to change it later:

| Decision | Shipped value (the answer) | To change it |
|---|---|---|
| D1 | `graveshift.merits.replace_hours` true, which makes `game.role_timer_override` default to `GraveShiftMeritHeads` (2.8, 2.13, 3.1) | `replace_hours` false, or an explicit `game.role_timer_override` in the server config |
| D2 | `graveshift.merits.gate` true; `gate_min_qualified` 3 (2.4) | `gate` false; another number for the valve |
| D3 | eleven `gates` in `rules.yml` (2.5): 5, 5, 5, 5, 5, 8, 12 and four at 3 | edit the lines; `merits_stats` shows who qualifies |
| D4 | **Superseded 2026-12-22.** `per_receiver_merits` 3, `per_receiver_demerits` 3 (2.4); no budgets, no receiver cap, no pair window | the two settings (0 to 10; 0 switches a kind off) |
| D5 | `graveshift.merits.min_crew` 5 | 3, or 0 |
| D6 | **Superseded 2026-12-22** as far as the budget goes. `stationWide`, `assigners` and `actionJobs` contain `StationAi` (2.5) | remove `StationAi` from the three lists |
| D7 | `antag_rule` `none` (2.4) | `receiver` or `both`; with either, `ignoredAntagRoles` (2.5) decides about a law-changed AI |
| D8 | `exam_required` true, `audit_enabled` true (2.4) | either CVar false; the code stays |

**Answered 2026-12-22 (11.5):** Q1 keep the thresholds, Q2 the floor is display only, Q3 the console demotes,
Q6 no wait after a move. Q4, Q5 and Q7 were not asked and stay as built. The paragraph below is kept as it was
written while the questions were open.

**Still open:** the seven questions of 11.3 (job thresholds, a real floor, demotion at the console, who can be
opened, heads never moved, the 10-minute wait, what an authority may read), each built with a stated default
behind one switch; and the confirm-or-veto list in 9.1. The owner has not yet answered it
(`Docs/Designs/owner-decisions.md`: "Not yet answered"). Its items 1 to 15 are the core's, 16 to 27 are new with
the two extras. Building does not wait for it: every item is a default with a setting, or a small data change.

---

## 9. Defaults for the owner to confirm or veto

These were chosen in the design and are not among the eight questions. The owner has answered the eight questions
(section 8) but not yet this list. It is shown as one short list: "these are the defaults; say which, if any, you
want different". Each can be changed later; where a setting exists it is named. Items 10 and 15 were reworded
after answer D7, item 14 after answer D3; items 16 to 27 are new and come from the two extras (D8). After the
build the list was checked against the code and the prototypes: item 16 now says 25, items 17, 24 and 25 say what
was built, and item 28 is new (section 11.2).

**9.1 Things players will notice** (plain wording, to be shown as written):

1. Entries only count from the end of the round. Until then the receiver sees them as "pending".
2. Merits are listed publicly in the round-end summary, with the receiver's name, department, reason and the giver's
   job. Demerits are never listed publicly. (`graveshift.merits.roundend_summary`)
3. The notice a player gets about a demerit names who gave it and why. Only the receiver and admins ever see it.
4. Only someone who joined the round as a head can record entries for a department. Someone promoted to acting head
   during the round cannot, so a round without a head produces department entries only from the Captain, the Head of
   Personnel or the AI.
5. Demerits stop counting after 30 days; merits never expire. (`graveshift.merits.demerit_lapse_days`)
6. A department's standing never reads lower than -3. (`graveshift.merits.standing_floor`)
7. The Captain can record entries but can never receive one. Department heads receive only from the Captain, the
   Head of Personnel or the AI.
8. The reason is picked from four presets, with an optional note of up to 200 characters.
   (`graveshift.merits.note_mode`: `off` stores no player text at all, `required` makes the note mandatory)
9. The list an authority picks from shows every crew member's real name and the job they joined as, including crew
   who have died or left. A person claiming a job they did not join as is not on it.
10. An entry that an admin later voids still uses its points of the giver's allowance for that person that
    round. (Nothing is struck for antagonist rounds: answer D7.)
11. A crew member turned into a cyborg, or whose brain is in a man-machine interface, can no longer record or
    receive entries.
12. A dead crew member can still be given an entry for what they did alive, also after taking a ghost role.
13. A new arrival cannot be given an entry in their first 10 minutes, and nobody can in the round's first 10.
    (`graveshift.merits.min_round_minutes`)
14. Demerits never lock ordinary jobs; they only matter for the eleven jobs that need standing.
15. After a server crash, the unfinished round's entries are filed when the next round starts. Until then they
    show as pending and count for nothing.

Command exam (2.18):

16. The exam is 10 questions drawn from 25, each with four answers; 8 right answers pass. A pass is permanent.
    (`questionsPerAttempt` and `passMark` in `exam.yml`)
17. It is open book and has no time limit: every answer is in the guidebook's Standard Operating Procedures, and
    players may read them while answering. The result shows the score, not which answers were wrong. It runs on
    the honour system: someone who modifies their game client can read off the right answers, and nothing is
    built against that.
18. After a failed attempt the next one is possible 30 minutes later. (`graveshift.merits.exam_retry_minutes`)
19. The exam belongs to the seven command jobs only, and to the same "fewer than 3 qualify" rule as standing:
    while a command job is open to everyone under that rule, nobody needs the exam for it; once 3 players have
    both the standing and the pass, everyone else needs both. (`graveshift.merits.exam_required`)
20. In the lobby the exam (and the record) is opened with the **Service Record** button at the top of the lobby
    screen, or with the console command `merits`; the locked job's tooltip names both. In game it is also in the
    PDA app. **OWNER, 2026-12-22: add a lobby button** (as first built there was only the command). Built: 11.2
    item 17.
21. The wording of the 25 questions and their answers (2.18.3) is ours and is waiting for the owner's read-through.
22. Leaving mid-exam does not fail it, and "Start" shows the same questions again until they are handed in.

Department audit (2.17):

23. An audit is occasional, not every round: at most one per round, from minute 20, with at least 10 players, at
    about a quarter of the station goal's chance of being picked, and with no fallback if it is not picked.
    (`graveshift.merits.audit_enabled`; weight, minute and player count in `merit_audit.yml`)
24. The inspector is a raffled ghost role. If no ghost takes it within 10 minutes, nothing happens and nothing is
    announced; a raffle already running at that moment still finishes. (`graveshift.merits.audit_wait_minutes`)
25. The inspector arrives at the station's arrivals point, unarmed, with an ID that opens ordinary department
    doors and maintenance only (not the bridge, armoury, vault, head offices or AI core; it does not work the
    communications console) and a Central Command headset that hears every station channel. (gear and access in
    `audit.yml`)
26. The department is drawn at random among Cargo, Engineering, Medical, Science, Security and Service with at
    least 3 living crew; the inspector does not choose it and never gets a department their own player worked
    in that round. Civilian is never audited. (`graveshift.merits.audit_min_department_crew`, `auditDepartments`)
27. The verdict is possible 15 minutes after arrival, once, and is announced to the whole station, a reprimand
    included. It gives one merit or one demerit to **the head of that department only**, provided the head joined
    at least 10 minutes earlier, a dead or departed head included, outside every limit. A
    department without a head hears its verdict and nothing is recorded. If the inspector is killed or never
    decides, nothing is recorded. (`graveshift.merits.audit_min_minutes`)
    **OWNER, 2026-12-22: head only** (as first built it went to everyone in the department, which was the largest
    single swing in the system). The edge cases are in 2.17.1 item 5; built: 11.2 item 18.
28. A hand-in of the exam is refused while the Service Record is switched off; the open attempt is kept.

Limits, reading records and reassignment (owner decisions of 2026-12-22, 11.3; items marked Q are the questions
of 11.3, of which Q1, Q2, Q3 and Q6 were answered the same day, 11.5; they were open questions
there, built with the default stated):

29. A giver may record up to 3 merit points and 3 demerit points for one person per round, and nothing else limits
    amounts. Both numbers are settings; 0 switches a kind off. (`graveshift.merits.per_receiver_merits`,
    `per_receiver_demerits`)
30. One entry is worth 1 to 3: one line of the record, one notice. An admin voids an entry whole.
31. The limits follow accounts, across characters and departments. A second character of a player therefore shows
    what the giver already gave the first.
32. The tab is called "Crew records"; the picked name stays picked after an entry.
33. The round-end list shows the amount ("Teamwork +3"); demerits stay private.
34. Whoever you may record for, you may read. Nobody can open the record of someone who cannot receive entries:
    the Captain, the AI, cyborgs. (Q4)
35. A department head sees only their own department's entries and standing of their crew; Captain, Head of
    Personnel and AI see the whole record. (Q7)
36. An authority sees reasons, notes and the names of whoever recorded each entry; not lapsed demerits, voided or
    struck entries, exam failures, admin names or admin notes. (Q7)
37. When a player has had two characters in a round, only the newest one's record can be opened.
38. The person is not told that their record was opened. Views are counted for the admins, not logged one by one.
39. A dead, ghosted, visiting or cyborged authority can neither read records nor assign, as they cannot record.
40. ID card console: only a job preset moves someone; a job title typed by hand does not.
41. ID card console: only the ID card a character spawned with moves them; replacement and blank cards move nobody.
42. ID card console: any card that passes the console's own access check moves people; the real job of the person
    at the console is not checked.
43. ID card console: a card whose station record is gone (cryostorage, a clerical error, deleted) does not move its
    owner on the first write; the Assign control does.
44. A job change inside the same department moves nobody; a job without a tracked department moves nobody.
45. Heads, the Captain and the AI are never moved. (Q5)
46. A move makes nobody a giver and nobody the head an audit answers to. A head whose own ID card is written to
    another job at the ID card console loses the right to record entries, open records and assign until that
    card is written back to the job they joined as; the console never gives these rights to anyone. (Q3,
    answered 2026-12-22; `graveshift.merits.console_demotes`. Until then this item read: "a fired head keeps
    authority until the round ends.")
47. The Assign department control belongs to the Head of Personnel, the Captain and the AI; it offers all seven
    departments, Civilian included, from minute 0; "Back to ..." is the undo; there is no cap on moves, only two
    admin alerts.
48. A department head can record for someone as soon as they are moved into the department; there is no wait.
    (Q6, answered 2026-12-22; `graveshift.merits.moved_in_wait`. Until then this item read: "A department head
    waits 10 minutes before recording for someone moved into their department.")
49. The old head loses reach at once when a person is moved out, and is told who did it when it was done in the
    app. The console notice names nobody; the app notice names the assigner.
50. Moved crew count toward the new department for the audit draw; an inspector audits neither of the two.
51. An assignment ends with the round and does not carry to a new character.
52. Admins are alerted at 9 merit points from one giver to one person in 7 days, 9 demerit points from one giver in
    a round, 9 merit points for one person in a round, the third move of a person, and 6 moves by one player.
    (`graveshift.merits.watch_*`)
53. Job thresholds (3 / 5 / 8 / 12) and the floor arithmetic are unchanged. (Q1, Q2;
    `graveshift.merits.hard_floor`)

**9.2 Things players will not notice:**

- Player-facing name "Service Record"; code folder and identifiers `Merits`.
- An entry is one ledger row whatever its amount (`Amount` +1 to +3 or -1 to -3); no schema change.
- Head of Personnel covers Service and Civilian and is station-wide. Blueshield, NT Representative, Career Trainer
  and Command Maid have no part.
- Silicons, Central Command, response teams, ghost roles and jobless minds cannot receive.
- The entry goes to the receiver's current department (the primary department of the joined job, unless
  reassigned this round); the giver does not choose.
- SSD and disconnected receivers can be given entries; givers must be alive in their own body.
- Totals are plain sums of the seven departments.
- Reciprocal block 72 hours.
- History is visible to the player, to admins, and in part to an authority who may record for the player (1.2);
  50 entries in the app, 30 in `merits_show`.
- Missing data on the server means "not locked".
- The safety valve counts accounts on record, at each round start; until the first count after a server start has
  finished, every gated job is open.
- The PDA app is installed in code on the PDA worn at spawn; no PDA prototype is edited.
- Admin commands need `AdminFlags.Admin`; grants are limited to 50 points either way per command.
- Own admin-log type `GraveShiftMerits = 20001`.
- No new art or sound.
- The personal-data dump and erase tools are not extended in this build.
- Exam results are stored as point-less entries in the same table; no second migration. Exam rows show in the
  history and in `merits_show`, and `merits_void` works on them.
- The exam's answer key ships in the game's text files like all other text; it is not treated as a secret.
- An audit's entries carry the inspector's account as the giver; they use no counter and raise no alert.
- Roster tokens are not restarted at 1 each round, and the entry ids sent with someone else's record are all 0.
- The removed settings were deleted, not left as switches.
- The inspector has no job, is not counted as living crew, and cannot receive or issue ordinary entries.
- The hours of the seven command jobs are dropped by changing a CVar's default from our own code, not by editing
  the official CVar file.

---

## 10. Notes for whoever implements this

- Three texts went to the owner: the summary in section 0, the eight decisions in section 8 and the confirm-or-veto
  list in 9.1. The eight decisions are answered (`Docs/Designs/owner-decisions.md`); 9.1 is not, and has grown by
  items 16 to 27. The repository's standing rules ask that each answer is also recorded in
  `Docs/upstream-sync-review.md`; that entry was made after the build (section "Merits and demerits: built").
- The repository's standing rules say inspired features are designed from the feature inventory under `Docs/`; this
  task forbade opening it, so the design rests on the brief alone. If the inventory says something the brief did
  not, the owner decides.
- The brief says jobs unlock by points "instead of" hours. The owner's answers go that way for the seven command
  jobs (D1: merits only) and add standing on top of hours for four senior jobs (D3); every other job stays on
  hours. Replacing hours for all jobs was not offered: a new player would then have no way to earn their first
  job without someone noticing them first.
- The working directory is not a git repository according to the environment; no commit hash is quoted.
- Repository facts confirmed by reading, possibly worth keeping:
  - `Content.Client` references `Content.Goobstation.Shared`, and `Content.Shared` references
    `Content.Goobstation.Common`; `Content.Server.Database` references only `Content.Shared.Database`.
  - `RoundEndTextAppendEvent` is raised before `RoundEndMessageEvent` (`ServerGameTicker.RoundFlow.cs:495-496`,
    `:604-614`), so anything that must be decided before the summary text is built belongs in the first.
  - `Resources/Prototypes/Guidebook/command.yml` already has a `children:` list with `StationGoals`.
  - All seven command jobs carry exactly one non-playtime requirement today (inverted Felinid species).
  - `JobRequirementsManager` is registered twice on the client (as itself and as `ISharedPlaytimeManager`,
    `ClientContentIoC.cs:62, 65`); UI code uses the concrete registration.
  - A `UIFragment` subclass may live in `Content.Goobstation.Client` (`JanitorMapUi`).
- The step that generates migrations needs permission to run `dotnet ef`; every other step is ordinary build and
  test work.

---

## 11. Changes from the draft

Each review finding was checked against the code before it was acted on. Where the check changed the fix, that is
said.

Applied:

1. **Test crew are dummy sessions** (5.3). A mind cannot be given a user the server has no player data for
   (`MindSystem.cs:335-339`), so `MakeCrew` now starts from `AddDummySession`. One part of the suggested fix did
   not hold: a dummy session is not spawned by the game in a running round (status Connected only; spawning needs
   InGame), so the helper still builds the body and the mind itself, on the dummy's user.
2. **Missing player row is detected by a query, not by a failed insert** (2.3, 2.8, `NoPlayerRow`), because Entity
   Framework's own Error logs are forwarded at Error.
3. **The round-end text handler acts only in PostRound** (2.9), so an admin's early scoreboard neither settles nor
   reveals; `Settle()` now works per entry and can run any number of times; an insert that finishes after settling
   settles its own row. New test `ScoreboardMidRoundDoesNotSettle`.
4. **Status changes hit the cache before the database call is awaited** (2.8: `Settle`, `SetStatus`), so state sent
   right after is current on a real, threaded database.
5. **No class-level CVar attributes in the test fixtures** (5.3, 5.4); tests call `OverrideCVar` in the body.
6. **Postgres snapshot test added** (`MeritDatabaseTest`, 2.3, 5.7, plan steps 2 and 3, Risk 1), and the risk text
   now says a mismatch stops the server from starting. The plan says the whole Sqlite fixture is red between steps
   2 and 3.
7. **Leftover entries are scoped to this server's earlier rounds** (2.3 `FileStaleMeritEntriesAsync`, 2.8), and
   pending entries no longer count toward standing anywhere (2.7). No assumption about shared databases is needed.
8. **`SetJob` is `MindAddJobRole` only**, and the helper documents that a mind must own a body before any role is
   added (5.3).
9. **Lock text and its arguments agree** (2.11, 2.14): the colour tag around the department name was removed
   rather than a colour passed, because the helper that would turn the colour into text was not confirmed by
   reading. `LocaleIsComplete` checks both lock strings.
10. **State push on connect is null-tolerant and wrapped** (2.9 `SendState`, `PlayerLoaded`).
11. **Prototype ids are `EntProtoId` constants; the action event is subscribed broadcast** (2.9). The open question
    about how the action event is raised is closed from source.
12. **`AdminGrant` and `AdminSetVoided` belong to plan step 5**; the gate system moved to step 5 as well because the
    issuing system now uses it. `_settled` became the public read-only `SettledRound` (2.9, `FilingAtRoundEnd`).
13. **`merits` on the main menu** prints a message instead of resolving a system that is not running (2.11, new
    locale key).
14. **Migration citation corrected** to each folder's own newest file (2.3).
15. **Demerit pair limit** (`pair_window_demerits` = 1 per giver per account per 7 days) **and a per-department
    floor** (`standing_floor` = -3) (1.1, 1.3, 2.4, 2.7, 2.9, 4, D4). New test `DemeritPairWindow`; floor cases in
    `MeritMathTest`. Section 4 states honestly what a persistent giver can still do.
16. **Law-changed AI** (1.4, 2.5 `ignoredAntagRoles`, 2.9 `HasCountedAntagRole`, 4, D7). The draft's statement that
    such an AI holds no antagonist role was wrong and is corrected. The default ignores that one role; the stricter
    behaviour is a D7 option. New test `LawChangedAiIsNotStruck`.
17. **Safety valve for the gate** (`gate_min_qualified` = 3; 1.5, 2.4, 2.6, 2.10, 2.11, 4, Risk 8, D2), with the
    bootstrap risk stated inside D2. New test `ValveHoldsGateOpenWhileFewQualify`.
18. **Owner decisions reworked** (8, 9, 10): D1 asks only about hours and says only command jobs are affected; the
    "senior roles" choice moved to D3; D4 includes the pair limits; D5 is now the crew minimum (the note mode moved
    to the confirm list); D7 names the law-changed AI; the preamble says D8 is a build decision; config keys moved
    out of the question text into a table. Section 9 is now a confirm-or-veto list with the player-visible items
    first, and section 10 says it is shown to the owner. Section 10 also states where the defaults differ from the
    brief's "instead of hours".
19. **Receivers are resolved by account, including the original owner** (1.7, 2.9 `TryGetReceiver`), so a dead crew
    member who took a ghost role stays listed. New test `GhostRoleReceiver`.
20. **Cyborgs and brains** (1.2, 1.7, 2.9 `PassesBodyRule`, Risk 16): enforced by a body check, with the Station AI
    exempt through its job entity. The mind-swap row now says what really happens. New test
    `BorgedHeadHasNoAuthority`.
21. **Receiver cap raised to 3** (1.3, 2.4, 4, D4), and the document says struck entries still use a slot.
22. **Crash leftovers keep the antagonist rule** (2.6 `Flagged`, 2.9 `FlagEntriesOf`, 1.7, Risk 10): a hidden mark
    written when a party becomes an antagonist, never shown to clients. New test `CrashLeftoversAreResolved`
    replaces `StaleEntriesCountAfterRestart`. The late-insert race is closed in `FinishIssue`.
23. **Wording**: no assistant-derived file names or process wording remain (header, section 10).

Not applied as written:

- *Roster as an information leak*: the list was not reduced. It is accepted and stated in 1.3, 4 and 9.1, and the
  claim that refusals reveal nothing was narrowed to what is true. Reasons: the crew manifest gives the same
  information at round start, and resolving typed names instead would add a guessing channel of its own.
- *Receiver cap per giver class*: the simpler alternative offered in the same finding (cap 3) was taken.
- *Passing a department colour to the lock text*: the tag was removed instead (item 9).
- *Dummy sessions spawn as Passenger with a mind*: not what the code does in a running round (item 1).

Size after the revision: about 34 new files (7 of them tests, roughly 50 test cases), 5 existing source or data
files with 6 marked edits plus the two generated snapshots, 1 new database table with one migration per engine,
3 more CVars than the draft plus 1 changed default, 1 more status value, 1 more rules field.

### 11.1 Changes after the owner's answers (second revision)

The owner answered D1 to D8 on 2026-12-22 (`Docs/Designs/owner-decisions.md`). Their answers were applied as the
shipped defaults, and the two extras were specified. Code read for this revision is cited where it is used; the
job ids, departments, the override CVar, `OverrideDefault`, the replication of CVars, the config preset loader, the
ghost-role spawner path, the station-goal rule and its tables, the spawn-point component, the Central Command gear
and the SOP pages were all opened.

Applied:

1. **D1, merits only** (0, 1.5, 2.2, 2.4, 2.7, 2.8, 2.13, 3.1, 5.1, 6 step 10, 8, Risk 17). The override
   prototype is the shipped default. The earlier text made it an optional config line; now the server sets the
   default of `game.role_timer_override` from our own code at start (`graveshift.merits.replace_hours`, new CVar),
   so no official or Goob file is edited and no config line is needed. The config line and the one-line fallback
   in the official CVar file are both stated. `OverrideKeepsNonPlaytimeRequirements` now reads the job's own set,
   since the override is active by default. New test `HoursOverrideIsShippedDefault`.
2. **D2, gate on from day one** (0, 1.5, 2.4, 2.10, 3.1, 4, 5.4, 5.5, 5.8, 6, 8, Risk 8, Risk 18). `gate` is true in
   code. Two consequences were designed rather than assumed: before the first count has finished every gate is
   open (it was "nothing is waived", which with the gate on by default would have locked eleven jobs for everyone
   during a slow start), and the existing tests need no pool CVar and no change, because an empty database leaves
   every gate open. New tests `DefaultsLockNothingOnAFreshServer`, `NothingIsLockedBeforeTheFirstCount`;
   `GateOffChangesNothing` now switches the gate off itself.
3. **D3, command plus seniors** (0, 1.5, 2.5, 2.10, 2.12, 2.15, 3.4, 4, 5.1, 5.4, 8, Risk 19). Four more gate
   lines; the four job ids and their single, primary departments were verified in the job and department files.
   "Seven gated jobs" became eleven throughout; the seniors keep their hours.
4. **D4, D5, D6** were already the defaults; they are now pinned by the test `DefaultsMatchOwnerDecisions` (5.1).
5. **D7, everything counts** (0, 1.3, 1.4, 1.7, 2.4, 2.5, 2.9, 2.14, 2.15, 4, 5.3, 8, 9.1 items 10 and 15, Risk
   10). `antag_rule` ships as `none`. Because the design already had that CVar, the mechanism was kept behind it
   and not removed; the text says everywhere that it is idle by default. `AntagonistEntriesAreStruck` was split
   into `AntagonistEntriesCountByDefault` and `AntagRuleStrikesWhenSwitchedOn`; `LawChangedAiIsNotStruck` and
   `CrashLeftoversAreResolved` say which CVar value they run under. Section 4 now states plainly that antagonists
   buying or framing is not defended against by default.
6. **D8, module C** (2.18, 5.9, 6 step 11, 9.1 items 16 to 22, Risks 20 and 21): expanded from a seven-line sketch
   to a full specification with its 25 questions. Changed from the sketch: the retry wait is 30 minutes, not 24
   hours; the exam is part of "qualifies" and therefore under the safety valve, instead of a separate lock that
   worked with the gate off; it applies to the seven gates marked `exam`, not to every gate; the right answer is
   by convention the first answer key and shuffled per attempt, instead of an index in the prototype; `exam_required`
   is server-only and reaches the client in the state event. Storage stayed as sketched (rows of kind Exam, no
   migration) after comparing it with a column and with a table. One new database query.
7. **D8, module B** (2.17, 5.10, 6 step 12, 9.1 items 23 to 27, Risks 22 and 23): the missing design pass was done.
   Changed from the sketch: the inspector arrives through a ghost-role marker that creates the body only when the
   role is taken, at a late-join spawn point, not as a pre-spawned mob; the department is drawn when the inspector
   arrives, not when the event starts, so the inspector's own department can be excluded and nothing is announced
   for an offer nobody takes; entries carry the inspector's account as the giver, and the pair and reciprocal
   counts were narrowed to kind Award so that this has no side effect; "No finding" is allowed early; own gear and
   an ID with department-door access instead of the existing all-access Central Command loadouts; `audit_enabled`
   defaults to true; two table lines, not one (the station goal also has two).
8. **Sections 0, 6, 8, 9, 10** rewritten to match: summary, plan steps 10 to 14, each decision marked ANSWERED with
   where it lives, twelve new confirm-or-veto items, and the note that 9.1 is still unanswered.

Not done in this revision, and why:

- Nothing was built or run. Every statement about behaviour is from reading.
- `Docs/upstream-sync-review.md` was not updated with the answers (this revision was limited to this file).
- The citations tagged **(map)** in the first revision were not re-opened.
- The existing sections that this revision did not need to change were not re-verified line by line.

Size after the second revision: about 47 new files (9 of them test files, roughly 95 test cases), 5 existing source
or data files with 6 marked edits, 2 event-table files with one marked two-line edit each, the two generated
snapshots, 1 new database table with one migration per engine and no second migration, 22 CVars, 1 new prototype
kind beside `meritRules` (`meritExam`), 1 game rule, 1 ghost role.

### 11.2 As built (2026-12-22)

The core, the command exam and the department audit were built from this document, reviewed, and the review
findings resolved. This is every place known where the code differs from the text above as first written. Where
a section was corrected to match, that is said; the rest of the text was not re-verified line by line against the
code, so a difference not listed here is possible.

Command exam (module C):

1. **25 questions, 125 lines**, not 24 and 120: the question list of 2.18.3 always had 25, the count was wrong.
   Corrected throughout.
2. **Hand-in window closed** (2.18.6, corrected): `_storing` set, `TryStart` and `TrySubmit` refuse while a hand-in
   is on its way to the database. Review finding (major): without it a modified client had unlimited attempts
   with no wait on a real, threaded database.
3. **`TrySubmit` re-checks** the feature switch, a pass and the retry wait before accepting (2.18.6, corrected).
   A hand-in while the feature is off is refused and keeps the attempt (9.1 item 28).
4. **The exam does not resist a modified client** (2.18.5, corrected; 9.1 item 17). The sentence that nothing sent
   says which answer is right was not true: `Order` is sent and answer 1 is right by convention. Built as
   designed; kept as an honour-system reading check. Open for the owner.
5. **A pass recounts through `MeritSystem.RecountAndPush`**, not `MeritGateSystem.Recount` alone, so every client
   learns of a job that is no longer waived (2.18.6, corrected). `AdminReset` also takes the admin's name, for
   the log.
6. **Two earlier tests of the feature gained one set-up line each** (`exam_required` false in `MeritClientTest`
   and `MeritCommandTest`), assertions unchanged (5.8, corrected).
7. **Test hook** `MeritManager.BeforeStoreForTest` (awaited before a row is written) was added so that tests can
   hold a write open or make it fail; the test database otherwise answers within the call. It is null outside
   tests. `MeritManager.LoadEmptyForTest` already existed.
8. Tests added beyond 5.9: `HandInBeingStoredBlocksNewAttempt`, `HandInIsCheckedAgain`,
   `DisabledFeatureRefuses`, `DisabledFeatureRefusesHandIn`, `AdminPassAndResetOffline`, `ExamTabShowsAttempt`
   (5.9, corrected).

Department audit (module B):

9. **The inspector's ID has no `Command` access** (2.17.8, corrected). The YAML block of this document listed it,
   against its own prose; it would have let a raffled ghost role use the communications console and the
   teleporter console. Review finding (major). Bridge entry for the inspector is an owner question.
10. **A rule that cannot begin is marked `Abandoned` and ends on its next update**, instead of ending itself inside
    `Started`; `IsAuditRunning` ignores abandoned rules; the marker is removed in an `Ended` override; rules are
    added and started through `StartAudit` (2.17.4 and 2.17.7, corrected).
11. **The offer does not expire while a raffle for it is running** (2.17.1, 2.17.4, 9.1 item 24, corrected).
    Review finding: a ghost who joined the raffle in the offer's last seconds lost the role mid-raffle.
12. **`Affected` is the number of entries stored**, not the number of receivers (2.17.4, corrected).
    `RecordSystemEntry` returns its task; the count is final at once on a database that answers within the call,
    and is corrected (admin log, inspector's state) when the writes return otherwise. The verdict's own admin-log
    line now says "crew affected". The line the inspector sees ("Recorded for N crew") can therefore be one
    higher than what was stored, for the moment before the correction, when an account has no player row.
    (Wording superseded by item 18: the admin-log line now reads "N head(s) of the department, N entries
    recorded", and the inspector's line is "Recorded for the department's head.")
13. **`TakeRole` in the tests uses the ghost role system's take-over** (as 5.10 allowed), and two new tests drive
    the real raffle: `RaffleOutlastsOffer`, `AbandonedRaffleLetsOfferExpire`. Also new:
    `AffectedCountsStoredEntries`, `AffectedLeavesOutFailedEntry`; `AuditPrototypesAreConsistent` pins the ID's
    access (5.10, corrected).

Core:

14. **`MakeCrew` in the tests relies on the game spawning a dummy session** into the running round (body, PDA and
    mind), then renames the character and sets the job. Section 5.3 and item 1 of section 11 say the game does
    not do this and that the helper builds body and mind itself; with the lobby off in the test pool it does.
    Sections 5.3 and 11 were left as written.
15. **Migrations**: `20261222061900_GraveShiftMerits` (Sqlite) and `20261222061905_GraveShiftMerits` (Postgres).
16. No other difference of the core from sections 1 to 5 was reported by its implementer or found in review; the
    core was not compared line by line for this list.

Changes after the owner's answers of 2026-12-22 (morning):

17. **Lobby button** (9.1 item 20; 1.6, 2.11, 2.15 and 2.18.1 corrected). `LobbyGui.xaml` has a `CommandButton`
    `ServiceRecordButton` in the header row of the right-hand panel that runs the `merits` console command; no
    code-behind, so there is one code path. New locale keys `merits-lobby-button` and
    `merits-lobby-button-tooltip`; `merits-lock-exam` and the guidebook page name the button. `MeritsCommand.Name`
    and `MeritClientSystem.WindowOpen` were added for the test. New test `MeritLobbyTest.LobbyButtonOpensRecord`
    (a client in the lobby presses the button; the window opens, and closes on a second press). Not looked at in a
    running game: where the button sits and whether the header row is too crowded at narrow window widths (the
    server name gives way first: it clips).
18. **Audit verdict: the head only** (9.1 item 27; 2.17, 2.17.1, 2.17.4, 2.17.8, 2.17.9 and 5.10 corrected).
    `MeritSystem.AuditReceivers` returns the minds whose job the rules' `heads` table names for the audited
    department instead of everyone whose primary department it is; nothing else of the write path changed (still
    `RecordSystemEntry`, outside every budget and limit). `MeritAuditRuleComponent.Heads` is new: the number of
    receivers found, which tells "no head" (announcement, inspector's answer and round-end line say so) from "head
    found, entry not stored". Locale: the arrival and verdict announcements, the inspector's brief, the notices,
    the ghost-role description and the admin command's description now say "the department's head";
    `merits-audit-ok` and `merits-audit-roundend` no longer say "N crew"; four keys are new
    (`merits-audit-ok-no-head`, `merits-audit-announce-commended-no-head`,
    `merits-audit-announce-reprimanded-no-head`, `merits-audit-roundend-no-head`). Tests: every test of
    `MeritAuditTest` that asserted whole-department entries was rewritten to assert the head-only behaviour (none
    was removed; `CommendWritesOneRowPerAccount` is now `CommendWritesRowForHeadOnly`), and
    `NoHeadRecordsNothing` (both verdicts), `DeadOrGoneHeadStillReceives`, `ServiceVerdictGoesToHeadOfPersonnel`
    and `EveryAuditedDepartmentHasOneHeadJob` are new. The eligibility of a department is unchanged: it still
    needs 3 living crew and does not need a head, so a headless department can be drawn; its verdict is then
    announcement only. Whether a headless department should be skipped by the draw instead is left as built
    (simplest, and the owner was shown this behaviour as the recommendation).
    Review corrections: the verdict's admin-log line says "N head(s) of the department, N entries recorded"
    (it said "crew affected", item 12). The 10-minute join rule of the audit is measured per mind
    (`_mindJoinedAt`) instead of per account, because the account's join time is overwritten by every later
    spawn and, with a single receiver, a respawned head would have turned the verdict into "no head"; new test
    `RespawnedHeadStillReceives`. The ordinary entries' join rule stays per account. Known and accepted: the
    public announcement is chosen from `Heads` alone, so when a head exists and the entry cannot be stored it
    still says the entry goes on the head's record (2.17.1).
19. **Ended audit rules are not asked about** (found in the targeted server test, `Docs/overnight-round-test.md`).
    A game rule that has ended has lost its `GameRuleComponent`, and `GameTicker.IsGameRuleActive` logs an error
    for such an entity. `MeritAuditRuleSystem` asked it about the rule of an inspector whose audit an admin had
    ended before the verdict (`endgamerule`), every time that player's service record was sent or they tried a
    verdict: the answers were right ("You are not conducting an audit", no Audit tab), but each one logged an
    error with a stack trace. The two calls now go through a private `IsRunning`, which checks for the component
    first. No behaviour change. New test `AuditEndedWithoutVerdictIsOver`.

Not verified in a running game (all of it is from tests): the inspector's gear and door access, the announcements,
the look of the Audit and Command exam tabs, and the answer buttons of the exam enabling "Hand in" (the tab test
checks that it starts disabled and hands in through the client system, not by pressing the buttons). These belong
to the planned play-test round.

### 11.3 As built: limits per person, reading records, reassignment (2026-12-22, later)

The owner changed three things after the first play-test notes (`Docs/pending-decisions.md`, "Owner answers,
2026-12-22 (later)"). They **supersede D4 and D6** (section 8):

- Limits are per person per round instead of a budget per giver: 3 merit points and 3 demerit points per giver,
  per receiver, per round, and nothing else. An entry is worth 1 to 3.
- Authorities can read other people's records in the app: a head their own department's part of their crew;
  Captain, Head of Personnel and Station AI everyone who can receive.
- A person can be moved to another department for the rest of the round, by a job change at the ID card console
  or by the Assign department control of the Head of Personnel, the Captain and the AI.

Built from a separate specification (limits, viewing, reassignment) in two steps: server, shared code, data and
tests first, then the window, the guidebook page and this document. The sections rewritten to match the code:
0 (summary), 1.1, 1.2, 1.3, 1.4, 1.6, 1.7 (three rows), 2.1 (file tables), 2.2 (one new row), 2.4, 2.5, 2.6, 2.9 (with the new 2.9.1
Viewing, 2.9.2 Reassignment, 2.9.3 Admin alerts), 2.11, 2.12, 4, 5.1, 5.3, 5.5, 5.6, 5.10 (two rows), the new
5.11 and 5.12, section 8 (D4 and D6 marked superseded), 9.1 (item 10 reworded, items 29 to 53 new) and 9.2. The
copies of the locale file and of the guidebook page in 2.14 and 2.15 were not re-copied and have since been
removed (11.4); each section keeps a note listing what changed, and the files are authoritative. Sections 2.8, 6, 7 and 10 were not rewritten: 2.8 does not
list the manager's additions (item 8 below), and 6, 7 and 10 still speak of budgets where they describe the first
build.

What exists now, beyond what the rewritten sections say:

1. **Removed, not switched off:** `MeritBudget` and the rules fields `headBudget`, `stationWideBudget`,
   `budgetOverrides`; the settings `receiver_round_cap`, `pair_window_days`, `pair_window_merits`,
   `pair_window_demerits`; the giver round state; the locale keys `merits-issue-budget`, `-fail-budget`,
   `-fail-repeat`, `-fail-cap`, `-fail-pair`, `-fail-pair-demerit`. Kept unchanged: the 72-hour reciprocal rule,
   minimum crew 5, round age 10 minutes, receiver joined 10 minutes ago, the floor of -3 on the reading, the
   30-day demerit lapse.
2. **One row per entry** (`Amount` = +count or -count). No schema change and no migration. Rows of 1 with a count
   were rejected: three writes per action, a store that can half-fail, three times the rows.
3. **Counters are round state only.** A server crash mid-round loses them; the next start is a new round anyway.
4. **No limit came back.** In their place: five admin alerts, `merits_given`, `merits_pairs`, the round lines of
   `merits_stats`, the true sum in `merits_show`, more detail in the issue and settle log lines (2.9.3, 2.12).
5. **Viewing is decided on the server on every request** and again after a database read, with round, viewer
   mind, target mind and account pinned (2.9.1). Roster tokens are no longer restarted at 1 each round.
6. **One new edit to an official file:** `Content.Server/Access/Systems/IdCardConsoleSystem.cs`,
   `TryWriteToTargetId`, two blocks marked `GraveShift`: remember the job the card stood for before the write, and
   raise `IdCardJobWrittenEvent` after the job is written and before the access checks. The event is declared in
   the new `Content.Goobstation.Shared/_GraveShift/Merits/MeritAssignEvents.cs`. Recorded in
   `Docs/upstream-sync-review.md`.
7. **New server files:** `MeritSystem.Viewing.cs`, `MeritSystem.Reassignment.cs`, `MeritSystem.Watch.cs` (the
   class was already `partial`).
8. **`MeritManager`:** reads `watch_window_days` for the giver's recent rows (their only reader is now the pair
   alert and `merits_given`); pass-throughs for the two queries; the test hook `BeforeOfflineReadForTest` beside
   `BeforeStoreForTest`. No cache of other people's rows. **Database:** one new grouped read,
   `GetMeritPairSumsAsync(since, min, take)`.
9. **Three settings that the specification did not have** were added as the single switch of an open question:
   `hard_floor` (Q2, off), `console_demotes` (Q3, off), `moved_in_wait` (Q6, on), with the text
   `merits-issue-fail-floor`. The non-default sides are built and tested (`HardFloorSwitch`,
   `ConsoleDemotesSwitch`, the end of `MovedInWaitForHeads`). The hard floor judges connected receivers only,
   whose rows are in memory. (The defaults of `console_demotes` and `moved_in_wait` named here are those of
   this build; the owner's answers changed both the same day, see 11.5.)
10. **Client** (2.11): `MeritClientSystem` holds the one open record, retries after "busy", drops stale answers
    and clears the record when its owner leaves the roster; `MeritRecordControl` has the Crew records tab as one
    scrolling column with the record panel, the amount buttons and the Assign control. One text was added beyond
    the specification's list: `merits-view-exam-passed`.
11. **Station AI:** a station AI that joins the way players do (its brain spawned into a core by the game) passes
    the giver check and records, reads and assigns (`MeritViewTest.StationAiViewsAndAssigns`). Its action button
    opens the same window (`MeritClientTest.AiActionOpensCrewRecords`).

Differences from the specification, all small:

- `merits_stats` prints the round on two lines (numbers, then record views) and up to five giver lines, where the
  specification had one round line.
- The test helpers `View` and `Assign` call `MeritSystem.HandleView` and `HandleAssign`, the bodies of the network
  handlers, because a dummy session has no client to send a message from. The client tests send the real
  messages from the real client.
- `ViewIsRecheckedAfterTheDatabase` is six tests instead of one with five cases: each case destroys the round.
- "Newest character of an account" falls back to the higher entity id when a mind has no recorded join time.
- The head notice of a move is not sent to the assigner, who has the answer in the window.
- The unknown-player answer of `merits_given` is not tested (the lookup had not answered when the test looked).
- When two service record windows are open they share one open record (2.11).
- The answer line of the Crew records tab is a wrapping rich-text label (it was a plain label), and
  `IssueFormAsksForACrewMember` looks it up as one.

**Answered on 2026-12-22, see 11.5:** Q1 keep, Q2 display only, Q3 the console demotes (the default is now
on), Q6 no wait (the default is now off); Q4, Q5 and Q7 were not asked and stay as built. The table below is
kept as it was put to the owner; its "Built now" column is no longer current for Q3 and Q6.

**Open questions for the owner** (each built at the default named, behind one switch; nothing waits for them):

| | Question | Recommendation | Built now (the default) | Where to change it |
|---|---|---|---|---|
| Q1 | **Job thresholds.** 3 (senior jobs), 5 (heads), 8 (Head of Personnel) and 12 (Captain) were set for about one merit every other round. With 3 per giver per person a liked regular reaches a senior job in one round, a head job in two, and Captain in one round if four givers agree. Raise them? | Keep them for the play-test, look at `merits_stats` and `merits_pairs` after two weeks, and if the gates mean too little double them (6 / 10 / 16 / 24) | Unchanged: 3 / 5 / 8 / 12 | The `standing:` number on each gate line of `Resources/Prototypes/_GraveShift/Merits/rules.yml` (the test `MeritRulesPrototypeTest.DefaultsMatchOwnerDecisions` pins them and changes with them) |
| Q2 | **Should the floor of -3 be real?** Today -3 is only how the number reads; the sum underneath keeps falling. With up to 3 demerits per giver per round one giver can bury a player (ten rounds are -30), who then reads -3 for a month whatever they earn. | Make it real when a demerit is recorded: refuse a demerit that would take that department's sum below -3, with "Their standing in (department) is already as low as the record goes." No change to stored data | Off: arithmetic unchanged. Admins see the true sum in `merits_show` and get an alert at 9 demerit points from one giver in a round | Setting `graveshift.merits.hard_floor` (true = the recommendation; as built it only judges receivers who are connected) |
| Q3 | **Should a head who is demoted at the ID card console lose the right to record entries and open records?** Today authority follows the job a player joined as, so a fired head whose ID was taken can still give -3 to every member of the department and read their records until the round ends. | Yes: the console can take authority away but never grant it (a head whose own spawn card is rewritten to another job stops being an authority until it is written back) | No change: the joined job decides | Setting `graveshift.merits.console_demotes` (true = the recommendation; can be flipped during a round) |
| Q4 | **"Captain, Head of Personnel and AI for everyone": does that include people who cannot receive entries?** As built they open everyone who can receive, the six heads included. Nobody can open the Captain's, the AI's or a cyborg's record in the app. | Keep it that way (those records get no entries in a round; admins have `merits_show`) | Openable = can receive | The one commented condition in `CanView`, `Content.Goobstation.Server/_GraveShift/Merits/MeritSystem.Viewing.cs`. Not a minutes change: such a person has no department in the record, so widening it needs one |
| Q5 | **Heads, Captain and AI are never moved**, by the console or the Assign control: a Chief Engineer whose card is rewritten to Medical Doctor stays the head of Engineering in the Service Record. Right? | Yes, together with Q3 (a demoted head then loses authority but is still not turned into an ordinary member of another department) | Never moved. The Assign control is not offered for them | `IsMovable` in `MeritSystem.Reassignment.cs` (one condition for both paths); the window follows through `MeritClientSystem.IsAuthorityJob` |
| Q6 | **The 10-minute wait.** A department head cannot record an entry for someone moved into their department less than 10 minutes ago (Captain, Head of Personnel and AI can). Nobody asked for it; it stops a friend being walked through several departments to collect 3 merits from each head. | Keep it | On, 10 minutes (the existing `graveshift.merits.min_round_minutes`) | Setting `graveshift.merits.moved_in_wait` (false = no wait) |
| Q7 | **What an authority may read.** The reason, the note and the name of whoever recorded each entry; not lapsed demerits, not entries an admin voided, not exam failures. A department head sees only their own department's entries and standing of a crew member; Captain, Head of Personnel and AI the whole record. The person is not told their record was opened. | As designed | As designed | `ViewableRows` in `MeritSystem.Viewing.cs`, the single place that hides rows and blanks admin names and notes; the head's department filter is there too |

Not looked at in a running game (no live or simulated-client testing, as instructed): how the Crew records tab
looks at a PDA's width and how tall it gets, and pressing the amount buttons, "Record it" and "Assign" by hand.
The tests send what those buttons send. A deleted setting left in a live server's config was not tried.

### 11.4 Fixes after the independent review (2026-12-22, later still)

Behaviour that differs from what the sections above say, or that they did not say:

1. **Who is told of a move (2.9.2).** The chat line to the moved person goes only to a player who is that
   character now. A player who has come back as another character, taken a ghost role or gone to the lobby is not
   told about the earlier character; their window is still refreshed. The line to the heads of the two
   departments skips the assigner only on the Assign path (the answer is in their window). A head who makes the
   transfer at the ID card console is told like any other head, because the console gives no answer.
2. **Jobs the console cannot show (2.9.2).** The console's window lists only jobs a player can pick
   (`setPreference`, or `overrideConsoleVisibility`). For a card that stands for any other job (the event jobs
   Security Clown, Party Maker, Command Maid) the window shows its default job and sends it with every save, as it
   does for a card with no job. Such a write moves nobody and writes one Low admin log line; the write stores the
   new job, so a second, deliberate change moves the owner, and the Assign control always works.
3. **Restoring a voided entry (`merits_void`).** A restored entry of the running round that is not settled yet
   is open again (Pending, or Flagged under the antagonist rule) and is filed or struck with the rest at round
   end. Before, it was filed at once and counted in the middle of the round. Entries of earlier rounds, entries of
   an already settled round and administrative grants are filed at once, as before. The command answers "Entry N
   is restored."
4. **Numbers for admins.** The settle log line counts ordinary entries only, like `merits_stats`, and names audit
   verdicts apart ("N other entries filed (audit verdicts)"). An entry that could not be stored no longer leaves
   its receiver in the giver's "to k people" count.
5. **A kind that is switched off** (`per_receiver_merits` or `per_receiver_demerits` = 0): the form hides the
   Amount row and says "Recording merits is switched off on this server." (`merits-issue-off`) instead of "You
   have given them all 0 merits this shift."
6. **Assigners are authorities.** The server gives the Assign control only to a job that is in `assigners` and is
   also an authority (a head's or a station-wide job), and the control travels in the authority's state. With the
   shipped rules every assigner is station-wide and a test pins that. A job added to `assigners` alone would get
   nothing; list it under `stationWide` or `heads` as well.
7. **2.3, 2.8, 2.17:** the three places that still described the removed pair limits and budgets as current were
   reworded, and the stale listings in 2.14 and 2.15 were removed.

New tests: `MeritAssignTest.HiddenJobIsNotMovedByARename`, `MeritAssignTest.MoveNoticeFollowsTheCharacter`,
`MeritIssueTest.RestoredEntryWaitsForRoundEnd`, `MeritIssueTest.FailedStoreGivesThePersonBack`; added
assertions in `MeritAuditTest.CommendWritesRowForHeadOnly` (settle line) and
`MeritClientTest.PickingANameShowsTheirRecord` (a limit of 0).

### 11.5 The owner's answers to the questions of 11.3 (2026-12-22)

The owner answered four of the seven questions. The other three were not asked.

| | Question | Answer | What it means in the build |
|---|---|---|---|
| Q1 | Raise the job thresholds? | Keep 3 / 5 / 8 / 12 | Nothing changes |
| Q2 | Should the floor of -3 be real? | Display only | `graveshift.merits.hard_floor` stays `false` |
| Q3 | Should a head demoted at the ID card console lose authority? | **Yes.** A head demoted at the ID card console loses the right to record entries and to open records (and to assign). The console can take authority away but never grant it. Writing the card back to the head job restores it | `graveshift.merits.console_demotes` is now `true` by default |
| Q4 | Can the station-wide authorities open people who cannot receive? | Not asked | Stays as built: openable means can receive |
| Q5 | Heads, Captain and AI are never moved? | Not asked | Stays as built: never moved |
| Q6 | Keep the 10-minute wait for a head after a move into their department? | **No, remove it** | `graveshift.merits.moved_in_wait` is now `false` by default |
| Q7 | What an authority may read | Not asked | Stays as built |

Both settings stay switches; only their defaults changed. The other side of each is still built and tested, by
tests that now set the setting themselves.

What the demotion does, as shipped (2.9.2; all of it was already built behind the switch, see below):

1. It applies to a mind that joined as an authority (the six heads, the Head of Personnel, the Captain; the
   station AI has no ID card) when the card that mind spawned with is written at the ID card console to any job
   other than the one the mind joined as. Another head's job counts as "other".
2. `TryGetAuthority` is then false for that mind. Everything that asks it follows: `TryIssue` answers
   `merits-issue-fail-authority`; `CanView` refuses (`merits-view-fail`); `CanAssign` is false and the Assign
   request answers `merits-assign-fail`; `GetAuthorityData` is null, so the state sent to the client has no
   authority part and the Crew records tab is hidden; the head is no longer told of moves in the department.
3. State is sent to everyone at the moment of the write and of the write-back, so the tab goes and comes back
   without the client asking, and an open record is dropped by the client.
4. The demoted head is **not** moved (Q5): their department, their own record and what they can receive stay.
   Having no authority, they can now be recorded for by another head of their department, if there is one, as
   well as by the station-wide authorities.
5. Only a write of the same card back to the job the mind joined as restores authority. The points the head gave
   before still count against the per-person limits.
6. The console never grants authority: a card written to a head's job moves its owner into that department and
   gives no authority (`AssignedHeadJobGrantsNoAuthority`), and that holds for a demoted head too.
7. The switch can still be flipped during a round; who was demoted is remembered either way.
8. Not changed, and not asked: a department audit still answers to the head who joined as one, demoted or not,
   as it does for a head who has died or left (2.9, `AuditReceivers`).

Was anything of the Q3 path missing? No rule was. Recording, opening, assigning, the client state and the
write-back were all behind `TryGetAuthority` already. Two things were added because the rule is now what players
meet by default:

- **The head is told.** One chat line when demoted, `merits-demote-notice` ("Your ID card was written to another
  job at the ID card console. Until it is written back to (job), you cannot record service record entries or open
  crew records."; to a Head of Personnel or Captain it ends "..., open crew records or assign departments."),
  and one when restored, `merits-demote-restored`, which names the same rights (11.6). Like every console
  notice it names nobody, and it goes only to a player who is that character now. Without it the only sign was a
  tab that disappeared. Sent only while the switch is on; flipping the switch during a round tells nobody.
- **The admins are told.** One Medium admin log line for the demotion and one for the write-back, after the
  existing Low line "an authority's service record does not move".

What removing the wait does: check 8 of `TryIssue` (2.9) passes everyone unless `moved_in_wait` is switched on.
`merits-issue-fail-moved` is kept for that case. The wait for a new arrival (`merits-issue-fail-new`, the
receiver joined less than `min_round_minutes` ago) is a different rule and is unchanged. What it gives up: a
friend can be walked through several departments and collect 3 merits from each head without delay, if each
head takes part; every move is in the admin log at Medium and the two move alerts are unchanged (4.1, 4.2).

Player-facing text: the guidebook page lost the sentence about waiting ten minutes and gained "The head of your
new department can record entries for you as soon as you are moved.", a sentence that no ID card makes anyone a
head, and the section "Demotion". The locale file has the two new texts above and a comment on
`merits-issue-fail-moved` saying when it is used. No key was removed.

Tests (5.5, 5.12). New, all at default settings: `MeritAssignTest.DemotedHeadLosesAuthorityUntilWrittenBack`,
`MeritAssignTest.DemotedAssignerCannotAssignUntilWrittenBack`, `MeritAssignTest.HeadRecordsForNewlyMovedAtOnce`,
`MeritClientTest.DemotedHeadLosesCrewRecords`. Changed to set the setting themselves, with every assertion kept:
`MeritAssignTest.HeadsAreNeverMoved` (`console_demotes` off), `MeritAssignTest.ConsoleDemotesSwitch` (starts with
it off, then flips it on), `MeritAssignTest.MovedInWaitForHeads` (`moved_in_wait` on). The pins of the defaults
in those tests and in `MeritRulesPrototypeTest.DefaultsMatchOwnerDecisions` changed with the defaults;
`MeritRulesPrototypeTest` also pins the two new texts and the guidebook wording.

Checks: Release build of the whole solution 0 errors; YAML linter "No errors found in 75499 ms."; merit tests
(`test =~ Merit`, with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`) 182 of 182 passed in 21 m 26 s (178 before, four
new). The other GraveShift tests and the full integration suite were not run for this change, and nothing was
tried in a running game.

### 11.6 Fixes after the review of 11.5 (2026-12-22)

`OnIdJobWritten` (2.11) treated a card with no previous job, and a previous job the console cannot show, as "says
nothing, return" before it looked at who owns the card. For crew that is right. For a mind that joined as an
authority it left two holes in Q3, both closed by moving the authority branch (`OnAuthorityJobWritten`) in front
of those returns:

1. **Write-back with the record gone.** A head demoted while their station record existed has no job on the card
   itself; if the record is then removed (Clerical Error event, cryostorage, admin erase) the write-back arrives
   with `PreviousJob == null`. It now restores: a write of the job the mind joined as removes the demotion
   whatever the card stood for before. Only a demoted mind, so one that joined as an authority, has anything to
   get back, so this grants nothing.
2. **Demotion with the record gone.** The window sends its default job (`MeritSystem.ConsoleDefaultJob`,
   Passenger, the same as `IdCardConsoleWindow._defaultJob`) with every save of such a card. That job therefore
   still demotes nobody; the log line is Medium while the switch is on and the head is not demoted, and says so.
   Any other job was picked by hand and demotes at once. Whether Passenger should demote too is open with the
   owner (`Docs/pending-decisions.md`).

The two chat lines take a second value, `assigner` ("true" for a job listed under `assigners` in the rules), and
name assigning only then; the restore line names the same rights as the demotion line. `TellDemotion` holds the
Medium log line, the chat line and the state push for both directions.

Not changed, open with the owner: a crew member built into an AI core gets the Station AI job from the game
(`StationAiSystem`, `MindAddJobRole`) and with it station-wide authority and the Assign control.

Tests: `MeritAssignTest.DemotedHeadIsRestoredAfterTheRecordIsGone`, `MeritAssignTest.HeadCardWithoutRecord` (new);
`ConsoleDemotesSwitch` now also switches the setting off while the head is demoted and on again;
`DemotedHeadLosesAuthorityUntilWrittenBack`, `DemotedAssignerCannotAssignUntilWrittenBack` and
`MeritRulesPrototypeTest` pin the two variants of the chat lines.

Checks: Release build of the whole solution 0 errors; YAML linter "No errors found in 74769 ms."; merit tests
(`test =~ Merit`, with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`) 184 of 184 passed in 21 m 57 s (182 before, two new). The other
GraveShift tests and the full integration suite were not run for this change, and nothing was tried in a running
game.
