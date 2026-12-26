# SPDX-License-Identifier: AGPL-3.0-or-later

# Security forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-sec-incident-name = Incident report
graveshift-form-sec-incident-desc = What happened, where, when, who was involved and what was done. Printed by the reporting officer.
graveshift-form-sec-incident-content =
    {"["}bold]1. REPORTING OFFICER[/bold]
    Name: { $name }
    Job: { $job }
    Alert level at the time: { $alert }

    {"["}bold]2. THE INCIDENT[/bold]
    Place: [form]
    Time: [form]
    {"["}check] Theft or damage
    {"["}check] Violence
    {"["}check] Trespass
    {"["}check] Death
    {"["}check] Other

    {"["}bold]3. WHO WAS INVOLVED[/bold]
    Suspects: [form]
    Victims: [form]
    Witnesses (take a statement on LAW-01): [form]

    {"["}bold]4. WHAT HAPPENED[/bold]
    {"["}italic]Facts first, in the order they happened. Say what you saw and what you were told, and keep the two apart.[/italic]
    {"["}form]

    {"["}bold]5. WHAT WAS DONE[/bold]
    {"["}check] Arrest made (SEC-02)
    {"["}check] Property taken (SEC-05)
    {"["}check] Medical called
    {"["}check] Scene handed to the Detective
    Still to do: [form]

    {"["}bold]6. SIGNED[/bold]
    Reporting officer: [signature]

    {"["}italic]The Warden files the original. Write it before the end of the shift, while you still remember it.[/italic]

graveshift-form-sec-arrest-record-name = Arrest and sentencing record
graveshift-form-sec-arrest-record-desc = Records who was detained, on what charges, the sentence given and who signed for it. Printed by the arresting officer.
graveshift-form-sec-arrest-record-content =
    {"["}bold]1. THE DETAINED[/bold]
    Name: [form]
    Job on ID: [form]
    Detained at (place and time): [form]

    {"["}bold]2. ARRESTING OFFICER[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]3. CHARGES[/bold]
    {"["}italic]Write the Space Law code and name of each charge, for example "I-II Petty Theft" or "III-I Assault/Battery", and the time given for it.[/italic]
    Charge 1: [form]
    Charge 2: [form]
    Charge 3: [form]
    Evidence and witnesses: [form]

    {"["}bold]4. SENTENCE[/bold]
    {"["}italic]Times for separate charges add up, but no timed sentence may run longer than ten minutes. Past that point the answer is form SEC-07, not a longer timer.[/italic]
    Total time, in minutes: [form]
    {"["}check] Released with a warning
    {"["}check] Timed sentence in a cell
    {"["}check] Referred for permanent confinement (attach SEC-07)
    Sentenced by: [form]
    {"["}italic]Sentencing belongs to the Warden. With no Warden, the Head of Security. With neither, the highest-ranking member of Command.[/italic]

    {"["}bold]5. BEFORE THE CELL DOOR CLOSES[/bold]
    {"["}check] The charges were read out to the detained
    {"["}check] Searched, and anything taken is listed on a receipt (SEC-05)
    {"["}check] Kept their uniform, headset, PDA and shoes, and whatever they need to stay alive
    {"["}check] Injuries treated, or a medic called
    {"["}check] Told they may ask for a lawyer
    {"["}check] Cell timer set and cuffs removed

    {"["}bold]6. SIGNATURES[/bold]
    Arresting officer: [signature]
    Sentencing authority: [signature]
    Detained (optional): [signature]

    {"["}italic]The Warden keeps the original. The detained may ask for a copy.[/italic]

