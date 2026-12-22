# SPDX-License-Identifier: AGPL-3.0-or-later

# Science forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-sci-anomaly-report-name = Anomaly and artifact report
graveshift-form-sci-anomaly-report-desc = Records what was found, how it behaves, how it is contained and who is responsible for it. Printed by the scientist in charge.
graveshift-form-sci-anomaly-report-content =
    {"["}bold]1. WHAT WAS FOUND[/bold]
    {"["}check] Anomaly
    {"["}check] Artifact
    {"["}check] Something else
    Where and when: [form]
    Found by: [form]

    {"["}bold]2. HOW IT BEHAVES[/bold]
    What it does when left alone: [form]
    What sets it off: [form]
    What it has done so far: [form]
    {"["}check] Has hurt somebody
    {"["}check] Has damaged the station

    {"["}bold]3. CONTAINMENT[/bold]
    Kept at: [form]
    How it is contained: [form]
    {"["}check] Contained
    {"["}check] Contained for now
    {"["}check] Not contained (tell Command at once)

    {"["}bold]4. RESPONSIBLE[/bold]
    Scientist in charge: { $name }, { $job }
    Next check at: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Scientist: [signature]
    Research Director: [signature]

    {"["}italic]Research keeps the original beside the thing itself, at a safe distance.[/italic]

graveshift-form-sci-cyborg-consent-name = Cyborgification consent
graveshift-form-sci-cyborg-consent-desc = A person's consent to have their brain placed in a cyborg. Robotics keeps it safe. Printed by the person giving consent.
graveshift-form-sci-cyborg-consent-content =
    {"["}bold]1. THE DONOR[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. WHAT I AGREE TO[/bold]
    {"["}italic]No brain goes into a cyborg without the consent of its owner, written or spoken.[/italic]
    {"["}check] I agree to have my brain placed in a cyborg
    {"["}check] I understand that a cyborg follows its laws and not its own wishes
    {"["}check] I understand that this may not be undone
    {"["}check] Only if I die and cannot be revived
    Module I would prefer: [form]

    {"["}bold]3. WHAT HAPPENS TO THE REST[/bold]
    My body: [form]
    My belongings: [form]

    {"["}bold]4. IF CONSENT WAS SPOKEN[/bold]
    Heard by: [form]
    Time: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Donor: [signature]
    Roboticist: [signature]
    Witness: [signature]

    {"["}italic]Robotics keeps this form safe for as long as the cyborg is in service.[/italic]

graveshift-form-sci-mech-authorisation-name = Combat mech authorisation
graveshift-form-sci-mech-authorisation-desc = Permission to build a combat mech, with the promise to deliver it to the Armory. Printed by the scientist who will build it.
graveshift-form-sci-mech-authorisation-content =
    {"["}bold]1. THE MECH[/bold]
    Model: [form]
    Weapons and equipment: [form]
    Built by: { $name }, { $job }

    {"["}bold]2. WHY IT IS NEEDED[/bold]
    Alert level: { $alert }
    Reason: [form]
    Who will pilot it: [form]

    {"["}bold]3. PERMISSION[/bold]
    {"["}italic]On Green alert no combat mech is built without the express permission of the Captain or Head of Security. On Blue alert and above it may be built, but it goes to the Armory. The Research Director is bound by the same rule.[/italic]
    {"["}check] Permission given to build
    {"["}check] Refused
    Captain or Head of Security: [signature]

    {"["}bold]4. DELIVERY[/bold]
    {"["}italic]A combat mech that is not delivered to the Armory will be destroyed.[/italic]
    {"["}check] I will deliver the finished mech to the Armory
    {"["}check] Delivered (time): [form]
    Received for the Armory by: [signature]

    {"["}bold]5. SIGNATURES[/bold]
    Builder: [signature]
    Research Director: [signature]

    {"["}italic]Robotics keeps the original. The Warden keeps a copy, and the mech.[/italic]
