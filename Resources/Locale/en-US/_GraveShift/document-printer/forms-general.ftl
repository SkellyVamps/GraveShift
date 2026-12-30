# SPDX-License-Identifier: AGPL-3.0-or-later

# General forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-gen-memorandum-name = Memorandum
graveshift-form-gen-memorandum-desc = A short written message from one person or department to another. Printed by the sender.
graveshift-form-gen-memorandum-content =
    {"["}bold]1. MEMORANDUM[/bold]
    From: { $name }, { $job }
    To: [form]
    Subject: [form]

    {"["}bold]2. MESSAGE[/bold]
    {"["}form]

    {"["}bold]3. WHAT IS ASKED OF YOU[/bold]
    {"["}check] Nothing, this is for your information
    {"["}check] A reply
    {"["}check] Action, by this time: [form]

    {"["}bold]4. SIGNED[/bold]
    Sender: [signature]

    {"["}italic]Keep it or pass it on. Sooner or later somebody will ask who was told.[/italic]

graveshift-form-gen-fax-cover-name = Fax cover sheet
graveshift-form-gen-fax-cover-desc = The first page of a fax: who sends it, who should read it, how many pages follow and how urgent it is. Printed by the sender.
graveshift-form-gen-fax-cover-content =
    {"["}bold]1. ROUTING[/bold]
    From: { $name }, { $job }
    Sent from: { $station }
    To (person or office): [form]
    Fax machine it is addressed to: [form]

    {"["}bold]2. WHAT FOLLOWS[/bold]
    Pages after this one: [form]
    Subject: [form]
    {"["}check] Routine
    {"["}check] Urgent
    {"["}check] Lives depend on it

    {"["}bold]3. WHAT WE NEED BACK[/bold]
    {"["}check] No reply needed
    {"["}check] Confirm that it arrived
    {"["}check] An answer, by this time: [form]
    Notes for whoever picks this up: [form]

    {"["}bold]4. SIGNED[/bold]
    Sender: [signature]

    {"["}italic]If this reached you by mistake, pass it to the person named above. Somebody is waiting for it.[/italic]

graveshift-form-gen-conduct-name = Complaint or commendation
graveshift-form-gen-conduct-desc = Reports a crew member's conduct, bad or good, to their Head of Staff and records what was done about it. Printed by the person reporting.
graveshift-form-gen-conduct-content =
    {"["}bold]1. WHO IS REPORTING[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. WHO IT IS ABOUT[/bold]
    Name: [form]
    Job and department: [form]
    {"["}check] Complaint
    {"["}check] Commendation

    {"["}bold]3. WHAT HAPPENED[/bold]
    {"["}italic]Say what you saw or heard yourself, where and when. Leave out what you only guess.[/italic]
    Account: [form]
    Witnesses: [form]

    {"["}bold]4. HEAD OF STAFF[/bold]
    {"["}italic]Cause for dismissal or demotion is a major breach of procedure or law, serious incompetence, refusing a lawful order, or making the workplace unsafe. That takes form PER-03.[/italic]
    {"["}check] Noted, no action needed
    {"["}check] Spoken to
    {"["}check] Commended in front of the department
    {"["}check] Referred for dismissal or demotion (PER-03)
    Remarks: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Reported by: [signature]
    Head of Staff: [signature]

    {"["}italic]The Head of Staff keeps the original. A complaint about a Head of Staff goes to the Captain instead.[/italic]