graveshift-form-sec-search-warrant-name = Search warrant
graveshift-form-sec-search-warrant-desc = Authorises a search of a named person or place on Green alert, or a search for implants. Printed by the officer asking for it.
graveshift-form-sec-search-warrant-content =
    {"["}bold]1. WHO OR WHAT MAY BE SEARCHED[/bold]
    Person or place: [form]
    Looking for: [form]
    {"["}check] A search of the person and what they carry
    {"["}check] A search of a room or department
    {"["}check] A search for implants, by surgery

    {"["}bold]2. GROUNDS[/bold]
    {"["}italic]On Green alert a search without reasonable suspicion of a crime needs a warrant signed and stamped by the Captain or Head of Personnel, and a crew member may refuse it without one. On Blue alert and above no warrant is needed.[/italic]
    Alert level when issued: { $alert }
    Reason to suspect a crime: [form]

    {"["}bold]3. LIMITS[/bold]
    {"["}italic]Surgery to look for implants needs this warrant, unless the person is a confirmed enemy of the station or is known to have stolen something that cannot be found.[/italic]
    Valid until: [form]
    To be carried out by: [form]

    {"["}bold]4. AFTER THE SEARCH[/bold]
    {"["}check] Nothing found, everything returned
    {"["}check] Contraband taken and listed on a receipt (SEC-05)
    {"["}check] The search became an arrest (SEC-02)

    {"["}bold]5. SIGNATURES[/bold]
    Requested by: { $name }, { $job }
    Captain or Head of Personnel (implant search: Captain or Head of Security): [signature]
    Searching officer: [signature]

    {"["}italic]Show this to the person being searched. The Warden files it afterwards.[/italic]

graveshift-form-sec-arrest-warrant-name = Arrest warrant
graveshift-form-sec-arrest-warrant-desc = Orders the arrest of a named person on listed charges. Printed by the officer asking for it.
graveshift-form-sec-arrest-warrant-content =
    {"["}bold]1. THE WANTED[/bold]
    Name: [form]
    Job on ID: [form]
    Last seen: [form]
    {"["}check] Believed armed
    {"["}check] Believed to have help

    {"["}bold]2. CHARGES[/bold]
    {"["}italic]Write the Space Law code and name of each charge, as on the arrest record.[/italic]
    Charge 1: [form]
    Charge 2: [form]
    Charge 3: [form]
    Evidence so far: [form]

    {"["}bold]3. THE ORDER[/bold]
    {"["}italic]Bring the person named above to the brig, alive, to answer these charges. Use the force the arrest needs and no more. This warrant is not an order to kill.[/italic]
    Valid until: [form]

    {"["}bold]4. WHEN IT IS DONE[/bold]
    {"["}check] Arrested, and an arrest record opened (SEC-02)
    {"["}check] Withdrawn, for this reason: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Requested by: { $name }, { $job }
    Warden, Head of Security or Captain: [signature]
    Arresting officer: [signature]

    {"["}italic]The Warden keeps the original. Set the wanted status on the records console as well. Paper does not show up on a HUD.[/italic]

graveshift-form-sec-confiscation-name = Confiscated property receipt
graveshift-form-sec-confiscation-desc = Lists what was taken from someone, why, where it is kept and whether it will be returned. Printed by the officer who took it.
graveshift-form-sec-confiscation-content =
    {"["}bold]1. TAKEN FROM[/bold]
    Name: [form]
    Job on ID: [form]
    Place and time: [form]

    {"["}bold]2. WHY[/bold]
    {"["}check] Search with a warrant (SEC-03)
    {"["}check] Search on Blue alert or above
    {"["}check] Search with probable cause
    {"["}check] Taken on arrest (SEC-02)

    {"["}bold]3. WHAT WAS TAKEN[/bold]
    {"["}bullet/]Item: [form]
    {"["}bullet/]Item: [form]
    {"["}bullet/]Item: [form]
    {"["}bullet/]Item: [form]
    {"["}bullet/]Item: [form]
    Kept at: [form]

    {"["}bold]4. WHAT HAPPENS TO IT[/bold]
    {"["}italic]After a search every legal item goes back to its owner. A prisoner keeps their uniform, headset, PDA and shoes, and anything they need to stay alive. Contraband and tampered items are not returned.[/italic]
    {"["}check] Everything will be returned on release
    {"["}check] Contraband kept as evidence
    {"["}check] Contraband to be destroyed
    Returned at (time): [form]

    {"["}bold]5. SIGNATURES[/bold]
    Officer: { $name }, { $job }
    Signed: [signature]
    Owner (optional): [signature]

    {"["}italic]The owner gets a copy of this receipt. The original stays with what was taken.[/italic]

