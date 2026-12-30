# SPDX-License-Identifier: AGPL-3.0-or-later

# Personnel forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-per-hiring-name = Hiring and transfer request
graveshift-form-per-hiring-desc = Asks for a crew member to be hired into, or moved to, a job, with the approval of the Head of Staff who would receive them. Printed by the applicant.
graveshift-form-per-hiring-content =
    {"["}bold]1. WHO IS MOVING[/bold]
    Name: { $name }
    Job now: { $job }
    Job asked for: [form]
    Department: [form]
    {"["}check] New hire
    {"["}check] Transfer from another department
    {"["}check] Promotion inside the department
    {"["}check] Cover for this shift only

    {"["}bold]2. WHY[/bold]
    Reason, and any experience that counts: [form]

    {"["}bold]3. THE RECEIVING DEPARTMENT[/bold]
    {"["}italic]Nobody joins a department without the approval of its Head of Staff. A department with no Head needs one appointed by the Captain or Acting Captain first (form CMD-01).[/italic]
    {"["}check] Approved
    {"["}check] Refused
    Conditions, or the reason for refusing: [form]
    Head of Staff: [signature]

    {"["}bold]4. SECURITY AND COMMAND POSTS ONLY[/bold]
    {"["}check] Mindshield implanted
    {"["}check] Checked for implants, contraband and suspicious radios
    Checked by: [signature]
    {"["}italic]A newly promoted Head of Staff is "Acting" on their ID and needs the approval of the Captain or Acting Captain. Nanotrasen Representative and Blueshield Officer are appointed by Central Command alone; this form cannot do it.[/italic]

    {"["}bold]5. HEAD OF PERSONNEL[/bold]
    {"["}check] ID updated with the new job and access
    {"["}check] The old department has been told
    Processed by: [signature]

    {"["}italic]The Head of Personnel keeps the original. The new department gets a copy.[/italic]

graveshift-form-per-access-change-name = Access change request
graveshift-form-per-access-change-desc = Asks for extra access on an ID, with the approval of the Head of Staff who owns that area. Printed by the person who needs the access.
graveshift-form-per-access-change-content =
    {"["}bold]1. WHO NEEDS IT[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. WHAT IS ASKED FOR[/bold]
    Access wanted (area or department): [form]
    Reason: [form]
    {"["}check] Until the end of the shift
    {"["}check] For one task, then removed
    {"["}check] Until withdrawn

    {"["}bold]3. THE HEAD WHO OWNS THE AREA[/bold]
    {"["}italic]The Head of Personnel adds no access without the approval of the Head of Staff responsible for that area. Captain access goes to an Acting Captain and to nobody else.[/italic]
    {"["}check] Approved
    {"["}check] Refused
    Conditions, or the reason for refusing: [form]
    Head of Staff: [signature]

    {"["}bold]4. HEAD OF PERSONNEL[/bold]
    {"["}check] ID updated
    {"["}check] Access to be removed again at: [form]
    Processed by: [signature]

    {"["}italic]The Head of Personnel keeps the original. In an emergency, emergency access comes first and this form afterwards.[/italic]

graveshift-form-per-dismissal-name = Notice of dismissal or demotion
graveshift-form-per-dismissal-desc = Tells a crew member they are dismissed or demoted, why, and what happens to their ID and access. Printed by the Head of Staff or Captain who decides it.
graveshift-form-per-dismissal-content =
    {"["}bold]1. WHO THIS NOTICE IS FOR[/bold]
    Name: [form]
    Job now: [form]
    Department: [form]

    {"["}bold]2. THE DECISION[/bold]
    {"["}check] Dismissed: ID marked "Terminated", maintenance access only
    {"["}check] Demoted inside the department, to: [form]
    {"["}check] Moved to a Service job or to Assistant: [form]

    {"["}bold]3. THE CAUSE[/bold]
    {"["}italic]A dismissal or demotion needs the authority of the person's Head of Staff or the Captain, unless Central Command ordered it or the breach of Space Law was severe.[/italic]
    {"["}check] Major breach of Standard Operating Procedure without good cause
    {"["}check] Major breach of Space Law
    {"["}check] Serious incompetence
    {"["}check] Refused a lawful and relevant order
    {"["}check] Made the workplace abusive, dangerous or unsafe
    {"["}check] Vote of no confidence (attach CMD-03)
    What happened: [form]

    {"["}bold]4. WHAT HAPPENS NOW[/bold]
    {"["}italic]Report to the Head of Personnel with your ID. From now on you are trespassing in areas you no longer have access to. Hand back what belongs to the department. You may keep what is yours and is not contraband.[/italic]
    Extra access left on the ID, and who approved it: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Issued by: { $name }, { $job }
    Head of Staff or Captain: [signature]
    Head of Personnel: [signature]
    Received by the person named above (optional): [signature]

    {"["}italic]The Head of Personnel keeps the original. The person it is about gets a copy.[/italic]

graveshift-form-per-replacement-id-name = Replacement ID request
graveshift-form-per-replacement-id-desc = Asks for a new ID after loss or destruction, with someone vouching for the holder. Printed by the person who vouches.
graveshift-form-per-replacement-id-content =
    {"["}bold]1. WHO NEEDS AN ID[/bold]
    Name: [form]
    Job: [form]
    Department: [form]

    {"["}bold]2. WHAT HAPPENED TO THE OLD ONE[/bold]
    {"["}check] Lost
    {"["}check] Destroyed
    {"["}check] Stolen (tell Security)
    {"["}check] Taken by Security
    Where and when it was last seen: [form]

    {"["}bold]3. WHO VOUCHES FOR THEM[/bold]
    {"["}italic]Without an ID, somebody has to say you are who you say you are: your Head of Staff, or a crew member who knows you.[/italic]
    Vouched for by: { $name }, { $job }
    Signed: [signature]

    {"["}bold]4. HEAD OF PERSONNEL[/bold]
    {"["}check] Checked against the crew manifest
    {"["}check] New ID issued with the same job and access
    {"["}check] The old ID is no longer valid

    {"["}bold]5. SIGNATURES[/bold]
    Applicant: [signature]
    Head of Personnel: [signature]

    {"["}italic]The Head of Personnel keeps the original. If the old ID turns up, hand it in.[/italic]

graveshift-form-per-clock-out-name = Clock-out declaration
graveshift-form-per-clock-out-desc = Records that someone is leaving their post before the shift ends, who covers it and what was handed back. Printed by the person clocking out.
graveshift-form-per-clock-out-content =
    {"["}bold]1. WHO IS CLOCKING OUT[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. WHY[/bold]
    {"["}check] The work is done and the post is quiet
    {"["}check] Unfit to continue
    {"["}check] Ordered off the post
    {"["}check] Going into cryogenic storage
    Reason in a few words: [form]

    {"["}bold]3. THE POST[/bold]
    Covered by: [form]
    Left unfinished (or attach a handover note, GEN-04): [form]

    {"["}bold]4. HANDED BACK[/bold]
    {"["}check] Department equipment and keys
    {"["}check] Anything issued for this shift only
    Still held, and why: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Clocking out: [signature]
    Head of Staff: [signature]

    {"["}italic]The Head of Staff keeps the original. The roster does not get shorter. Somebody else's shift gets longer.[/italic]