graveshift-form-gen-handover-name = Shift handover note
graveshift-form-gen-handover-desc = Tells whoever takes over a post what state it is in, what is dangerous and what was left unfinished. Printed by the person handing over.
graveshift-form-gen-handover-content =
    {"["}bold]1. THE POST[/bold]
    Post or department: [form]
    Handed over by: { $name }, { $job }
    Handed over to: [form]
    Alert level at handover: { $alert }

    {"["}bold]2. HOW THINGS STAND[/bold]
    {"["}check] Power is steady
    {"["}check] The air is breathable
    {"["}check] Doors and locks work
    {"["}check] Supplies will last the shift
    What is broken, missing or held together with tape: [form]

    {"["}bold]3. WHAT WILL HURT YOU[/bold]
    Hazards, sealed rooms, and anything that must not be switched off: [form]

    {"["}bold]4. WORK LEFT OPEN[/bold]
    {"["}bullet/]First: [form]
    {"["}bullet/]Then: [form]
    {"["}bullet/]If there is time: [form]

    {"["}bold]5. KEYS AND KIT[/bold]
    Handed over (IDs, remotes, tools): [form]
    Still missing: [form]

    {"["}bold]6. SIGNED[/bold]
    Going off: [signature]
    Coming on: [signature]

    {"["}italic]Leave this where the next person will find it. If there is no next person, leave it anyway.[/italic]

graveshift-form-gen-roster-sheet-name = Roster sign-in sheet
graveshift-form-gen-roster-sheet-desc = Ten numbered signature lines for a muster, a meeting or a show of hands. Printed by whoever calls the roster.
graveshift-form-gen-roster-sheet-content =
    {"["}bold]1. THE OCCASION[/bold]
    What this roster is for: [form]
    Place: [form]
    Called by: { $name }, { $job }

    {"["}bold]2. SIGN THE ROSTER[/bold]
    {"["}italic]One line each. Signing says you were here, and nothing more.[/italic]
    1. [signature]
    2. [signature]
    3. [signature]
    4. [signature]
    5. [signature]
    6. [signature]
    7. [signature]
    8. [signature]
    9. [signature]
    10. [signature]

    {"["}bold]3. CLOSED[/bold]
    Number present: [form]
    Closed by: [signature]

    {"["}italic]Whoever called the roster keeps it. Count the names again before the lights go out.[/italic]

graveshift-form-gen-haunting-name = Haunting report
graveshift-form-gen-haunting-desc = Joke form. Reports a suspected haunting to the Chaplain, after ruling out the ventilation. Printed by the witness.
graveshift-form-gen-haunting-content =
    {"["}bold]1. THE WITNESS[/bold]
    Name: { $name }
    Job: { $job }
    Hours awake: [form]

    {"["}bold]2. WHAT WAS SEEN OR HEARD[/bold]
    Where: [form]
    {"["}check] Lights flickering
    {"["}check] Doors opening for nobody
    {"["}check] Cold spots
    {"["}check] Voices on an empty channel
    {"["}check] Something that used to be a coworker
    In your own words: [form]

    {"["}bold]3. BEFORE YOU BLAME THE DEAD[/bold]
    {"["}italic]Most hauntings are the ventilation. Rule out the ordinary first.[/italic]
    {"["}check] Engineering has checked the power
    {"["}check] Atmospherics has checked the vents
    {"["}check] The witness has slept
    {"["}check] It is not the clown

    {"["}bold]4. THE CHAPLAIN'S FINDING[/bold]
    {"["}check] Not a haunting
    {"["}check] A haunting, and harmless
    {"["}check] A haunting, and somebody should do something
    What was done about it: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Witness: [signature]
    Chaplain: [signature]

    {"["}italic]The Chaplain keeps the original. The ghost may ask for a copy.[/italic]

graveshift-form-gen-relief-name = Request for relief crew
graveshift-form-gen-relief-desc = Joke form. A formal request to be relieved. The reply comes pre-printed to save everyone time.
graveshift-form-gen-relief-content =
    {"["}bold]1. REQUEST[/bold]
    Requested by: { $name }, { $job }
    Hours on shift (a number, or "all of them"): [form]
    {"["}check] Tired
    {"["}check] Outnumbered
    {"["}check] On fire
    {"["}check] Would simply like to go home
    Anything else the relief crew should know: [form]

    {"["}bold]2. SIGNED[/bold]
    Applicant: [signature]

    {"["}bold]3. REPLY (PRE-PRINTED)[/bold]
    {"["}mono]REQUEST RECEIVED. RELIEF IS NOT SCHEDULED.[/mono]
    {"["}mono]YOU ARE THE SHIFT. KEEP THE LIGHTS ON.[/mono]

    {"["}italic]This form may be burned for warmth.[/italic]
