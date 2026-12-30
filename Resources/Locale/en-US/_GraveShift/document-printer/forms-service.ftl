# SPDX-License-Identifier: AGPL-3.0-or-later

# Service forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-srv-kitchen-order-name = Kitchen and bar order
graveshift-form-srv-kitchen-order-desc = A written order for food or drink for a department or an event, with numbers and a time. Printed by the person ordering.
graveshift-form-srv-kitchen-order-content =
    {"["}bold]1. ORDERED BY[/bold]
    Name: { $name }
    Job: { $job }
    For (department or event): [form]

    {"["}bold]2. THE ORDER[/bold]
    Number of people: [form]
    Wanted at (time): [form]
    Deliver to: [form]
    {"["}bullet/]Food: [form]
    {"["}bullet/]Food: [form]
    {"["}bullet/]Drink: [form]
    {"["}bullet/]Drink: [form]

    {"["}bold]3. GOOD TO KNOW[/bold]
    Who cannot eat what: [form]
    {"["}check] No alcohol
    {"["}check] Must travel well
    {"["}check] Hot when it arrives

    {"["}bold]4. THE KITCHEN OR BAR[/bold]
    {"["}check] Accepted
    {"["}check] Accepted with changes: [form]
    {"["}check] Cannot be done, because: [form]
    {"["}check] Delivered

    {"["}bold]5. SIGNATURES[/bold]
    Requester: [signature]
    Chef or Bartender: [signature]

    {"["}italic]The kitchen keeps the order until the plates come back. Thanking the cook is not on the form, but it is expected.[/italic]

graveshift-form-srv-crop-permit-name = Controlled crop permit
graveshift-form-srv-crop-permit-desc = Permission to hand out experimental plants, or to grow poisons on request. Printed by the Botanist.
graveshift-form-srv-crop-permit-content =
    {"["}bold]1. THE BOTANIST[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. WHAT IS ASKED FOR[/bold]
    {"["}check] To hand out experimental plants
    {"["}check] To let plant life grow outside Hydroponics
    {"["}check] To harvest or hand out a plant or fungus poison
    Plant or product: [form]
    For whom, and what for: [form]
    Amount: [form]

    {"["}bold]3. PERMISSION[/bold]
    {"["}italic]Experimental plants are handed out only with the Head of Personnel's permission, except to Medical for chemistry. Plants spreading outside Hydroponics need the Captain or Head of Personnel. Poisons are harvested only when the Captain or Head of Security asks for them.[/italic]
    {"["}check] Approved
    {"["}check] Refused
    Conditions: [form]
    Valid until: [form]
    Head of Personnel or Captain (plants): [signature]
    Captain or Head of Security (poisons): [signature]

    {"["}bold]4. HANDED OVER[/bold]
    Given to: [form]
    Amount and time: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Botanist: [signature]
    Received by: [signature]

    {"["}italic]Hydroponics keeps the original. Dangerous plants stay inside Botany, permit or not.[/italic]

graveshift-form-srv-funeral-name = Funeral and final wishes record
graveshift-form-srv-funeral-desc = A person's wishes for their body and belongings, or the record of a funeral held. Printed by the person whose wishes they are, or by a witness.
graveshift-form-srv-funeral-content =
    {"["}bold]1. WHOSE WISHES[/bold]
    Name: { $name }
    Job: { $job }
    {"["}check] These are my own wishes, written while I can
    {"["}check] This records a funeral already held, for: [form]

    {"["}bold]2. IF I DIE[/bold]
    {"["}check] Try everything to bring me back
    {"["}check] Do not clone me
    {"["}check] My brain may be placed in a cyborg (sign SCI-02 as well)
    {"["}check] Let me rest

    {"["}bold]3. THE BODY[/bold]
    {"["}check] Burial in space
    {"["}check] Cremation
    {"["}check] The morgue, until the shift ends
    {"["}check] Whatever is least trouble
    Words to be said, or not said: [form]

    {"["}bold]4. WHAT I LEAVE BEHIND[/bold]
    My belongings go to: [form]
    A message for those still on shift: [form]

    {"["}bold]5. THE FUNERAL[/bold]
    Held at (place and time): [form]
    Present: [form]

    {"["}bold]6. SIGNATURES[/bold]
    The person, or a witness: [signature]
    Chaplain: [signature]

    {"["}italic]The Chaplain keeps the original. Medical should be told it exists before they need it.[/italic]

graveshift-form-srv-press-access-name = Press access authorisation
graveshift-form-srv-press-access-desc = Lets a Reporter into a named secure area for a stated time and purpose. Printed by the Reporter.
graveshift-form-srv-press-access-content =
    {"["}bold]1. THE REPORTER[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. THE ACCESS[/bold]
    Secure area: [form]
    Purpose of the visit: [form]
    From: [form]
    Until: [form]

    {"["}bold]3. CONDITIONS[/bold]
    {"["}italic]A Reporter asks the Captain or the Head of Staff responsible before entering a secure area, and is let in by that department's own staff.[/italic]
    {"["}check] Escorted at all times by: [form]
    {"["}check] Recording equipment allowed
    {"["}check] Nothing leaves the area
    Not to be shown or reported: [form]

    {"["}bold]4. SIGNATURES[/bold]
    Reporter: [signature]
    Captain or Head of Staff for the area: [signature]

    {"["}italic]The Reporter carries this while inside. It lets you in. It does not make anyone talk to you.[/italic]
