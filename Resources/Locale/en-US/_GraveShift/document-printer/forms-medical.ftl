# SPDX-License-Identifier: AGPL-3.0-or-later

# Medical forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-med-treatment-name = Patient treatment record
graveshift-form-med-treatment-desc = What a patient came in with, what was done and what they must do next. Printed by the treating doctor.
graveshift-form-med-treatment-content =
    {"["}bold]1. THE PATIENT[/bold]
    Name: [form]
    Job: [form]
    Brought in by: [form]

    {"["}bold]2. ON ARRIVAL[/bold]
    {"["}check] Walking
    {"["}check] Carried
    {"["}check] Critical
    {"["}check] Dead on arrival
    Injuries and symptoms: [form]
    Cause, if known: [form]

    {"["}bold]3. TREATMENT[/bold]
    What was given or done: [form]
    {"["}check] Surgery (consent on MED-02)
    {"["}check] Medicine to continue (MED-03)
    {"["}check] Kept for observation

    {"["}bold]4. ON LEAVING[/bold]
    {"["}check] Fit for duty
    {"["}check] Light duty only
    {"["}check] Not fit for duty
    What the patient must do next: [form]
    Come back if: [form]

    {"["}bold]5. TREATED BY[/bold]
    Name: { $name }
    Job: { $job }
    Signed: [signature]

    {"["}italic]Medical keeps the original. The patient may ask for a copy.[/italic]

graveshift-form-med-surgery-consent-name = Surgery consent
graveshift-form-med-surgery-consent-desc = The patient's agreement to a named operation after hearing its risks. Printed by the surgeon.
graveshift-form-med-surgery-consent-content =
    {"["}bold]1. THE PATIENT[/bold]
    Name: [form]
    Job: [form]

    {"["}bold]2. THE OPERATION[/bold]
    Operation: [form]
    Why it is needed: [form]
    What could go wrong: [form]
    What happens if nothing is done: [form]

    {"["}bold]3. THE PATIENT AGREES[/bold]
    {"["}check] The operation and its risks were explained to me
    {"["}check] I had the chance to ask questions
    {"["}check] I agree to the operation named above, and to nothing else
    {"["}check] I agree to whatever more is needed to keep me alive during it

    {"["}bold]4. IF THE PATIENT CANNOT SIGN[/bold]
    {"["}check] Unconscious or dying, and the operation cannot wait
    {"["}check] Agreed to on their behalf by: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Surgeon: { $name }, { $job }
    Signed: [signature]
    Patient: [signature]

    {"["}italic]Medical keeps the original. Consent given under anaesthetic does not count.[/italic]

graveshift-form-med-prescription-name = Prescription
graveshift-form-med-prescription-desc = Orders a named medicine, dose and duration for a named patient. Printed by the doctor or chemist who prescribes it.
graveshift-form-med-prescription-content =
    {"["}bold]1. THE PATIENT[/bold]
    Name: [form]
    Job: [form]

    {"["}bold]2. THE MEDICINE[/bold]
    Medicine: [form]
    Dose: [form]
    How often: [form]
    For how long: [form]
    {"["}check] Pill
    {"["}check] Injection
    {"["}check] Patch or cream
    {"["}check] Drink

    {"["}bold]3. WARNINGS[/bold]
    Do not take with: [form]
    Stop and come back if: [form]
    {"["}check] May cause drowsiness. No heavy machinery, no airlocks
    {"["}check] Not to be given to anyone else

    {"["}bold]4. DISPENSED[/bold]
    {"["}check] Made up exactly as written
    Amount handed over: [form]
    Chemist: [signature]

    {"["}bold]5. PRESCRIBED BY[/bold]
    Name: { $name }
    Job: { $job }
    Signed: [signature]

    {"["}italic]The patient keeps this and shows it to the Chemist. More is not better.[/italic]

graveshift-form-med-death-certificate-name = Death certificate
graveshift-form-med-death-certificate-desc = Records who died, when, of what, whether revival was tried and where the body went. Printed by the doctor who certifies the death.
graveshift-form-med-death-certificate-content =
    {"["}bold]1. THE DECEASED[/bold]
    Name: [form]
    Job: [form]
    Identified by: [form]

    {"["}bold]2. THE DEATH[/bold]
    Found at: [form]
    Time of death, known or estimated: [form]
    Cause of death: [form]
    {"["}check] Accident
    {"["}check] Illness
    {"["}check] Violence (Security has been told)
    {"["}check] Unknown

    {"["}bold]3. REVIVAL[/bold]
    {"["}check] Defibrillation tried
    {"["}check] Cloning or other revival tried
    {"["}check] Not tried, because: [form]
    {"["}check] The deceased left final wishes (SRV-03)

    {"["}bold]4. THE BODY[/bold]
    {"["}check] Morgue
    {"["}check] Handed to the Chaplain
    {"["}check] Held by Security as evidence
    {"["}check] Not recovered
    Belongings handed to: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Certified by: { $name }, { $job }
    Doctor: [signature]
    Chief Medical Officer: [signature]

    {"["}italic]Medical keeps the original. A copy goes to the Head of Personnel, who takes the name off the roster.[/italic]

graveshift-form-med-quarantine-name = Quarantine notice
graveshift-form-med-quarantine-desc = A notice for a door: what is inside, who may enter, and when it will be reviewed. Printed by the Chief Medical Officer or senior doctor.
graveshift-form-med-quarantine-content =
    {"["}bold]1. THIS AREA IS UNDER QUARANTINE[/bold]
    Area: [form]
    Since: [form]
    {"["}check] Disease
    {"["}check] Chemical or gas
    {"["}check] Unknown

    {"["}bold]2. WHAT IS INSIDE[/bold]
    What we know about it: [form]
    How it spreads: [form]

    {"["}bold]3. WHO MAY ENTER[/bold]
    {"["}italic]Nobody comes out without being cleared by Medical. That includes whoever signed this notice.[/italic]
    {"["}check] Nobody
    {"["}check] Medical staff in sealed suits
    {"["}check] These people only: [form]
    Before entering you must wear: [form]

    {"["}bold]4. REVIEW[/bold]
    Next review at: [form]
    {"["}check] Quarantine lifted (time and name): [form]

    {"["}bold]5. ISSUED BY[/bold]
    Name: { $name }
    Job: { $job }
    Chief Medical Officer or senior doctor: [signature]

    {"["}italic]Fix this to the door. Medical keeps a copy. Taking the notice down does not cure anything.[/italic]
