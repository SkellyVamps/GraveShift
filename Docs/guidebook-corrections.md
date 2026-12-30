# Guidebook corrections, 2026-12-24

The owner asked for the outdated places in the guidebook to be corrected to match the game (players study from it for
the department exams), and decided that a search on green alert without suspicion needs a signed and stamped warrant from
the Captain or Head of Personnel. Texts below are summaries, not quotes.

**Status:** in the game files since 2026-12-24.

| File | Before | Now |
|---|---|---|
| `SearchesSOP.xml` | 1: green search requires probable cause and/or approval from the Captain and/or HoS. Box: verbal or radio approval is enough. | 1: requires probable cause or a signed and stamped warrant from the Captain or Head of Personnel. Box: without probable cause, verbal or radio permission is not enough. |
| `GreenAlertSOP.xml` | Random searches need express permission from the HoS or Captain. Searches of a person or department need a warrant from the Captain or HoP. | Random searches need a signed and stamped warrant from the Captain or HoP, and reasonable-suspicion searches stay permitted. The second sentence now applies to searches without reasonable suspicion. |
| `OfficerCadetSOP.xml` | Further searches require a warrant from the Captain and/or Head of Security. | Further searches require a signed and stamped warrant from the Captain or Head of Personnel. |
| `SpaceLaw.xml` | A crewmate may decline any search without a warrant on green. | May decline unless there is reasonable suspicion of a crime. Without it, a green search needs a warrant signed and stamped by the Captain or HoP. |
| `forms-security.ftl` | Search warrant: probable cause or approval of the Captain or HoS. Signature: Captain or Head of Security. | A search without reasonable suspicion needs a warrant signed and stamped by the Captain or HoP. Signature: Captain or Head of Personnel (implant search: Captain or Head of Security). |
| `CriminalRecords.xml` | Statuses None, Wanted, Detained; reason asked for Wanted; filter for wanted, detained, paroled; 'status to arrested'. | All 12 statuses; reason asked for Suspect, Wanted, Hostile, Search, Dangerous, Demote; filter by a chosen status; 'status to Detained'. |
| `ExecutionSOP.xml` | 1: set status to *Execute* and enter crimes. Box: 'set it as before'. | 1: enter crimes into the sec record. Box: 'enter them as before'. Numbering unchanged. |
| `HeadOfSecuritySOP.xml` | Locker equipment, including their submachine gun. | Locker equipment, and their submachine gun if they have one. |
| `DeltaAlertSOP.xml` | Called by: anyone with Command access at a Communications Console, Malfunctioning AI Units, the Supermatter delaminating, or a nuclear device. | Set automatically, not from a Communications Console. Triggers include the Supermatter delaminating or a nuclear device activating on board. |
| `AlertLevelsSOP.xml` | No Amber Alert; no Omicron link. | Amber box with the in-game announcement and how it unlocks; Omicron link added. |
| `SupermatterDelam.xml` | Set the alert to Delta and call the evacuation shuttle. | Call the evacuation shuttle. Crew cannot select Delta; the alert level is set automatically when delamination begins. |
| `SingularityTeslaEngine.xml` | The PA will not function if you do not scan it. | The control computer detects parts on its own; Scan Parts is a backup. |
| `Atmospherics.xml` | 78% N2 and 22% O2 | 79% N2 and 21% O2 |
| `AtmosphericUpsets.xml` | 78% nitrogen, 22% oxygen | 79% nitrogen, 21% oxygen |
| `AirScrubber.xml` | Scrubs all gasses except Nitrogen and Oxygen. | Except Nitrogen, Oxygen and Pluoxium. |
| `Power.xml` | [Antimatter Engine], or [link "AME."] | [Antimatter Engine], or AME. |
| `InspectingPower.xml` | If it is zero with the generator load below the total network load | If the total battery usage is zero while the total generator output is below the total network load |
| `AtmosTechSOP.xml` | Central Alarms Computer | Atmospheric Alerts Computer |
| `QuartermasterSOP.xml` | 9 rules, including 3 (hack the Autolathe) and 6 (Supermatter Crate needs the Chief Engineer). | Both removed; rules renumbered 1-7. |
| `forms-supply.ftl` | SUP-02 had a Supermatter crate sentence, checkbox and CE signature; SUP-01 and SUP-02 mentioned engine crates. | Those items removed. |
| `CargoSOP.xml` | Three jobs linked. | Shaft Miner link added. |
| `CargoTechSOP.xml` | Order Forms produced by the Requests Console | requisition slip handed to Cargo |
| `SalvageSpecialistSOP.xml` | Ore Silo | Material Silo (Ore Silo) |
| `ShaftMinerSOP.xml` | Ore Silo; 'not permitted to any of the ... locker equipment' | Material Silo (Ore Silo); 'not permitted to use any of ...' |
| `Cargo.xml` | Technicians and Salvage Specialists; carry spesos back to the Cargo Request Computer. | Adds Shaft Miners; spesos are credited to the station on sale. |
| `Salvage.xml` | Nitrogen or Oxygen; up to two unique PKA upgrades from three. | Adds Plasma for plasmamen; up to four modkits, such as Damage, Fire Rate, Range, Space. |
| `medicine.ftl` | Mannitol: 'Efficiently restores brain damage.' | 'Used to make other medicines. It does not repair brain damage.' with a GraveShift comment on the line above. |
| `ChemistSOP.xml` | #3 names Life, Lazarus and Sanguine Reagent; #5 Osseous and Sanguine; #6 includes Brain damage; garbled box. | Those reagents and Brain removed; box reads 'Failure to follow this Guideline, or to attempt to follow it, within thirty (30) minutes'. |
| `DoctorInternSOP.xml` | #7: Biomass, Osseous Reagent and Sanguine Reagent. | #7: Biomass. |
| `Medicalpatches.xml` | Basic, rapid, therapeutic 40u; large 60u with 15% (10u). | 20u; large 40u with 10% (4u). |
| `PartManipulation.xml` | Medical Biofabricator board in the CMO locker | flatpack |
| `OrganManipulation.xml` | Medical Biofabricator board | flatpack |
| `Medical.xml` | Interns, Doctors, Paramedics, Chemists | Adds Psychologists and Virologists. |
| `MedicalDoctor.xml` | Revive under 200 total damage. | Under 200 total damage to the head, chest and groin. |
| `Science.xml` | Two staff roles; 75% of a tier opens the next; tier 3 locks out other tier 3s. | Adds Roboticists; linked prerequisites plus points; no tier 3 lockout. |
| `Technologies.xml` | a cost and a tier requirement | a cost and a tier, and some require other technologies first |
| `Robotics.xml` | steel, plastic or glass | such as steel, plastic, glass, gold, silver or plasma |
| `Xenobiology.xml` | Tamed slimes won't latch onto you unless very hungry. | A tamed baby slime won't latch onto its tamer, a grown one still can. |
| `ResearchDirectorSOP.xml` | Red 2: Protolathe weapon; Red 3: 'outside of Security'. | Science Techfab; 'outside of Science'. |
| `ScientistSOP.xml` | Green 1 names Toxin bombs with an exception box; Blue 4 about Toxin bombs. | Toxin bomb text and Blue 4 (the last rule) removed. |
| `RoboticistSOP.xml` | Green 1-4 and Blue 1-2, including two combat mech rules. | Mech rules and their boxes removed; Green 1-3; Blue 1 carries over 1, 2 and 3. |

