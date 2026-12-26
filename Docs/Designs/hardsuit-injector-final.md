# Hardsuit injector (emergency injector compartment) - FINAL design

Target: GraveShift, branch `claude/practical-ritchie-wt9twk`, HEAD `ca0403038cd`, engine RobustToolbox 299.2.1.

Status: design only. Nothing in the repository was changed and nothing was built or run (dotnet was off limits).
Every path, class, method and prototype id below was opened and read at HEAD by the second (reviewing) agent; none of
it has been compiled.

Clean-room statement: produced only from the short behaviour description in the task and from GraveShift's own code.
Nothing under `/home/user/imperial-space` was opened, listed or searched, the other project was not looked up, and
`Docs/imperial-feature-inventory.md` in this repository was left unopened. All names, numbers, wording and structure
are ours.

This file is self-contained. Section 11 lists what changed from the first draft and why.

---

## 0. Summary

Selected hardsuits get a chest compartment that holds one of Goob's existing sealed autoinjector cartridges. The
wearer has two action buttons: open/close the compartment, and fire the injector. Other people can open or close the
compartment on the wearer after a strip-style delay, and load or pull a cartridge through an open compartment. While
the wearer is in critical condition the suit fires a loaded cartridge by itself; a fresh cartridge pushed into a
downed wearer's suit fires almost at once.

**Relation to Goob's overlapping pieces: sit beside both, reuse Goob's cartridges.**

| Goob piece (verified at HEAD) | What it is | Decision |
|---|---|---|
| `ClothingAutoInjectComponent` (`Content.Goobstation.Shared/Clothing/Components/ClothingAutoInjectorComponent.cs`) + `ClothingAutoinjectorSystem` (`Content.Goobstation.Server/Clothing/ClothingAutoInjector/ClothingAutoinjectorSystem.cs`) + `ClothingAutoInjectRelayedEvent` (`Content.Goobstation.Shared/Clothing/AutoInjectEvents.cs`) | Server-only, not networked. Conjures a fixed reagent dictionary from nothing when the wearer enters crit (120 s interval) and optionally on a button (`ActionActivateAutoinjector`, `useDelay: 70`, usable even unconscious). No cartridge, no admin log. Used by `ModsuitModuleBuiltinAutoInjector` (in the HoS, corporate and contractor MODsuits) and by `ClothingOuterHardsuitHeadOfSecurityExperimental`, which only `Resources/Maps/Test/dev_map.yml` places. | **Leave untouched.** It is the free injector of Goob's MODsuits. Extending it would mean rewriting it (networking, item slot, finite doses) while keeping the infinite mode alive; replacing it would change MODsuit balance the owner chose to keep. |
| `ModInjectModuleComponent` / `ModInjectModuleSystem` (`Content.Goobstation.Shared/ModSuits/Modules/`) | A usable MODsuit module that adds a fixed solution to the bloodstream. | **Leave untouched.** Different item class and resource. |
| Goob autoinjector cartridges: `BaseAutoinjectorCartridge` and children in `Resources/Prototypes/_Goobstation/Entities/Objects/Specific/Medical/hypospray.yml`, tag `AutoinjectorCartridge`, contents in `SolutionCartridgeComponent.Solution` (`Content.Shared/Chemistry/EntitySystems/Hypospray/SolutionCartridgeComponent.cs`) | Sealed 10u cartridges for `ParamedHypo` / `SecHypo`. Already in the NanoMed Plus, SecTech, medical and security techfabs, kits, belts, a box. | **Reuse as the suit's cartridge.** No new items or art, Goob's own medicine numbers, already obtainable, and factory-sealed: the reagents are a plain data field, not a refillable solution, so a chemist cannot fill one. |

One self-contained module, `_GraveShift/HardsuitInjector`: four new C# files, no edit to any existing C# file, no new
item prototypes, no new sprites or sounds.

---

## 1. Player-facing behaviour

### 1.1 The compartment

- An injector suit has a small **injector compartment** holding **one** autoinjector cartridge (the cartridges the
  medical and security cartridge autoinjectors use).
- It is **closed** by default. Closed: the cartridge cannot be put in or taken out. Open: it can. Open or closed makes
  no difference to whether the injector can fire.
- Examining the suit closely shows: compartment open or closed; a green (loaded) or red (empty) status light; the
  cartridge's name when the compartment is open; the remaining recycle time after a shot.

### 1.2 The wearer

While the suit is worn in the outer clothing slot the wearer has two action buttons:

1. **Injector compartment** - opens or closes it at once. Lit while open.
2. **Fire suit injector** - injects the whole loaded cartridge into the wearer. The cartridge is used up and the
   injector recycles (60 s by default; the button shows the countdown). With no cartridge the injector clicks and says
   so; while recycling it says how long is left.

Both buttons need the wearer to be conscious and able to act (the action defaults; no use while cuffed or stunned).

Loading: with the compartment open, click the worn suit's inventory slot with a cartridge in hand
(`InventorySystem.OnUseSlot` turns that into `InteractUsing` on the suit, which `ItemSlotsSystem` handles). A seated
cartridge is swapped out into the hand. The suit's context menu has "Load cartridge into injector" / "Eject injector
cartridge"; alt-click ejects. With the compartment closed, clicking with a cartridge answers "The injector compartment
is closed." All of that is stock `ItemSlots` behaviour (same as an ID in a worn PDA).

### 1.3 Other people

Right-click the wearer (the verbs are also on the suit in the strip window, because they are `EquipmentVerb`s):

- **Open injector compartment** / **Close injector compartment** - strip-style delay (3 s by default; shortened or
  made silent by whatever shortens or silences stripping, such as thieving gloves). The wearer gets the standard large
  "X is fumbling around with your suit!" warning. The user moving or taking damage cancels it.
- **Load cartridge into injector** - offered when the compartment is **open** and empty and the person holds a
  cartridge. Instant; the wearer sees a popup naming them.
- **Eject injector cartridge** - offered when the compartment is open and loaded. Instant; popup to the wearer.

So a rescuer needs two steps on a closed suit: open (3 s), then load. A suit that is not worn (floor, hand, locker,
suit storage) can be opened, closed and loaded by anyone who can reach it, without delay.

### 1.4 Automatic injection

Twice a second the server looks at every worn injector suit. The suit fires by itself when all of these hold:

- the wearer is in **critical** condition (`MobState.Critical`; not dead, not merely hurt),
- a cartridge is loaded,
- the injector is not recycling,
- the wearer can be injected at all (1.5).

| Situation | Result |
|---|---|
| Wearer falls into crit with a loaded suit | Injects within half a second. |
| Wearer is in crit, the suit is empty or already fired, a rescuer loads a cartridge | The remaining recycle time is cut down to a short **rescue gap** (10 s after the previous shot by default; owner decision D7), so a cartridge loaded more than 10 s after the last shot fires within half a second. The rescuer is told if there is a wait. |
| A loaded suit is put on someone who is in crit | Injects. |
| Wearer is dead | Nothing; the cartridge stays loaded. If they are revived into crit the suit fires then. |
| Wearer leaves crit | Automatic firing stops; the normal recycle time applies to the button. |

The wearer sees "Your suit's emergency injector fires!"; people nearby see "X's suit hisses as its injector fires."
and hear the hypospray sound.

### 1.5 Edge cases

- **One dose per cartridge.** The injector always delivers the whole cartridge (10u for every existing cartridge) and
  destroys it, as the hand-held cartridge injectors do.
- **One recycle timer** for manual and automatic shots. Only loading into a *critical* wearer's suit shortens it, and
  never below the rescue gap.
- **Species that cannot be injected** (`BlockInjectionComponent`, `Content.Shared/_DV/Components/`: Chitinid and Synth
  at HEAD): no injection, cartridge kept - the rule `InjectorSystem.TryMobsDoAfter` applies to hand-held injectors.
- **Suit taken off during someone's do-after:** the result is ignored unless the do-after's target still wears it.
- **Wearer toggles the compartment while someone else is mid-do-after:** the do-after carries the wanted end state, so
  finishing it never flips the compartment the wrong way.
- **The suit does not look at what is already in the blood.** A medic's shot plus the suit's add up like any two
  injections.
- **Hostile cartridges** (`CartridgePuncturase`, `CartridgeEphedrine`, `CartridgeTirizene`; printable only at an
  emagged medical techfab) fit by default and behave like medical ones, including firing at crit. Deliberate traitor
  option; owner decision D5.