graveshift-form-sec-weapon-permit-name = Weapon permit
graveshift-form-sec-weapon-permit-desc = Allows a named person to carry a named weapon, for a stated reason and time. Printed by the Captain, Head of Security or Warden who issues it.
graveshift-form-sec-weapon-permit-content =
    {"["}bold]1. THE HOLDER[/bold]
    Name: [form]
    Job on ID: [form]

    {"["}bold]2. THE WEAPON[/bold]
    Weapon: [form]
    Where it came from: [form]
    {"["}check] Non-lethal only
    {"["}check] Lethal

    {"["}bold]3. TERMS[/bold]
    {"["}italic]This permit covers the weapon named above and nothing else. It ends early if the holder is charged with a violent crime, or if the issuer withdraws it.[/italic]
    Reason for carrying it: [form]
    Valid until: [form]
    {"["}check] For self-defence only
    {"["}check] To be carried holstered or in a bag
    {"["}check] To be handed in at the armory when the permit ends

    {"["}bold]4. ISSUED BY[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]5. SIGNATURES[/bold]
    Captain, Head of Security or Warden: [signature]
    Holder: [signature]

    {"["}italic]The holder carries this permit with the weapon. The Warden keeps a copy.[/italic]

graveshift-form-sec-perma-order-name = Permanent confinement order
graveshift-form-sec-perma-order-desc = Orders permanent confinement, with the grounds and the checklist for carrying it out. Printed by whoever passes the sentence.
graveshift-form-sec-perma-order-content =
    {"["}bold]1. THE PRISONER[/bold]
    Name: [form]
    Job on ID: [form]
    Arrest record attached (SEC-02): [form]

    {"["}bold]2. GROUNDS[/bold]
    {"["}italic]Permanent confinement is for the gravest charges and for those who will not stop offending. Sentencing belongs to the Warden, then the Head of Security, then the highest-ranking member of Command.[/italic]
    Charges: [form]
    Why a timed sentence is not enough: [form]

    {"["}bold]3. CARRYING IT OUT[/bold]
    {"["}check] ID terminated (PER-03)
    {"["}check] Belongings stored in a prisoner gear locker
    {"["}check] Given a prison uniform, shoes, a prisoner ID, a PDA and a headset
    {"["}check] Brought to the permanent brig, and the doors closed behind
    {"["}check] Cuffs removed and recovered
    {"["}check] All Security staff have left the permanent brig

    {"["}bold]4. WHILE THEY ARE HELD[/bold]
    {"["}check] Told they may ask for a lawyer and for a review (LAW-03)
    Medical needs: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Ordered by: { $name }, { $job }
    Sentencing authority: [signature]
    Captain: [signature]

    {"["}italic]The Warden keeps the original for as long as the prisoner is held, which is the point.[/italic]

graveshift-form-sec-execution-order-name = Execution order
graveshift-form-sec-execution-order-desc = The Captain's authorisation of an execution, with the charges, the method and the witnesses. Printed by the Captain, or by whoever stands in for them in the chain of command.
graveshift-form-sec-execution-order-content =
    {"["}bold]1. THE CONDEMNED[/bold]
    Name: [form]
    Job on ID: [form]
    Charges: [form]
    Arrest record attached (SEC-02): [form]

    {"["}bold]2. AUTHORISATION[/bold]
    {"["}italic]Only the Captain may authorise an execution. With no Captain, follow the chain of command. If nobody in it can authorise, it must come from Central Command. Without authorisation, an execution is murder.[/italic]
    Authorised by: { $name }, { $job }
    {"["}check] Captain
    {"["}check] Acting Captain, by the chain of command
    {"["}check] Central Command (attach the order)

    {"["}bold]3. METHOD[/bold]
    {"["}italic]The condemned may ask for a method, if it is reasonable. Otherwise use the most humane one available.[/italic]
    Method: [form]
    Place and time: [form]

    {"["}bold]4. BEFORE[/bold]
    {"["}check] Security record set to Execute, with the charges entered
    {"["}check] ID terminated and belongings stored
    {"["}check] Final words allowed
    {"["}check] Chaplain present, if asked for and allowed
    {"["}check] Medical staff present to confirm death

    {"["}bold]5. AFTER[/bold]
    Time of death: [form]
    Witnesses: [form]
    {"["}check] Considered for cyborgification

    {"["}bold]6. SIGNATURES[/bold]
    Captain, or whoever stands in the chain of command: [signature]
    Head of Security: [signature]
    Witness: [signature]

    {"["}italic]The Captain keeps the original. Nobody enjoys filing this one.[/italic]