## Rules that contradicted each other (decided by the owner, 2026-12-24)

- **Implant search warrant:** the Captain or Head of Security signs it. Ordinary searches need the Captain or Head of
  Personnel. The Searches page now says the two differ.
- **Processing time without evidence:** 10 minutes, and 5 on blue alert or higher (Punishments and Detective pages).
- **Permanent brig:** sentences are cut to 10 minutes, but charges that add up to more than 20 minutes before that cut may
  mean the permanent brig (all three Space Law pages).
- **Refusing a legal search:** Failure to Comply at any alert level (Searches page; Space Law already said so).
- **Grenades made by scientists on red alert:** allowed outside Science with a reason, as on blue.
- **Research Director on red alert:** harmful chemicals stay in Science, except when they are for Security.

## Also removed

- The document printer's "Combat mech authorisation" form (SCI-03), at the owner's request: crew cannot build combat mechs
  any more. The printer now has 47 forms.

## Left as they are

- The Head of Security's energy gun rules: the locker does not hold those guns, but the rules are weapon permissions.
- Internal bleeding in the Doctor page; the malfunctioning AI parts of the Delta Alert page; Geneticists in two pages.
- The Searches page tells officers to set the status "Released"; the console calls it Discharged.
- Some links on the alert level page may not work (ids with a space); not tried in the game.