- **Inherited suits.** A prototype that inherits from an injector suit gets the compartment too. At HEAD that is:
  `ClothingOuterHardsuitSyndieMedic` and the six `ClothingOuterHardsuitERT*` (from the Syndicate suits),
  `ClothingOuterHardsuitDetective` (from `ClothingOuterVoidsuitSecurity`),
  `ClothingOuterHardsuitHeadOfSecurityExperimental` (from the HoS suit; dev map only; it then has Goob's free
  injector and ours, both simply run) and `ClothingSingulothArmor` (from the Chief Engineer's suit).
- **MODsuits:** unchanged, no compartment.
- **Paused maps:** skipped by the scan (`EntityQueryEnumerator` skips paused entities).

---

## 2. Architecture

### 2.1 Files

Nothing is needed in `Content.Goobstation.Common` (no core code calls into this feature) or in
`Content.Goobstation.Client` (no window, no visuals).

| New file | Purpose |
|---|---|
| `Content.Goobstation.Shared/_GraveShift/HardsuitInjector/HardsuitInjectorComponent.cs` | Networked component on the suit. |
| `Content.Goobstation.Shared/_GraveShift/HardsuitInjector/HardsuitInjectorEvents.cs` | Two action events, one do-after event. |
| `Content.Goobstation.Shared/_GraveShift/HardsuitInjector/HardsuitInjectorSystem.cs` | Shared, predicted: slot registration, open/close, actions, verbs, strip-style do-after, examine, small API. |
| `Content.Goobstation.Server/_GraveShift/HardsuitInjector/HardsuitInjectorDosingSystem.cs` | Server only: manual injection, automatic scan, rescue gap, admin logs. |
| `Resources/Prototypes/_GraveShift/Entities/Clothing/OuterClothing/hardsuit_injector.yml` | Abstract parent `ClothingOuterHardsuitInjector`. |
| `Resources/Prototypes/_GraveShift/Actions/hardsuit_injector.yml` | `ActionHardsuitInjectorToggle`, `ActionHardsuitInjectorInject`. |
| `Resources/Prototypes/_GraveShift/Guidebook/medical.yml` | `guideEntry` `HardsuitInjector`. |
| `Resources/Locale/en-US/_GraveShift/hardsuit-injector/hardsuit-injector.ftl` | All feature text. |
| `Resources/Locale/en-US/_GraveShift/guidebook/guides.ftl` | `guide-entry-hardsuit-injector`. |
| `Resources/ServerInfo/_GraveShift/Guidebook/Medical/HardsuitInjector.xml` | Guidebook page. |
| `Content.IntegrationTests/Tests/_GraveShift/HardsuitInjector/HardsuitInjectorTest.cs` | Behaviour tests. |
| `Content.IntegrationTests/Tests/_GraveShift/HardsuitInjector/HardsuitInjectorPrototypeTest.cs` | Prototype wiring test. |

These are the first `_GraveShift` folders in the Goob module projects, `Resources/Prototypes` and
`Resources/ServerInfo` (only `Resources/Locale/en-US/_GraveShift/` exists at HEAD, with `labels.ftl` and
`warp-points.ftl`). `Content.IntegrationTests.csproj` already references `Content.Goobstation.Shared`, `.Server` and
`.Client`.

Namespaces: `Content.Goobstation.Shared._GraveShift.HardsuitInjector`,
`Content.Goobstation.Server._GraveShift.HardsuitInjector`. Every new file starts with the SPDX header.

Code shape to copy (all read at HEAD):

- `Content.Goobstation.Shared/ModSuits/Modules/ModInjectModuleSystem.cs` and
  `Content.Shared/Containers/ItemSlots/ItemSlotsSystem*.cs` for today's style: `public sealed partial class XSystem :
  EntitySystem`, `[Dependency] private X _x = default!;` (no `readonly`), `[SubscribeLocalEvent]` on private handler
  methods taking `Entity<TComp>` and `ref TEvent`. If the generator rejects a handler shape, fall back to classic
  `SubscribeLocalEvent<,>()` in `Initialize()` (still used by `ToggleableClothingSystem`).
- `Content.Shared/PDA/SharedPdaSystem.cs` (`OnComponentInit` / `OnComponentRemove`) for a component that owns an
  `ItemSlot` data field and registers it with `ItemSlotsSystem.AddItemSlot` / `RemoveItemSlot`.
- `Content.Shared/Clothing/EntitySystems/ToggleableClothingSystem.cs` (`OnGetVerbs`, `GetRelayedVerbs`,
  `StartDoAfter`) for the two `EquipmentVerb` subscriptions and the strip-style do-after.
- `Content.Shared/_EinsteinEngines/SelfExtinguisher/` for a networked clothing component with an action entity created
  at MapInit (`ActionContainerSystem.EnsureAction` logs an error before map-init), a paused cooldown field and examine
  text.

### 2.2 Component `HardsuitInjectorComponent`

```csharp
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(HardsuitInjectorSystem))]
public sealed partial class HardsuitInjectorComponent : Component
{
    /// Container and item slot id. Prototypes must declare it under ContainerContainer.
    public const string CartridgeSlotId = "hardsuit-injector-cartridge";

    /// The cartridge slot, registered with ItemSlotsSystem on ComponentInit (PDA pattern).
    /// AlwaysPushInheritance lets a child prototype override one sub-field (startingItem) and keep the rest.
    [DataField, AlwaysPushInheritance]
    public ItemSlot CartridgeSlot = new();

    [DataField, AutoNetworkedField]
    public bool Open;

    /// Inventory slot the suit must be worn in for the actions and for automatic injection.
    [DataField]
    public SlotFlags RequiredSlot = SlotFlags.OUTERCLOTHING;

    /// False makes the suit a manual-only injector.
    [DataField]
    public bool AutoInject = true;

    /// Recycle time after any injection.
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    /// When a cartridge is inserted while the wearer is critical, the recycle time is cut so that the injector is
    /// ready this long after the previous shot. Null: no shortening (full recycle). Zero: fires at once.
    [DataField]
    public TimeSpan? RescueCooldown = TimeSpan.FromSeconds(10);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextInjectTime = TimeSpan.Zero;

    /// Base delay for another person opening/closing the compartment on the wearer.
    /// Null: nobody else can operate it while the suit is worn.
    [DataField]
    public TimeSpan? StripDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public EntProtoId<InstantActionComponent> ToggleAction = "ActionHardsuitInjectorToggle";

    [DataField]
    public EntProtoId<InstantActionComponent> InjectAction = "ActionHardsuitInjectorInject";

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleActionEntity;

    [DataField, AutoNetworkedField]
    public EntityUid? InjectActionEntity;

    [DataField] public SoundSpecifier InjectSound = new SoundPathSpecifier("/Audio/Items/hypospray.ogg");
    [DataField] public SoundSpecifier OpenSound = new SoundPathSpecifier("/Audio/Machines/screwdriveropen.ogg");
    [DataField] public SoundSpecifier CloseSound = new SoundPathSpecifier("/Audio/Machines/screwdriverclose.ogg");
    [DataField] public SoundSpecifier EmptySound = new SoundPathSpecifier("/Audio/Weapons/Guns/Empty/empty.ogg");
}
```

Notes (each checked against the code):

- Field shapes follow `SelfExtinguisherComponent` (`[DataField, AutoNetworkedField] EntityUid? ActionEntity`;
  `TimeOffsetSerializer` + `AutoPausedField` on the cooldown; the same attribute set is used in
  `Content.Goobstation.Shared/Projectiles/ProjectileImmunityComponent.cs`). If `EntProtoId<InstantActionComponent>`
  does not convert to the `string` parameter of `EnsureAction`, use plain `EntProtoId` as `SelfExtinguisherComponent`
  does.
- `[AlwaysPushInheritance]`: `SerializationManager.PushInheritanceDefinition`
  (`RobustToolbox/Robust.Shared/Serialization/Manager/SerializationManager.Composition.cs`) merges a field that both
  parent and child define only when it has `InheritanceBehavior.Always`; `ItemSlot` is a `[DataDefinition]`, so the
  merge is then field by field. `SolutionComponent.Solution` uses the same attribute.
- Prototype save test: nothing serialised changes at spawn. Action entities are created at MapInit only (the test's
  entities are not map-initialised); `ItemSlot.Locked`, `ItemSlot.Name`, `ItemSlot.StartingItem` and
  `ItemSlotsComponent.Slots` are `[DataField(readOnly: true)]`; `TimeOffsetSerializer.Write` returns "0" before
  map-init; the container and the `ItemSlots` component are declared in YAML (2.6). They must be declared, because
  `AddItemSlot` otherwise adds a component and a container at spawn.
- `ItemSlot` is `[Access(typeof(ItemSlotsSystem))]`: our code never writes `Locked`, it calls
  `ItemSlotsSystem.SetLock(uid, CartridgeSlotId, locked)`.
- Always resolve the slot with `ItemSlotsSystem.TryGetSlot(uid, CartridgeSlotId, out var slot)` instead of using
  `comp.CartridgeSlot` directly: on the client `HandleItemSlotsState` can register a fresh `ItemSlot` object for the
  key before our `ComponentInit` runs.

### 2.3 Events (`HardsuitInjectorEvents.cs`)

```csharp
public sealed partial class HardsuitInjectorToggleActionEvent : InstantActionEvent;
public sealed partial class HardsuitInjectorInjectActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class HardsuitInjectorToggleDoAfterEvent : DoAfterEvent
{
    /// The state the compartment should end up in.
    public bool Open;

    public HardsuitInjectorToggleDoAfterEvent(bool open)
    {
        Open = open;
    }

