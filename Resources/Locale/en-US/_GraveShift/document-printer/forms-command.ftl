# SPDX-License-Identifier: AGPL-3.0-or-later

# Command forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-cmd-acting-head-name = Appointment of acting head of staff
graveshift-form-cmd-acting-head-desc = Names an acting Head of Staff and records the "Acting" title for their ID. Printed by the Captain or Acting Captain.
graveshift-form-cmd-acting-head-content =
    {"["}bold]1. THE APPOINTMENT[/bold]
    Department: [form]
    Appointed as Acting Head of Staff: [form]
    Their job until now: [form]
    {"["}check] The department has no Head of Staff
    {"["}check] The Head of Staff is absent or unfit
    {"["}check] The Head of Staff was dismissed or demoted (attach PER-03)

    {"["}bold]2. CONDITIONS[/bold]
    {"["}italic]An acting Head of Staff needs the approval of the Captain or Acting Captain, and carries "Acting" in front of the title on their ID.[/italic]
    {"["}check] ID retitled with "Acting" and given the department's access
    {"["}check] Mindshield implanted
    {"["}check] Checked for implants, contraband and suspicious radios
    {"["}check] The department has been told
    Appointment ends: [form]

    {"["}bold]3. APPOINTED BY[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]4. SIGNATURES[/bold]
    Captain or Acting Captain: [signature]
    Acting Head of Staff: [signature]
    Head of Personnel: [signature]

    {"["}italic]The Head of Personnel keeps the original. Nanotrasen Representative and Blueshield Officer are never filled this way.[/italic]

graveshift-form-cmd-succession-name = Command succession record
graveshift-form-cmd-succession-desc = Records who became Acting Captain, their place in the succession list, and who was passed over and why. Printed by the new Acting Captain.
graveshift-form-cmd-succession-content =
    {"["}bold]1. WHY THE CHAIR IS EMPTY[/bold]
    Previous Captain: [form]
    {"["}check] Never arrived
    {"["}check] Dead or missing
    {"["}check] Unfit or absent
    {"["}check] Removed (attach CMD-03 or the order from Central Command)

    {"["}bold]2. THE NEW ACTING CAPTAIN[/bold]
    Name: { $name }
    Job until now: { $job }
    {"["}italic]The order runs Head of Personnel, Head of Security, Warden, Research Director, Chief Medical Officer, Chief Engineer, Quartermaster, then a Security Officer. Nanotrasen Representative and Blueshield Officer never take command.[/italic]
    Place in that order: [form]

    {"["}bold]3. PASSED OVER[/bold]
    {"["}italic]Anyone higher in the order who was skipped is named here, with the reason. Declining is allowed, with a reason. Being skipped by the others takes a vote of the successors.[/italic]
    Name and reason: [form]
    Name and reason: [form]

    {"["}bold]4. TAKING THE POST[/bold]
    {"["}check] ID retitled "Acting Captain"
    {"["}check] Captain's access obtained with as little damage as possible
    {"["}check] The crew has been told
    {"["}check] Central Command has been told

    {"["}bold]5. SIGNATURES[/bold]
    Acting Captain: [signature]
    Another Head of Staff: [signature]

    {"["}italic]Keep this on the bridge. If a Captain sent by Central Command arrives, hand it over with the chair.[/italic]

