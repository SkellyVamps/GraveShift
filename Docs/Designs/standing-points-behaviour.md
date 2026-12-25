# Standing points: behaviour to rebuild

Written in our own words on 2026-12-22 from the public Imperial Space wiki guide pages (index guide, index rules,
CentCom representative), at the owner's request. It describes behaviour and gameplay numbers only. Their wording,
names and artwork are not used; our names stay "Service Record" (the PDA program) and "standing points".
This replaces the merits-and-demerits rules in `merits-demerits-final.md` where the two differ.

## Owner decisions (2026-12-22)

- Rebuild the system to behave as below, with the wiki's numbers.
- Which jobs need points: at first the seven command jobs plus Warden, Atmospheric Technician, Chemist and Salvage
  Specialist (later also the station AI). **Replaced on 2026-12-24:** no job asks for playtime any more. A job needs
  points or is open to everyone; the full list is under "Job requirements".
- Only jobs GraveShift already has; no new station jobs.
- Keep the command exam (decided later the same day): needed for Captain, Head of Personnel, the five department
  heads, the station AI and, since 2026-12-24, the Nanotrasen Representative (each head has had their own
  department's exam since then); offered once the player has the points for one of those jobs; one pass covers all;
  not needed in a round where the seat is open to everyone.
- Inspector: keep the ghost-role event, restyled as a CentCom representative who arrives from CentCom, and give
  them an audit console with the five report categories and a department-wide effect.
- The PDA tab should have the same arrangement as described under "PDA program".

## Points

- Each account has one counter per department: Command, Security, Engineering, Medical, Science, Synthetics,
  Cargo, Service. Counters are shared by all characters on the account.
- A counter runs from 0 to 230. Awards past 230 are lost; it never goes below 0.
- A department head belongs to their own department and to Command.
- If a player was an antagonist in a round, every change they received that round is undone at round end.

## Job requirements (wiki numbers; * marks a number the owner chose)

- Captain: Command 200, Security 100, Medical 30, Science 30, Engineering 30, Cargo 30.
- Head of Personnel: Command 150, Security 30, Medical 30, Science 30, Engineering 30, Cargo 30.
- Head of Security: Security 200. Chief Medical Officer: Medical 200. Research Director: Science 200.
  Chief Engineer: Engineering 200. Quartermaster: Cargo 100.
- Warden: Security 150. Atmospheric Technician: Engineering 100. Chemist: Medical 110. Salvage Specialist: Cargo 30.
- Station AI: Command 200, Synthetics 200, Security 100.
- Added on 2026-12-24: Security Officer: Security 30. Detective: Security 80. Brigmedic: Security 40, Medical 30.
  Blueshield Officer: Security 100, Medical 60. Medical Doctor: Medical 30. Paramedic: Medical 130.
  Virologist*: Medical 110. Station Engineer: Engineering 30. Scientist and Roboticist: Science 30.
  Cyborg: Security 30, Medical 30, Engineering 30. Nanotrasen Representative*: Command 150 and the command exam.
- Open to everyone: Passenger, the four assistants, Cargo Technician, Shaft Miner*, every Service job except Head of
  Personnel, Psychologist, Reporter, Tram Driver and Radio Host.
- A job with several places is on points for a round only when three ready players qualify for it (two where it has
  two places, one where it has one). Below that it is open to everyone for the round.*
- A player whose counter falls below a threshold loses that job again.

## Who may change points

- Captain and station AI: everyone, including each other.
- Head of Personnel: everyone except the Captain and the AI.
- Department heads: members of their own department only; they cannot move people between departments.
- Only someone who held the role from round start, using their own PDA. A person promoted or made acting head
  during the round cannot, and a stolen PDA does not work.
- Server admins can correct points.

## Changing points

- Pick an employee, choose an amount (stepped up or down by one), write a reason, apply. The counter updates at
  once and a history line is added. There is also a right-click option on a person that opens the same menu.
- Limits for a department head: per employee per round at most +10 and -8; across the department per round at
  most +7X and -2X, X being the number of department members other than the head.
- Limits for Head of Personnel, Captain and AI: per employee per round at most +12 and -10; across the station per
  round at most +4X and -X, X being the number of players on the station.
- For everyone: to the same player within 48 hours at most +15 and -10.
- X is fixed at round start.
- Captain and AI may each overturn 3 decisions per round, Head of Personnel 1. A lower rank's decision, or with an
  investigation the Captain's or AI's, can be overturned.

## Changing a job

- From the same program an authority can move a person to another job: Captain, AI and Head of Personnel pick a
  department and then a job; a department head picks only a job inside their own department.
- The new department's head can then change that person's points. The move is written to the person's history.
- ID card access is not changed; that still needs the ID card console.
- The AI and cyborgs cannot be dismissed this way.

## PDA program

Own record, top to bottom:
- A header block: the character's portrait on the left; to its right the name, then a row with the department
  name and current points on the left and this round's net change on the right, then a row with the job on the
  left and the number of rounds worked in it on the right, then a two-line hint naming the next job to unlock
  with "current / needed" points on the right (or that the department maximum is reached).
- A grid of department tiles, four per row, each with a department badge, the department name and its points.
  A counter at the maximum is shown in green.
- A history list, newest first. Each entry: signed amount, a short department tag, the author's name with a job
  icon, on the right "this round" or the round number, and under it the reason in italics. Job changes are
  listed here too.

Authority version (a second program with a differently coloured frame):
- First screen: a list grouped under department headings; each row shows points, the job in brackets, a job
  icon and the name, with a "profile" link on the right. The viewer's own row is marked and opens their own
  record.
- Profile screen: "back" and "change job" buttons across the top, then the same header block (portrait, name,
  job and rounds worked, department points with a "change" link in place of the round's net change), then that
  person's history.
- Change dialog over the profile: name and current points with department; a row of minus one, the pending
  amount, plus one; a reason box; cancel and apply.

Lobby: the job-selection tab of the character editor shows the department counters along the top; a counter at
the maximum is marked.

## CentCom representative and audit

- A representative from CentCom arrives by shuttle to inspect the station, with access everywhere and a headset
  on all channels.
- An audit console: "start audit" prints an order naming a department. The inspector visits it, then files a
  written report with one of five outcomes: no violations (department gains points); minor violations (no
  change); serious violations (department loses points); department obstructed the inspection (larger loss);
  inspection impossible (no change).
- After sending, a timer runs and CentCom returns a verdict document. The wait grows with each report, to about
  ten minutes at most.
- The inspector earns one Command point per three correct reports, not counting "impossible" ones.
- Only an inspector who arrived in the role can use the console.

## Conduct guidance (for our own guidebook text)

- Award on the spot, for any good work and not only exceptional work; the amount shows how exceptional it was.
- A deduction is only for deliberate misconduct, never for inexperience or honest mistakes.
- Reasons are short and specific. Treat everyone by the same standard. Hear the other side before deducting.
- Captain, Head of Personnel and AI supervise the heads: Command points for leading well, and deduct Command
  before department points so a head is not stripped of their job for a lesser fault.
