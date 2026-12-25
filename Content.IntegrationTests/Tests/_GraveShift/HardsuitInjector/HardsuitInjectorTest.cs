// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Server._GraveShift.HardsuitInjector;
using Content.Goobstation.Shared._GraveShift.HardsuitInjector;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.HardsuitInjector;

/// <summary>
/// Behaviour tests for the hardsuit injector compartment: loading, the wearer's actions, manual and automatic
/// injection, the shortened recycle time for a rescue reload and the verbs for other people.
/// </summary>
/// <remarks>
/// The tests use their own suit prototypes with short timers, so they neither depend on which real suits have a
/// compartment nor have to wait out a full recycle time. Mob states are forced, because damage numbers do not
/// reliably reach a state on a human.
/// </remarks>
[TestOf(typeof(HardsuitInjectorSystem))]
[TestOf(typeof(HardsuitInjectorDosingSystem))]
public sealed class HardsuitInjectorTest : InteractionTest
{
    private const string EmptySuit = "HardsuitInjectorTestSuit";
    private const string LoadedSuit = "HardsuitInjectorTestSuitLoaded";
    private const string Human = "MobHuman";
    private const string Adrenaline = "CartridgeEpinephrine";
    private const string Brute = "CartridgeBicaridine";
    private const string OuterSlot = "outerClothing";

    private static readonly ProtoId<ReagentPrototype> Epinephrine = "Epinephrine";
    private static readonly ProtoId<ReagentPrototype> TranexamicAcid = "TranexamicAcid";

    [TestPrototypes]
    private const string InjectorTestPrototypes = $@"
- type: entity
  parent: [ClothingOuterHardsuitInjector, ClothingOuterHardsuitEngineering]
  id: {EmptySuit}
  name: injector test suit
  components:
  - type: HardsuitInjector
    cooldown: 4
    rescueCooldown: 1
    stripDelay: 1

- type: entity
  parent: [ClothingOuterHardsuitInjector, ClothingOuterHardsuitEngineering]
  id: {LoadedSuit}
  name: loaded injector test suit
  components:
  - type: HardsuitInjector
    cooldown: 4
    rescueCooldown: 1
    stripDelay: 1
    cartridgeSlot:
      startingItem: {Adrenaline}
";

    // The player needs an inventory, a bloodstream and two hands.
    protected override string PlayerPrototype => Human;

    private HardsuitInjectorSystem Injector => SEntMan.System<HardsuitInjectorSystem>();
    private HardsuitInjectorDosingSystem Dosing => SEntMan.System<HardsuitInjectorDosingSystem>();
    private ItemSlotsSystem ItemSlots => SEntMan.System<ItemSlotsSystem>();
    private InventorySystem Inventory => SEntMan.System<InventorySystem>();
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private MobStateSystem MobStates => SEntMan.System<MobStateSystem>();
    private SharedVerbSystem Verbs => SEntMan.System<SharedVerbSystem>();
    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    #region Helpers

    private Entity<HardsuitInjectorComponent> SuitEnt(EntityUid suit)
    {
        return (suit, SEntMan.GetComponent<HardsuitInjectorComponent>(suit));
    }

    private ItemSlot Slot(EntityUid suit)
    {
        Assert.That(ItemSlots.TryGetSlot(suit, HardsuitInjectorComponent.CartridgeSlotId, out var slot),
            "The suit has no cartridge slot.");
        return slot!;
    }

    private string? PrototypeOf(EntityUid? uid)
    {
        return uid == null ? null : SEntMan.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID;
    }

    private async Task WaitSeconds(double seconds)
    {
        await RunTicks((int) Math.Ceiling(seconds / TickPeriod) + 1);
    }

    /// <summary>
    /// Spawns a suit without making it the interaction target.
    /// </summary>
    private async Task<EntityUid> SpawnSuit(string prototype)
    {
        return ToServer(await Spawn(prototype));
    }

