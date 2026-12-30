# SPDX-License-Identifier: AGPL-3.0-or-later

# Shared by every form of the document printer.
# Every form receives: $station $date $time $shift $alert $name $job $code $title $accent
# A line of a multi-line message cannot begin with "[", so a line that starts with a tag is written {"["}tag].

graveshift-form-letterhead =
    {"["}color={ $accent }][bold]{ $station }[/bold][/color]
    {"["}head=2]{ $title }[/head]
    {"["}mono]Form { $code }  /  Shift { $shift }  /  { $date }  /  { $time }[/mono]
    {"["}color={ $accent }]────────────────────────────[/color]

graveshift-form-footer =
    {"["}color={ $accent }]────────────────────────────[/color]
    {"["}italic]A form is only paper until somebody signs it. Keep the lights on.[/italic]

# Department tabs: name and the prefix of form numbers.
graveshift-form-category-general = General
graveshift-form-category-general-code = GEN
graveshift-form-category-command = Command
graveshift-form-category-command-code = CMD
graveshift-form-category-personnel = Personnel
graveshift-form-category-personnel-code = PER
graveshift-form-category-legal = Legal
graveshift-form-category-legal-code = LAW
graveshift-form-category-security = Security
graveshift-form-category-security-code = SEC
graveshift-form-category-medical = Medical
graveshift-form-category-medical-code = MED
graveshift-form-category-science = Science
graveshift-form-category-science-code = SCI
graveshift-form-category-engineering = Engineering
graveshift-form-category-engineering-code = ENG
graveshift-form-category-supply = Supply
graveshift-form-category-supply-code = SUP
graveshift-form-category-service = Service
graveshift-form-category-service-code = SRV
