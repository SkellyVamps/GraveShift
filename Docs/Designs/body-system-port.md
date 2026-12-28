# Moving to official's body system: design

Written 2026-12-26 from a study of our code, official's `master` and Goob's. The owner chose "Move everything" for the body system.
Goob's surgery, wounds and limbs are kept and rebuilt on official's storage and looks.

**Status:** design only. Nothing here was built or run when it was written. "UNTESTED" marks judgement. Section 1 compares two
drafts that were judged against each other; "First" and "Second" are those drafts.

**Owner's answers so far**

- Move everything (2026-12-26). Characters blink. The 5-second healing pause is for every species and for playable creatures.
- Saved characters (2026-12-26): there is no active database. We make our own test database, test the update on it and write the
  results down in `Docs/upstream-sync-review.md`. No copy of a real database is needed, and the looks switch doesn't wait for one.
- Vulpkanin come after the body system.
- Marking limits (2026-12-26): where one body area holds several of today's types, the old limits are added together.
- Official's marking window replaces today's in the character editor. The height and width sliders and the bark and voice choices stay.
- Ears and an appendix are added as organs, as in official's bodies. They exist and drop when somebody is gibbed, but do nothing else
  for now. This goes against the design's recommendation; add them in stage 5 with the new body lists, and let the recorded body lists
  of stage 0 change by exactly these two organs in stage 6.