    private async Task Equip(EntityUid wearer, EntityUid suit)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryEquip(wearer, suit, OuterSlot, silent: true, force: true),
                "Could not equip the suit.");
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Injector.TryGetWearer(SuitEnt(suit), out var actual));
            Assert.That(actual, Is.EqualTo(wearer));
        });
    }

    /// <summary>
    /// Opens the compartment, puts a new cartridge in and closes it again. Must run on the server thread.
    /// </summary>
    private EntityUid LoadNow(EntityUid suit, string prototype)
    {
        var ent = SuitEnt(suit);
        Injector.SetOpen(ent, true, null);

        var cartridge = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(suit).Coordinates);
        Assert.That(ItemSlots.TryInsert(suit, HardsuitInjectorComponent.CartridgeSlotId, cartridge, null),
            $"Could not load {prototype} into the suit.");

        Injector.SetOpen(ent, false, null);
        return cartridge;
    }

    private async Task<EntityUid> Load(EntityUid suit, string prototype)
    {
        var cartridge = EntityUid.Invalid;
        await Server.WaitAssertion(() => cartridge = LoadNow(suit, prototype));
        await RunTicks(2);
        return cartridge;
    }

    private EntityUid Cartridge(EntityUid suit)
    {
        Assert.That(Injector.TryGetCartridge(SuitEnt(suit), out var cartridge), "No cartridge is loaded.");
        return cartridge;
    }

    private FixedPoint2 ReagentIn(EntityUid mob, ProtoId<ReagentPrototype> reagent)
    {
        Assert.That(Solutions.TryGetInjectableSolution(mob, out _, out var solution),
            "The mob has no injectable solution.");
        return solution!.GetTotalPrototypeQuantity(reagent);
    }

    private Entity<ActionComponent> ActionEnt(EntityUid? action)
    {
        Assert.That(action, Is.Not.Null, "The suit has no action entity.");
        var ent = Actions.GetAction(action);
        Assert.That(ent, Is.Not.Null, "The suit's action entity is not an action.");
        return ent!.Value;
    }

    private async Task PerformToggle(EntityUid suit)
    {
        await Server.WaitAssertion(() =>
        {
            Actions.PerformAction(SPlayer, ActionEnt(SuitEnt(suit).Comp.ToggleActionEntity));
        });
        await RunTicks(3);
    }

    private async Task PerformInject(EntityUid suit)
    {
        await Server.WaitAssertion(() =>
        {
            Actions.PerformAction(SPlayer, ActionEnt(SuitEnt(suit).Comp.InjectActionEntity));
        });
        await RunTicks(3);
    }

    private Verb? FindVerb(EntityUid target, string locId)
    {
        var text = Loc.GetString(locId);
        return Verbs.GetLocalVerbs(target, SPlayer, typeof(EquipmentVerb)).FirstOrDefault(v => v.Text == text);
    }

    #endregion

    #region Compartment and cartridge slot

    [Test]
    public async Task StartsClosedAndLocked()
    {
        await AddAtmosphere();
        await SpawnTarget(EmptySuit);
        var suit = STarget!.Value;

        await InteractUsing(Adrenaline);

        await Server.WaitAssertion(() =>
        {
            var slot = Slot(suit);
            Assert.Multiple(() =>
            {
                Assert.That(SuitEnt(suit).Comp.Open, Is.False);
                Assert.That(slot.Locked, Is.True);
                Assert.That(slot.HasItem, Is.False);
                Assert.That(PrototypeOf(HandSys.GetActiveItem((SPlayer, Hands))),
                    Is.EqualTo(Adrenaline),
                    "The cartridge left the player's hand although the compartment is closed.");
            });
        });
    }

    [Test]
    public async Task OpenAllowsLoadSwapAndEject()
    {
        await AddAtmosphere();
        await SpawnTarget(EmptySuit);
        var suit = STarget!.Value;

        await Server.WaitPost(() => Injector.SetOpen(SuitEnt(suit), true, null));
        await RunTicks(5);

        Assert.Multiple(() =>
        {
            Assert.That(SuitEnt(suit).Comp.Open, Is.True);
            Assert.That(CEntMan.GetComponent<HardsuitInjectorComponent>(CTarget!.Value).Open,
                Is.True,
                "The open compartment was not networked to the client.");
        });

        await InteractUsing(Adrenaline);
        await RunTicks(5);

        var first = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            Assert.That(PrototypeOf(Slot(suit).Item), Is.EqualTo(Adrenaline));
            first = Slot(suit).Item!.Value;
        });

        await InteractUsing(Brute);
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var slot = Slot(suit);
            Assert.Multiple(() =>
            {
                Assert.That(PrototypeOf(slot.Item), Is.EqualTo(Brute), "The cartridge was not swapped.");
                Assert.That(HandSys.IsHolding((SPlayer, Hands), first),
                    "The swapped-out cartridge did not end up in the player's hands.");
            });

            Assert.That(ItemSlots.TryEjectToHands(suit, slot, SPlayer));
        });
        await RunTicks(5);

        await Server.WaitAssertion(() => Assert.That(Slot(suit).HasItem, Is.False));
    }

    [Test]
    public async Task StartingCartridgeSpawns()
    {
        await AddAtmosphere();
        await SpawnTarget(LoadedSuit);
        var suit = STarget!.Value;

        await Server.WaitAssertion(() =>
        {
            var slot = Slot(suit);
            Assert.Multiple(() =>
            {
                Assert.That(PrototypeOf(slot.Item), Is.EqualTo(Adrenaline));
                Assert.That(slot.Whitelist, Is.Not.Null, "The slot settings of the parent prototype were lost.");
                Assert.That(slot.Locked, Is.True);
            });
        });
    }

    #endregion

    #region Actions

    [Test]
    public async Task WornSuitGrantsBothActions()
    {
        await AddAtmosphere();
        var suit = await SpawnSuit(EmptySuit);
        await Equip(SPlayer, suit);

        await Server.WaitAssertion(() =>
        {
            var comp = SuitEnt(suit).Comp;
            var granted = SEntMan.GetComponent<ActionsComponent>(SPlayer).Actions;
            Assert.Multiple(() =>
            {
                Assert.That(comp.ToggleActionEntity, Is.Not.Null);
                Assert.That(comp.InjectActionEntity, Is.Not.Null);
            });
            Assert.Multiple(() =>
            {
                Assert.That(granted, Does.Contain(comp.ToggleActionEntity!.Value));
                Assert.That(granted, Does.Contain(comp.InjectActionEntity!.Value));
            });
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryUnequip(SPlayer, OuterSlot, silent: true, force: true),
                "Could not take the suit off.");
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var comp = SuitEnt(suit).Comp;
            var granted = SEntMan.GetComponent<ActionsComponent>(SPlayer).Actions;
            Assert.Multiple(() =>
            {
                Assert.That(granted, Does.Not.Contain(comp.ToggleActionEntity!.Value));
                Assert.That(granted, Does.Not.Contain(comp.InjectActionEntity!.Value));
            });
        });
    }

    [Test]
    public async Task ToggleActionFlipsState()
    {
        await AddAtmosphere();
        var suit = await SpawnSuit(EmptySuit);
        await Equip(SPlayer, suit);

        await PerformToggle(suit);
        await Server.WaitAssertion(() =>
        {
            var comp = SuitEnt(suit).Comp;
            Assert.Multiple(() =>
            {
                Assert.That(comp.Open, Is.True);
                Assert.That(Slot(suit).Locked, Is.False);
                Assert.That(ActionEnt(comp.ToggleActionEntity).Comp.Toggled, Is.True);
            });
        });

        await PerformToggle(suit);
        await Server.WaitAssertion(() =>
        {
            var comp = SuitEnt(suit).Comp;
            Assert.Multiple(() =>
            {
                Assert.That(comp.Open, Is.False);
                Assert.That(Slot(suit).Locked, Is.True);
                Assert.That(ActionEnt(comp.ToggleActionEntity).Comp.Toggled, Is.False);
            });
        });
    }

    #endregion

    #region Manual injection

    [Test]
    public async Task ManualInjectConsumesCartridge()
    {
        await AddAtmosphere();
        var suit = await SpawnSuit(EmptySuit);
        await Equip(SPlayer, suit);

        var first = await Load(suit, Adrenaline);
        await PerformInject(suit);

        await Server.WaitAssertion(() =>
        {
            var comp = SuitEnt(suit).Comp;
            var remaining = comp.NextInjectTime - STiming.CurTime;
            var cooldown = comp.Cooldown;
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.Deleted(first), "The cartridge was not used up.");
                Assert.That(Slot(suit).HasItem, Is.False);
                Assert.That(ReagentIn(SPlayer, Epinephrine), Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(ReagentIn(SPlayer, Epinephrine), Is.LessThanOrEqualTo(FixedPoint2.New(7)));
                Assert.That(ReagentIn(SPlayer, TranexamicAcid), Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(remaining, Is.LessThanOrEqualTo(cooldown));
                Assert.That(remaining, Is.GreaterThan(cooldown - TimeSpan.FromSeconds(1)));
            });
        });

        // A second cartridge cannot be fired while the injector is recycling.
        var second = await Load(suit, Adrenaline);
        await PerformInject(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(second), Is.False, "The injector fired while it was recycling.");
            Assert.That(Cartridge(suit), Is.EqualTo(second));
        });

        var wait = TimeSpan.Zero;
        await Server.WaitPost(() => wait = Injector.GetRemainingCooldown(SuitEnt(suit)));
        await WaitSeconds(wait.TotalSeconds + 0.25);

        await PerformInject(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(second), "The injector did not fire after it had recycled.");
        });
    }

    [Test]
    public async Task ManualInjectWithoutCartridge()
    {
        await AddAtmosphere();
        var suit = await SpawnSuit(EmptySuit);
        await Equip(SPlayer, suit);

        await PerformInject(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SuitEnt(suit).Comp.NextInjectTime, Is.EqualTo(TimeSpan.Zero));
                Assert.That(Injector.IsReady(SuitEnt(suit)));
                Assert.That(ReagentIn(SPlayer, Epinephrine), Is.EqualTo(FixedPoint2.Zero));
            });
        });
    }

    #endregion

    #region Automatic injection

    [Test]
    public async Task AutoInjectOnlyWhenCritical()
    {
        await AddAtmosphere();
        await SpawnTarget(Human);
        var wearer = STarget!.Value;
        var suit = await SpawnSuit(LoadedSuit);
        await Equip(wearer, suit);

        var cartridge = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            cartridge = Cartridge(suit);

            Assert.That(Dosing.TryAutoInject(suit), Is.False, "The suit fired for a healthy wearer.");

            MobStates.ChangeMobState(wearer, MobState.Dead);
            Assert.That(Dosing.TryAutoInject(suit), Is.False, "The suit fired for a dead wearer.");
            Assert.That(Cartridge(suit), Is.EqualTo(cartridge));
            Assert.That(Injector.IsReady(SuitEnt(suit)));

            MobStates.ChangeMobState(wearer, MobState.Critical);
            Assert.That(Dosing.TryAutoInject(suit), Is.True, "The suit did not fire for a critical wearer.");

            Assert.That(Injector.IsReady(SuitEnt(suit)), Is.False, "The recycle time did not start.");
            Assert.That(ReagentIn(wearer, Epinephrine), Is.GreaterThan(FixedPoint2.Zero));
        });
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(cartridge), "The cartridge was not used up.");
            Assert.That(Slot(suit).HasItem, Is.False);
        });
    }

    [Test]
    public async Task RescueLoadShortensRecycle()
    {
        await AddAtmosphere();
        await SpawnTarget(Human);
        var wearer = STarget!.Value;
        var suit = await SpawnSuit(LoadedSuit);
        await Equip(wearer, suit);

        var fired = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            MobStates.ChangeMobState(wearer, MobState.Critical);
            Assert.That(Dosing.TryAutoInject(suit), Is.True);
            fired = STiming.CurTime;
        });

        // The used cartridge is deleted at the end of the tick.
        await RunTicks(2);

        var second = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            MobStates.ChangeMobState(wearer, MobState.Critical);
            second = LoadNow(suit, Adrenaline);

            var comp = SuitEnt(suit).Comp;
            var rescue = comp.RescueCooldown;
            Assert.That(rescue, Is.Not.Null);

            var expected = fired + rescue!.Value;
            Assert.That(Math.Abs((comp.NextInjectTime - expected).TotalSeconds),
                Is.LessThan(0.05),
                "Loading into a critical wearer's suit did not cut the recycle time down to the rescue gap.");

            Assert.That(Dosing.TryAutoInject(suit), Is.False, "The suit fired before the rescue gap had passed.");
            Assert.That(Cartridge(suit), Is.EqualTo(second));

            // Taking the cartridge out and loading again must not cut the recycle time a second time.
            var shortened = comp.NextInjectTime;
            Injector.SetOpen(SuitEnt(suit), true, null);
            Assert.That(ItemSlots.TryEject(suit, HardsuitInjectorComponent.CartridgeSlotId, null, out _));
            Assert.That(ItemSlots.TryInsert(suit, HardsuitInjectorComponent.CartridgeSlotId, second, null));
            Injector.SetOpen(SuitEnt(suit), false, null);
            Assert.That(comp.NextInjectTime, Is.EqualTo(shortened), "Reloading undercut the rescue gap.");
        });

        var wait = TimeSpan.Zero;
        await Server.WaitPost(() => wait = Injector.GetRemainingCooldown(SuitEnt(suit)));
        await WaitSeconds(wait.TotalSeconds + 0.25);

        // The periodic scan may already have fired the injector if the forced state survived the wait.
        await Server.WaitPost(() =>
        {
            MobStates.ChangeMobState(wearer, MobState.Critical);
            Dosing.TryAutoInject(suit);
        });
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(second), "The suit did not fire once the rescue gap had passed.");
        });
    }

    [Test]
    public async Task ScanInjectsOnItsOwn()
    {
        await AddAtmosphere();
        await SpawnTarget(Human);
        var wearer = STarget!.Value;
        var suit = await SpawnSuit(LoadedSuit);
        await Equip(wearer, suit);

        var cartridge = EntityUid.Invalid;
        await Server.WaitAssertion(() => cartridge = Cartridge(suit));

        // The scan runs twice a second. Keep the wearer critical for up to two seconds.
        var ticks = (int) Math.Ceiling(2 / TickPeriod);
        for (var i = 0; i < ticks && !SEntMan.Deleted(cartridge); i++)
        {
            await Server.WaitPost(() => MobStates.ChangeMobState(wearer, MobState.Critical));
            await RunTicks(1);
        }

        await RunTicks(2);
        Assert.That(SEntMan.Deleted(cartridge), "The periodic scan did not fire the injector of a critical wearer.");
    }

    #endregion

    #region Other people

    [Test]
    public async Task OtherPersonOpensAfterStripDelay()
    {
        await AddAtmosphere();
        await SpawnTarget(Human);
        var wearer = STarget!.Value;
        var suit = await SpawnSuit(EmptySuit);
        await Equip(wearer, suit);

        await Server.WaitAssertion(() =>
        {
            var verb = FindVerb(wearer, "hardsuit-injector-verb-open");
            Assert.That(verb, Is.Not.Null, "No verb to open the compartment of somebody else's suit.");
            Verbs.ExecuteVerb(verb!, SPlayer, wearer);
        });

        await RunTicks(3);
        Assert.That(SuitEnt(suit).Comp.Open, Is.False, "The compartment opened without the strip delay.");

        await AwaitDoAfters();
        Assert.That(SuitEnt(suit).Comp.Open, Is.True, "The compartment did not open after the strip delay.");
    }

    [Test]
    public async Task OtherPersonLoadsThroughOpenCompartment()
    {
        await AddAtmosphere();
        await SpawnTarget(Human);
        var wearer = STarget!.Value;
        var suit = await SpawnSuit(EmptySuit);
        await Equip(wearer, suit);

        await Server.WaitPost(() => Injector.SetOpen(SuitEnt(suit), true, null));
        await RunTicks(3);

        await PlaceInHands(Adrenaline);

        await Server.WaitAssertion(() =>
        {
            var verb = FindVerb(wearer, "hardsuit-injector-verb-load");
            Assert.That(verb, Is.Not.Null, "No verb to load a cartridge through the open compartment.");
            Verbs.ExecuteVerb(verb!, SPlayer, wearer);
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(PrototypeOf(Slot(suit).Item), Is.EqualTo(Adrenaline));
                Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);
            });

            Assert.That(FindVerb(wearer, "hardsuit-injector-verb-eject"),
                Is.Not.Null,
                "No verb to pull the cartridge out through the open compartment.");
        });

        // A closed compartment offers neither loading nor ejecting to other people.
        await Server.WaitPost(() => Injector.SetOpen(SuitEnt(suit), false, null));
        await RunTicks(3);
        await PlaceInHands(Brute);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(FindVerb(wearer, "hardsuit-injector-verb-load"), Is.Null);
                Assert.That(FindVerb(wearer, "hardsuit-injector-verb-eject"), Is.Null);
                Assert.That(FindVerb(wearer, "hardsuit-injector-verb-open"), Is.Not.Null);
            });
        });
    }

    #endregion
}
