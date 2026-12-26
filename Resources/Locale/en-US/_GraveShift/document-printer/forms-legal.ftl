# SPDX-License-Identifier: AGPL-3.0-or-later

# Legal forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-law-witness-statement-name = Witness statement
graveshift-form-law-witness-statement-desc = One witness's account of what they saw, in their own words. Printed by the witness.
graveshift-form-law-witness-statement-content =
    {"["}bold]1. THE WITNESS[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. WHAT THIS IS ABOUT[/bold]
    Incident, place and time: [form]
    {"["}check] I saw it myself
    {"["}check] I heard it myself
    {"["}check] I was told about it by: [form]

    {"["}bold]3. STATEMENT[/bold]
    {"["}italic]In the witness's own words. Whoever takes the statement writes down what is said, not what they think was meant.[/italic]
    {"["}form]
    Others who were there: [form]

    {"["}bold]4. DECLARATION[/bold]
    {"["}check] This is true as far as I know
    {"["}check] Nobody told me what to say

    {"["}bold]5. SIGNATURES[/bold]
    Witness: [signature]
    Taken by: [signature]

    {"["}italic]Security keeps the original with the case. The witness may keep a copy.[/italic]

graveshift-form-law-representation-name = Request for legal representation
graveshift-form-law-representation-desc = A detained person's request for a lawyer, with the time it was made and who was told. Printed by, or for, the detained person.
graveshift-form-law-representation-content =
    {"["}bold]1. THE DETAINED[/bold]
    Name: { $name }
    Job: { $job }
    Held at: [form]
    Held since: [form]

    {"["}bold]2. THE REQUEST[/bold]
    {"["}italic]A prisoner must be given access to legal counsel during an interrogation, if they ask for it and counsel is available.[/italic]
    {"["}check] I ask for a lawyer
    {"["}check] I ask for this person to speak for me: [form]
    {"["}check] I will say nothing more until they arrive

    {"["}bold]3. WHO WAS TOLD[/bold]
    Request made at (time): [form]
    Officer who received it: [form]
    {"["}check] A lawyer has been called
    {"["}check] No lawyer is available, and the detained has been told so
    Lawyer arrived at (time): [form]

    {"["}bold]4. SIGNATURES[/bold]
    Detained: [signature]
    Officer: [signature]
    Lawyer: [signature]

    {"["}italic]This stays with the arrest record (SEC-02). The lawyer gets a copy.[/italic]

graveshift-form-law-sentence-review-name = Sentence review request
graveshift-form-law-sentence-review-desc = Asks the Warden, Head of Security or Captain to look again at a sentence, with the grounds. Printed by the detained person or their lawyer.
graveshift-form-law-sentence-review-content =
    {"["}bold]1. THE SENTENCE[/bold]
    Detained: [form]
    Charges and time given: [form]
    Sentenced by: [form]
    {"["}check] Timed sentence
    {"["}check] Permanent confinement

    {"["}bold]2. WHO ASKS[/bold]
    Name: { $name }
    Job: { $job }
    {"["}check] I am the detained
    {"["}check] I speak for the detained

    {"["}bold]3. GROUNDS[/bold]
    {"["}italic]Sentencing belongs to the Warden, then the Head of Security, then the highest-ranking member of Command. Ask one of them who did not pass this sentence, if there is one.[/italic]
    {"["}check] The charge does not fit what happened
    {"["}check] The time is longer than the law allows
    {"["}check] New evidence or a new witness
    {"["}check] The detained was not treated as the law requires
    Explain: [form]

    {"["}bold]4. THE REVIEW[/bold]
    {"["}check] Sentence upheld
    {"["}check] Sentence reduced to: [form]
    {"["}check] Charges dropped, release at once
    Reasons: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Asked by: [signature]
    Reviewed by: [signature]

    {"["}italic]The Warden keeps the original with the arrest record. Asking for a review does not stop the timer.[/italic]

graveshift-form-law-agreement-name = Crew agreement
graveshift-form-law-agreement-desc = A plain contract between two parties: what each promises, until when, and who witnessed it. Printed by the first party.
graveshift-form-law-agreement-content =
    {"["}bold]1. THE PARTIES[/bold]
    First party: { $name }, { $job }
    Second party: [form]

    {"["}bold]2. THE AGREEMENT[/bold]
    The first party will: [form]
    The second party will: [form]
    In force until: [form]

    {"["}bold]3. IF IT IS BROKEN[/bold]
    {"["}italic]Nothing written here can make a crime legal or set aside an order from Command.[/italic]
    What the other party may then do or claim: [form]

    {"["}bold]4. DECLARATION[/bold]
    {"["}check] Both parties have read every line
    {"["}check] Nobody was forced or threatened into this
    {"["}check] Each party has a copy

    {"["}bold]5. SIGNATURES[/bold]
    First party: [signature]
    Second party: [signature]
    Witness: [signature]

    {"["}italic]Each party keeps a copy. A lawyer or the Head of Personnel may hold a third, if you trust them.[/italic]