graveshift-form-cmd-no-confidence-name = Vote of no confidence tally
graveshift-form-cmd-no-confidence-desc = The third party's count of a vote to remove a member of Command, with the reason and the result. Printed by the third party.
graveshift-form-cmd-no-confidence-content =
    {"["}bold]1. THE VOTE[/bold]
    Member of Command the vote is about: [form]
    Their post: [form]
    Called by: [form]
    {"["}check] Department crew against their Head of Staff (passes with two thirds in favour)
    {"["}check] Heads of Staff against the Captain (passes with a majority in favour)

    {"["}bold]2. REASON GIVEN[/bold]
    {"["}italic]Valid reasons include cause for dismissal, long absence, a critical lack of communication, abuse of authority and incompetence. A personal grudge, a fair dismissal or a refused request is not a reason.[/italic]
    Reason: [form]

    {"["}bold]3. THE TALLY[/bold]
    {"["}italic]The count belongs to a third party who is on the station: the Captain if the vote is not about them, otherwise Central Command staff such as the Nanotrasen Representative. With a tie or a short crew, the third party may vote.[/italic]
    Entitled to vote: [form]
    In favour of removal: [form]
    Against: [form]
    Abstained: [form]

    {"["}bold]4. RESULT[/bold]
    {"["}check] Passed
    {"["}check] Failed
    {"["}check] Dismissed by the third party (it is as if no vote was held)
    {"["}check] Central Command told, with names, reason and tally

    {"["}bold]5. THIRD PARTY[/bold]
    Name: { $name }
    Job: { $job }
    Signed: [signature]

    {"["}italic]The third party keeps the original. A copy goes to Central Command when the vote passes.[/italic]

graveshift-form-cmd-sitrep-name = Situation report to Central Command
graveshift-form-cmd-sitrep-desc = A fax-ready summary of the station's state: alert level, losses, threats and what is being asked for. Printed by the Captain or senior officer.
graveshift-form-cmd-sitrep-content =
    {"["}bold]1. FROM[/bold]
    Station: { $station }
    Reporting officer: { $name }, { $job }
    Alert level: { $alert }

    {"["}bold]2. THE STATION[/bold]
    {"["}italic]Tick what is working. Explain what is not.[/italic]
    {"["}check] Power
    {"["}check] Air
    {"["}check] Hull
    {"["}check] Communications
    Not working: [form]

    {"["}bold]3. THE CREW[/bold]
    Fit for duty: [form]
    Dead, missing or in the brig: [form]
    Command still at their posts: [form]

    {"["}bold]4. THREATS[/bold]
    What we know: [form]
    What we only suspect: [form]

    {"["}bold]5. WHAT WE ASK FOR[/bold]
    {"["}check] Nothing, this is for information
    {"["}check] Advice or a ruling
    {"["}check] Supplies
    {"["}check] An emergency response team
    {"["}check] Evacuation
    Details: [form]

    {"["}bold]6. SIGNED[/bold]
    Captain or senior officer: [signature]

    {"["}italic]Fax this to Central Command and keep the original on the bridge. Send what is true, not what sounds better.[/italic]

graveshift-form-cmd-ai-law-change-name = AI law change authorisation
graveshift-form-cmd-ai-law-change-desc = Records the approval of the Captain and a second Head of Staff before the AI's laws are changed, with the exact new wording. Printed by the Research Director.
graveshift-form-cmd-ai-law-change-content =
    {"["}bold]1. THE CHANGE[/bold]
    AI unit: [form]
    Lawset now: [form]
    {"["}check] Replace the whole lawset
    {"["}check] Add a law
    {"["}check] Remove a law
    {"["}check] Reset to the standard lawset
    Exact new wording: [form]

    {"["}bold]2. WHY[/bold]
    Reason: [form]

    {"["}bold]3. APPROVAL[/bold]
    {"["}italic]The Research Director may change the AI's laws only with the approval of the Captain and one other Head of Staff. If no other Head of Staff is aboard, the Captain's approval is enough.[/italic]
    {"["}check] No other Head of Staff is aboard
    Captain: [signature]
    Second Head of Staff: [signature]

    {"["}bold]4. CARRIED OUT[/bold]
    Requested by: { $name }, { $job }
    {"["}check] Laws changed exactly as written above
    {"["}check] The AI has stated its new laws
    {"["}check] The upload is locked again

    {"["}bold]5. SIGNED[/bold]
    Research Director: [signature]

    {"["}italic]The Research Director keeps the original. The AI will remember either way.[/italic]
