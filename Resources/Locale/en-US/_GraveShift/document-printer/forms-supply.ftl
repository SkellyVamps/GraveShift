# SPDX-License-Identifier: AGPL-3.0-or-later

# Supply forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-sup-requisition-name = Requisition slip
graveshift-form-sup-requisition-desc = Asks Cargo to order something for a department, with the reason and the Head of Staff's approval. Printed by the person asking.
graveshift-form-sup-requisition-content =
    {"["}bold]1. REQUESTED BY[/bold]
    Name: { $name }
    Job: { $job }
    Department it is for: [form]

    {"["}bold]2. THE ORDER[/bold]
    Item and quantity: [form]
    Item and quantity: [form]
    Item and quantity: [form]
    Reason: [form]
    Deliver to: [form]

    {"["}bold]3. HEAD OF STAFF[/bold]
    {"["}italic]An order for something outside your own department needs the Quartermaster's permission, and the Quartermaster may ask for your Head of Staff's stamp first.[/italic]
    {"["}check] Approved
    {"["}check] Refused
    Head of Staff: [signature]

    {"["}bold]4. CARGO[/bold]
    {"["}check] The requester's ID and reason were checked
    {"["}check] Ordered
    {"["}check] Delivered
    {"["}check] Refused, because: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Requester: [signature]
    Quartermaster: [signature]
    Received by: [signature]

    {"["}italic]Cargo keeps a copy until the order is finished. Security gear and engine crates take form SUP-02 as well.[/italic]

graveshift-form-sup-restricted-order-name = Restricted order authorisation
graveshift-form-sup-restricted-order-desc = Approval for an order Cargo may not place on its own word, such as security gear or an engine crate. Printed by the person asking for the order.
graveshift-form-sup-restricted-order-content =
    {"["}bold]1. THE ORDER[/bold]
    Crate or item: [form]
    Quantity: [form]
    For: [form]
    Reason: [form]

    {"["}bold]2. WHAT KIND OF ORDER[/bold]
    {"["}italic]Security equipment needs the express permission of the Head of Security or Captain. A Supermatter crate needs the Chief Engineer's. In an extreme emergency security gear may be ordered at once, and goes straight to Security.[/italic]
    {"["}check] Security equipment or gear
    {"["}check] Supermatter crate
    {"["}check] Other restricted crate: [form]
    {"["}check] Extreme emergency, ordered before approval

    {"["}bold]3. APPROVAL[/bold]
    {"["}check] Approved
    {"["}check] Refused
    Head of Security or Captain (security gear): [signature]
    Chief Engineer (Supermatter crate): [signature]

    {"["}bold]4. HANDLING[/bold]
    {"["}italic]Cargo Technicians are not permitted to handle restricted crates, meaning crates for Security or Command.[/italic]
    {"["}check] Ordered
    {"["}check] Delivered unopened to: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Requested by: { $name }, { $job }
    Quartermaster: [signature]
    Received by: [signature]

    {"["}italic]Cargo keeps the original until the crate is delivered, and for as long afterwards as it wants to stay out of the brig.[/italic]

graveshift-form-sup-salvage-log-name = Salvage expedition log
graveshift-form-sup-salvage-log-desc = Who went out, where to, when they are due back and what they brought home. Printed by the salvage lead.
graveshift-form-sup-salvage-log-content =
    {"["}bold]1. THE EXPEDITION[/bold]
    Destination: [form]
    Led by: { $name }, { $job }
    Others going: [form]
    Left at: [form]
    Due back by: [form]

    {"["}bold]2. BEFORE LEAVING[/bold]
    {"["}italic]The Quartermaster carries a handheld radio to stay in touch with Salvage. Take one too.[/italic]
    {"["}check] Radio checked with the Quartermaster
    {"["}check] Suits, air and jetpacks checked
    {"["}check] Medical supplies aboard
    {"["}check] Somebody on the station knows the destination

    {"["}bold]3. WHAT WAS FOUND[/bold]
    Hazards met: [form]
    Brought home: [form]
    Left behind, and why: [form]
    {"["}check] Weapons found were declared (they are for self-defence only)
    {"["}check] Contraband found was handed to Security

    {"["}bold]4. BACK ABOARD[/bold]
    Returned at: [form]
    {"["}check] Everybody who left came back
    Missing or hurt: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Salvage lead: [signature]
    Quartermaster: [signature]

    {"["}italic]Cargo keeps the original. If nobody has signed by the time written in section 1, start looking.[/italic]