    public override DoAfterEvent Clone() => this;
}
```

Shape of `ClothingEquipDoAfterEvent` (`Content.Shared/Clothing/Components/ClothingComponent.cs`). Action events are
raised on the suit: the action lives in the suit's action container and `ActionComponent.RaiseOnUser` is false by
default (`SharedActionsSystem.PerformAction` targets the container).

### 2.4 Shared system `HardsuitInjectorSystem`

Dependencies: `IGameTiming`, `INetManager`, `ISharedAdminLogManager`, `ActionContainerSystem`, `SharedActionsSystem`,
`ItemSlotsSystem`, `InventorySystem`, `SharedStrippableSystem`, `SharedDoAfterSystem`, `SharedPopupSystem`,
`SharedAudioSystem`, `MobStateSystem`.

| Subscription (on `HardsuitInjectorComponent`) | What it does |
|---|---|
| `ComponentInit` | `_itemSlots.AddItemSlot(uid, CartridgeSlotId, comp.CartridgeSlot)`, then `_itemSlots.SetLock(uid, CartridgeSlotId, !comp.Open)`. Re-deriving the lock from `Open` also repairs map-saved suits (`Locked` is not saved). |
| `ComponentRemove` | `_itemSlots.RemoveItemSlot(uid, comp.CartridgeSlot)` (it returns early while the entity is terminating). If `!TerminatingOrDeleted(uid)`: `_actionContainer.RemoveAction(comp.ToggleActionEntity, logMissing: false)` and the same for the inject action (both accept null). |
| `MapInitEvent` | `_actionContainer.EnsureAction(uid, ref comp.ToggleActionEntity, comp.ToggleAction)`; same for the inject action; `_actions.SetToggled(comp.ToggleActionEntity, comp.Open)`; `_actions.SetUseDelay(comp.InjectActionEntity, comp.Cooldown)`; `Dirty`. The pre-loaded cartridge needs no code: `ItemSlotsSystem.OnMapInit` spawns `StartingItem` for every registered slot. |
| `GetItemActionsEvent` | Return unless `args.SlotFlags is { } flags && (flags & comp.RequiredSlot) != SlotFlags.NONE`. Then `args.AddAction(comp.ToggleActionEntity)` and `args.AddAction(comp.InjectActionEntity)` (the null-tolerant overload). Removal on unequip is done by `SharedActionsSystem.OnDidUnequip` (`RemoveProvidedActions`). |
| `HardsuitInjectorToggleActionEvent` | `SetOpen(ent, !comp.Open, args.Performer)`; `args.Handled = true`. Predicted. |
| `GetVerbsEvent<EquipmentVerb>` and `InventoryRelayedEvent<GetVerbsEvent<EquipmentVerb>>` | Both call `AddVerbs(ent, args)` / `AddVerbs(ent, args.Args)`. `InventorySystem.OnGetEquipmentVerbs` relays the event to every equipped item that is not strip-hidden from the user, which is what puts the verbs on the wearer's context menu. |
| `HardsuitInjectorToggleDoAfterEvent` | Return if `args.Cancelled`, `args.Handled`, `args.Target == null`, or `!TryGetWearer(ent, out var wearer) || wearer != args.Target`. `SetOpen(ent, args.Open, args.User)`. `_adminLogger.Add(LogType.Stripping, LogImpact.Low, $"{ToPrettyString(args.User):actor} {(args.Open ? "opened" : "closed")} the injector compartment of {ToPrettyString(ent):item} worn by {ToPrettyString(wearer):target}")`. `args.Handled = true`. |
| `ExaminedEvent` | If `args.IsInDetailsRange`: push one of the four state lines; if `NextInjectTime > CurTime` push the recycling line with `Math.Ceiling` seconds (`args.PushMarkup`). |

`AddVerbs(Entity<HardsuitInjectorComponent> ent, GetVerbsEvent<EquipmentVerb> args)`:

1. Return unless `args.CanAccess && args.CanInteract && args.CanComplexInteract && args.Hands != null`
   (gate of `SharedSelfExtinguisherSystem.OnGetVerbs` plus the hands check of `ToggleableClothingSystem.OnGetVerbs`).
   For equipment verbs `SharedVerbSystem.GetLocalVerbs` already ORs in `SharedInteractionSystem.CanAccessEquipment`.
2. `worn = TryGetWearer(ent, out var wearer)`; `other = worn && wearer != args.User`. If `other && comp.StripDelay == null`:
   return (same rule as `ToggleableClothingSystem.OnGetVerbs`).
3. Verb **Open / Close injector compartment** (text `hardsuit-injector-verb-open` / `-close`; icons
   `/Textures/Interface/VerbIcons/open.svg.192dpi.png` / `close.svg.192dpi.png`). `Act`:
   `other` -> `StartToggleDoAfter(ent, user, wearer, open: !comp.Open)`; otherwise `SetOpen(ent, !comp.Open, user)`.
4. Only when `other && comp.Open`, with the slot from `TryGetSlot`:
   - **Load cartridge into injector** (`insert.svg.192dpi.png`) when `args.Using is { } used`, `!slot.HasItem` and
     `_itemSlots.CanInsert(ent, slot, used, args.User)`. `Act`: `TryLoadFromHand(ent, user)`.
   - **Eject injector cartridge** (`eject.svg.192dpi.png`) when `slot.HasItem`. `Act`:
     `_itemSlots.TryEjectToHands(ent, slot, user)`; on success and `_net.IsServer`, popup
     `hardsuit-injector-popup-ejected-by-other` to the wearer.

   The wearer needs neither: `ItemSlotsSystem`'s own insert/eject verbs (`AddInteractionVerbs`,
   `AddAlternativeVerbs`) and click-to-insert work on the suit entity for them. Those stock verbs are gated on
   `args.CanAccess` without the equipment exception, so other people do not get them on a worn suit.
   `ItemSlotsSystem.Insert` writes a `LogType.Action` admin log for every insert with a user.

`StartToggleDoAfter` (shape of `ToggleableClothingSystem.StartDoAfter`, with our event, `Hidden = stealth`, and
without that method's hard-coded English popup):

```csharp
var (time, stealth) = _strippable.GetStripTimeModifiers(user, wearer, ent.Owner, ent.Comp.StripDelay.Value);
var args = new DoAfterArgs(EntityManager, user, time,
    new HardsuitInjectorToggleDoAfterEvent(open), ent.Owner, wearer, ent.Owner)
{
    BreakOnDamage = true,
    BreakOnMove = true,
    DistanceThreshold = 2,
    FaceTarget = false,
    Hidden = stealth,
};
if (!_doAfter.TryStartDoAfter(args))
    return;
if (!stealth)
    _popup.PopupEntity(Loc.GetString("strippable-component-alert-owner-interact",
        ("user", Identity.Entity(user, EntityManager)), ("item", ent.Owner)), wearer, wearer, PopupType.Large);
```

`strippable-component-alert-owner-interact` is the existing official string. `GetStripTimeModifiers`
(`Content.Shared/Strip/SharedStrippableSystem.cs`) raises `BeforeItemStrippedEvent`, `BeforeStripEvent` and
`BeforeGettingStrippedEvent`, so thieving gloves and similar modifiers apply for free.

Public API (the server system and the tests use it; these methods are the only writers of the component):

```csharp
public bool TryGetWearer(Entity<HardsuitInjectorComponent> ent, out EntityUid wearer);
    // _inventory.InSlotWithFlags(ent.Owner, ent.Comp.RequiredSlot) ? Transform(ent).ParentUid : false
public void SetOpen(Entity<HardsuitInjectorComponent> ent, bool open, EntityUid? user);
    // no-op if unchanged; Open = open; Dirty; _itemSlots.SetLock(ent.Owner, CartridgeSlotId, !open);
    // _actions.SetToggled(ToggleActionEntity, open); _audio.PlayPredicted(open ? OpenSound : CloseSound, ent, user);
    // if user != null: _popup.PopupClient(opened-loaded / opened-empty / closed, ent, user.Value)
public bool TryGetCartridge(Entity<HardsuitInjectorComponent> ent, out EntityUid cartridge);
public bool TryLoadFromHand(Entity<HardsuitInjectorComponent> ent, EntityUid user);
    // TryGetSlot + _itemSlots.TryInsertFromHand(ent, slot, user); on the server, if someone else wears the suit:
    // popup "loaded-by-other" to the wearer
public bool IsReady(Entity<HardsuitInjectorComponent> ent);           // CurTime >= NextInjectTime
public void StartCooldown(Entity<HardsuitInjectorComponent> ent);     // NextInjectTime = CurTime + Cooldown; Dirty;
                                                                      // _actions.SetCooldown(InjectActionEntity, Cooldown)
public TimeSpan ShortenCooldownForRescue(Entity<HardsuitInjectorComponent> ent);
    // if RescueCooldown == null or NextInjectTime <= CurTime: return remaining (zero if ready).
    // earliest = NextInjectTime - Cooldown + RescueCooldown; if earliest < NextInjectTime:
    //   NextInjectTime = earliest; Dirty; earliest > CurTime ? _actions.SetCooldown(InjectActionEntity, CurTime, earliest)
    //                                                        : _actions.ClearCooldown(InjectActionEntity)
    // returns the remaining wait (never negative)