- Random markings only come with the random button in the character editor: at most one for each body area, with a chance of 30 percent
  (2026-12-27; official's 60 percent for each free place would give a human about 97 with our limits).
  Random crew, ghost roles and scrambled DNA stay without.
- For stage 8 (2026-12-27):
  - Someone who loses the eyes organ loses the eyes in the picture too, as in official.
  - Slime people, Diona, Yowies and banana people keep eyes that are only a picture on the head.
  - Zombies get official's look: markings on the tail, the sides and top of the head and the snout take the zombie colour too.
  - The magic mirror applies everything in one go as in official: 7 seconds on somebody else, a third of it on oneself.
  - Hair and beard are chosen in official's marking window. The hair section with its tiles, its preview and "beard matches hair" goes.
  - Markings on layers that never show on a species (21 pairs of species and layer) are no longer offered. Saved characters look as before.
  - Markings of which only a part is missing (the 16 pairs below) are drawn completely, also on saved characters: the parts on `TailBehind`
    and `TailOversuit` of Chitinid, Feroxi, Harpy, IPC, Resomi, Rodentia, Shadowkin and Vulpkanin. They stay offered.

## 1. Verdict on the two designs

Both agree on the core, and it holds: official's flat container `body_organs` becomes the only storage. Limbs are official organs that also carry Goob's parts. `SharedBodySystem` stays as a facade with today's function names and events. Severed limbs stay single items.

| Point | Taken from | Reason, checked in code |
|---|---|---|
| Goob's own fields | Second (own component) | Official's `BodySystem` subscribes to `BodyComponent` for ComponentInit, container insert and remove, CanDragEvent, ApplyMetabolicMultiplierEvent and TryVomitEvent. Ours subscribe to the same pairs. The engine throws "Duplicate Subscriptions". Extra fields on official's class (the first of two drafts) don't solve this |
| When a new body is ready | Second | Goob's component listens to MapInitEvent with `after: InitialBodySystem`. No official file changes |
| Medicine | First | Goob's metabolizer works per organ with groups, a random order and a cap. Nine C# files name it, one of them a test. Keeping it needs no hook in official's code and no change to about 418 reagent entries |
| Marking file format as its own early stage | Second | It takes about 4,016 entries out of the one big looks stage |
| Reading looks through functions before the switch | First | 143 C# files name `HumanoidAppearanceComponent` |
| Tail layers | Second (torso), with one extra rule | See section 6 |
| Copy of the old looks | First (column) | `SaveCharacterSlotAsync` updates the existing row in place, so a column survives saves and goes when the character is deleted |

Claims that were wrong:
- "Adding a groin in our own file gives legs two parents." No. `InitialBody.Relationships` has no AlwaysPushInheritance, so a child entry replaces the parent's list.
- "Surgery leaves the hand on the arm." No. `AmputateWoundableSafely` always takes child limbs off first. Only direct `DetachPart` callers (autosurgeon, corpse eating) can carry children along.

Better than both: the engine supports partial prototypes (`!Partial`, `!Clear`, `!CombineIndex`), so changes to official YAML entries can sit in our own files. The release notes say the linter supports them. Proven in stage 5: they work in the game and in the linter. The rules are at the top of `Resources/Prototypes/_GraveShift/Partial/voice_radio.yml`.

## 2. Types

- Official `BodyComponent`, `OrganComponent`, `BodySystem`, `OrganRelationSystem`, `InitialBodySystem` and `HandOrganSystem` are taken unedited.
- `SurgicalBodyComponent` (new): RootPart, LegEntities, RequiredLegs, GibSound, BodyType, ThermalVisibility, HealAt.
- `SurgicalOrganComponent`: today's Goob `OrganComponent`, renamed, on INTERNAL organs only. "All organs" loops then can't pick up a limb, and the compiler shows each place to change. It also protects checks such as CyberneticsSystem's "is this an organ, else is it a limb", which would silently take the wrong branch once limbs are official organs.
- `BodyPart`, `Woundable`, `Nerve`, the bone and wound containers and the chest cavity slot stay on the limb.
- Our server and client `BodySystem` classes are renamed. `SharedBodySystem` keeps its name.
- `HumanoidVisualLayers` gains official's TailOverlay and Overlay. Ours (Wings, Face, Groin, TailBehind, TailBehindBackpack, TailOversuit) go last. Characters store marking names, not these numbers.

## 3. Body layout

- Tree: Torso > Head, both Arms, Groin, Heart, Lungs. Groin > both Legs, Stomach, Liver, Kidneys, Butt. Head > Brain, Eyes, Tongue. Arm > Hand. Leg > Foot.
- Our own categories: Groin, Butt, Tail, Core, Posbrain, Pump, Battery, second stomach and brain, the xenomorph organs, one per augment slot, and numbered ones for Drone's repeated arms.
- `BodyPart.Children` and `BodyPart.Organs` stay as the list of what a limb MAY hold. A slot is taken when a related child carries that slot name. Surgery and antagonists that add slots keep their calls.
- The facade lists limbs in the order of `BodyPart.Children`. Official keeps children in an unordered set, and today's order decides damage rounding and every "first" pick.

## 4. Attach, detach, first spawn

First spawn: official inserts everything, then relates it. The facade only notes parts until its own MapInit runs. It then walks from the root once, sets Goob's Body fields, links wounds and raises Goob's events, parent before child.

Attach:
1. Check slot, type and symmetry as today.
2. `Relate`.
3. Insert the limb, then what it carries. Undo everything if one insert fails.
4. Set the Body fields, wound links, legs and speed.
5. Raise the events in today's order.

Official raises its insert event BEFORE it sets `organ.Body`, so the facade uses the event's target.

Detach: raise Goob's removal events, unlink wounds, `Orphan` the limb only, take the limb and its descendants out, and put the descendants into a container `severed_limb` on the limb. Relations below the limb stay, so surgery on a severed head works. Official's `DetachableOrganSystem` isn't used, because it wraps the limb in a second body.

Wound links: today `WoundSystem.Wounding.cs` makes them when a limb enters its PARENT LIMB's container. In a flat body that never fires, and nothing would crash. Stage 1 moves this into one method that the facade calls. `OnBodyPartInserted` also gives up everything except its chest cavity branch.

Client: the facade does nothing while the engine applies server state.

## 5. Hands and gibbing

- Official's `HandOrganSystem` becomes the only code that adds and removes hands. Goob's code in both `HandsSystem` files is deleted in the same change.
- Extra hands get their own hand ID before insertion.
- Held items must fall before the hand is gone.
- Today a hand still on its arm isn't added or removed when the arm moves through a direct attach or detach, because only the arm raises an event. The new path handles this. It's a small repair to record.
- A cybernetic arm hit by an EMP doesn't lose its hand today: `BodyPartEnableChangedEvent` has no listener, and nothing raises the enabled and disabled events that the hands listen for. The port keeps that.
- Gibbing: `GibBody` keeps its options, works on a copied list and empties the body. `GibbableOrgan` also goes on limbs and organs, so future official callers drop them too. Nothing drops twice, because the second path finds an empty body.

## 6. Looks

- Each limb gets `VisualOrgan` and `VisualOrganMarkings`. The look stays on the limb, so it leaves and returns with it.
- `HumanoidAppearanceSystem` stays as a facade. A reduced Goob component keeps size, bark, custom base layers and shader. The height and width code stays. It changes only the hitbox, here and in Goob, not how big somebody looks.
- Exactly one organ owns each layer. Official throws an error on two owners and silently drops markings with none. Wings, Special and all tail layers belong to the Torso, Face to the Head, Groin to the Groin.
- Why tails belong to the torso: official's torso entry already lists Tail in a set that only adds on inheritance, and official's saved and exported format files tails there. Today losing the groin hides the tail, so a small Goob rule hides tail layers while the groin is missing.
- `MarkingLayerData` gets two optional fields, `Layer` and `ColorLink`. `MarkingPrototype` keeps `Wagging`. One marked line in the client's `VisualBodySystem` sends markings that use them to Goob's drawing. Layer names stay `{marking}-{state}`, as in both systems.
- Prosthetics and special limbs carry a component that restores their own colour, because official tints every organ with skin colour.
- Base pictures come from the SPECIES sprite set, not from the limb item. The study found 39 of 352 limbs where they differ. BananaMen need their own limb prototypes.
- An IPC's visible body IS its required markings, so limits must never remove them.
- Limits: each layer gets the sum of today's category limits that can reach it, and stays unlimited where a category is unlimited today.

## 7. Data conversion

- A tool in `Tools/_GraveShift`, repeatable, edits text and keeps comments and licence headers.
- Limb and organ names (HeadHuman, OrganHumanBrain and so on) stay. 38 map files hold loose limbs or organs. My search found no map storing our Body, Organ, BodyPart or HumanoidAppearance component, and no file under Resources naming the old containers. No map is edited.
- Official's limb bases become parents of our limbs. Internal organs keep our definitions, because official's metabolizer blocks don't fit Goob's.
- By hand: Drone, "hand 1", box and right-arm root bodies, borgs, mobs with a Body but no body prototype, two gauze markings with two body parts, and three markings whose layering names a missing picture.

## 8. Future merges

Official's body C# stays unedited except: the layer list, two marking fields, one drawing line, the beard fix, and the size, bark and voice fields that are already ours. Lasting differences: Goob's metabolizer, the groin, severed limbs as items. A test fails if a species lacks a groin, a layer has no owner or two, a limb lacks Goob's parts, or no organ in the game can process a reagent.

## 9. Size

Stages 0 to 5 are small to medium and go out one by one. Stages 6 and 8 are very large, and each goes out as one piece. `SaveLoadReparentTest` reads nested containers directly and must be rewritten for the flat layout: every limb and organ keeps its body, parent and slot after save and load, plus wound links. That checks more than today.

## 10. How each feature survives

- **Wounds, bleeding and healing:** The components and the wound container stay on the limb. Links between parent and child limbs are made by the facade instead of by nested containers. Tests from stage 0 cover them.
- **Aiming at 11 body parts:** Aiming uses body part type and side, which don't change. The groin is an organ of our own on every body that has one today.
- **Severing and reattaching:** The same amputation code and rules; only the final container step changes. The limb stays one item, and what it carries waits in a container on the limb.
- **Surgery:** Surgery keeps calling AttachPart, InsertOrgan, RemoveOrgan and the calls that add slots. The one surgery condition that reads a body prototype is moved to the new body list.
- **Bones:** The bone stays in its container inside the limb. The bone alert is updated when the facade links or unlinks limbs.
- **Pain and nerves:** They keep listening to Goob's limb added and removed events, raised for the same limbs and in the same order as today.
- **Consciousness and death by missing parts:** They listen to the same limb and organ events. Because a new body is assembled in a different order, the facade raises them once after the body is complete.
- **Tourniquets:** They act on the limb and its wounds, which don't change. A test is written first.
- **Armour per body part:** Coverage uses body part type and side, unchanged. A test records the damage for each part first.
- **Prosthetics and cybernetics:** They stay limbs with the same names. A small component restores their colour after official's skin tint. Reaction to EMPs stays as it is today.
- **Augments:** They stay internal organs with the same events and get a category per slot. The augment tool panel must stop assuming that the augment sits inside the limb entity.
- **Health doll and health analyzer:** They get the same limb list from the facade. The analyzer's two direct container reads are replaced in stage 1.
- **Organ damage and transplants:** All of Goob's organ values move unchanged into the renamed component.
- **Antagonists that use limbs or organs:** Slasher, Devil, Heretic, Changeling, xenomorph larvae, Wizard, slimes and others call facade functions that keep their names. Heretic's replacement stomach stays inside the same lookup function.
- **Hands and held items:** Official's hand organ replaces Goob's hand code in one step. Extra hands get their own IDs, and items drop first.
- **Legs and speed:** The leg list and the required number of legs move to Goob's own body component and are updated on attach and detach.
- **Gibbing:** The repairs already agreed come first. After that, one copied list of limbs and organs is dropped, so nothing falls twice or goes missing.
- **Chest cavity items, larva bursting, slime regrowth, nymphs:** The cavity slot stays on the limb. Regrowth reads the new body list. Nymphs use the same organ removed event.
- **Height and width sliders:** They scale the whole character and don't depend on organs. Database columns and limits per species stay.
- **All markings:** No marking name changes. The files are converted in their own stage, and a test proves that everything allowed before is allowed after, for every species and sex.
- **Tails behind and in front, linked colours, glowing markings, wagging:** Each picture of a marking can name its own layer and the picture it takes its colour from. Glow uses official's field for each picture. Wagging swaps the marking through the facade.
- **Looks on loose limbs, second skin, Hulk and zombie colours:** The look is stored on the limb and drawn on the item too. Special base layers stay in Goob's reduced component.
- **Fitted clothing and displacement:** Marking displacement moves to the organ. Clothing and held items keep theirs.
- **Cloning, mirrors, disguises, holograms:** They use the appearance facade. Direct reads of the old component are replaced by functions before the switch.
- **Medicine strength and speed:** Goob's metabolizer, stomach, lungs and reagent files stay. Recorded numbers are compared after the switch.
- **Voices, barks and character voice:** Their fields and database columns are not touched.

## 11. Stages

**Done:** 0 to 9, and the clean-up of stage 10 (2026-12-28). The merge of newer official commits is left. Vulpkanin have official's body since the same day, see below. Stage 8 was built in two halves, looks on the organs (8a) and saved characters with all windows (8b), which
go out as one change. What they taught:

- Attaching checks the kind of limb but not the side today. The new attach code must check the side too.
- A loaded body has no wound links, damage or blood today, so the rewritten `SaveLoadReparentTest` can't compare them with today.
  Wound links after loading are a new requirement.
- The only places in the tests that read inner fields are `BodyLayoutAccess`, `LimbTestAccess`, `LooksAccess`, `CharacterLooks` and
  `MedicinePatients`, apart from a few reads of limb, organ, wound and bone components in the tests themselves.
- Wounds are linked and unlinked by `WoundSystem.AddWoundableToParent` and `RemoveWoundableFromParent`. `SharedBodySystem` calls them
  from its container event handlers, not from attach and detach: only those also cover spawning, map load, deletion and the client.
- For stage 6: `EyesSystem.OnEyesRemoved` does nothing today, because the eyes no longer know their body by then; it could start to
  act. `XenomorphLarvaSystem` takes the larva out of whatever holds it. The slot in the limb added and removed events is the hand
  name and must keep its value. A limb put into the chest is linked to it as a wound child.
- For stage 8: the second skin, hulk, zombie and wizard mirror change looks without sending them and send the component themselves,
  so the functions must then send the organs. The changeling and the Obra Dinn clock keep a copy of
  the organs' looks.

From stage 2 (names):

- Limbs must never get `SurgicalOrganComponent`. Many checks ask "is it an organ, else is it a limb": both EMP handlers,
  `CyberneticsSystem`, `EatCorpseSystem`, the flesh heretic's multiplier, the container handlers of `SharedBodySystem`, the cavity
  surgery, `GoobInventorySystem`, the mechanism commands and five lists in the data. Keep all of them
  on our component. Official's `bounties.yml` names `Organ` as a component: don't take that line, or limbs count as organs.
- Two classes can't both be `BodyComponent`, so official's comes in when ours goes (stage 6). Official's files under
  `Resources/Prototypes/Body` use the IDs of most of our organs and of 13 player mobs. `Body/Animals/dishes.yml` exists in both.
  Leave official's `Metabolism` folder out: ours stays.
- `SharedBodySystem` adds `SurgicalBody` when a `Body` starts, an event that official's `BodySystem` listens to as well. Move it to
  the prototypes and the map start in stage 6. The root limb field was left for stage 6 too.

From stage 5 (new body lists, the prepared part):

- `Resources/Prototypes/_GraveShift/Body/body_layouts.yml` holds the 74 bodies in official's shape (`organs`, `relationships`) with
  our slots and sides. Since stage 6 it is the source, see below.
- Ears go into the head and the appendix into the groin, for the eight bodies that official gives them to. **Owner's decision,
  2026-12-27:** species that official lacks get the ones that are already made for them here, too: Synth and Shadowkin get ears and
  an appendix, Abductor, Felinid and IPC get ears. They do nothing yet. This is part of stage 6, in the same step as the eight
  species of official.
- Our organs, limbs, 13 player mobs and marking groups stay in stage 6. Official's species files name looks components that only
  come in stage 8, so which of them to take is decided there. Stage 6 adds the `InitialBody` lists as parents of our mobs.
- Limbs and organs used twice in one body (the drone's arms and hands, the second stomach, liver and kidneys) are the same
  prototype. Official's category can't tell them apart: the new code must find them by slot.
- Official's `MobDwarf` builds on `MobHuman`, `MobDionaReformed` on `MobDiona`, and `MobGingerbreadAI` on `MobGingerbread`.

From the trial of stage 5 (2026-12-27, thrown away afterwards except as the start of stage 6). Result: go on, with these changes to
the design. One flat container, official's relations and `SharedBodySystem` as the facade work for all 74 bodies.

- `InitialBody` has no place for slot names. `SurgicalBody` names its list (`layout`), and a small component of ours on each limb and
  organ (`BodySlot`) holds the slot it is in.
- Code never looks up limbs by organ category. The first spawn finds them by parent and prototype, so parts used twice are no problem.
- Every removal goes through official's `OrganRemovedFromEvent`, and our events come after the limb has left the container, as before.
- A deleted limb no longer takes its hand and organs along by itself. The facade does it.
- While the client takes over the server's state, `BodyPartAdded` and `BodyPartRemoved` stay silent; otherwise a client drops held
  items when somebody walks out of sight. Two events of our own tell the parts that only draw something.
- Before a limb is gibbed, what hangs on it or is in it is dropped, so the results stay the same.
- `BodySystem.Relay.cs`, `HandOrganComponent.cs` and `InitialBodySystem.cs` need small marked edits.
- A right arm in the left place is refused now. Before, it was accepted and didn't work.

From stage 6 (the storage switch, with ears and appendix):

- All limbs and organs of a body are in official's one container on the body. `ChildOrgan` says which limb they hang on, our
  `BodySlot` in which slot. A limb that is off holds what hangs on it in its own container. `SharedBodySystem.Storage.cs` does it all.
- `body_layouts.yml` is the only place where a body is written. `Tools/_GraveShift/write_initial_bodies.py` writes
  `initial_bodies.yml` from it (`--check` changes nothing), one abstract `InitialBody<ID>` for each body. A mob gets its body by taking
  that as its first parent. The old `body` prototypes and `BodyPrototype` are gone. `BodyLayoutListTest` compares all of them.
- To take over a body change from Goob, make it in `body_layouts.yml` by hand and run the tool.
- Goob's code answers events of a body through `SurgicalBodyComponent`, because official's `BodySystem` already answers many of
  them for `BodyComponent` and only one system may.
- Limbs and organs are made, and brought back by rejuvenation, in the order of `organs` in `body_layouts.yml`. A heart asks whether
  a brain is there already, so the order matters.
- The body's container and the one of a severed limb refuse everything that `SharedBodySystem` doesn't put there itself. Otherwise the
  engine drops things into them that leave a limb, for example an animal that bursts out of a chest.
- Being in the same body doesn't mean being in reach: `SharedInteractionSystem.CanAccess` asks `CanReachInBody` first.
- Ears and appendix carry `InertOrgan`: wounds don't damage them, the devil takes them last and slimes leave them in the limb. Take it
  off an organ as soon as it gets a use. The ones of Arachnid, Moth, Reptilian, Vox and Vulpkanin are in
  `_GraveShift/Body/ears_and_appendix.yml` with official's IDs and go if official's species files ever come. Stage 8 did without them.
- Wounds of a body on a saved map are linked again when it is loaded (`WoundSystem.RestoreWoundLink`).
- Something that a system works out from limb or organ events and that the client needs too must be sent by the server, as the list of
  installed augments is now.
- While the client takes over the server's state, limb added and removed events stay silent. `LimbShownEvent` and `LimbHiddenEvent`
  tell the two places that draw.
- Marked edits in official's files: four events of the looks in `BodySystem.Relay.cs` are off until stage 8, and small ones in
  `HandOrganComponent.cs` and `InitialBodySystem.cs`.
- Limbs and organs don't have official's `GibbableOrgan`. With it a dragon without a rift would drop its limbs and organs, which it
  doesn't today. Whoever moves gibbing to official's way has to decide this.

From stage 4 (markings):

- Colours: official falls back to the skin colour where we fall back to white. 48 markings would change. Keep our default.
- Official's `CategoryColoring` ignores the category it names. 344 colour rules need our version.
- 406 markings have a category that differs from their body part (`markingCategory`, our own field) and would move in official's
  editor. 487 pictures have their own layer and 377 a linked colour; only those need Goob's drawing.
- Official's species files bring groups with the names we use in `_GraveShift/markings_groups.yml`. Remove ours then. The groups hold
  no limits yet. Official's Vulpkanin markings use `parent`, `abstract` and `strategy`, which our class doesn't read. Ours are written out without them.

From stage 7 (database column and converter, nothing uses them in play yet):

- Where it is: `LooksConverter` in `Content.Shared/_GraveShift/Humanoid` converts, reads files and compares. `SavedLooks` in
  `Content.Server/_GraveShift/Database` reads and writes the columns. In stage 8 loading a character calls `SavedLooks.Read`, saving
  one calls `SavedLooks.Write`, both with `EnsureValid`, and `FromStream` uses `ReadFile`.
- Columns: `OrganMarkings` (official's name and type) and `OldLooks` (ours): the untouched texts of hair, beard, their colours, eyes,
  skin and markings, with species and sex. Size, bark and voice are not in it, the switch doesn't change them.
- **Official's migration `OrganMarkings` (`20260118084622` and `20260118084629`) must stay out of every merge.** We have its commit
  already, without those files. Ours, `GraveShiftOrganMarkings`, adds the same column. Both together add it twice, and then neither
  a new nor an old database starts. The tests with empty databases would fail. The line in `Model.cs`, the conversion in
  `ModelSqlite.cs` and the entry in the two snapshots are the same as official's.
  If a server was started once with both, taking official's files out again is not enough: its migration is older, so it ran and is
  recorded, and ours fails at every start. Restore the backup, or, only while `GraveShiftOrganMarkings` is **not** in
  `__EFMigrationsHistory`: drop the column `organ_markings` of `profile` (it holds nothing then) and delete the row of official's
  `OrganMarkings` from `__EFMigrationsHistory`. Tried on both engines with 19439 characters, all came through unchanged.
  Take over a later migration of official that changes this column as usual.
- Own types, because two of official's names are taken today: `OrganLooks` stands for official's `HumanoidCharacterAppearance` and
  has the same three parts. It holds today's `Marking` class, not official's struct. In stage 8 replace `OrganLooks` by official's
  class, take official's `Marking`, and remove `WriteMarkings` and the reading by hand if they are not needed. `OldLooks` stays as long
  as old characters and files exist. Official's layers `Overlay` and `TailOverlay` don't exist here yet; nothing needs them.
- The layer owners are one table in `LooksConverter`. In stage 8 the organs' `VisualOrganMarkings` say it, and `GetOwners` reads them.
  Slimes, Diona, Skeleton, Banana Men and Yowie have no eyes, so there the head owns the layers `Eyes` and `OverEyes`, or
  71 markings that are allowed today would have no place. Their heads need these layers in stage 8.
- The names of organs and layers in a saved file or column are ignored: each marking goes where its prototype belongs. That also covers
  markings that move to another layer later.
- A database doesn't keep the order of organs and layers. Within a layer the order is kept, between layers it is fixed.
- The limit of a layer is the sum of the limits of all categories that can have a marking there. If a layer holds more, only markings
  above today's limit of their own category go, the last ones first. So nothing goes that is worn today, but some characters that are
  above today's limits keep more than today. The editor of stage 8 needs the same limits (`GetLimit`). Official's own check drops the
  earliest and doesn't know the categories, so ours stays.
- **Default markings are never saved.** `EnsureValid` doesn't add them, `Dress` does, for a body or the picture in the lobby only.
  Otherwise the tail, ears or IPC limbs that nobody chose would keep their old colour when the player changes the skin colour. `Dress`
  adds them as `MarkingSet.EnsureDefault` did it, also for categories that aren't called required, but never one that is there
  already. Official's `EnsureValidLimits` puts them into the saved looks, so stage 8 must not take that part.
- `Dress` also sets the colours that the game sets itself (skin colour on some layers, markings with a forced colour). In stage 8
  official's `ResolveMarkings` does that.
- Order within a layer: the first marking lies on top. Today a body in a round and the lobby don't always agree on it. The lobby starts
  with an empty list, while a body had the default looks before, and what is left of them mixes up the order of the categories
  (`GetWornNow` does the same steps, tests hold it against real bodies and the real lobby picture). `Dress` gives the
  order of the lobby: the saved order, a forced colour behind the others of its category, a category with nothing but forced colours
  behind the other categories, and default markings at the very bottom. Official's `ResolveMarkings` puts every forced colour behind
  everything else, which would hide more face paint under snouts than today. So stage 8 must keep the order of `Dress`.
- The version before draws the categories in the order of the old list. So `ConvertBack` keeps the order of the old list as far as the
  order within each layer allows it.
- Official's form has no hair colour for somebody without hair. When a character is saved it is taken from the old columns. In a file
  it is lost.
- `visible` of a marking isn't saved in the new form, as in official's. No saved marking has it off.
- Saving the old way empties `OrganMarkings`. If stage 8 is taken back to stage 7, a character saved then isn't hidden by its old
  value. Versions before stage 7 don't know the column and can't do that: go back to stage 7 at most.
- The copy `OldLooks` is made whenever `OrganMarkings` is empty, because then the old columns were last written the old way. Normally
  that is once. After stage 8, back to stage 7 and forward again there is a second copy, with the first one inside ("earlier").
- A colour in the old columns that isn't in the form `#RRGGBBAA`, for example "Red", is read if possible but always reported: today such
  a character can't be loaded at all.
- A marking without a place is kept in the copy of the first save. If a marking is removed from the game after that, the next save drops
  it, as today.
- Before stage 8 goes live, a host runs `checksavedlooks` on the server. It changes nothing and lists each difference in the console and
  the log, also another order than in a round today.

From stage 8 (looks are stored on the organs and drawn from them; profile, database, editor, mirrors, admin window and character files
have official's form):

- Where things are: `VisualOrgan` (picture, sex, colours) and `VisualOrganMarkings` on limbs and eyes, `HumanoidProfile` (species, sex,
  gender, age, voice), `VisualBody` and `HideableHumanoidLayers` on the body. `HumanoidAppearanceComponent` only keeps what no organ can
  hold: own pictures of single layers, layers that are always hidden, height and width, and the bark voice.
- `SharedHumanoidAppearanceSystem` stays the door for all game code. `MarkingLayoutSystem` is the only place that reads and writes the
  markings on the organs of a body as a whole. `LooksDoorsTest` guards both.
- **An organ is only found by `Organ.category`.** Without it nothing is drawn or loaded. `Partial/limb_categories.yml` has the categories of
  the basic limbs and eyes, `LayerOwnerTest` checks all.
- Data: `Partial/limb_looks.yml` (pictures of limbs and eyes), `Partial/humanoid_components.yml`, `Body/species_limbs.yml` (own limbs of
  Dwarf and Banana Men, own eyes of 18 species), `markings_groups.yml` (limits, defaults, rules for each species). `Partial` entries only
  work in the folder `Partial`.
- A layer is closed for a species if no limb lists it in `markingData.layers`. The 16 pairs are drawn because the mobs and dolls of the
  eight species have the sprite layers `TailBehind` and `TailOversuit`; nothing else decides that.
- Only bodies with `VisualBody` are drawn from their organs. Slimes, xenomorphs, drones and others have organs with a picture that must not
  show, and some bodies have no sprite at all.
- Markings are always drawn for the whole body: torso, groin, head, eyes, then the other limbs by name. The first one drawn lies on top.
  If a foot and a leg both have a marking on the leg, the one of the foot lies on top. The order between two limbs isn't saved.
- `OwnColor` keeps the colour of a prosthetic. New limbs and eyes without it take the picture of the body's species and its colours
  (`AdaptLimb`), a limb that had an owner (`BodyPart.HadOwner`) stays as it was.
- Every limb that can get onto a character needs `VisualOrgan`, also one without a picture of its own (cyborg, xenomorph, animal). Without
  it `AdaptLimb` does nothing and the limb is invisible.
- Copied looks bring the picture of each organ and its `SexStateOverrides`. These aren't sent to the client, so a new colour never picks
  the picture anew. Markings on layers that no organ of the new body owns stay on the organ they were copied to.
- The tail belongs to the torso and is hidden while the groin is gone; the severed groin shows it.
- The dolls in windows have the body of their species, so they also get what its limbs give, like the flight of a harpy, but not everything
  a mob has. Code that a limb switches on must not count on components like `GravityAffected`.
- Size is loaded before the limbs exist, the looks afterwards. Together at map start the hitbox for fire would be scaled twice.
  Don't call `LoadProfile` before map start, it logs an error.
- Shared and client code: write `new() { x }` instead of `[x]` for a `List`, the client refuses the short form.
- `CooksAs` lets the microwave treat an organ as another one. The eyeball soup takes the 16 new eyes that way.
- A mob that inherits from official's picture data can't clear it (`!Clear` and `data: {}` keep the value of the parent).
- `HumanoidCharacterAppearance` has official's form: markings by organ, then layer. `MarkingManager.GetOffered` alone says what a window
  offers (`GetOfferedStyles` for hair and beards), `NotOffered` of a marking group closes a layer for new choices only. So Hydrakin keep
  hair and Resomi keep beards that they have.
- All windows (character editor, magic mirror, wizard mirror, admin window) use `MarkingsViewModel` and official's `MarkingPicker`. In
  each, set `OrganProfileData` before `OrganData`, or the window stays empty the first time. A window that turns to another character
  calls `ForgetStyleColors`, or new hair gets the colour of the character before.
- Setting `OrganProfileData` or `OrganData` builds all tabs anew and leads back to the first layer. Do it only if they changed. To put
  what is worn first in the lists again, call `PutWornFirst`. It keeps the tabs.
- The controls of the marking window only listen to the model while they are on the screen, so each brings itself up to date in
  `EnteredTree`. The character editor in a round is filled before it is shown.
- `LoadProfile` corrects the skin to what the species allows, also for pictures. The wizard mirror allows any colour, so its picture needs
  `LoadLooksInAnyColor` afterwards.
- `HumanoidCharacterAppearance.GetMarking` gives what lies on top of a layer, `GetStyle` gives the hair or beard. The comb of a Vox lies on
  the layer `Hair`, too.
- A layer without a limit keeps at most 10 of the same marking (`LooksConverter.MaxCopies`), against changed clients.
- Official's window sends each click of the magic mirror. Ours sends everything with the button "Apply", and the server checks it when it
  arrives and when the time is over. Markings above a limit that somebody wears already are never cut.
- **Old limits:** `Body/old_marking_limits.yml` (`OldMarkingLimitsPrototype`) is what is left of `markingPoints`: how many markings of each
  kind a species could have, and its default markings. `LooksConverter` needs it for characters with more markings than a layer holds
  now, for the order of default markings and for the comparison in `checksavedlooks`. A new species has none and goes by its marking
  group. `MarkingFilesTest` checks that the default markings in both files agree, so a new default goes into both.
- `markingCategory` of 406 markings and the enum `MarkingCategories` stay: they say which kind lies on top on a layer with several
  kinds, that hair replaces hair but not the comb of a Vox, and from where a marking takes its colour (`CategoryColoring`).
- `MarkingManager.cs` is official's file again with a few marked changes. Ours is in `MarkingManager.Offer.cs`. `EnsureValidLimits` and
  `EnsureValidGroupAndSex` are official's and not for saved characters, because the first adds default markings: use
  `MarkingManager.Looks`.
- Colouring rules take a flat list of markings as in official. Rules that ask for a kind, such as hair, need the markings of the whole body
  in it (`LooksConverter.Flatten`), not only those of one layer.
- `SharedVisualBodySystem.ApplyProfileTo` of official stays switched off: `LoadProfile` of the facade does it with default markings, forced
  colours and size.
- Character files: `HumanoidProfileExportV1` is the old form with all our fields, `HumanoidProfileExportV2` today's. Version 1 goes through
  the same conversion as the database. We write version 2. No version counts as 1, an unknown one is refused, and so is a file with more
  than 50000 YAML nodes. A file without height and width gets the usual size of the species.
- `VersionChangeTest` compares with a copy of the old rules (`LooksConverter.Compare`), not with the old program. It lists the differences
  that are allowed.
- Of the `humanoidBaseSprite` entries only `MobHumanoidMarkingMatchSkin` is left, which zombie and hulk name. The other 548 went in stage 10
  (owner, 2026-12-28).
- Known and older than stage 8: `HumanoidCharacterProfile.EnsureValid` checks markings before it corrects a sex that the species doesn't have.
- **A marking on a layer that the species doesn't show stays in the saved character**, unseen, as before. The converter puts it on the
  organ that has the layer on a human, else on the torso. Only `WithNewSpecies`, for windows in which somebody changes the species,
  takes it off. So `ValidateMarkings` of the marking window doesn't call official's `EnsureValidLayers`.
- The skin colour that a layer forces on its markings is put on by `Dress`. The profile keeps the colour that the player chose.
- Unknown markings and unknown hair aren't loaded into a profile. After the next save only the copy `OldLooks` has them.
- `checksavedlooks` compares only characters that are still in the old form, and counts the others.


### 0a. Safety net: body behaviour

First let the agreed gibbing repairs land. Then write tests in Content.IntegrationTests/Tests/_GraveShift/Body on today's bodies: sever and reattach every limb by damage and by surgery, with the hand and its item; remove and insert every organ, also in a severed head; parent and child wound links; bones and leg speed; augments in and out; damage per body part with and without armour; tourniquets; death by missing head, brain, heart and chest; an extra hand; cavity items; what a gibbed body drops; limbs, organs, parents and slots of all 74 bodies; limb use by Slasher, Devil, Heretic, Changeling and larva.

- **Pushed on its own:** yes
- **Checks:** The tests use only facade functions and visible results, never container names, so they can run unchanged later. They must pass on today's code. For each group, break the code once on purpose and see the test fail. Faults found on the way are reported, not recorded as correct.

### 0b. Safety net: looks of every species

Record the drawn layers of each species and sex as text files in the test project: order, picture, colour, visibility, shader. Do it bare, with one marking of each kind (behind and in front, linked colours, glowing, wagging, forced colour), after losing each limb, with a prosthetic, and with hiding clothes. Also record the list of allowed markings and limits per species and sex.

- **Pushed on its own:** yes
- **Checks:** Two runs give the same files. First confirm that the headless test client exposes sprite layers. If it doesn't, record the appearance data and make screenshots instead. One picture per species is kept for comparison by eye.

### 0c. Safety net: saved characters and medicine

Save, close and load characters through the real database code: every marking on every allowed species, a beard with a different colour from the hair, bald with a beard, two-picture hair, wings with a tail, a character at its limits, size, bark, voice, and an unknown marking. Also save and load a body on a map. Record healing, amount used and time for every reagent on a human, plus species with their own organs and cybernetic organs, with a fixed random seed.

- **Pushed on its own:** yes
- **Checks:** All pass on today's code. The old database rows are kept as fixed test data for the converter in stage 7. Test on SQLite, and on Postgres where it is available.

### 1. Close the side doors to the body containers

Replace every use of container names, slot name prefixes and RootContainer outside SharedBodySystem with facade functions: about 16 files plus three tests, including WoundSystem.Destruction, FumbleOnDamage, AugmentToolPanel, SlimeRegrowth, both hand and limb commands and the health analyzer. Put wound linking into one method. No change in behaviour.

- **Pushed on its own:** yes
- **Checks:** All stage 0 tests unchanged. A search test fails if a container name is used outside the facade.

### 2. Names and separation

Rename Goob's OrganComponent to SurgicalOrganComponent in code and YAML. Move Goob's extra body fields to SurgicalBodyComponent. Rename our server and client BodySystem. No change in behaviour.

- **Pushed on its own:** yes
- **Checks:** Build, linter, stage 0 tests. Search prototypes and maps for the old names. Read every check for "has an organ component" by hand.

### 3. Close the side doors to the looks

Replace direct reads and writes of HumanoidAppearanceComponent and MarkingSet outside the humanoid folders with functions. No change in behaviour.

- **Pushed on its own:** yes
- **Checks:** Looks records from 0b are identical. A search test covers new direct uses.

### 4. Marking files in the new format

The tool rewrites the marking files: groups instead of species lists, one entry per picture with colour rule, shader, layer and linked colour. Add the marking groups per species. The old code reads the new files and still applies today's category limits. Five odd markings are done by hand.

- **Pushed on its own:** yes
- **Checks:** Looks records and allowed lists from 0b are identical. The number of markings in and out is equal. The tool lists every field it couldn't convert.

### 5. Prepare the new bodies without using them

Add organ categories and relations. The tool writes the new body lists for all 74 bodies. Prove partial prototypes on one small case with the game and the linter. Try the facade on one species in a local copy and throw that copy away.

- **Pushed on its own:** yes
- **Checks:** The generated lists match today's bodies exactly: limbs, organs, parents and slots. If the local trial fails, stop here and report; nothing players use has changed.

### 6. Storage switch

Official's body, organ, relation, first spawn and hand code become active. The inside of SharedBodySystem is rewritten: attach, detach, severed limbs, wound links, legs, gibbing, regrowth. All bodies change together. BodyPrototype is removed and SaveLoadReparentTest is rewritten. The old appearance system still draws. Work in small local commits.

- **Pushed on its own:** no, only when complete
- **Checks:** Nothing is pushed until the stage is complete; then it goes out as one change. All stage 0 tests, official's body tests, every map loads, spawn and gib every body. A real client with two players for prediction, late joining and losing limbs. Measure server time with many bodies. A played round before stage 8 starts.

### 7. Database column and converter in the background

New migrations for SQLite and Postgres add two nullable columns: official's organ markings and a copy of the old looks. Write the converter in both directions. The game still reads and writes the old way.

- **Pushed on its own:** yes
- **Checks:** Migrations on an empty database and on a copy of a real one. The converter runs on all test data from 0c, and a command lists every difference on a copy of the real database.

From stage 9 (characters blink):

- `EyeBlinking` is on `BaseMobSpecies` (`Partial/humanoid_components.yml`) and not on the eyes as in official: some species have no eyes to
  take out, and the button for closing damaged eyes sits on the mob too. Dolls, cyborgs, IPCs, monkeys and kobolds don't have it.
- `_GraveShift/Body/eyelids.yml` says which eyelids fit which eyes. To let a species blink, draw eyelids that cover its eyes from all four
  sides, add them there and add the species to the list in `BlinkingTest`. Vulpkanin have official's own eyelids since they have official's head.
- The client decides by what it draws (`ClientEyeBlinkingSystem.Characters.cs`): the picture on the layer `Eyes` gives the eyelids, the colour
  on the layer `Head` gives theirs, or that of a marking in `colorFrom`. `EyelidsSprite` and `EyelidsColor` stay empty on the server, except for creatures with their own, like mice.
- The sprite of every mob that can blink or can be made to look like one that can needs the layer `Eyelids` right after `Eyes`.
- A new marking over the eyes must be sorted into `coveredBy` or `notWith` if it lies partly over the eyelids. One that paints the face around
  the eyes must go into `colorFrom` or `notWith`. A test names both kinds.
- `VisualBodySystem.Redraw` and `UpdateVisibility` call `UpdateEyelids`. Whoever draws eyes in another way has to do that too.

### 8. Looks switch

Pushed as one piece, built in this order: visual organs and drawing; the appearance facade, limb items and prosthetic colours; species, limits and base pictures; official's marking editor with our sliders, bark and voice; export and import; then saved characters go live. Needs stages 3, 4, 6 and 7.

- **Pushed on its own:** no, only when complete
- **Checks:** Looks records from 0b match, or each difference is explained. Everything allowed before is allowed now. One owner per layer in every species. Create, save, load, export and import a character of every species. The converter run on a fresh database copy has no unexplained line. Pictures of every species compared by eye. Database backup, then a played round.

### 9. Agreed extras

Blinking where official's eyelids fit, hidden when the head or eyes are gone. Random markings as the owner decides. The 5-second healing pause doesn't depend on the port and can go in at any time.

- **Pushed on its own:** yes
- **Checks:** Normal checks and a blink test per species.

### 10. Clean-up, then Vulpkanin

The clean-up is done, see Docs/upstream-sync-review.md, "Body system, stage 10". The 548 `humanoidBaseSprite` entries
that nothing used are gone too.

Remove old appearance types and temporary readers. Record the lasting differences in Docs/upstream-sync-review.md and update Docs/claude-handoff.md. Try a merge of newer official commits. Vulpkanin start after that, with their torso cut into chest and groin.

**Vulpkanin (2026-12-28):** built, see "Vulpkanin with official's body" in Docs/upstream-sync-review.md. What later work needs to know:

- The limbs, `Partial/limb_looks.yml`, name official's pictures. `_GraveShift/Mobs/Species/Vulpkanin/torso.rsi` holds official's torso in two
  halves. If official changes `torso_m` or `torso_f`, cut it again (same rows as now); `VulpkaninTest` fails until then.
- The muzzle is in the picture of the head (`_GraveShift/Mobs/Species/Vulpkanin/head.rsi`: official's `head` with `snout` of its `snout_markings.rsi`), so
  that patterns on the layer `Head` lie on it. If official changes one of the two, put them together again; `VulpkaninTest` fails until then. In
  official it is a marking that everybody must wear, so its `VulpBaseMarking...` parents and the required snout of its group stay out.
- `markingsDisplacement` of an organ is now used: `VulpkaninHair` moves hair, `VulpkaninFit` cuts what lies beside the body. Loose limbs do both.
- A new marking that is drawn for official's body, or sticks out on purpose, needs `canBeDisplaced: false`, or it may lose pixels.
  So does every marking whose picture isn't 32x32: the game stretches the map over it. `VulpkaninTest` finds those.

Vulpkanin have official's sulfur blood (2026-12-28). `PartVulpkaninBase` gives it to all limbs, together with the colour of wounds. See Docs/upstream-sync-review.md,
"Vulpkanin: sulfur blood".

- **Pushed on its own:** yes
- **Checks:** Normal checks. The old database columns and the copy of the old looks stay until the owner agrees to remove them.

## 12. Saved characters

**Today**: hair, beard, their colours, eyes, skin, size, bark and voice have their own columns. Other markings are a JSON list of texts, "name@colour,colour". Official adds one column, OrganMarkings: organ > layer > markings.

**Official's conversion can't be used as it is** (checked in code):
- It reads the hair name and colour twice and never the beard. Every beard is lost and hair is doubled.
- It skips hair and beard completely when the old marking list is empty in the database (null).
- It drops markings that are unknown or whose layer has no organ, without a message.
- It throws an error when two organs own one layer. Official's save code fails the same way.
- Over the limit it walks from the end of the list, so the FIRST markings are removed.
- When saving, it also writes hair and beard into the old marking list. Going back to our previous version would show them twice.

**Ours**:
1. Two new nullable columns: official's organ markings and a copy of the old looks. No old column changes.
2. Load: use the new column if filled. Otherwise convert in memory. Nothing is written until the player saves that character, so a faulty converter can be corrected.
3. Hair and beard are each read once, with their own colour, also when the marking list is empty. A style with several pictures gets that one colour for all of them, as the server does today.
4. Each marking goes to the organ that owns its layer. Order stays. All colours stay in place, also the ones hidden because they are linked.
5. If the number of colours is wrong, keep those present and fill the rest. Today the whole marking is reset to white.
6. A marking that can't be placed is logged and stays in the copy of the old looks.
7. Limits are never stricter than today, so no valid character is trimmed. If trimming is needed, the earliest markings stay. Missing required ones, such as an IPC's body, are added when the character is drawn, but not saved.
8. The first save in the new format copies the untouched old values once. Later saves of that character don't overwrite the copy. If the old way of saving was used again in between, a new copy holds the first one. It is deleted with the character.
9. The old columns keep being written, with hair and beard only in their own columns. The previous version then still shows the characters, apart from things only the new format can hold.
10. Our old export files go through the same converter. Official's two file versions are accepted, with the beard fix for the first.

**Before it goes live**: a fresh PostgreSQL database and an SQLite one are filled with characters made by today's version: every
species, every marking, beards in another colour than the hair, tails, wings, sizes and voices. The update runs on both. Every
character is compared before and after for hair, beard, markings, order, colours, eyes, skin, size, bark and voice, and the
differences are written down and explained. An empty database is started too. The live server uses PostgreSQL.

## 13. Risks

- Nothing was built or run. The facade over official's storage is still only an idea; stage 5 tries it on one species before anything depends on it.
- Wound links can break without any error: bleeding, healing and amputation would just be wrong. The stage 0a tests must cover this before stage 1.
- A new body is assembled in another order: official inserts all parts first and relates them later. Code that runs when a body is created, such as consciousness, may find no limbs yet. Every such listener must be checked.
- Goob's metabolizer creates the blood solution when an organ is created, if the organ already knows its body. In the new order it may not, so this must also happen when the organ is inserted.
- Parts and their relations reach the client separately. Hands, tails or the health doll may flicker. Only a test with a real client shows this.
- Organs will sit directly in the mob instead of in the limb. One place that relies on this is known (augment tool panel). How heat, radiation, EMPs and similar effects that go through containers behave was not checked.
- The game asks for a body's limbs very often. Reading them through relations may be slower than today and must be measured with many players.
- Stages 6 and 8 are very large and each goes out in one piece. Other work on bodies, species or markings would conflict while one of them is open.
- Partial prototypes are documented in the engine but unused here. If they don't work for this, about ten official YAML entries need marked edits that a script repeats after each merge.
- Drawing order can change where several markings overlap. The layer records help, but somebody must look at pictures of every species.
- The looks records depend on the test client giving access to sprite layers. This wasn't checked; without it the net for looks is weaker.
- Once a player saves a character in the new format, only the copy of the old looks or the database backup brings back the exact old state.
- Goob's medicine, the groin and severed limbs as items stay different from official. New official species, organs and reagents need small additions each time; tests should catch missing ones.
- A tight limit on test time (20 minutes) means that the new tests need the longer setting described in CLAUDE.md.
- The study's figures for mismatched limb art (39 of 352) and layers fed by several categories were not counted again.

## 14. Questions for the owner

All four questions were answered on 2026-12-26, see the answers at the top.
