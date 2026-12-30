# SPDX-License-Identifier: AGPL-3.0-or-later

# Engineering forms of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-eng-work-order-name = Work order
graveshift-form-eng-work-order-desc = Asks Engineering for a repair or a build, with place and urgency, and records its completion. Printed by the person asking.
graveshift-form-eng-work-order-content =
    {"["}bold]1. REQUESTED BY[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. THE JOB[/bold]
    Where: [form]
    What is wrong, or what is wanted: [form]
    {"["}check] Repair
    {"["}check] New construction
    {"["}check] Removal
    {"["}check] Inspection

    {"["}bold]3. HOW URGENT[/bold]
    {"["}check] Somebody will die
    {"["}check] A department cannot work
    {"["}check] It can wait its turn
    {"["}check] Whenever there is time
    Hazards the engineer should know about: [form]

    {"["}bold]4. ENGINEERING[/bold]
    Taken by: [form]
    {"["}check] Done
    {"["}check] Made safe, not finished
    {"["}check] Cannot be done, because: [form]
    Materials used: [form]

    {"["}bold]5. SIGNATURES[/bold]
    Requester: [signature]
    Engineer: [signature]

    {"["}italic]Engineering keeps the original. A hull breach does not need a form. It needs an engineer.[/italic]

graveshift-form-eng-building-permit-name = Building permit
graveshift-form-eng-building-permit-desc = The Chief Engineer's permission for a named person to build in, or alter, a named area. Printed by the person who wants to build.
graveshift-form-eng-building-permit-content =
    {"["}bold]1. THE BUILDER[/bold]
    Name: { $name }
    Job: { $job }

    {"["}bold]2. THE PROJECT[/bold]
    Where: [form]
    What will be built or changed: [form]
    Materials, and where they come from: [form]
    {"["}check] Changes walls, floors or windows
    {"["}check] Changes wiring or power
    {"["}check] Changes pipes or air
    {"["}check] Opens the hull to space

    {"["}bold]3. CONDITIONS[/bold]
    {"["}italic]Building permits are granted by the Chief Engineer. Materials must be accounted for and not taken from another department.[/italic]
    {"["}check] The area will be kept safe while work goes on
    {"["}check] Engineering may inspect at any time
    {"["}check] The builder puts right whatever they break
    Valid until: [form]
    Further conditions: [form]

    {"["}bold]4. SIGNATURES[/bold]
    Builder: [signature]
    Chief Engineer: [signature]

    {"["}italic]Keep this permit at the site. The Chief Engineer keeps a copy, and may withdraw it.[/italic]

graveshift-form-eng-condemned-name = Condemned area notice
graveshift-form-eng-condemned-desc = A notice for a door: the area is condemned, why, and who may still enter. Printed by the Chief Engineer.
graveshift-form-eng-condemned-content =
    {"["}bold]1. THIS AREA IS CONDEMNED[/bold]
    Area: [form]
    Since: [form]

    {"["}bold]2. WHY[/bold]
    {"["}italic]The Chief Engineer may condemn an area that is too badly damaged to repair in reasonable time. Engineering blocks it off, and it is announced to the station.[/italic]
    {"["}check] Open to space
    {"["}check] No air, or bad air
    {"["}check] Fire or extreme heat
    {"["}check] Radiation
    {"["}check] Structure unsafe
    Details: [form]

    {"["}bold]3. WHO MAY ENTER[/bold]
    {"["}check] Nobody
    {"["}check] Engineering only
    {"["}check] These people only: [form]
    Protection needed: [form]

    {"["}bold]4. STATUS[/bold]
    {"["}check] Blocked off
    {"["}check] Announced to the station
    Repair expected: [form]
    {"["}check] Reopened (time and name): [form]

    {"["}bold]5. ISSUED BY[/bold]
    Name: { $name }
    Job: { $job }
    Chief Engineer: [signature]

    {"["}italic]Fix this to every door into the area. What is behind it will still be there after the shift.[/italic]

graveshift-form-eng-engine-log-name = Engine inspection log
graveshift-form-eng-engine-log-desc = A list of engine checks, one line every thirty minutes: time, state, fuel, initials. Printed by the engineer who opens the log.
graveshift-form-eng-engine-log-content =
    {"["}bold]1. THE ENGINE[/bold]
    Engine: [form]
    Log opened by: { $name }, { $job }

    {"["}bold]2. INSPECTIONS[/bold]
    {"["}italic]Every running engine is checked at least once every thirty minutes, for safety and for fuel. One line per check: time, state, fuel, initials.[/italic]
    1. [form]
    2. [form]
    3. [form]
    4. [form]
    5. [form]
    6. [form]
    7. [form]
    8. [form]

    {"["}bold]3. FAULTS AND REPAIRS[/bold]
    What went wrong, and what was done: [form]
    {"["}check] Reported to the Chief Engineer

    {"["}bold]4. SIGNED[/bold]
    Engineer on watch: [signature]
    Relieved by: [signature]

    {"["}italic]Leave the log at the engine. An engine nobody has looked at is not a safe engine, only a quiet one.[/italic]