```

Prediction: verbs are predicted at HEAD (`Content.Client/Verbs/VerbSystem.cs` raises `ExecuteVerbEvent` through
`RaisePredictiveEvent`; `SharedVerbSystem.HandleExecuteVerb` runs on both sides), and so are instant actions and
do-afters, so `PopupClient` and `PlayPredicted` are the right calls in `SetOpen`. Popups meant for someone other than
the acting player are sent from the server only (`_net.IsServer`).

### 2.5 Server system `HardsuitInjectorDosingSystem`

Dependencies: `IGameTiming`, `ISharedAdminLogManager`, `HardsuitInjectorSystem`, `SharedSolutionContainerSystem`,
`ReactiveSystem` (`Content.Shared/Chemistry/ReactiveSystem.cs`), `SharedPopupSystem`, `SharedAudioSystem`,
`EntityQuery<MobStateComponent>`.

Why server only: the trigger for automatic injection is server state and the cartridge is deleted. The manual button
works like Goob's `ActionActivateAutoInjectorEvent`, which is also handled only on the server: the client's predicted
`PerformAction` finds no handler (so predicts nothing), the server validates the request and raises the event.

| Piece | What it does |
|---|---|
| `[SubscribeLocalEvent]` `HardsuitInjectorInjectActionEvent` | Return if `args.Handled`. Check `TryGetWearer` equals `args.Performer`, then `TryInject(ent, wearer, automatic: false)`. `args.Handled = true` **only on `Injected`**: `SharedActionsSystem.PerformAction` then removes the action cooldown and restarts it from the action's use delay, which MapInit set equal to `Cooldown`, so the button shows the right countdown. On failure: matching popup to the wearer (`-no-cartridge` with `EmptySound`, `-recycling` with seconds, `-cannot-inject`). |
| `[SubscribeLocalEvent]` `EntInsertedIntoContainerMessage` on `HardsuitInjectorComponent` | Return unless `args.Container.ID == CartridgeSlotId`, the suit is worn (`TryGetWearer`) and the wearer's `MobStateComponent.CurrentState == MobState.Critical`. `var wait = _injector.ShortenCooldownForRescue(ent)`. If `wait > 0`: popup `hardsuit-injector-popup-will-fire` (seconds) at the wearer for everyone in view. The injection itself is left to the scan (no deletion inside a container event). The MapInit starting cartridge is harmless here: an unworn suit returns early. |
| `Update(float frameTime)` | Every 0.5 s (a `TimeSpan _nextScan` compared with `CurTime`): `EntityQueryEnumerator<HardsuitInjectorComponent, TransformComponent>`; skip if `!AutoInject`; skip unless the parent has `MobStateComponent` with `CurrentState == MobState.Critical`; then `TryAutoInject`. Cost: one component lookup per suit per scan. |
| `public bool TryAutoInject(Entity<HardsuitInjectorComponent?> suit)` | Per-suit body of the scan, public so tests can call it in the tick they force a mob state: resolve; `AutoInject`; worn in `RequiredSlot`; wearer critical; `TryInject(..., automatic: true) == Injected`. |
| `TryInject(suit, wearer, automatic)` returning `Injected / NoCartridge / Recycling / Blocked` | Below. |

`TryInject`, mirroring the essentials of `InjectorSystem.TryInject`
(`Content.Shared/Chemistry/EntitySystems/InjectorSystem.cs`, lines 498-546 at HEAD):

1. `!_injector.IsReady(suit)` -> `Recycling`.
2. `!_injector.TryGetCartridge(suit, out var cartridge)` or `!TryComp<SolutionCartridgeComponent>(cartridge, out var cart)`
   or `cart.Solution.Volume <= 0` -> `NoCartridge`.
3. `HasComp<BlockInjectionComponent>(wearer)` -> `Blocked`.
4. `!_solutions.TryGetInjectableSolution(wearer, out var soln, out var target)` or `target.AvailableVolume <= 0` -> `Blocked`.
5. `var dose = cart.Solution.Clone();` if `dose.Volume > target.AvailableVolume`, trim it with
   `dose.SplitSolution(target.AvailableVolume)` (keep the split-off part as the dose).
6. `_reactive.DoEntityReaction(wearer, dose, ReactionMethod.Injection);` `_solutions.Inject(wearer, soln.Value, dose);`
7. `QueueDel(cartridge)` (the hand-held injectors also destroy theirs: `SolutionCartridgeSystem.OnHyposprayInjected`).
8. `_injector.StartCooldown(suit)`.
9. `_audio.PlayPvs(comp.InjectSound, wearer)`; popup to the wearer (`-fired-auto` or `-fired-self`,
   `PopupType.Medium`); `-fired-others` to `Filter.PvsExcept(wearer)`.
10. Admin log:
    `_adminLogger.Add(automatic ? LogType.ForceFeed : LogType.Ingestion, LogImpact.Medium, $"{ToPrettyString(suit):using} worn by {ToPrettyString(wearer):target} {(automatic ? "auto-injected" : "injected on the wearer's command")} a solution {SharedSolutionContainerSystem.ToPrettyString(dose):solution} from {ToPrettyString(cartridge):cartridge}")`.

A cartridge is always full or gone: `SolutionCartridgeSystem` copies `SolutionCartridgeComponent.Solution` into a
hand-held injector on insertion and clears the injector on removal, never touching the cartridge's own data.

Deliberately **not** raised: `SelfBeforeInjectEvent` (user-side fumbling, e.g. clumsy) and `TargetBeforeInjectEvent`.
At HEAD nothing cancels `TargetBeforeInjectEvent`; its only subscriber is an achievement counter in
`Content.Goobstation.Server/Achievements/Conditions/InteractionConditions.cs`, which a suit shot should not feed.

No `MobStateChangedEvent` subscription. Reasons: `MobStateSystem.ChangeState`
(`Content.Shared/Mobs/Systems/MobStateSystem.StateMachine.cs`) raises it twice as a broadcast (on the mob and on its
nerve-system entity); suits already worn when a map loads get no equip event; and the state-based scan gives "fires
when ready" with no bookkeeping.

### 2.6 Prototypes

#### Abstract parent - `Resources/Prototypes/_GraveShift/Entities/Clothing/OuterClothing/hardsuit_injector.yml`

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later

# Emergency injector compartment for hardsuits.
# Put this FIRST in a suit's `parent:` list. The first-listed parent wins for ContainerContainer.containers, and the
# cartridge container has to be declared or the prototype save test fails.
- type: entity
  abstract: true
  id: ClothingOuterHardsuitInjector
  components:
  - type: HardsuitInjector
    cartridgeSlot:
      name: hardsuit-injector-slot-name
      insertVerbText: hardsuit-injector-verb-load
      ejectVerbText: hardsuit-injector-verb-eject
      lockedFailPopup: hardsuit-injector-slot-closed
      priority: -1
      whitelist:
        tags:
        - AutoinjectorCartridge
  - type: ItemSlots
  - type: ContainerContainer
    containers:
      toggleable-clothing: !type:Container {}
      hardsuit-injector-cartridge: !type:ContainerSlot {}
  - type: GuideHelp
    guides:
    - HardsuitInjector
```

Details that matter:

- **Parent order.** `SerializationManager.PushComposition(type, parents[], child)` applies parents in list order and
  an ordinary field is only taken from a parent when the node does not have it yet, so the child wins, then the
  earliest-listed parent. `ContainerManagerComponent.Containers` is such a field; `ClothingOuterHardsuitBase`
  (`Resources/Prototypes/Entities/Clothing/OuterClothing/base_clothingouter.yml`) declares only
  `toggleable-clothing: !type:Container {}`. None of the three hardsuit files redeclares `ContainerContainer`
  (grep at HEAD); the paramedic suit in `softsuits.yml` does and needs the line inline.
- **No `whitelistFailPopup`.** `ItemSlotsSystem.TryInsertWithConditions` (`ItemSlotsSystem.Goob.cs`) would show it
  for every non-cartridge item used on the suit. `lockedFailPopup` is only shown for items that pass the whitelist.
- **`priority: -1`** keeps the paramedic suit's power cell (`cell_slot`, priority 0) ahead of the cartridge.
- No ancestor of any hardsuit declares `GuideHelp` (grep at HEAD), so nothing is overridden.
  `GuideHelpComponent` is client-only and in the server's ignored-component list.

Per-suit use is a one-line edit, for example:

```yaml
  parent: [ClothingOuterHardsuitInjector, ClothingOuterHardsuitBase, BaseCommandContraband] # GraveShift: injector compartment
  id: ClothingOuterHardsuitMedical
```

and, for a suit that starts loaded, a block at the end of its component list:

```yaml
  - type: HardsuitInjector # GraveShift: starts loaded
    cartridgeSlot:
      startingItem: CartridgeEpinephrine
```

Per-suit tuning uses the same component: `cooldown`, `rescueCooldown`, `stripDelay`, `autoInject`.

#### Actions - `Resources/Prototypes/_GraveShift/Actions/hardsuit_injector.yml`

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later

- type: entity
  parent: BaseAction
  id: ActionHardsuitInjectorToggle
  categories: [ HideSpawnMenu ]
  components:
  - type: Action
    itemIconStyle: BigAction
    icon:
      sprite: _Goobstation/Objects/Specific/Medical/cartridge.rsi
      state: base
    useDelay: 1
  - type: InstantAction
    event: !type:HardsuitInjectorToggleActionEvent {}

- type: entity
  parent: BaseAction
  id: ActionHardsuitInjectorInject
  categories: [ HideSpawnMenu ]
  components:
  - type: Action
    itemIconStyle: BigAction
    icon:
      sprite: _Goobstation/Actions/modsuit.rsi
      state: stim
    useDelay: 60 # overwritten from the suit's cooldown at MapInit
  - type: InstantAction
    event: !type:HardsuitInjectorInjectActionEvent {}
```

Shape of `ActionActivateAutoinjector` (`Resources/Prototypes/_Goobstation/Actions/security.yml`), but keeping the
defaults `checkCanInteract: true` and `checkConsciousness: true`. Names and descriptions come from Fluent
(`ent-ActionHardsuitInjectorToggle` with `.desc`; resolved by `LocalizationManager.Entity.cs`, a pattern Goob's
en-US locale already uses, e.g. `Resources/Locale/en-US/_Goobstation/blob/blob.ftl`).

#### Guide entry - `Resources/Prototypes/_GraveShift/Guidebook/medical.yml`

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later

- type: guideEntry
  id: HardsuitInjector
  name: guide-entry-hardsuit-injector
  text: "/ServerInfo/_GraveShift/Guidebook/Medical/HardsuitInjector.xml"
```

Registered the way Goob registers `MedicalPatches` and `Virology`: an entry prototype
(`Resources/Prototypes/_Goobstation/Guidebook/medical.yml`) plus a line in `children` of `Medical` in
`Resources/Prototypes/Guidebook/medical.yml`.

#### Cartridges (existing, reused unchanged)

| Prototype | Contents (10u) | Sources at HEAD |
|---|---|---|
| `CartridgeEpinephrine` "adrenaline" | Epinephrine 7, tranexamic acid 3 | `SecTechInventory` (2), medical + security techfab, Goob first-aid kit fill |
| `CartridgeSaline` "airloss" | Saline 7, Dexalin Plus 3 | `NanoMedPlusInventory` (4), SecTech (2), techfabs, `BoxAutoinjectorCartidges` |
| `CartridgeBicaridine` "brute" | Bicaridine 4, ibuprofen 4, salicylic acid 1, tranexamic acid 1 | NanoMed Plus (4), SecTech (2), techfabs, box |
| `CartridgeDermaline` "burn" | Kelotane 5, dermaline 4, leporazine 1 | NanoMed Plus (4), SecTech (2), techfabs, box |
| `CartridgeAtropine` "emergency" | Atropine 10 | NanoMed Plus (4), techfabs, ERT medic gear |
| `CartridgePuncturase`, `CartridgeEphedrine`, `CartridgeTirizene` | hostile / stimulant | emagged `MedicalTechFab` only (`SyndicateCatridgesStatic` in `emagStaticPacks`) |
| `CartridgeAmnestic` | amnestic | CentComm dispenser only |

Techfab packs: `ParamedHypoStatic` on `MedicalTechFab`, `SecurityHypoStatic` on `SecurityTechFab`
(`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`); recipes in
`Resources/Prototypes/_Goobstation/Recipes/Lathes/security.yml` (e.g. adrenaline: Glass 100 + Plasma 100, 1 s).
The box is in the security locker fill (`Resources/Prototypes/Catalog/Fills/Lockers/security.yml`).

### 2.7 Locale - `Resources/Locale/en-US/_GraveShift/hardsuit-injector/hardsuit-injector.ftl`

```ftl
# SPDX-License-Identifier: AGPL-3.0-or-later

ent-ActionHardsuitInjectorToggle = Injector compartment
    .desc = Open or close the cartridge compartment of your suit's emergency injector.
ent-ActionHardsuitInjectorInject = Fire suit injector
    .desc = Inject the loaded cartridge into yourself. The cartridge is used up.

hardsuit-injector-slot-name = injector cartridge
hardsuit-injector-slot-closed = The injector compartment is closed.

hardsuit-injector-verb-open = Open injector compartment
hardsuit-injector-verb-close = Close injector compartment
hardsuit-injector-verb-load = Load cartridge into injector
hardsuit-injector-verb-eject = Eject injector cartridge

hardsuit-injector-examine-closed-loaded = Its injector compartment is closed. The status light is [color=green]green[/color]: a cartridge is loaded.
hardsuit-injector-examine-closed-empty = Its injector compartment is closed. The status light is [color=red]red[/color]: no cartridge.
hardsuit-injector-examine-open-loaded = Its injector compartment is open and holds: [color=white]{$cartridge}[/color].
hardsuit-injector-examine-open-empty = Its injector compartment is open and empty.
hardsuit-injector-examine-recycling = The injector is recycling: ready in {$seconds} {$seconds ->
        [one] second
       *[other] seconds
    }.

hardsuit-injector-popup-opened-loaded = You open the injector compartment. It holds: {$cartridge}.
hardsuit-injector-popup-opened-empty = You open the injector compartment. It is empty.
hardsuit-injector-popup-closed = You close the injector compartment.
hardsuit-injector-popup-fired-self = Your suit injects you with the {$cartridge}.
hardsuit-injector-popup-fired-auto = Your suit's emergency injector fires!
hardsuit-injector-popup-fired-others = {CAPITALIZE(THE($wearer))}'s suit hisses as its injector fires.
hardsuit-injector-popup-no-cartridge = The injector clicks. No cartridge is loaded.
hardsuit-injector-popup-recycling = The injector is still recycling ({$seconds} s).
hardsuit-injector-popup-cannot-inject = The injector cannot deliver its dose.
hardsuit-injector-popup-loaded-by-other = {CAPITALIZE(THE($user))} loads a cartridge into your suit.
hardsuit-injector-popup-ejected-by-other = {CAPITALIZE(THE($user))} pulls the cartridge out of your suit.
hardsuit-injector-popup-will-fire = The injector is recycling. It will fire in {$seconds} s.
```

`$cartridge` is the cartridge's entity name (`Name(cartridge)`), `$wearer` and `$user` are
`Identity.Entity(...)`.

`Resources/Locale/en-US/_GraveShift/guidebook/guides.ftl`:

```ftl
# SPDX-License-Identifier: AGPL-3.0-or-later

guide-entry-hardsuit-injector = Suit Injector
```

26 message ids (2 entity names with descriptions, 23 feature strings, 1 guide name). One existing official string is
reused: `strippable-component-alert-owner-interact`.

### 2.8 Guidebook page - `Resources/ServerInfo/_GraveShift/Guidebook/Medical/HardsuitInjector.xml`

```xml
<!--
SPDX-License-Identifier: AGPL-3.0-or-later
-->

<Document>
# Suit Injector

Some hardsuits have an emergency injector built into the chest. It holds one autoinjector cartridge and can put the whole cartridge into the wearer.

<GuideEntityEmbed Entity="CartridgeEpinephrine"/>
<GuideEntityEmbed Entity="CartridgeBicaridine"/>
<GuideEntityEmbed Entity="CartridgeDermaline"/>

## Loading
- Use the [bold]Injector compartment[/bold] button to open the compartment, then click your suit with a cartridge.
- Close it again so nobody can swap your cartridge without you noticing.
- Looking closely at a suit shows a green light if it is loaded and a red one if it is empty.

## Firing
- [bold]Fire suit injector[/bold] injects the loaded cartridge into you. The cartridge is used up.
- If you go critical with a cartridge loaded, the suit fires on its own.
- After firing, the injector needs a minute to recycle.

## Helping someone else
- Right-click the wearer and pick [bold]Open injector compartment[/bold]. It takes a few seconds and they will notice.
- Then, holding a cartridge, right-click them again and pick [bold]Load cartridge into injector[/bold].
- If the wearer is critical the suit fires the new cartridge almost at once.

The medical and security techfabs print cartridges, and the NanoMed Plus and SecTech sell them.
</Document>
```

Format of `Resources/ServerInfo/_Goobstation/Guidebook/Medical/Medicalpatches.xml`. Adjust the numbers in the text
to the owner's answers to D4, D6 and D7.

### 2.9 Existing files to touch (YAML only; each edit marked `# GraveShift`)

No existing C# file is touched. The list is for the **recommended** answers to D1, D2, D3, D6. Numbers are the
`parent:` line at HEAD.

| File | Prototype (parent line) | Edit |
|---|---|---|
| `Resources/Prototypes/Entities/Clothing/OuterClothing/hardsuits.yml` | `ClothingOuterHardsuitSecurity` (396; in no fill at HEAD, mapper-placeable), `ClothingOuterHardsuitBrigmedic` (442), `ClothingOuterHardsuitWarden` (480), `ClothingOuterHardsuitCap` (523), `ClothingOuterHardsuitEngineeringWhite` (573), `ClothingOuterHardsuitMedical` (625), `ClothingOuterHardsuitRd` (673), `ClothingOuterHardsuitSecurityRed` (727) | Put `ClothingOuterHardsuitInjector` first in `parent:`. |
| same | `ClothingOuterHardsuitSyndie` (813), `ClothingOuterHardsuitSyndieElite` (893), `ClothingOuterHardsuitSyndieCommander` (943), `ClothingOuterHardsuitDeathsquad` (1356), `ClothingOuterHardsuitCBURN` (1419) | Same. `ClothingOuterHardsuitSyndieMedic` (869) and the six `ClothingOuterHardsuitERT*` (1209-1334) inherit. |
| same | `ClothingOuterHardsuitMedical`, `ClothingOuterHardsuitBrigmedic` | `HardsuitInjector` block with `startingItem: CartridgeEpinephrine`. |
| same | the three Syndicate suits, `ClothingOuterHardsuitDeathsquad`, `ClothingOuterHardsuitCBURN` | `HardsuitInjector` block with `stripDelay: 5` and `startingItem: CartridgeEpinephrine`. |
| `Resources/Prototypes/Entities/Clothing/OuterClothing/softsuits.yml` | `ClothingOuterHardsuitVoidParamed` (107; parents `ClothingOuterEVASuitBase, ClothingOuterBaseToggleable`) | Parent first; add `hardsuit-injector-cartridge: !type:ContainerSlot {}` to its own `ContainerContainer` (it redeclares the dictionary for `cell_slot`, `toggleable-clothing`, `storagebase`); add the starting-item block. Its `ItemSlots` with `cell_slot` stays as is and merges with the parent's empty `ItemSlots`. |
| `Resources/Prototypes/_Goobstation/Entities/Clothing/OuterClothing/hardsuits.yml` | `ClothingOuterHardsuitBlueshieldLight` (63), `ClothingOuterVoidsuitSecurity` (223; the suit in `FillSuitStorageSecurity`; `ClothingOuterHardsuitDetective` inherits) | Parent first. |
| `Resources/Prototypes/_EinsteinEngines/Entities/Clothing/OuterClothing/hardsuits.yml` | `ClothingOuterHardsuitCombatOfficer` (48; its other parent is `ClothingOuterHardsuitCombatStandard`), `ClothingOuterHardsuitCombatMedical` (63), `ClothingOuterHardsuitCombatRiot` (108) | Parent first (the armory-crate suits of `Resources/Prototypes/_Goobstation/Catalog/Fills/Crates/armory.yml`); starting-item block on the medical one. |
| `Resources/Prototypes/Guidebook/medical.yml` | `Medical` | Add `- HardsuitInjector # GraveShift` to `children`. |
| `Resources/Prototypes/Catalog/VendingMachines/Inventories/medical.yml` | `NanoMedPlusInventory` | Add `CartridgeEpinephrine: 4 # GraveShift` next to the other cartridges (D6). |

Totals: 19 `parent:` lines, 9 short component blocks, 1 container line, 1 guidebook line, 1 vending line.

Side effect to accept or avoid: `ClothingSingulothArmor` (Goob, `parent: [BaseMagicalContraband,
ClothingOuterHardsuitEngineeringWhite]`) inherits the compartment from the Chief Engineer's suit. Accepting it is
harmless; to avoid it, leave the Chief Engineer's suit out of D1.

### 2.10 Art and sound - nothing new

| Use | Asset (already in the repository) | Note |
|---|---|---|
| "Fire suit injector" icon | `Resources/Textures/_Goobstation/Actions/modsuit.rsi`, state `stim` | referenced in place; its `meta.json` licence line untouched |
| "Injector compartment" icon | `Resources/Textures/_Goobstation/Objects/Specific/Medical/cartridge.rsi`, state `base` | CC-BY-SA-3.0, referenced in place |
| Verb icons | `Resources/Textures/Interface/VerbIcons/open.svg.192dpi.png`, `close…`, `insert…`, `eject…` | official; all four exist |
| Injection | `/Audio/Items/hypospray.ogg` | mono (Vorbis header checked: 1 channel) |
| Open / close | `/Audio/Machines/screwdriveropen.ogg`, `/Audio/Machines/screwdriverclose.ogg` | mono (checked) |
| Dry click | `/Audio/Weapons/Guns/Empty/empty.ogg` | mono (checked) |
| Cartridge insert / eject | `ItemSlot` default sounds | official |

Optional later: a dedicated 32x32 `compartment` icon in a new
`Resources/Textures/_GraveShift/Actions/hardsuit_injector.rsi` (grey rounded rectangle with a white cross; easy to
script). Not needed.

---

## 3. Interaction with existing systems and what must not break

| System | Interaction | Guard |
|---|---|---|
| Goob `ToggleableClothing` (helmet attached to the suit) | Shares the suit's `ContainerContainer`. | The abstract parent redeclares `toggleable-clothing: !type:Container {}`; the prototype test asserts it for every injector suit. |
| Paramedic siren (`ToggleClothing`, `PowerCellSlot`, `ItemSlots` with `cell_slot`) | Same `ItemSlots` component gets a second slot at init. | `AddItemSlot` only adds a key; `priority: -1` keeps the cell first. |
| `ItemSlotsSystem` incl. Goob/Lavaland additions (`TryInsertWithConditions`, `InsertDelay`, `EjectDelay`) | Owns insert, eject, swap, sounds, the closed popup, insert admin logs, the starting item. | We call only its public API and set neither delay. |
| `SolutionCartridgeSystem` | Subscribes on `InjectorComponent` only. | Suits have no `InjectorComponent`; we only read `SolutionCartridgeComponent.Solution`. |
| Goob `ClothingAutoinjectorSystem` + its relay (`Content.Goobstation.Shared/Inventory/GoobInventorySystem.Relays.cs`) | None. | Not subscribed to, not modified. |
| `InjectorSystem` / hyposprays | None at runtime; we mirror its reaction-inject-log sequence. | - |
| Strip system | `GetStripTimeModifiers` and the standard alert string. | `EquipmentVerb`s, so the strip-hidden rule of `InventorySystem.OnGetEquipmentVerbs` applies. |
| Actions | Two more action entities in the suit's action container. | Created at MapInit only; granted only in the outer clothing slot. |
| Mob state / Shitmed | Read-only use of `MobStateComponent.CurrentState`. | No event subscription. |
| Goob medicine and cryo numbers | Untouched. The suit injects what a `ParamedHypo` would inject from the same cartridge, into the same injectable solution, with the same `ReactionMethod.Injection`. | No reagent, metabolism or cryo value changes; no cartridge holds a cryo-only medicine. |
| Contraband | Cartridges are `BaseSecurityMedicalContraband` (`allowedDepartments: [ Security, Medical ]`, `allowedJobs: [ BlueshieldOfficer ]`). | Command or other wearers carrying spares hold restricted items (risk 8). |

---

## 4. Balance

**Dose.** One whole cartridge, 10u. Adrenaline = 7u epinephrine + 3u tranexamic acid. Epinephrine at HEAD
(`Resources/Prototypes/Reagents/medicine.yml`) only heals while the mob is critical (asphyxiation -3, poison -0.5,
brute group -1, burn group -1 per tick) and starts doing damage from 20u in the body. One cartridge stabilises someone
just over the edge; it does not undo heavy damage. The brute cartridge is the strongest: Goob's own comment in the
prototype puts it at about 60 damage over a full spread.

**Why this is not an infinite heal.**

1. Every injection destroys a physical cartridge (techfab materials, or 2-4 per type per vending machine).
2. One injection per suit per recycle period, shared by button and automatic firing. Goob's hand-held cartridge
   injectors recycle in 30 s (`BaseCartridgeAutoinjector` / `ParamedHypo`, `UseDelay`) and 45 s (`SecHypo`). At 60 s
   the suit is the slower of a wearer's two cartridge tools.
3. The only shortcut is the rescue gap: it applies only when a cartridge is inserted while the wearer is critical
   (the wearer cannot do that themselves), never drops below 10 s between shots, and stops by itself when the wearer
   leaves crit.
4. Reloading needs a free hand and an open compartment; on someone else it needs the strip delay and warns them.

**Griefing by chemists.** Not possible through this feature: cartridges are sealed
(`SolutionCartridgeComponent.Solution` is a data field; a cartridge has no refillable, injectable or drawable
solution), the compartment accepts nothing else, and this design adds no empty cartridge.

**Traitors.** The three Syndicate cartridges fit by default (D5). Getting one needs an emag and a medical techfab;
using it needs the victim's suit unattended or a strip delay that warns the victim. Loads and injections are in the
admin log. Turning it off is YAML only: a new tag `HardsuitInjectorCartridge` (declared in a new
`Resources/Prototypes/_GraveShift/tags.yml`), added to the five medical cartridges' `Tag` lists and used as the
whitelist.

**Security and antagonist suits.** Mechanically identical; differences are data: security and command suits start
empty with a 3 s strip delay; medical-type suits start with adrenaline; Syndicate, ERT, CBURN and Death Squad suits
start with adrenaline and use a 5 s strip delay. Left out: the Juggernaut and the Cybersun, contractor, wizard,
changeling, pirate, clown/mime, santa, chrono-legionnaire and nanorep suits, and all MODsuits.

**Where cartridges come from.** Existing sources (medical techfab, security techfab, NanoMed Plus, SecTech, the
cartridge box in security lockers) plus, recommended (D6), four adrenaline cartridges in the NanoMed Plus. The
ChemVend and chemistry lab are deliberately not a source.

**Mapping.** Nothing new to map. Injector suits appear wherever their suits already do (`SuitStorageCMO`,
`SuitStorageSec`, `SuitStorageHOS`, `SuitStorageWarden`, `SuitStorageCaptain`, `SuitStorageCE`, `SuitStorageRD` in
`Resources/Prototypes/Catalog/Fills/Lockers/suit_storage.yml`, lockers, armory crates). A mapper who wants spare
cartridges on the map can place the cartridge prototypes or `BoxAutoinjectorCartidges`.

---

## 5. Tests

### 5.1 `HardsuitInjectorPrototypeTest : GameTest` (new; `GameTest` is the base `GuideEntryPrototypeTests` uses)

For every non-abstract entity prototype with `HardsuitInjectorComponent` (skip `Pair.IsTestPrototype`):

- it has `ItemSlotsComponent`, `ContainerManagerComponent` and `ClothingComponent`;
- `ContainerManagerComponent.Containers` contains `HardsuitInjectorComponent.CartridgeSlotId`, failure message "list
  ClothingOuterHardsuitInjector first in parent:, or declare the container on the suit";
- if it has `ToggleableClothingComponent`, `Containers` also contains that component's `ContainerId`;
- `ClothingComponent.Slots` shares a bit with `RequiredSlot`;
- `CartridgeSlot.Whitelist` is not null (catches a lost `AlwaysPushInheritance` merge);
- if `CartridgeSlot.StartingItem` is set, that prototype has `SolutionCartridgeComponent`.

Once: at least one such prototype exists and `ClothingOuterHardsuitMedical` is one (it is in every option of D1).

### 5.2 `HardsuitInjectorTest : InteractionTest` (new), `PlayerPrototype => "MobHuman"`

Test-only prototypes (`[TestPrototypes]`), so the tests do not depend on which real suits the owner picks:

- `HardsuitInjectorTestSuit`: `parent: [ClothingOuterHardsuitInjector, ClothingOuterHardsuitBase]`.
- `HardsuitInjectorTestSuitLoaded`: the same plus `cartridgeSlot: { startingItem: CartridgeEpinephrine }`.

Helper `Load(suit, proto)` on the server: `SetOpen(true, null)`, spawn the cartridge,
`ItemSlotsSystem.TryInsert(suit, CartridgeSlotId, cartridge, null)`, `SetOpen(false, null)`.
Mob states are forced with `MobStateSystem.ChangeMobState` and `TryAutoInject` is called in the same
`Server.WaitPost`, because damage numbers do not reliably reach a state on `MobHuman` (Shitmed caps per-part damage;
`DefibrillatorTest.KillAndReviveTest` is `[Ignore]`d at HEAD for that reason).

| Test | Steps | Assertions |
|---|---|---|
| `StartsClosedAndLocked` | Spawn the empty suit on the floor; `InteractUsing("CartridgeEpinephrine")`. | `Open` false; slot from `TryGetSlot` has `Locked == true`, `HasItem == false`; the cartridge is still in the player's hand. |
| `OpenAllowsLoadSwapAndEject` | `SetOpen(true)` on the server, run ticks, `InteractUsing("CartridgeEpinephrine")`, then `InteractUsing("CartridgeBicaridine")`. | Server and client components have `Open == true`; after the first interaction the slot holds `CartridgeEpinephrine`; after the second it holds `CartridgeBicaridine` and the hand holds the first. `TryEjectToHands` then empties the slot. |
| `StartingCartridgeSpawns` | Spawn `HardsuitInjectorTestSuitLoaded`. | Slot holds `CartridgeEpinephrine`; `Whitelist` not null; slot locked. |
| `WornSuitGrantsBothActions` | `InventorySystem.TryEquip(player, suit, "outerClothing", force: true)`; then unequip. | While worn `ActionsComponent.Actions` contains both action entities (non-null); after unequipping neither. |
| `ToggleActionFlipsState` | Worn; `SharedActionsSystem.PerformAction(player, toggleAction)` twice. | `Open` true then false; slot lock and `ActionComponent.Toggled` follow. |
| `ManualInjectConsumesCartridge` | Worn by the player, loaded; `PerformAction` with the inject action. | Cartridge deleted; slot empty; the wearer's injectable solution holds > 0 and <= 7u `Epinephrine` and > 0 `TranexamicAcid`; `NextInjectTime` is about `CurTime + Cooldown`. `Load` again and perform at once: cartridge still there. Run past the cooldown, perform: cartridge gone. |
| `ManualInjectWithoutCartridge` | Worn, empty; perform. | Nothing injected; `NextInjectTime` unchanged. |
| `AutoInjectOnlyWhenCritical` | `SpawnTarget("MobHuman")`, equip a loaded suit on it. `TryAutoInject` while alive; force `Dead`, call; force `Critical`, call. | false, false (cartridge still loaded), then true: cartridge deleted, epinephrine in the target, cooldown started. |
| `RescueLoadShortensRecycle` | Target wears a loaded suit, forced critical, `TryAutoInject` (fires). `Load` a second cartridge at once. | `NextInjectTime - CurTime` is about `RescueCooldown` (not `Cooldown`); `TryAutoInject` is false now and true after running `RescueCooldown` plus a few ticks (re-force `Critical` in the same post). |
| `ScanInjectsOnItsOwn` | Target wears a loaded suit; force `Critical`; `RunTicks` for one second of server time. | Cartridge deleted. The only test that exercises `Update`; if the forced state does not survive the ticks on `MobHuman`, drop this test (every other path goes through `TryAutoInject`). |
| `OtherPersonOpensAfterStripDelay` | Target wears the empty suit. `SharedVerbSystem.GetLocalVerbs(target, player, typeof(EquipmentVerb))`; `ExecuteVerb` on the one whose text is `Loc.GetString("hardsuit-injector-verb-open")`. | Verb exists; a few ticks later `Open` is still false; after `AwaitDoAfters()` `Open` is true. |
| `OtherPersonLoadsThroughOpenCompartment` | Target wears the empty suit, compartment set open; player holds `CartridgeEpinephrine`; get verbs, execute the "load" one. Then a second query with the compartment closed. | Slot holds the cartridge, hand empty; with the compartment closed no load or eject verb is offered. |

### 5.3 Existing tests that will exercise the feature

- `Content.YAMLLinter`: all new and edited prototypes (action ids, whitelist tag, guide id).
- `PrototypeSaveTest.UninitializedSaveTest`: fails if the container is not declared or the parent order is wrong.
- `EntityTest.SpawnAndDeleteAllEntitiesOnDifferentMaps`, `SpawnAndDeleteAllEntitiesInTheSameSpot`,
  `SpawnAndDirtyAllEntities`, `SpawnAndDeleteEntityCountTest`: spawn, MapInit (two actions, starting cartridge), dirty
  and delete every suit; the cartridge and actions are contained and die with the suit.
- `EntityTest.AllComponentsOneToOneDeleteTest`: adds the component alone to a bare, already map-initialised entity
  (no MapInit for us, so both action entities stay null) and removes it: `ComponentInit` and `ComponentRemove` must
  cope with a missing `ItemSlots` and null actions (PDA parity).
- `GuideEntryPrototypeTests`: parses the new guide page.
- `VendingMachineRestockTest`, `VendingInteractionTest`: cover the NanoMed Plus line of D6.
- No lathe, research, cargo or storage-fill prototypes are added.

---

## 6. Implementation plan (each step builds)

1. **Component and events.** Build.
2. **Shared system, slot and state.** `ComponentInit` / `ComponentRemove`, `SetOpen`, `TryGetWearer`,
   `TryGetCartridge`, `IsReady`, `StartCooldown`, `ShortenCooldownForRescue`, examine. Locale file. Build.
3. **Actions.** Action prototypes; `MapInitEvent`, `GetItemActionsEvent`, toggle handler. Build, YAML linter.
4. **Verbs and the strip-style do-after.** `AddVerbs`, `StartToggleDoAfter`, do-after handler, `TryLoadFromHand`. Build.
5. **Server dosing, manual.** Inject action handler and `TryInject`. Build.
6. **Server dosing, automatic.** `Update` scan, `TryAutoInject`, the insert handler for the rescue gap. Build.
7. **Abstract parent and one real suit** (`ClothingOuterHardsuitMedical`). Add `HardsuitInjectorPrototypeTest`. Run
   the YAML linter, that test, `PrototypeSaveTest`, `EntityTest`.
8. **Behaviour tests.** Run them.
9. **Roll out** to the suits the owner chose (2.9), including the paramedic special case, pre-loads and the 5 s strip
   delay. Re-run step 7's tests.
10. **Guidebook and supply.** Guide entry, page, `Medical.children`, guide locale, NanoMed Plus line if approved.
11. **Full pass.** Whole integration suite and linter, then a play test on the dev map: load, fire, crit, rescue by a
    second player, sabotage with a Syndicate cartridge.

---

## 7. Risks and open technical questions

1. **Not compiled.** Signatures were read from source; analyzer details (access analyzer around `ItemSlot`, handler
   shapes for the `[SubscribeLocalEvent]` generator, `EntProtoId<InstantActionComponent>` to `string`) are confirmed
   only by the first build. Fallbacks are named in 2.1 and 2.2.
2. **Parent order.** A wrong order fails `PrototypeSaveTest` and, with a clear message, the new prototype test.
   Alternative if the owner finds it fragile: declare the cartridge container on `ClothingOuterHardsuitBase` (one
   line in `base_clothingouter.yml`), which gives every hardsuit an unused empty container.
3. **Inheritance leaks.** Any future prototype that inherits from an injector suit gets the compartment (today:
   `ClothingSingulothArmor`, the dev-map HoS parade suit). There is no per-child opt-out short of not inheriting.
4. **Action cooldown bookkeeping.** `PerformAction` clears the action cooldown and restarts it from the use delay
   after a handled action, so the inject action's use delay must equal `Cooldown` (set at MapInit). A per-suit
   `cooldown` override therefore only works because MapInit copies it; changing `Cooldown` at runtime (VV) does not
   update the button.
5. **Manual injection is not predicted** (one round trip), like Goob's existing auto-injector button.
6. **Mob state in tests.** See 5.2; `ScanInjectsOnItsOwn` may have to be dropped.
7. **Half-second latency** between going critical and the shot (scan interval; one constant).
8. **Contraband wording.** Outside Security, Medical and the Blueshield, carrying cartridges shows as restricted.
9. **Action bar clutter.** Two more buttons per suit; four on the paramedic suit.
10. **Sabotage reports** with D5 at its recommended value; the admin log shows who loaded the cartridge and when it fired.
11. **The CentComm amnestic cartridge fits** (same tag); not obtainable by crew; D5's second option excludes it.
12. **Upstream merges** can conflict on the edited `parent:` lines.
13. **Later extensions, not in this design:** an "injector empty" chirp for critical wearers; a one-step open-and-load
    verb for rescuers; a retrofit kit for other hardsuits; a MODsuit module wrapping the component.

---

## 8. Owner decisions

All can be changed later with YAML only.

**D1. Which station hardsuits get the injector compartment?**
- *Medical and rescue suits only* - CMO, paramedic, brigmedic, medical combat suit.
- *Medical, security and command suits* (recommended) - adds the security suits, detective, warden, HoS, armory combat
  suits, Captain, Chief Engineer, Research Director, Blueshield.
- *Every station hardsuit* - also engineering, atmospherics, spationaut, salvage.

**D2. Do special forces and antagonists get it?**
- *Nobody outside the crew*.
- *Response teams only* - ERT, CBURN, Death Squad (eight edits; ERT suits inherit from the Syndicate ones).
- *Response teams and Syndicate suits* (recommended).

**D3. Do suits start with a cartridge loaded?**
- *All empty* / *Medical-type and special-forces suits start with adrenaline* (recommended) / *All loaded*.

**D4. Recycle time between two injections from the same suit?**
- *30 s* / *60 s* (recommended) / *120 s*.

**D5. May harmful Syndicate cartridges be loaded into a suit?**
- *Yes, any autoinjector cartridge fits* (recommended) / *No, only the five medical cartridges*.

**D6. Cartridge supply?**
- *No change* / *Add adrenaline cartridges to the NanoMed Plus* (recommended) / *NanoMed Plus plus a cargo crate*.

**D7. A rescuer loads a fresh cartridge into a critical wearer's suit that fired moments ago. When does it inject?**
- *After the full recycle time* (`rescueCooldown: null`).
- *After a short gap: at least 10 s since the last shot* (recommended; the default).
- *At once* (`rescueCooldown: 0`).

---

## 9. Defaults chosen (changeable later)

- Cartridges are Goob's existing ones; no new cartridge prototypes, no fillable cartridge.
- Whole cartridge per shot; cartridge destroyed.
- Automatic injection only in critical condition, never for dead or merely injured wearers.
- State-based scan every 0.5 s.
- Compartment starts closed; open or closed does not affect firing.
- Strip delay for others: 3 s on station suits, 5 s on Syndicate, ERT, CBURN, Death Squad suits. Loading and ejecting
  by others only through an already open compartment, instant, with a popup to the wearer.
- The wearer's buttons need consciousness and the ability to act.
- Species that block injections are not injected and keep the cartridge.
- Pre-loaded cartridge type: adrenaline (`CartridgeEpinephrine`).
- Juggernaut, Cybersun, contractor, wizard, changeling, pirate, clown and all MODsuits get no compartment.
- No held-item status line, no alert icon, no "injector empty" chirp, no new sprites or sounds, no client code.
- Guidebook page under Medical, linked from every injector suit through `GuideHelp`.
- Action names and descriptions come from Fluent `ent-` entries.
- Tests use test-only suit prototypes.

---

## 10. Notes for the orchestrating session

- Memory: the listing was empty; nothing here came from memory. Context7 needs authorisation in this environment and
  was not needed (no third-party library involved).
- Repository facts learned by reading the code, possibly worth keeping:
  - With several parents the earliest-listed parent wins for ordinary data fields
    (`SerializationManager.PushComposition`); `ContainerContainer.containers` is one, so a prototype that adds a
    container must redeclare the existing ones.
  - `MobStateSystem.ChangeState` broadcasts `MobStateChangedEvent` twice (mob, then nerve-system entity).
  - `DefibrillatorTest.KillAndReviveTest` is ignored because Shitmed caps per-part damage; tests should force mob
    states instead of dealing damage to `MobHuman`.
  - Nothing cancels `TargetBeforeInjectEvent` at HEAD; its only subscriber is a Goob achievement counter.
  - `ItemSlotsSystem` is split into partial files with Goob/Lavaland additions; a slot's `whitelistFailPopup` is
    shown for every item used on its owner.
  - No `_GraveShift` folder exists yet in any `Content.Goobstation.*` project, `Resources/Prototypes` or
    `Resources/ServerInfo`.
  - `Docs/imperial-feature-inventory.md` exists in the repository and was not opened, for clean-room reasons.

---

## 11. Changes from the draft

Verified and kept: the "sit beside both, reuse Goob's cartridges" decision; the PDA-style item slot with
`AlwaysPushInheritance`; the parent-first container rule; MapInit action creation; the strip-style do-after copied
from `ToggleableClothingSystem`; the server-side scan; all cited line numbers, prototype ids, supply sources, sound
files (mono) and icon states.

Corrected or changed:

1. **Wrong claim about `TargetBeforeInjectEvent`.** The draft said the Juggernaut suit blocks hyposprays through it.
   Nothing cancels that event at HEAD (only a code comment mentions the idea); the sole subscriber is an achievement
   counter. The Juggernaut is still left out, but as a plain design choice.
2. **Missed inheritance.** `ClothingSingulothArmor` inherits from the Chief Engineer's suit and would silently gain
   the compartment; now listed (1.5, 2.9, risk 3). The draft also did not say that `ClothingOuterHardsuitCombatOfficer`
   parents off `ClothingOuterHardsuitCombatStandard`; parent-first still works there.
3. **Rescue loading contradicted the brief.** The brief says a fresh cartridge put into an incapacitated wearer's
   suit triggers an injection. In the draft's default the typical case (suit fired at crit, rescuer arrives seconds
   later) did nothing for up to a minute. Added `RescueCooldown` (10 s default) and the insert handler; D7 now has
   three options expressed through that one field.
4. **Removed the "injector empty" chirp** (field, timer, sound, locale key, test): not in the brief, and noise when
   many people are down. Listed as a later extension.
5. **Removed the combined open-and-load do-after** (`LoadHeld`): others now open first (delay), then load (instant).
   Less code, and the load/eject verbs are simply "only when open", which is easier to reason about for griefing.
6. **Removed the `SpentCartridge` result** and its locale key: a cartridge is always full or gone; the defensive case
   folds into `NoCartridge`.
7. **Do-after is hidden when stripping is stealthy** (`Hidden = stealth`); the draft copied only the popup rule.
8. **`ComponentRemove` no longer touches actions while the entity is terminating**, and uses
   `ActionContainerSystem.RemoveAction(..., logMissing: false)`.
9. **`GetItemActionsEvent` check rewritten** for the nullable `SlotFlags`.
10. **Load verb uses `ItemSlotsSystem.CanInsert`** instead of a separate whitelist-system call (one dependency less).
11. **Locale:** examine and popup lines no longer use `INDEFINITE()` on a plain name string; ids reduced from 28 to 26.
12. **Tests:** dropped the invented threshold-only dummy mob (`HardsuitInjectorTestWearer`, unverified parents);
    added `RescueLoadShortensRecycle`; merged the alive/dead/critical cases; replaced the one-step load test.
13. **HEAD** is `ca0403038cd`, one commit after the draft's `7c19dfa1734`; the commit touches none of the files cited.
14. **Admin logs** now carry an explicit `LogImpact` and the third-party open/close log is spelled out.
